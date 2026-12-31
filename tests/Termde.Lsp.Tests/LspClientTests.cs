/**
* LspClientTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for LspClient against a fake server: the start, the order of what is sent,
* edits in both column units, requests and what goes wrong with them, what the server asks,
* and the shutdown.
*/

using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Termde.Core.Events;
using Termde.Core.Notifications;
using Termde.Core.Text;
using Termde.Lsp.Protocol;
using Termde.Sdk.LanguageServers;
using Termde.Sdk.Notifications;
using Termde.Sdk.Text;

namespace Termde.Lsp.Tests;

/**
* <summary>
* Tests for <see cref="LspClient"/>.
* </summary>
*/
public sealed class LspClientTests : IAsyncDisposable
{
    /** <summary>The address of the document tested with.</summary> */
    private const string Uri = "file:///project/a.x";

    /** <summary>Starts the fake server.</summary> */
    private readonly FakeStarter _starter = new();

    /** <summary>The notifications posted.</summary> */
    private readonly NotificationService _notifications = new(new EventBus(NullLogger<EventBus>.Instance), TimeProvider.System, NullLogger<NotificationService>.Instance);

    /** <summary>The client; null before it is started.</summary> */
    private LspClient? _client;

    /** <summary>What the server is described as.</summary> */
    private LanguageServerDefinition _definition = new() { Id = "fake", Name = "Fake", Languages = ["x"], Command = "fake" };

    /** <summary>The fake server.</summary> */
    private FakeServer Server => _starter.Servers[0];

    /** <inheritdoc/> */
    public async ValueTask DisposeAsync()
    {
        if (_client is not null)
        {
            await _client.DisposeAsync();
        }
    }

    /** <summary>The server is told who termde is, the project, and what it understands, then its settings, before anything else.</summary> */
    [Fact]
    public async Task TheServerIsStarted()
    {
        _definition = _definition with
        {
            Arguments = ["--stdio"],
            InitializationOptions = new JsonObject { ["fast"] = true },
            Settings = new JsonObject { ["fake"] = new JsonObject { ["Lint"] = "all" } },
        };
        LspClient client = Start();
        client.OpenDocument(Uri, "x", TextBuffer.FromText("a").Current);
        await client.Ready;
        await Until(() => Server.Received.Count == 4);

        Assert.Equal(["initialize", "initialized", "workspace/didChangeConfiguration", "textDocument/didOpen"], Server.Methods);
        JsonNode first = Server.Of("initialize")[0]!;
        Assert.Equal(Environment.ProcessId, first["processId"]!.GetValue<int>());
        Assert.Equal("termde", first["clientInfo"]!["name"]!.ToString());
        Assert.Equal("file:///project", first["rootUri"]!.ToString());
        Assert.Equal("""[{"uri":"file:///project","name":"project"}]""", first["workspaceFolders"]!.ToJsonString());
        Assert.Equal("""{"fast":true}""", first["initializationOptions"]!.ToJsonString());
        Assert.Equal("""["utf-16","utf-8"]""", first["capabilities"]!["general"]!["positionEncodings"]!.ToJsonString());
        Assert.True(first["capabilities"]!["workspace"]!["didChangeConfiguration"]!["dynamicRegistration"]!.GetValue<bool>());
        Assert.Equal("{}", Server.Of("initialized")[0]!.ToJsonString());
        Assert.Equal("""{"settings":{"fake":{"Lint":"all"}}}""", Server.Of("workspace/didChangeConfiguration")[0]!.ToJsonString());
        Assert.Equal("""{"textDocument":{"uri":"file:///project/a.x","languageId":"x","version":1,"text":"a"}}""", Server.Of("textDocument/didOpen")[0]!.ToJsonString());
        Assert.Equal(["--stdio"], _starter.Requests[0].Arguments);
        Assert.Equal("/project", _starter.Requests[0].WorkingDirectory);
        Assert.Equal(PositionEncoding.Utf16, client.Encoding);
    }

    /** <summary>A server that follows the edits it is sent has the same text, whatever it counts columns in and however it takes edits.</summary> */
    [Theory]
    [InlineData("utf-16", 2)]
    [InlineData("utf-8", 2)]
    [InlineData("utf-8", 1)]
    [InlineData(null, 2)]
    public async Task TheServerHasTheSameText(string? encoding, int change)
    {
        _starter.Initialize = new JsonObject
        {
            ["capabilities"] = new JsonObject { ["positionEncoding"] = encoding, ["textDocumentSync"] = new JsonObject { ["openClose"] = true, ["change"] = change } },
        };
        TextBuffer buffer = TextBuffer.FromText("naïve 日本 😀 x\nsecond\n\nlast é");
        LspClient client = Start();
        client.OpenDocument(Uri, "x", buffer.Current);
        buffer.Changed += (_, edit) => client.ChangeDocument(Uri, edit);
        Random random = new(4);
        string[] pieces = ["", "é", "😀", "\n", "日\nb", "plain"];
        for (int step = 0; step < 300; step++)
        {
            // Two places at once, so an edit has several changes; never inside a surrogate pair
            int[] places = [.. Enumerable.Range(0, 4).Select(_ => Whole(buffer.Current, random.Next(buffer.Current.Length + 1))).Order()];
            List<TextEdit> edits = [new(places[0], Math.Min(places[1] - places[0], 6), pieces[random.Next(pieces.Length)])];
            edits[0] = edits[0] with { Length = Whole(buffer.Current, edits[0].End) - edits[0].Offset };
            if (places[2] > places[1])
            {
                edits.Add(new TextEdit(places[2], 0, pieces[random.Next(pieces.Length)]));
            }

            buffer.Edit(edits);
            if (step % 20 == 0)
            {
                await Task.Yield();
                client.Notify("test/mark");
            }
        }

        client.Notify("test/end");
        await Until(() => Server.Of("test/end").Length == 1);
        Assert.Equal(buffer.Current.GetText(), Replay(encoding == "utf-8"));
        int[] versions = [.. Server.Of("textDocument/didChange").Select(sent => sent!["textDocument"]!["version"]!.GetValue<int>())];
        Assert.Equal(Enumerable.Range(2, versions.Length), versions);
    }

    /** <summary>Very many edits at once are sent as the whole text.</summary> */
    [Fact]
    public async Task ManyEditsAreOneText()
    {
        TextBuffer buffer = TextBuffer.FromText("a");
        LspClient client = Start();
        client.OpenDocument(Uri, "x", buffer.Current);
        buffer.Changed += (_, edit) => client.ChangeDocument(Uri, edit);
        for (int step = 0; step < 5000; step++)
        {
            buffer.Insert(0, "b");
        }

        client.Notify("test/end");
        await Until(() => Server.Of("test/end").Length == 1);

        Assert.Equal(buffer.Current.GetText(), Replay(isUtf8: false));
        Assert.InRange(Server.Of("textDocument/didChange").Length, 1, 4000);
    }

    /** <summary>A request comes after the edits made before it, and before those after it.</summary> */
    [Fact]
    public async Task ARequestKeepsItsPlace()
    {
        TextBuffer buffer = TextBuffer.FromText("a");
        LspClient client = Start();
        Server.Answers["test/ask"] = parameters => new JsonObject { ["asked"] = parameters!["n"]!.DeepClone() };
        client.OpenDocument(Uri, "x", buffer.Current);
        buffer.Changed += (_, edit) => client.ChangeDocument(Uri, edit);
        List<Task<JsonNode?>> answers = [];
        for (int step = 0; step < 50; step++)
        {
            buffer.Insert(0, "b");
            buffer.Insert(0, "c");
            answers.Add(client.RequestAsync("test/ask", new JsonObject { ["n"] = step }, TestContext.Current.CancellationToken));
        }

        JsonNode?[] all = await Task.WhenAll(answers);

        Assert.Equal(Enumerable.Range(0, 50), all.Select(answer => answer!["asked"]!.GetValue<int>()));

        // Two edits may go in one message or in two, as fast as the client takes them
        int edits = 0;
        foreach (JsonObject message in Server.Received)
        {
            edits += (message["params"]?["contentChanges"] as JsonArray)?.Count ?? 0;
            if (message["method"]?.ToString() == "test/ask")
            {
                Assert.Equal((message["params"]!["n"]!.GetValue<int>() + 1) * 2, edits);
            }
        }
    }

    /** <summary>A document is saved with its text when the server asks for it, and closed.</summary> */
    [Theory]
    [InlineData("""{ "openClose": true, "change": 1, "save": { "includeText": true } }""", """didOpen;didSave {"textDocument":{"uri":"file:///project/a.x"},"text":"a"};didClose""")]
    [InlineData("""{ "openClose": true, "change": 1, "save": true }""", """didOpen;didSave {"textDocument":{"uri":"file:///project/a.x"}};didClose""")]
    [InlineData("""{ "openClose": true, "change": 1 }""", "didOpen;didClose")]
    [InlineData("""{ "change": 1 }""", "")]
    [InlineData("1", """didOpen;didSave {"textDocument":{"uri":"file:///project/a.x"}};didClose""")]
    [InlineData("0", "")]
    [InlineData("null", "")]
    public async Task OnlyWhatTheServerWantsIsSent(string sync, string expected)
    {
        _starter.Initialize = new JsonObject { ["capabilities"] = new JsonObject { ["textDocumentSync"] = JsonNode.Parse(sync) } };
        LspClient client = Start();
        ITextSnapshot text = TextBuffer.FromText("a").Current;

        client.OpenDocument(Uri, "x", text);
        client.SaveDocument(Uri, text);
        client.CloseDocument(Uri);
        client.Notify("test/end");
        await Until(() => Server.Of("test/end").Length == 1);

        IEnumerable<string> sent = Server.Received.Where(message => message["method"]!.ToString().StartsWith("textDocument/", StringComparison.Ordinal))
            .Select(message => message["method"]!.ToString()["textDocument/".Length..] + (message["method"]!.ToString().EndsWith("didSave", StringComparison.Ordinal) ? $" {message["params"]!.ToJsonString()}" : string.Empty));
        Assert.Equal(expected, string.Join(';', sent));
    }

    /** <summary>A refused request says why, with the protocol's code.</summary> */
    [Fact]
    public async Task ARefusalIsTold()
    {
        LspClient client = Start();
        Server.Answers["test/ask"] = _ => new JsonObject { ["error"] = new JsonObject { ["code"] = -32801, ["message"] = "content modified" } };
        Server.Answers["test/nothing"] = _ => null;

        LanguageServerException refused = await Assert.ThrowsAsync<LanguageServerException>(() => client.RequestAsync("test/ask", null, TestContext.Current.CancellationToken));

        Assert.Equal((-32801, "content modified"), (refused.Code, refused.Message));
        Assert.Null(await client.RequestAsync("test/nothing", null, TestContext.Current.CancellationToken));
        Assert.All(Server.Received.Where(message => message["method"]?.ToString() == "test/nothing"), message => Assert.False(message.ContainsKey("params")));
    }

    /** <summary>A request taken back is taken back in the server too.</summary> */
    [Fact]
    public async Task ARequestIsTakenBack()
    {
        LspClient client = Start();
        using CancellationTokenSource source = new();
        Task<JsonNode?> asked = client.RequestAsync("test/slow", null, source.Token);
        await Until(() => Server.Of("test/slow").Length == 1);

        await source.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => asked);
        await Until(() => Server.Of("$/cancelRequest").Length == 1);
        Assert.Equal(Server.Received.Single(message => message["method"]?.ToString() == "test/slow")["id"]!.ToJsonString(), Server.Of("$/cancelRequest")[0]!["id"]!.ToJsonString());
    }

    /** <summary>A server that ends answers no more: requests waiting and new ones fail, and nothing hangs.</summary> */
    [Fact]
    public async Task ACrashFailsWhatWaits()
    {
        LspClient client = Start();
        await client.Ready;
        Task<JsonNode?> asked = client.RequestAsync("test/slow", null, TestContext.Current.CancellationToken);
        await Until(() => Server.Of("test/slow").Length == 1);

        Server.Exit(3);

        await Assert.ThrowsAsync<LanguageServerException>(() => asked.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        Assert.Equal(3, await client.Ended.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<LanguageServerException>(() => client.RequestAsync("test/slow", null, TestContext.Current.CancellationToken));
        client.Notify("test/nothing");
        client.CloseDocument(Uri);
    }

    /** <summary>A server that refuses to start, or exits as it starts, is not ready.</summary> */
    [Fact]
    public async Task AFailedStartIsTold()
    {
        _starter.Initialize = new JsonObject { ["error"] = new JsonObject { ["code"] = -32603, ["message"] = "no project" } };
        LanguageServerException refused = await Assert.ThrowsAsync<LanguageServerException>(() => Start().Ready);
        Assert.Equal("no project", refused.Message);
        await _client!.DisposeAsync();

        _starter.Initialize = null;
        _starter.Servers.Clear();
        LspClient client = Start();
        Task<JsonNode?> asked = client.RequestAsync("test/ask", null, TestContext.Current.CancellationToken);
        Server.WriteError("cannot open the project");
        Server.Exit(1);
        await Assert.ThrowsAsync<LanguageServerException>(() => client.Ready);
        await Assert.ThrowsAsync<LanguageServerException>(() => asked);
        Assert.Equal("cannot open the project", client.LastError);
    }

    /** <summary>What a server asks is answered, and a method nobody knows is refused.</summary> */
    [Fact]
    public async Task TheServersRequestsAreAnswered()
    {
        List<string> own = [];
        _definition = _definition with
        {
            Settings = new JsonObject { ["fake"] = new JsonObject { ["lint"] = new JsonObject { ["level"] = 2 } }, ["other.part"] = "x" },
            Handlers = new Dictionary<string, LanguageServerHandler>
            {
                ["fake/ask"] = (server, parameters, _) => Task.FromResult<JsonNode?>($"{server.Definition.Id} {parameters!["text"]}"),
                ["fake/told"] = (_, parameters, _) =>
                {
                    own.Add(parameters!["n"]!.ToString());
                    return Task.FromResult<JsonNode?>(null);
                },
            },
        };
        LspClient client = Start();
        await client.Ready;

        JsonObject settings = await Server.RequestAsync("workspace/configuration", JsonNode.Parse("""{ "items": [{ "section": "fake.lint" }, { "section": "fake.lint.level" }, { "section": "other.part" }, { "section": "none" }, {}] }"""));
        Assert.Equal("""[{"level":2},2,"x",null,{"fake":{"lint":{"level":2}},"other.part":"x"}]""", settings["result"]!.ToJsonString());
        Assert.Equal("""[{"uri":"file:///project","name":"project"}]""", (await Server.RequestAsync("workspace/workspaceFolders"))["result"]!.ToJsonString());
        Assert.True((await Server.RequestAsync("client/registerCapability", JsonNode.Parse("""{ "registrations": [] }"""))).ContainsKey("result"));
        Assert.True((await Server.RequestAsync("window/workDoneProgress/create", JsonNode.Parse("""{ "token": 1 }"""))).ContainsKey("result"));
        Assert.Equal("fake hello", (await Server.RequestAsync("fake/ask", new JsonObject { ["text"] = "hello" }))["result"]!.ToString());
        Assert.Equal(-32601, (await Server.RequestAsync("fake/unknown", new JsonObject()))["error"]!["code"]!.GetValue<int>());

        // Notifications are taken in their order
        for (int number = 0; number < 100; number++)
        {
            await Server.NotifyAsync("fake/told", new JsonObject { ["n"] = number });
        }

        await Server.NotifyAsync("fake/unknown", new JsonObject());
        await Server.RequestAsync("workspace/workspaceFolders");
        Assert.Equal(Enumerable.Range(0, 100).Select(number => $"{number}"), own);
    }

    /** <summary>A server's warnings and errors are shown to the user, and nothing less.</summary> */
    [Fact]
    public async Task MessagesAreShown()
    {
        LspClient client = Start();
        await client.Ready;
        await Server.NotifyAsync("window/showMessage", new JsonObject { ["type"] = 3, ["message"] = "indexing" });
        await Server.NotifyAsync("window/logMessage", new JsonObject { ["type"] = 1, ["message"] = "for the log" });
        await Server.NotifyAsync("window/showMessage", new JsonObject { ["type"] = 1, ["message"] = "no compiler" });

        Assert.True((await Server.RequestAsync("window/showMessageRequest", new JsonObject { ["type"] = 2, ["message"] = "Reload?" })).ContainsKey("result"));

        Assert.Equal([(NotificationSeverity.Error, "no compiler", "Fake"), (NotificationSeverity.Warning, "Reload?", "Fake")], _notifications.Recent.Select(posted => (posted.Severity, posted.Message, posted.Source!)));
    }

    /** <summary>A server is asked to shut down and to exit, and is stopped only when it does not.</summary> */
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheServerIsShutDown(bool stubborn)
    {
        LspClient client = Start();
        await client.Ready;
        Server.IsStubborn = stubborn;

        await client.DisposeAsync();

        Assert.Equal(stubborn, Server.WasKilled);
        Assert.Equal(stubborn ? ["shutdown"] : ["shutdown", "exit"], Server.Methods.Where(method => method is "shutdown" or "exit"));
        Assert.True(client.Ended.IsCompleted);
    }

    /**
    * <summary>
    * Starts the client.
    * </summary>
    * <returns>The client.</returns>
    */
    private LspClient Start()
    {
        _client = LspClient.Start(_definition, "/project", _starter, _notifications, NullLogger.Instance);
        return _client;
    }

    /**
    * <summary>
    * Moves an offset off the middle of a surrogate pair.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="offset">The offset.</param>
    * <returns>The offset, or the one after the pair.</returns>
    */
    private static int Whole(TextSnapshot text, int offset)
    {
        return offset > 0 && offset < text.Length && char.IsLowSurrogate(text.GetText(offset, 1)[0]) ? offset + 1 : offset;
    }

    /**
    * <summary>
    * Makes the document's text from the messages the server got, as a server does.
    * </summary>
    * <param name="isUtf8">Whether its columns are bytes of UTF-8.</param>
    * <returns>The text.</returns>
    */
    private string Replay(bool isUtf8)
    {
        // Kept as bytes in the server's own unit, so columns are used as they were sent
        Encoding encoding = isUtf8 ? Encoding.UTF8 : Encoding.Unicode;
        int unit = isUtf8 ? 1 : 2;
        List<byte> text = [.. encoding.GetBytes(Server.Of("textDocument/didOpen")[0]!["textDocument"]!["text"]!.ToString())];
        byte[] lineBreak = encoding.GetBytes("\n");
        int OffsetOf(JsonNode place)
        {
            int offset = 0;
            for (int line = place["line"]!.GetValue<int>(); line > 0; line--)
            {
                while (!lineBreak.SequenceEqual(text.GetRange(offset, unit)))
                {
                    offset += unit;
                }

                offset += unit;
            }

            return offset + (place["character"]!.GetValue<int>() * unit);
        }

        foreach (JsonNode? change in Server.Of("textDocument/didChange").SelectMany(sent => sent!["contentChanges"]!.AsArray()))
        {
            byte[] inserted = encoding.GetBytes(change!["text"]!.ToString());
            if (change["range"] is { } range)
            {
                int start = OffsetOf(range["start"]!);
                text.RemoveRange(start, OffsetOf(range["end"]!) - start);
                text.InsertRange(start, inserted);
            }
            else
            {
                text = [.. inserted];
            }
        }

        return encoding.GetString([.. text]);
    }

    /**
    * <summary>
    * Waits until something is true; fails after ten seconds.
    * </summary>
    * <param name="condition">The condition.</param>
    * <returns>A task that completes when it is true.</returns>
    */
    private static async Task Until(Func<bool> condition)
    {
        DateTime end = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < end, "The condition did not come true in ten seconds.");
            await Task.Delay(5);
        }
    }
}

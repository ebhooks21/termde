/**
* LanguageServerServiceTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the service that runs language servers: which files get which, the files'
* changes, crashes, changed definitions, trust, and the shutdown; and one real server.
*/

using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Termde.Core.Buffers;
using Termde.Core.Configuration;
using Termde.Core.Events;
using Termde.Core.Files;
using Termde.Core.LanguageServers;
using Termde.Core.Notifications;
using Termde.Core.Platform.Processes;
using Termde.Core.Tests;
using Termde.Lsp.Protocol;
using Termde.Sdk.Configuration;
using Termde.Sdk.LanguageServers;
using Termde.Sdk.Workspaces;

namespace Termde.Lsp.Tests;

/**
* <summary>
* Tests for <see cref="LanguageServerService"/>.
* </summary>
*/
public sealed class LanguageServerServiceTests : IAsyncDisposable
{
    /** <summary>The workspace's folder.</summary> */
    private readonly string _folder = Directory.CreateTempSubdirectory("termde-lsp-").FullName;

    /** <summary>The event bus.</summary> */
    private readonly EventBus _events = new(NullLogger<EventBus>.Instance);

    /** <summary>The editor's loop, run by the test.</summary> */
    private readonly TestEditorLoop _loop = new();

    /** <summary>The time, which only the test moves.</summary> */
    private readonly FakeTimeProvider _time = new();

    /** <summary>Starts the fake servers.</summary> */
    private readonly FakeStarter _starter = new();

    /** <summary>The workspace.</summary> */
    private readonly FakeWorkspace _workspace;

    /** <summary>The notifications posted.</summary> */
    private readonly NotificationService _notifications;

    /** <summary>The open files.</summary> */
    private readonly BufferManager _buffers;

    /** <summary>The servers known.</summary> */
    private readonly LanguageServerRegistry _registry;

    /** <summary>The service.</summary> */
    private LanguageServerService _service;

    /** <summary>Creates the service with two servers: one for Python and one for C.</summary> */
    public LanguageServerServiceTests()
    {
        _workspace = new FakeWorkspace(_folder);
        Settings settings = new();
        foreach (SettingDefinition setting in new FileSettings().GetSettings().Concat(new BufferSettings().GetSettings()))
        {
            settings.Register(setting);
        }

        _notifications = new NotificationService(_events, TimeProvider.System, NullLogger<NotificationService>.Instance);
        _buffers = new BufferManager(settings, _notifications, _events, _loop, _time, NullLogger<BufferManager>.Instance);
        _registry = new LanguageServerRegistry(
            () => [new Contributor([
                new LanguageServerDefinition { Id = "snake", Name = "Snake", Languages = ["python"], Command = "snake", RootMarkers = ["py.toml"] },
                new LanguageServerDefinition { Id = "sea", Name = "Sea", Languages = ["c", "cpp"], Command = "sea" },
            ])],
            _events);
        _service = Create(_starter, _starter);
        _service.Start();
    }

    /** <inheritdoc/> */
    public async ValueTask DisposeAsync()
    {
        await _service.DisposeAsync();
        _buffers.Dispose();
        _registry.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    /** <summary>A server is started for the first file of its language in a project, and has the others too.</summary> */
    [Fact]
    public void EachProjectHasAServer()
    {
        Write("one/py.toml", string.Empty);
        Open("one/a.py", "a");
        Open("one/deep/b.py", "b");
        Open("two/c.py", "c");
        Open("notes.txt", "n");
        _loop.Run(() => _buffers.CreateUntitled());

        Assert.Equal([Path.Combine(_folder, "one"), _folder], _starter.Requests.Select(request => request.WorkingDirectory));
        Until(() => Opened(0).Length == 2 && Opened(1).Length == 1);
        Assert.Equal(["one/a.py", "one/deep/b.py"], Opened(0));
        Assert.Equal(["two/c.py"], Opened(1));
        Until(() => _service.Servers.All(server => server.State == LanguageServerState.Running));
    }

    /** <summary>Edits, saves, and the close of a file are told to its server.</summary> */
    [Fact]
    public void AFileIsFollowed()
    {
        EditorBuffer buffer = Open("a.py", "a");
        _loop.Run(() => buffer.Text.Insert(1, "b"));
        _loop.Run(() => _ = _buffers.SaveAsync(buffer, cancellationToken: TestContext.Current.CancellationToken));
        Until(() => Methods(0).Contains("didSave"));
        _loop.Run(() => _buffers.Close(buffer));

        Until(() => Methods(0).Contains("didClose"));
        Assert.Equal(["didOpen", "didChange", "didSave", "didClose"], Methods(0));
    }

    /** <summary>A file that gets another name or language is closed and opened again, in the servers for it then.</summary> */
    [Fact]
    public void ARenamedFileIsAnother()
    {
        EditorBuffer buffer = Open("a.py", "a");
        _loop.Run(() => _ = _buffers.SaveAsAsync(buffer, Path.Combine(_folder, "b.py"), TestContext.Current.CancellationToken));
        Until(() => Opened(0).Length == 2);
        Assert.Equal(["a.py", "b.py"], Opened(0));

        Assert.True(_buffers.FileTypes.TryGet("c", out Termde.Sdk.FileTypes.FileTypeDefinition? c));
        _loop.Run(() => _buffers.SetFileType(buffer, c));
        Until(() => _starter.Servers.Count == 2 && Opened(1).Length == 1);
        Assert.Equal(["didOpen", "didClose", "didOpen", "didSave", "didClose"], Methods(0));
        Assert.Equal("c", _starter.Servers[1].Of("textDocument/didOpen")[0]!["textDocument"]!["languageId"]!.ToString());
        Assert.Equal("sea", Assert.Single(_service.GetServers(buffer)).Definition.Id);
    }

    /** <summary>A server that crashes is started again with the text as it is, later each time, and given up after the fifth.</summary> */
    [Fact]
    public void ACrashedServerIsStartedAgain()
    {
        EditorBuffer buffer = Open("a.py", "a");
        for (int crash = 1; crash < LanguageServerService.CrashLimit; crash++)
        {
            WaitFor(LanguageServerState.Running);
            _starter.Servers[^1].Exit(9);
            WaitFor(LanguageServerState.Waiting);
            _loop.Run(() => buffer.Text.Insert(0, "b"));

            TimeSpan delay = TimeSpan.FromSeconds(Math.Pow(2, crash - 1));
            _time.Advance(delay - TimeSpan.FromMilliseconds(1));
            _loop.Run(() => { });
            Assert.Equal(crash, _starter.Servers.Count);
            _time.Advance(TimeSpan.FromMilliseconds(1));
            Until(() => _starter.Servers.Count == crash + 1 && Opened(crash).Length == 1);
            Assert.Equal(buffer.Text.Current.GetText(), _starter.Servers[crash].Of("textDocument/didOpen")[0]!["textDocument"]!["text"]!.ToString());
        }

        Assert.Empty(_notifications.Recent);
        WaitFor(LanguageServerState.Running);
        _starter.Servers[^1].WriteError("out of memory");
        _starter.Servers[^1].Exit(9);
        WaitFor(LanguageServerState.Failed);
        Assert.Equal("Snake does not run: It exited with code 9: out of memory. It did so 5 times, so it is not started again. Tools > Language Servers starts it again.", Assert.Single(_notifications.Recent).Message);

        // Until the user does
        _loop.Run(() => _service.Restart(_service.Servers[0]));
        WaitFor(LanguageServerState.Running);
        Assert.Equal(LanguageServerService.CrashLimit + 1, _starter.Servers.Count);
    }

    /** <summary>Crashes are forgotten once a server has run for a while.</summary> */
    [Fact]
    public void OldCrashesAreForgotten()
    {
        Open("a.py", "a");
        for (int crash = 1; crash <= LanguageServerService.CrashLimit + 2; crash++)
        {
            WaitFor(LanguageServerState.Running);
            _time.Advance(LanguageServerService.CrashPeriod);
            _starter.Servers[^1].Exit(9);
            WaitFor(LanguageServerState.Waiting);
            _time.Advance(LanguageServerService.FirstDelay);
            Until(() => _starter.Servers.Count == crash + 1);
        }

        Assert.Empty(_notifications.Recent);
    }

    /** <summary>A server that never ran is not tried again, and says why.</summary> */
    [Theory]
    [InlineData(true, "Snake does not run: It exited with code 1: no toolchain. Tools > Language Servers starts it again.")]
    [InlineData(false, "Snake does not run: bad options. Tools > Language Servers starts it again.")]
    public void AServerThatCannotStartIsGivenUp(bool exits, string expected)
    {
        _starter.Initialize = exits ? null : JsonNode.Parse("""{ "error": { "code": 1, "message": "bad options." } }""");
        _starter.OnStarted = server =>
        {
            if (exits)
            {
                server.WriteError("no toolchain.");
                server.Exit(1);
            }
        };

        Open("a.py", "a");

        WaitFor(LanguageServerState.Failed);
        Assert.Equal(expected, Assert.Single(_notifications.Recent).Message);
        _time.Advance(TimeSpan.FromMinutes(1));
        _loop.Run(() => { });
        Assert.Single(_starter.Servers);
    }

    /** <summary>A server that is not installed is quiet, and starts with the next file once it is.</summary> */
    [Fact]
    public void AMissingServerWaits()
    {
        _starter.Missing.Add("snake");
        EditorBuffer first = Open("a.py", "a");
        Assert.Equal(LanguageServerState.NotInstalled, Assert.Single(_service.GetServers(first)).State);
        Assert.Empty(_notifications.Recent);

        _starter.Missing.Clear();
        Open("b.py", "b");

        Until(() => _starter.Servers.Count == 1 && Opened(0).Length == 2);
        Assert.Equal(["a.py", "b.py"], Opened(0).Order());
    }

    /** <summary>The configuration turns a server off and on, points it at another program, and gives it settings while it runs.</summary> */
    [Fact]
    public void ChangedDefinitionsApplyAtOnce()
    {
        EditorBuffer buffer = Open("a.py", "a");
        WaitFor(LanguageServerState.Running);

        Configure(new LanguageServerConfiguration("snake", "x") { Settings = new JsonObject { ["snake"] = 1 } });
        Until(() => _starter.Servers[0].Of("workspace/didChangeConfiguration").Length == 1);
        Assert.Single(_starter.Servers);

        Configure(new LanguageServerConfiguration("snake", "x") { Command = "cobra", Arguments = ["-v"] });
        Until(() => _starter.Servers.Count == 2 && Opened(1).Length == 1 && _starter.Servers[0].Exited.IsCompleted);
        Assert.Equal(("cobra", "-v"), (_starter.Requests[1].FileName, _starter.Requests[1].Arguments[0]));
        Assert.False(_starter.Servers[0].WasKilled);

        Configure(new LanguageServerConfiguration("snake", "x") { IsEnabled = false });
        Until(() => _starter.Servers[1].Exited.IsCompleted);
        Assert.Empty(_service.Servers);
        Assert.Empty(_service.GetServers(buffer));

        Configure(
            new LanguageServerConfiguration("snake", "x") { Languages = ["ruby"] },
            new LanguageServerConfiguration("mine", "x") { Command = "mine", Languages = ["python"] });
        Until(() => _starter.Servers.Count == 3 && Opened(2).Length == 1);
        Assert.Equal("mine", Assert.Single(_service.GetServers(buffer)).Definition.Id);
    }

    /** <summary>No server runs in a workspace the user does not trust.</summary> */
    [Fact]
    public void AnUntrustedWorkspaceHasNoServers()
    {
        _workspace.IsWorkspace = true;
        Open("a.py", "a");
        Assert.Empty(_starter.Servers);

        _workspace.IsTrusted = true;
        _loop.Run(() => _events.Publish(new WorkspaceTrustChanged(true)));
        WaitFor(LanguageServerState.Running);

        _workspace.IsTrusted = false;
        _loop.Run(() => _events.Publish(new WorkspaceTrustChanged(false)));
        Until(() => _starter.Servers[0].Exited.IsCompleted);
        Assert.Empty(_service.Servers);
    }

    /** <summary>A file outside every project is given to a server that runs.</summary> */
    [Fact]
    public void ALibrarysFileUsesARunningServer()
    {
        string library = Directory.CreateTempSubdirectory("termde-lib-").FullName;
        try
        {
            Open("a.py", "a");
            File.WriteAllText(Path.Combine(library, "lib.py"), "l");
            _loop.Run(() => _buffers.Open(Path.Combine(library, "lib.py")));

            Until(() => _starter.Servers[0].Of("textDocument/didOpen").Length == 2);
            Assert.Single(_starter.Servers);
        }
        finally
        {
            Directory.Delete(library, recursive: true);
        }
    }

    /** <summary>Every server is shut down when termde exits, also one that waits for its next start.</summary> */
    [Fact]
    public async Task AllAreShutDown()
    {
        Open("a.py", "a");
        Open("a.c", "a");
        Until(() => _service.Servers.All(server => server.State == LanguageServerState.Running));
        _starter.Servers[1].Exit(1);
        Until(() => _service.Servers[1].State == LanguageServerState.Waiting);

        await _service.DisposeAsync();

        Assert.True(_starter.Servers[0].Exited.IsCompletedSuccessfully);
        Assert.False(_starter.Servers[0].WasKilled);
        _time.Advance(TimeSpan.FromMinutes(1));
        _loop.Run(() => { });
        Assert.Equal(2, _starter.Servers.Count);
    }

    /** <summary>A real server, when it is installed, reads the text as it is edited, not as it was saved, and shuts down.</summary> */
    [Theory]
    [InlineData("clangd", "c", "a.c", "int main(void) { return 0; }\n", "main", "naïve")]
    [InlineData("typescript-language-server --stdio", "typescript", "a.ts", "function main() { return 0; }\n", "main", "naïve")]
    [InlineData("rust-analyzer", "rust", "a.rs", "fn main() {}\n", "main", "naïve")]
    public async Task ARealServerFollows(string commandLine, string language, string file, string text, string old, string renamed)
    {
        string[] command = commandLine.Split(' ');
        PathExecutableLocator locator = new();
        ProcessRunner runner = new(locator, NullLogger<ProcessRunner>.Instance);
        Assert.SkipWhen(locator.Find(command[0]) is null, $"{command[0]} is not installed.");
        ProcessResult version = await runner.RunAsync(new ProcessRequest { FileName = command[0], Arguments = ["--version"] }, TestContext.Current.CancellationToken);
        Assert.SkipUnless(version.Succeeded, $"{command[0]} does not run here.");
        await _service.DisposeAsync();
        _service = Create(locator, runner);
        _service.Start();
        Configure(
            new LanguageServerConfiguration("sea", "x") { IsEnabled = false },
            new LanguageServerConfiguration("real", "x") { Command = command[0], Arguments = command[1..], Languages = [language] });

        EditorBuffer buffer = Open(file, text);
        LspClient client = _service.Servers.Single().Client!;
        await client.Ready.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        _loop.Run(() =>
        {
            // A character before the name that is two bytes, so wrong columns would show
            buffer.Text.Insert(0, "/* é😀 */ ");
            int start = buffer.Text.Current.GetText().IndexOf(old, StringComparison.Ordinal);
            buffer.Text.Replace(start, old.Length, renamed);
        });
        JsonNode? symbols = await client.RequestAsync(
            "textDocument/documentSymbol",
            new JsonObject { ["textDocument"] = new JsonObject { ["uri"] = DocumentUri.FromPath(buffer.Path!) } },
            TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.Contains(renamed, symbols!.AsArray().Select(symbol => symbol!["name"]!.ToString()));
        await _service.DisposeAsync();
        Assert.Equal(0, await client.Ended);
        Assert.Empty(_notifications.Recent);
    }

    /**
    * <summary>
    * Creates a service.
    * </summary>
    * <param name="locator">Finds programs.</param>
    * <param name="starter">Starts them.</param>
    * <returns>The service.</returns>
    */
    private LanguageServerService Create(IExecutableLocator locator, IProcessStarter starter)
    {
        return new LanguageServerService(_registry, _buffers, _workspace, locator, starter, _notifications, _events, _loop, _time, NullLogger<LanguageServerService>.Instance);
    }

    /**
    * <summary>
    * Sets what the user's configuration says of servers.
    * </summary>
    * <param name="servers">Its tables.</param>
    */
    private void Configure(params LanguageServerConfiguration[] servers)
    {
        _loop.Run(() => _registry.SetLayer(ConfigurationLayer.User, servers));
    }

    /**
    * <summary>
    * Runs the loop until something is true, which a server may make it without the loop
    * knowing; fails after ten seconds.
    * </summary>
    * <param name="condition">The condition.</param>
    */
    private void Until(Func<bool> condition)
    {
        DateTime end = DateTime.UtcNow.AddSeconds(10);
        for (_loop.Run(() => { }); !condition(); _loop.Run(() => { }))
        {
            Assert.True(DateTime.UtcNow < end, "The condition did not come true in ten seconds.");
            Thread.Sleep(2);
        }
    }

    /**
    * <summary>
    * Waits until the only server is in a state.
    * </summary>
    * <param name="state">The state.</param>
    */
    private void WaitFor(LanguageServerState state)
    {
        Until(() => Assert.Single(_service.Servers).State == state);
    }

    /**
    * <summary>
    * Writes a file.
    * </summary>
    * <param name="name">Its path in the folder.</param>
    * <param name="text">Its text.</param>
    * <returns>Its full path.</returns>
    */
    private string Write(string name, string text)
    {
        string path = Path.Combine(_folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    /**
    * <summary>
    * Writes and opens a file.
    * </summary>
    * <param name="name">Its path in the folder.</param>
    * <param name="text">Its text.</param>
    * <returns>Its buffer.</returns>
    */
    private EditorBuffer Open(string name, string text)
    {
        string path = Write(name, text);
        EditorBuffer? buffer = null;
        _loop.Run(() => buffer = _buffers.Open(path));
        return buffer!;
    }

    /**
    * <summary>
    * The files a server was told are open, by their paths in the folder.
    * </summary>
    * <param name="server">The server's number.</param>
    * <returns>The paths, in order.</returns>
    */
    private string[] Opened(int server)
    {
        return [.. _starter.Servers[server].Of("textDocument/didOpen").Select(sent => Path.GetRelativePath(_folder, DocumentUri.ToPath(sent!["textDocument"]!["uri"]!.ToString())!))];
    }

    /**
    * <summary>
    * What a server was told of files.
    * </summary>
    * <param name="server">The server's number.</param>
    * <returns>The methods, in order, without "textDocument/".</returns>
    */
    private string[] Methods(int server)
    {
        return [.. _starter.Servers[server].Methods.Where(method => method.StartsWith("textDocument/", StringComparison.Ordinal)).Select(method => method["textDocument/".Length..])];
    }

    /**
    * <summary>
    * Contributes the test's servers.
    * </summary>
    * <param name="servers">The servers.</param>
    */
    private sealed class Contributor(LanguageServerDefinition[] servers) : ILanguageServerContributor
    {
        /** <inheritdoc/> */
        public IEnumerable<LanguageServerDefinition> GetLanguageServers()
        {
            return servers;
        }
    }

    /**
    * <summary>
    * A workspace the test changes.
    * </summary>
    * <param name="folder">Its folder.</param>
    */
    private sealed class FakeWorkspace(string folder) : IWorkspace
    {
        /** <inheritdoc/> */
        public string Folder { get; } = folder;

        /** <inheritdoc/> */
        public bool IsWorkspace { get; set; }

        /** <inheritdoc/> */
        public string Name => "test";

        /** <inheritdoc/> */
        public IReadOnlyList<WorkspaceFolder> Folders => [new(Folder, Name)];

        /** <inheritdoc/> */
        public bool IsTrusted { get; set; }
    }
}

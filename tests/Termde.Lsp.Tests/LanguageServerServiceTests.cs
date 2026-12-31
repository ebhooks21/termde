/**
* LanguageServerServiceTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the service that runs language servers: which files get which, the files'
* changes, crashes, changed definitions, trust, and the shutdown; and the problems they find.
*/

using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Termde.Core.Buffers;
using Termde.Core.Commands;
using Termde.Core.Configuration;
using Termde.Core.Context;
using Termde.Core.Diagnostics;
using Termde.Core.Editors;
using Termde.Core.Events;
using Termde.Core.Files;
using Termde.Core.Keymaps;
using Termde.Core.LanguageServers;
using Termde.Core.Notifications;
using Termde.Core.Platform.Processes;
using Termde.Core.Syntax;
using Termde.Core.Tests;
using Termde.Core.Themes;
using Termde.Core.Views;
using Termde.Lsp.Protocol;
using Termde.Sdk.Commands;
using Termde.Sdk.Completion;
using Termde.Sdk.Configuration;
using Termde.Sdk.Diagnostics;
using Termde.Sdk.LanguageServers;
using Termde.Sdk.Navigation;
using Termde.Sdk.Syntax;
using Termde.Sdk.Text;
using Termde.Sdk.Themes;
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

    /** <summary>The settings.</summary> */
    private readonly Settings _settings = new();

    /** <summary>Starts the fake servers.</summary> */
    private readonly FakeStarter _starter = new();

    /** <summary>The workspace.</summary> */
    private readonly FakeWorkspace _workspace;

    /** <summary>The notifications posted.</summary> */
    private readonly NotificationService _notifications;

    /** <summary>The open files.</summary> */
    private readonly BufferManager _buffers;

    /** <summary>The problems found.</summary> */
    private readonly DiagnosticsService _diagnostics;

    /** <summary>What the names in the files are.</summary> */
    private readonly SemanticTokensService _tokens;

    /** <summary>The servers known.</summary> */
    private readonly LanguageServerRegistry _registry;

    /** <summary>The service.</summary> */
    private readonly LanguageServerService _service;

    /** <summary>Creates the service with two servers: one for Python and one for C.</summary> */
    public LanguageServerServiceTests()
    {
        _workspace = new FakeWorkspace(_folder);
        foreach (SettingDefinition setting in new FileSettings().GetSettings().Concat(new BufferSettings().GetSettings()).Concat(new EditorSettings().GetSettings()))
        {
            _settings.Register(setting);
        }

        _notifications = new NotificationService(_events, TimeProvider.System, NullLogger<NotificationService>.Instance);
        _buffers = new BufferManager(_settings, _notifications, _events, _loop, _time, NullLogger<BufferManager>.Instance);
        _diagnostics = new DiagnosticsService(_buffers, _loop);
        _tokens = new SemanticTokensService(_buffers, _settings, new ThemeService([new SyntaxThemeTokens()], _events), _events);
        _registry = new LanguageServerRegistry(
            () => [new Contributor([
                new LanguageServerDefinition { Id = "snake", Name = "Snake", Languages = ["python"], Command = "snake", RootMarkers = ["py.toml"], InstallHint = "charm it" },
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
        _diagnostics.Dispose();
        _tokens.Dispose();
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
    [InlineData(true, "Snake does not run: It exited with code 1: no toolchain. To install it: charm it. Tools > Language Servers starts it again.")]
    [InlineData(false, "Snake does not run: bad options. To install it: charm it. Tools > Language Servers starts it again.")]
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

    /** <summary>An extension's command gets the server of the file shown, or is told why there is none.</summary> */
    [Fact]
    public void TheShownFilesServerIsFound()
    {
        ContextKeys context = new(_events);
        CommandRegistry registry = new();
        CommandDispatcher dispatcher = new(registry, context, _notifications, _events, NullLogger<CommandDispatcher>.Instance);
        Keymap keymap = new(registry, _events, NullLogger<Keymap>.Instance);
        using Workbench workbench = new(_loop, _events, context, _notifications, keymap, registry, dispatcher, new ThemeService([new WorkbenchThemeTokens()], _events), _settings, new ConfigurationFiles("/config.toml", _folder, "/home"), _time);
        ShownLanguageServers servers = new(_service, workbench);
        Assert.Equal("No file is shown.", Assert.Throws<CommandException>(() => servers.GetShownFile("snake")).Message);

        EditorBuffer python = Open("a.py", "a");
        _loop.Run(() => workbench.ShowBuffer(python));
        LanguageServerFile file = servers.GetShownFile("snake");
        Assert.Equal((Path.Combine(_folder, "a.py"), _folder), (file.Path, file.Server.RootFolder));
        Assert.Equal(file.Path, servers.GetPath(file.Uri));
        Assert.Equal("The language server sea is not used for this file.", Assert.Throws<CommandException>(() => servers.GetShownFile("sea")).Message);

        _starter.Missing.Add("sea");
        EditorBuffer c = Open("a.c", "a");
        _loop.Run(() => workbench.ShowBuffer(c));
        Assert.Equal("Sea does not run: sea was not found. Tools > Language Servers says more.", Assert.Throws<CommandException>(() => servers.GetShownFile("sea")).Message);
    }

    /** <summary>The problems a server tells are shown, those of an older text are not, and they go when it takes them back or stops.</summary> */
    [Fact]
    public async Task ToldProblemsAreTaken()
    {
        EditorBuffer buffer = Open("a b.py", "é😀 x\n");
        WaitFor(LanguageServerState.Running);
        await Tell("a b.py", 1, Problem(0, 4, 5, "one", 2));
        Until(() => buffer.Diagnostics.Count == 1);
        Diagnostic found = buffer.Diagnostics[0].Diagnostic;
        Assert.Equal((DiagnosticSeverity.Warning, "one", "7", "Snake", 4), (found.Severity, found.Message, found.Code, found.Source, found.Range.Start.Column));

        _loop.Run(() => buffer.Text.Insert(0, "y"));
        await Tell("a b.py", 1, Problem(0, 0, 1, "old", 1));
        await Tell("a b.py", 2, Problem(0, 5, 6, "new", 1));
        await Tell("other.py", null, Problem(3, 0, 1, "closed", 1));
        Until(() => _diagnostics.Files.Count == 2);
        Assert.Equal("new", Assert.Single(buffer.Diagnostics).Diagnostic.Message);

        await Tell("a b.py", 2);
        Until(() => buffer.Diagnostics.Count == 0);
        _starter.Servers[0].Exit(1);
        Until(() => _diagnostics.Files.Count == 0);
        WaitFor(LanguageServerState.Waiting);
    }

    /** <summary>What cannot be read of what a server tells is left out.</summary> */
    [Fact]
    public async Task MalformedProblemsAreLeftOut()
    {
        EditorBuffer buffer = Open("a.py", "abc");
        WaitFor(LanguageServerState.Running);
        await _starter.Servers[0].NotifyAsync("textDocument/publishDiagnostics", new JsonObject { ["uri"] = 3 });
        await _starter.Servers[0].NotifyAsync("textDocument/publishDiagnostics", new JsonObject { ["uri"] = "untitled:1", ["diagnostics"] = new JsonArray(Problem(0, 0, 1, "x", 1)) });
        await Tell("a.py", null, null, 3, new JsonObject { ["message"] = "nowhere" }, new JsonObject { ["message"] = "odd", ["range"] = new JsonObject { ["start"] = 1 } }, Problem(-5, -5, 90, "clamped", 9));

        Until(() => buffer.Diagnostics.Count > 0);
        Diagnostic found = Assert.Single(buffer.Diagnostics).Diagnostic;
        Assert.Equal(("clamped", DiagnosticSeverity.Error, 0), (found.Message, found.Severity, found.Range.Start.Line));
    }

    /** <summary>A server that is asked is so when a file opens, once typing pauses, for the files that depend on it too, and when it says so; and what it says goes when the file closes.</summary> */
    [Fact]
    public void AServerIsAsked()
    {
        int answers = 0;
        Asked(depends: true, parameters => parameters!["previousResultId"]?.ToString() == "same"
            ? new JsonObject { ["kind"] = "unchanged", ["resultId"] = "same" }
            : new JsonObject { ["kind"] = "full", ["resultId"] = "same", ["items"] = new JsonArray(Problem(0, 0, 1, $"answer {Interlocked.Increment(ref answers)}", 1)) });
        EditorBuffer first = Open("a.py", "a");
        EditorBuffer second = Open("b.py", "b");
        Until(() => first.Diagnostics.Count == 1 && second.Diagnostics.Count == 1);
        Assert.Equal(["a.py", "b.py"], AskedFor());
        Assert.Equal("py", _starter.Servers[0].Of("textDocument/diagnostic")[0]!["identifier"]!.ToString());

        _loop.Run(() => second.Text.Insert(1, "c"));
        _time.Advance(LanguageServerService.DiagnosticsDelay / 2);
        _loop.Run(() => second.Text.Insert(1, "d"));
        _time.Advance(LanguageServerService.DiagnosticsDelay * 0.9);
        _loop.Run(() => { });
        Assert.Equal(2, AskedFor().Length);
        _time.Advance(LanguageServerService.DiagnosticsDelay);
        Until(() => AskedFor().Length == 4);
        Assert.Equal(["b.py", "a.py"], AskedFor()[2..]);
        Assert.Equal(["textDocument/didChange", "textDocument/diagnostic"], _starter.Servers[0].Methods.SkipLast(1).TakeLast(2));
        Assert.Single(first.Diagnostics);

        _loop.Run(() => _ = _starter.Servers[0].RequestAsync("workspace/diagnostic/refresh"));
        Until(() => AskedFor().Length == 6);

        _loop.Run(() => _buffers.Close(first));
        Assert.Equal([Path.Combine(_folder, "b.py")], _diagnostics.Files);
        _loop.Run(() => _registry.SetLayer(ConfigurationLayer.User, [new LanguageServerConfiguration("snake", "config.toml") { IsEnabled = false }]));
        Assert.Empty(_diagnostics.Files);
    }

    /** <summary>A server that is not ready is asked again after a while, a few times, and then only after an edit.</summary> */
    [Fact]
    public void AnUnreadyServerIsAskedAgain()
    {
        Asked(depends: false, _ => new JsonObject { ["error"] = new JsonObject { ["code"] = -32802, ["message"] = "not now" } });
        EditorBuffer buffer = Open("a.py", "a");
        Until(() => AskedFor().Length == 1);
        for (int tried = 1; tried <= LanguageServerService.DiagnosticsRetries; tried++)
        {
            Until(() =>
            {
                _time.Advance(TimeSpan.FromSeconds(10));
                return AskedFor().Length > tried;
            });
        }

        for (int round = 0; round < 20; round++)
        {
            Thread.Sleep(2);
            _loop.Run(() => { });
            _time.Advance(TimeSpan.FromSeconds(10));
        }

        Assert.Equal(1 + LanguageServerService.DiagnosticsRetries, AskedFor().Length);
        _loop.Run(() => buffer.Text.Insert(0, "b"));
        _time.Advance(LanguageServerService.DiagnosticsDelay);
        Until(() => AskedFor().Length == 2 + LanguageServerService.DiagnosticsRetries);
    }

    /** <summary>A problem deleted with its text comes back when the edit is undone, though the server would say that nothing changed since it was last asked.</summary> */
    [Fact]
    public void AProblemComesBackWithItsText()
    {
        Asked(depends: false, parameters => parameters!["previousResultId"] is not null
            ? new JsonObject { ["kind"] = "unchanged", ["resultId"] = "same" }
            : new JsonObject { ["kind"] = "full", ["resultId"] = "same", ["items"] = new JsonArray(Problem(0, 0, 3, "bad", 1)) });
        EditorBuffer buffer = Open("a.py", "bad");
        Until(() => buffer.Diagnostics.Count == 1);

        _loop.Run(() => buffer.Text.Delete(0, 3));
        Assert.Empty(buffer.Diagnostics);
        _loop.Run(() => buffer.Text.Insert(0, "bad"));
        _time.Advance(LanguageServerService.DiagnosticsDelay);
        Until(() => buffer.Diagnostics.Count == 1);
    }

    /** <summary>An edit does not take back what a server is asked about a file that has nothing to do with it.</summary> */
    [Fact]
    public void AnEditLeavesTheQuestionOfAnotherFile()
    {
        using ManualResetEventSlim edited = new();
        Asked(depends: false, _ =>
        {
            edited.Wait(TimeSpan.FromSeconds(10));
            return new JsonObject { ["kind"] = "full", ["items"] = new JsonArray(Problem(0, 0, 1, "bad", 1)) };
        });
        EditorBuffer first = Open("a.py", "a");
        Until(() => AskedFor().Length == 1);
        EditorBuffer second = Open("b.py", "b");
        _loop.Run(() => second.Text.Insert(0, "c"));
        edited.Set();
        Until(() => first.Diagnostics.Count == 1);
        _time.Advance(LanguageServerService.DiagnosticsDelay);
        Until(() => second.Diagnostics.Count == 1);
        Assert.Equal(["a.py", "b.py"], AskedFor());
    }

    /** <summary>An answer about a text that was edited since is not taken.</summary> */
    [Fact]
    public void AnAnswerOfAnOldTextIsNotTaken()
    {
        using ManualResetEventSlim edited = new();
        int asked = 0;
        Asked(depends: false, _ =>
        {
            bool isFirst = Interlocked.Increment(ref asked) == 1;
            if (isFirst)
            {
                edited.Wait(TimeSpan.FromSeconds(10));
            }

            return new JsonObject { ["kind"] = "full", ["items"] = new JsonArray(Problem(0, 0, 1, isFirst ? "old" : "new", 1)) };
        });
        EditorBuffer buffer = Open("a.py", "a");
        Until(() => Volatile.Read(ref asked) == 1);
        List<string> seen = [];
        _diagnostics.Changed += (_, _) => seen.AddRange(buffer.Diagnostics.Select(problem => problem.Diagnostic.Message));
        _loop.Run(() => buffer.Text.Insert(0, "b"));
        edited.Set();
        _time.Advance(LanguageServerService.DiagnosticsDelay);

        Until(() => seen.Count > 0);
        Assert.Equal(["new"], seen);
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
        return new LanguageServerService(_registry, _buffers, _workspace, locator, starter, _diagnostics, _tokens, new PlainWorkspaceEditor(_buffers), _notifications, _events, _loop, _time, NullLogger<LanguageServerService>.Instance);
    }

    /**
    * <summary>
    * Has the servers started from now on asked for problems.
    * </summary>
    * <param name="depends">Whether the files depend on one another.</param>
    * <param name="answer">What they answer.</param>
    */
    private void Asked(bool depends, Func<JsonNode?, JsonNode?> answer)
    {
        _starter.Initialize!["capabilities"]!["diagnosticProvider"] = new JsonObject { ["identifier"] = "py", ["interFileDependencies"] = depends, ["workspaceDiagnostics"] = false };
        _starter.OnStarted = server => server.Answers["textDocument/diagnostic"] = answer;
    }

    /** <summary>The files the first server was asked for the problems of, in order.</summary> */
    private string[] AskedFor()
    {
        return [.. _starter.Servers[0].Of("textDocument/diagnostic").Select(sent => Path.GetFileName(DocumentUri.ToPath(sent!["textDocument"]!["uri"]!.ToString())!))];
    }

    /**
    * <summary>
    * Has the first server tell the problems of a file.
    * </summary>
    * <param name="name">The file's name.</param>
    * <param name="version">The number of the text they are of; null to leave it out.</param>
    * <param name="problems">The problems.</param>
    * <returns>A task that completes when it has.</returns>
    */
    private Task Tell(string name, int? version, params JsonNode?[] problems)
    {
        // Written as some servers do: with a character left as it is that termde escapes
        string uri = $"file://{Path.Combine(_folder, name)}";
        JsonObject told = new() { ["uri"] = uri, ["diagnostics"] = new JsonArray(problems) };
        if (version is not null)
        {
            told["version"] = version;
        }

        return _starter.Servers[0].NotifyAsync("textDocument/publishDiagnostics", told);
    }

    /**
    * <summary>
    * A problem as a server writes it.
    * </summary>
    * <param name="line">Its line.</param>
    * <param name="start">The column it starts at.</param>
    * <param name="end">The column after its last.</param>
    * <param name="message">What it says.</param>
    * <param name="severity">The protocol's number for how bad it is.</param>
    * <returns>The problem.</returns>
    */
    private static JsonObject Problem(int line, int start, int end, string message, int severity)
    {
        return new JsonObject
        {
            ["range"] = new JsonObject { ["start"] = new JsonObject { ["line"] = line, ["character"] = start }, ["end"] = new JsonObject { ["line"] = line, ["character"] = end } },
            ["message"] = message,
            ["severity"] = severity,
            ["code"] = 7,
        };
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

    /** <summary>A server that can complete is asked with the text as it is, and again for the rest of an item, with its list's data.</summary> */
    [Fact]
    public async Task AServerCompletes()
    {
        _starter.Initialize!["capabilities"]!["completionProvider"] = JsonNode.Parse("""{ "triggerCharacters": [".", "::"], "resolveProvider": true }""");
        _starter.OnStarted = server =>
        {
            server.Answers["textDocument/completion"] = _ => JsonNode.Parse("""{ "isIncomplete": true, "itemDefaults": { "data": { "id": 5 } }, "items": [{ "label": "abs" }] }""");
            server.Answers["completionItem/resolve"] = _ => JsonNode.Parse("""{ "label": "abs", "documentation": "Good", "additionalTextEdits": [{ "range": { "start": { "line": 0, "character": 0 }, "end": { "line": 0, "character": 0 } }, "newText": "import\n" }] }""");
        };
        EditorBuffer buffer = Open("a.py", "x\ny");

        // Asked while it starts, it must not count as one that cannot complete for good
        _ = _service.GetTriggers(buffer.Path!);
        WaitFor(LanguageServerState.Running);
        Assert.Equal(['.'], _service.GetTriggers(buffer.Path!)!);
        Assert.Null(_service.GetTriggers(Path.Combine(_folder, "b.py")));

        _loop.Run(() => buffer.Text.Insert(3, "."));
        CompletionAnswer answer = await _service.CompleteAsync(new CompletionRequest(buffer.Path!, buffer.Text.Current, 4, '.'), TestContext.Current.CancellationToken);
        Assert.True(answer.IsIncomplete);
        CompletionItem item = Assert.Single(answer.Items);
        Assert.True(item.HasMore);
        Assert.Equal(["textDocument/didChange", "textDocument/completion"], _starter.Servers[0].Methods.TakeLast(2));
        JsonNode asked = _starter.Servers[0].Of("textDocument/completion")[0]!;
        Assert.Equal("""{"line":1,"character":2}""", asked["position"]!.ToJsonString());
        Assert.Equal("""{"triggerKind":2,"triggerCharacter":"."}""", asked["context"]!.ToJsonString());

        item = await _service.ResolveAsync(item, TestContext.Current.CancellationToken);
        Assert.Equal("""{"label":"abs","data":{"id":5}}""", _starter.Servers[0].Of("completionItem/resolve")[0]!.ToJsonString());
        Assert.Equal(("Good", false), (item.Documentation, item.HasMore));
        Assert.Equal(TextEdit.Insert(0, "import\n"), Assert.Single(item.OtherEdits));

        // Another's trigger, and a server that is gone
        Assert.Empty((await _service.CompleteAsync(new CompletionRequest(buffer.Path!, buffer.Text.Current, 4, '('), TestContext.Current.CancellationToken)).Items);
        _starter.Servers[0].Exit(1);
        WaitFor(LanguageServerState.Waiting);
        Assert.Null(_service.GetTriggers(buffer.Path!));
    }

    /** <summary>A server is asked about code only for what it says it can do, and its places are read.</summary> */
    [Fact]
    public async Task AServerKnowsItsWay()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        string other = Write("b.py", "zero\none\n");
        Can("""{ "hoverProvider": true, "definitionProvider": {}, "referencesProvider": false, "signatureHelpProvider": { "triggerCharacters": ["(", "::"] }, "renameProvider": { "prepareProvider": true } }""");
        _starter.OnStarted = server =>
        {
            server.Answers["textDocument/hover"] = _ => JsonNode.Parse("""{ "contents": { "kind": "markdown", "value": "**hi**" } }""");
            server.Answers["textDocument/definition"] = _ => JsonNode.Parse($$"""[{ "targetUri": "{{DocumentUri.FromPath(other)}}", "targetRange": {{At(0, 0, 9)}}, "targetSelectionRange": {{At(1, 0, 3)}} }]""");
            server.Answers["textDocument/signatureHelp"] = _ => JsonNode.Parse("""{ "signatures": [{ "label": "f(a)", "parameters": [{ "label": "a" }] }] }""");
            server.Answers["textDocument/prepareRename"] = _ => JsonNode.Parse(At(1, 0, 1));
        };
        EditorBuffer buffer = Open("a.py", "x\ny");
        string path = buffer.Path!;
        Assert.False(_service.Supports(CodeFeature.Hover, path));
        WaitFor(LanguageServerState.Running);
        Assert.Equal(
            [CodeFeature.Hover, CodeFeature.Signatures, CodeFeature.Definition, CodeFeature.Rename],
            Enum.GetValues<CodeFeature>().Where(feature => _service.Supports(feature, path)));
        Assert.False(_service.Supports(CodeFeature.Hover, other));
        Assert.Equal(['('], _service.GetSignatureTriggers(path));

        CodePlace place = new(path, buffer.Text.Current, 3);
        Assert.Equal(new CodeNote("**hi**", IsMarkdown: true), Assert.Single(await _service.HoverAsync(place, token)));
        Assert.Equal("""{"line":1,"character":1}""", _starter.Servers[0].Of("textDocument/hover")[0]!["position"]!.ToJsonString());
        Assert.Equal(new CodeLocation(other, new TextRange(new TextPosition(1, 0), new TextPosition(1, 3))), Assert.Single(await _service.FindAsync(CodeFeature.Definition, place, token)));
        Assert.Empty(await _service.FindAsync(CodeFeature.References, place, token));
        Assert.Equal(new TextSpan(2, 1), Assert.Single((await _service.GetSignaturesAsync(place, token))!.Signatures).Parameter);
        Assert.Equal(new CodeName(new TextSpan(2, 1), "y"), await _service.GetNameAsync(place, token));
    }

    /** <summary>What a server changes is for the text it was asked about, and files it would create are refused.</summary> */
    [Fact]
    public async Task AServerChangesCode()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        Can("""{ "renameProvider": true, "documentFormattingProvider": true }""");
        EditorBuffer buffer = Open("a.py", "old = old");
        string uri = DocumentUri.FromPath(buffer.Path!);
        _starter.Servers[0].Answers["textDocument/rename"] = _ => JsonNode.Parse($$"""{ "changes": { "{{uri}}": [{ "range": {{At(0, 0, 3)}}, "newText": "new" }, { "range": {{At(0, 6, 9)}}, "newText": "new" }] } }""");
        _starter.Servers[0].Answers["textDocument/formatting"] = _ => JsonNode.Parse($$"""[{ "range": {{At(0, 3, 4)}}, "newText": "\r\n" }]""");
        WaitFor(LanguageServerState.Running);
        ITextSnapshot text = buffer.Text.Current;
        CodePlace place = new(buffer.Path!, text, 1);
        Assert.Equal("old", (await _service.GetNameAsync(place, token))!.Name);

        FileEdits file = Assert.Single(await _service.RenameAsync(place, "new", token));
        Assert.Equal((buffer.Path, text), (file.Path, file.Text));
        Assert.Equal([new TextEdit(0, 3, "new"), new TextEdit(6, 3, "new")], file.GetEdits(text));
        Assert.Equal("new", _starter.Servers[0].Of("textDocument/rename")[0]!["newName"]!.ToString());

        file = (await _service.FormatAsync(new FormatRequest(buffer.Path!, text, null, 2, InsertSpaces: true), token))!;
        Assert.Equal([new TextEdit(3, 1, "\n")], file.GetEdits(text));
        Assert.Equal("""{"tabSize":2,"insertSpaces":true}""", _starter.Servers[0].Of("textDocument/formatting")[0]!["options"]!.ToJsonString());

        _starter.Servers[0].Answers["textDocument/rename"] = _ => JsonNode.Parse("""{ "documentChanges": [{ "kind": "create", "uri": "file:///x" }] }""");
        await Assert.ThrowsAsync<LanguageServerException>(() => _service.RenameAsync(place, "new", token));
    }

    /** <summary>A fix is asked for with the problem as the server wrote it, and done: its edit, or its command, whose changes the server asks for.</summary> */
    [Fact]
    public async Task AServersActionsAreDone()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        Can("""{ "codeActionProvider": { "resolveProvider": true }, "executeCommandProvider": { "commands": ["fix"] } }""");
        EditorBuffer buffer = Open("a.py", "abc");
        string uri = DocumentUri.FromPath(buffer.Path!);
        FakeServer server = _starter.Servers[0];
        string Edit(string text) => $$"""{ "documentChanges": [{ "textDocument": { "uri": "{{uri}}", "version": null }, "edits": [{ "range": {{At(0, 0, 0)}}, "newText": "{{text}}" }] }] }""";
        server.Answers["textDocument/codeAction"] = _ => JsonNode.Parse("""
            [
                { "title": "Sort", "kind": "source.sort", "data": 1 },
                { "title": "Off", "disabled": { "reason": "no" } },
                { "title": "Theirs", "command": { "title": "", "command": "client.only" } },
                { "title": "Older", "command": "fix", "arguments": [7] },
                { "title": "Fix", "kind": "quickfix", "data": 2 },
                { "title": "Best", "kind": "refactor.x", "isPreferred": true, "edit": {} }
            ]
            """);
        server.Answers["codeAction/resolve"] = asked => JsonNode.Parse($$"""{ "title": "Fix", "edit": {{Edit($"r{asked!["data"]}")}} }""");
        server.Answers["workspace/executeCommand"] = _ => null;
        WaitFor(LanguageServerState.Running);
        await Tell("a.py", null, JsonNode.Parse($$"""{ "range": {{At(0, 0, 1)}}, "message": "bad", "data": { "k": 1 } }"""));
        Until(() => buffer.Diagnostics.Count == 1);
        _loop.Run(() => buffer.Text.Insert(0, "_"));

        IReadOnlyList<CodeAction> actions = await _service.GetActionsAsync(new CodeActionRequest(buffer.Path!, buffer.Text.Current, new TextSpan(1, 0), [.. buffer.Diagnostics.Select(problem => problem.Diagnostic)]), token);
        Assert.Equal(["Best refactoring", "Fix quick fix", "Older ", "Sort whole file"], actions.Select(action => $"{action.Title} {action.Kind}"));
        JsonNode sent = Assert.Single(server.Of("textDocument/codeAction")[0]!["context"]!["diagnostics"]!.AsArray())!;
        Assert.Equal((1, 2, "1"), ((int)sent["range"]!["start"]!["character"]!, (int)sent["range"]!["end"]!["character"]!, sent["data"]!["k"]!.ToString()));

        await DoAsync(actions[1]);
        Assert.Equal("r2_abc", buffer.Text.Current.GetText());
        await DoAsync(actions[2]);
        Assert.Equal("""{"command":"fix","arguments":[7]}""", server.Of("workspace/executeCommand")[0]!.ToJsonString());

        // What the server asks for itself, for the text there is and for one that is gone
        JsonNode? applied = await AskedAsync(server.RequestAsync("workspace/applyEdit", JsonNode.Parse($$"""{ "edit": {{Edit("s")}} }""")));
        Assert.Equal(("true", "sr2_abc"), (applied!["applied"]!.ToJsonString(), buffer.Text.Current.GetText()));
        applied = await AskedAsync(server.RequestAsync("workspace/applyEdit", JsonNode.Parse($$"""{ "edit": {{Edit("t").Replace("null", "1", StringComparison.Ordinal)}} }""")));
        Assert.Equal(("false", "sr2_abc"), (applied!["applied"]!.ToJsonString(), buffer.Text.Current.GetText()));

        async Task DoAsync(CodeAction action)
        {
            Task? done = null;
            _loop.Run(() => done = _service.RunActionAsync(action, token));
            Until(() => done!.IsCompleted);
            await done!;
        }

        async Task<JsonNode?> AskedAsync(Task<JsonObject> asked)
        {
            Until(() => asked.IsCompleted);
            return (await asked)["result"];
        }
    }

    /** <summary>The names of the file shown are asked for as it opens, once typing pauses, when the server knows more, and when another file is shown; never of one not shown.</summary> */
    [Fact]
    public void TheNamesShownAreColored()
    {
        Can("""{ "semanticTokensProvider": { "legend": { "tokenTypes": ["keyword", "class", "function"], "tokenModifiers": [] }, "full": { "delta": true }, "range": true } }""");
        _starter.OnStarted = server => server.Answers["textDocument/semanticTokens/full"] = _ => JsonNode.Parse("""{ "data": [0, 0, 1, 1, 0, 0, 2, 1, 0, 0, 1, 0, 1, 2, 0] }""");
        Open("b.py", "f f\nf");
        EditorBuffer buffer = Open("a.py", "a a\na");
        Until(() => buffer.Semantics is not null);
        Assert.Equal("[class:a] a\n[function:a]", Names(buffer));
        Assert.Equal(["a.py"], AskedForNames());

        _loop.Run(() => buffer.Text.Insert(1, "b"));
        _loop.Run(() => buffer.Text.Insert(2, "c"));
        Assert.Equal("[class:abc] a\n[function:a]", Names(buffer));
        Assert.Single(AskedForNames());
        _time.Advance(LanguageServerService.SemanticTokensDelay);
        Until(() => AskedForNames().Length == 2 && Names(buffer) == "[class:a]bc a\n[function:a]");

        _loop.Run(() => _ = _starter.Servers[0].RequestAsync("workspace/semanticTokens/refresh"));
        Until(() => AskedForNames().Length == 3);
        _loop.Run(() => _buffers.Activate(_buffers.Find(Path.Combine(_folder, "b.py"))!));
        Until(() => AskedForNames() is [.., "b.py"]);

        // Closing the file shown shows the one before
        _loop.Run(() => _buffers.Close(_buffers.Find(Path.Combine(_folder, "b.py"))!));
        Until(() => AskedForNames() is [.., "b.py", "a.py"]);
        Until(() => buffer.Semantics is not null);

        _starter.Servers[0].Exit(1);
        Until(() => buffer.Semantics is null);
    }

    /** <summary>A server that gives only ranges is asked for one that is all of the file, one that is busy is asked again, and none is while the setting is off.</summary> */
    [Fact]
    public void ABusyServerIsAskedAgain()
    {
        Can("""{ "semanticTokensProvider": { "legend": { "tokenTypes": ["class"], "tokenModifiers": [] }, "full": false, "range": true } }""");
        int asked = 0;
        _starter.OnStarted = server => server.Answers["textDocument/semanticTokens/range"] = _ =>
            JsonNode.Parse(Interlocked.Increment(ref asked) == 1 ? """{ "error": { "code": -32801, "message": "modified" } }""" : """{ "data": [0, 0, 1, 0, 0] }""");
        _settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object> { [EditorSettings.SemanticColors.Key] = false });
        EditorBuffer buffer = Open("a.py", "a\nbc");
        WaitFor(LanguageServerState.Running);
        _loop.Run(() => { });
        Assert.Empty(_starter.Servers[0].Of("textDocument/semanticTokens/range"));

        _settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object>());
        _loop.Run(() => _events.Publish(new ConfigurationChanged([EditorSettings.SemanticColors.Key])));
        Until(() =>
        {
            _time.Advance(LanguageServerService.SemanticTokensDelay);
            return buffer.Semantics is not null;
        });
        Assert.Equal(2, Volatile.Read(ref asked));
        Assert.Equal("""{"start":{"line":0,"character":0},"end":{"line":1,"character":2}}""", _starter.Servers[0].Of("textDocument/semanticTokens/range")[0]!["range"]!.ToJsonString());
    }

    /**
    * <summary>
    * Writes a file with its names marked.
    * </summary>
    * <param name="buffer">The file.</param>
    * <returns>Its text, each name in brackets with what it is.</returns>
    */
    private static string Names(EditorBuffer buffer)
    {
        Theme theme = new("marks", new Dictionary<string, ThemeStyle> { ["syntax.entity.name.type"] = new() { Bold = true }, ["syntax.entity.name.function"] = new() { Bold = true } });
        SyntaxStyles styles = new(theme);
        return string.Join('\n', buffer.Text.Current.GetText().Split('\n').Select((line, index) => string.Concat(
            (buffer.Semantics!.Overlay(index, line.Length, [], styles) is { Count: > 0 } spans ? spans : [new SyntaxSpan(0, line.Length, string.Empty, SyntaxKind.Other)])
                .Select(span => (span.Style.Split('.')[^1] switch { "type" => "class:", string other => other + (other.Length > 0 ? ":" : string.Empty) }, line.Substring(span.Start, span.Length)))
                .Select(piece => piece.Item1.Length > 0 ? $"[{piece.Item1}{piece.Item2}]" : piece.Item2))));
    }

    /** <summary>The files the first server was asked for the names of, in order.</summary> */
    private string[] AskedForNames()
    {
        return [.. _starter.Servers[0].Of("textDocument/semanticTokens/full").Select(sent => Path.GetFileName(DocumentUri.ToPath(sent!["textDocument"]!["uri"]!.ToString())!))];
    }

    /**
    * <summary>
    * Has the servers started from now on say what they can do.
    * </summary>
    * <param name="capabilities">What, beside what they say already.</param>
    */
    private void Can(string capabilities)
    {
        foreach ((string name, JsonNode? value) in JsonNode.Parse(capabilities)!.AsObject())
        {
            _starter.Initialize!["capabilities"]![name] = value?.DeepClone();
        }
    }

    /**
    * <summary>
    * Writes a range in a line.
    * </summary>
    * <param name="line">The line.</param>
    * <param name="start">Its start.</param>
    * <param name="end">Its end.</param>
    * <returns>The protocol's range.</returns>
    */
    private static string At(int line, int start, int end)
    {
        return $$"""{ "start": { "line": {{line}}, "character": {{start}} }, "end": { "line": {{line}}, "character": {{end}} } }""";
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

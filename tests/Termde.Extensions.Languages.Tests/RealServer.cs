/**
* RealServer.cs
* Author: Eric Hooks, 2026
* Purpose: Runs an installed language server on a project through termde's own service, with
* the parts of termde it works with, for the tests of what real servers answer.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Termde.Core.Buffers;
using Termde.Core.Configuration;
using Termde.Core.Diagnostics;
using Termde.Core.Editors;
using Termde.Core.Events;
using Termde.Core.Files;
using Termde.Core.LanguageServers;
using Termde.Core.Notifications;
using Termde.Core.Platform.Processes;
using Termde.Core.Syntax;
using Termde.Core.Tests;
using Termde.Core.Themes;
using Termde.Lsp;
using Termde.Sdk.Configuration;
using Termde.Sdk.LanguageServers;
using Termde.Sdk.Workspaces;

namespace Termde.Extensions.Languages.Tests;

/**
* <summary>
* A language server that runs for a project's open files.
* </summary>
*/
internal sealed class RealServer : IAsyncDisposable
{
    /** <summary>How long a server may take to know its project.</summary> */
    private static readonly TimeSpan _limit = TimeSpan.FromSeconds(60);

    /** <summary>What describes it.</summary> */
    private readonly LanguageServerDefinition _definition;

    /** <summary>The problems found.</summary> */
    private readonly DiagnosticsService _diagnostics;

    /** <summary>What the names in the files are.</summary> */
    private readonly SemanticTokensService _tokens;

    /** <summary>The servers known: this one.</summary> */
    private readonly LanguageServerRegistry _registry;

    /**
    * <summary>
    * Sets the server up; it starts with the first file opened. The test is skipped when it is
    * not installed.
    * </summary>
    * <param name="server">Its id.</param>
    * <param name="definitions">The servers of the extensions.</param>
    * <param name="folder">The project's folder.</param>
    */
    public RealServer(string server, IEnumerable<LanguageServerDefinition> definitions, string folder)
    {
        _definition = definitions.Single(definition => definition.Id == server);
        PathExecutableLocator locator = new();
        ProcessRunner runner = new(locator, NullLogger<ProcessRunner>.Instance);
        Assert.SkipWhen(locator.Find(_definition.Command) is null, $"{_definition.Command} is not installed.");
        EventBus events = new(NullLogger<EventBus>.Instance);
        Settings settings = new();
        foreach (SettingDefinition setting in new FileSettings().GetSettings().Concat(new BufferSettings().GetSettings()).Concat(new EditorSettings().GetSettings()))
        {
            settings.Register(setting);
        }

        NotificationService notifications = new(events, TimeProvider.System, NullLogger<NotificationService>.Instance);
        Buffers = new BufferManager(settings, notifications, events, Loop, TimeProvider.System, NullLogger<BufferManager>.Instance);
        _diagnostics = new DiagnosticsService(Buffers, Loop);
        _tokens = new SemanticTokensService(Buffers, settings, new ThemeService([new SyntaxThemeTokens()], events), events);
        _registry = new LanguageServerRegistry(() => [new Only(_definition)], events);
        Service = new LanguageServerService(_registry, Buffers, new Workspace(folder), locator, runner, _diagnostics, _tokens, new PlainWorkspaceEditor(Buffers), notifications, events, Loop, TimeProvider.System, NullLogger<LanguageServerService>.Instance);
        Service.Start();
    }

    /** <summary>The editor's loop.</summary> */
    public TestEditorLoop Loop { get; } = new();

    /** <summary>The open files.</summary> */
    public BufferManager Buffers { get; }

    /** <summary>Runs the server.</summary> */
    public LanguageServerService Service { get; }

    /**
    * <summary>
    * Opens a file.
    * </summary>
    * <param name="path">Its path.</param>
    * <returns>Its buffer.</returns>
    */
    public EditorBuffer Open(string path)
    {
        EditorBuffer? buffer = null;
        Loop.Run(() => buffer = Buffers.Open(path));
        return buffer!;
    }

    /**
    * <summary>
    * Waits for a condition, as long as a server may take.
    * </summary>
    * <param name="condition">The condition.</param>
    * <returns>Whether it came true.</returns>
    */
    public bool Until(Func<bool> condition)
    {
        for (DateTime end = DateTime.UtcNow + _limit; !condition() && DateTime.UtcNow < end; Thread.Sleep(20))
        {
            Loop.Run(() => { });
            Assert.SkipWhen(Service.Servers is [{ State: LanguageServerState.Failed, Problem: { } problem }] && problem.Contains("Unknown binary", StringComparison.Ordinal), $"{_definition.Command} is only rustup's stand-in for it.");
        }

        return condition();
    }

    /** <inheritdoc/> */
    public async ValueTask DisposeAsync()
    {
        await Service.DisposeAsync();
        _registry.Dispose();
        _diagnostics.Dispose();
        _tokens.Dispose();
        Buffers.Dispose();
    }

    /**
    * <summary>
    * Has one server.
    * </summary>
    * <param name="definition">What describes it.</param>
    */
    private sealed class Only(LanguageServerDefinition definition) : ILanguageServerContributor
    {
        /** <inheritdoc/> */
        public IEnumerable<LanguageServerDefinition> GetLanguageServers()
        {
            return [definition];
        }
    }

    /**
    * <summary>
    * A plain folder.
    * </summary>
    * <param name="folder">The folder.</param>
    */
    private sealed class Workspace(string folder) : IWorkspace
    {
        /** <inheritdoc/> */
        public string Folder { get; } = folder;

        /** <inheritdoc/> */
        public bool IsWorkspace => false;

        /** <inheritdoc/> */
        public string Name => "test";

        /** <inheritdoc/> */
        public IReadOnlyList<WorkspaceFolder> Folders => [new(Folder, Name)];

        /** <inheritdoc/> */
        public bool IsTrusted => false;
    }
}

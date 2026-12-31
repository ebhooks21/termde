/**
* LanguageServerService.cs
* Author: Eric Hooks, 2026
* Purpose: Runs the language servers the open files need: starts each for a file's project,
* keeps the files' text the same in it, starts it again when it crashes, and stops it when it
* is turned off or termde exits. What they find wrong, complete, and know of the
* code is in LanguageServerService.Diagnostics.cs, .Completion.cs, .Navigation.cs, and
* .SemanticTokens.cs.
*/

using System.ComponentModel;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Termde.Core.Buffers;
using Termde.Core.LanguageServers;
using Termde.Core.Platform.Processes;
using Termde.Lsp.Protocol;
using Termde.Sdk.Diagnostics;
using Termde.Sdk.Events;
using Termde.Sdk.LanguageServers;
using Termde.Sdk.Navigation;
using Termde.Sdk.Syntax;
using Termde.Sdk.Notifications;
using Termde.Sdk.Text;
using Termde.Sdk.Threading;
using Termde.Sdk.Workspaces;

namespace Termde.Lsp;

/** <summary>How a language server stands.</summary> */
public enum LanguageServerState
{
    /** <summary>Its program was not found.</summary> */
    NotInstalled,

    /** <summary>It was started and has not answered yet.</summary> */
    Starting,

    /** <summary>It runs.</summary> */
    Running,

    /** <summary>It crashed, and is started again shortly.</summary> */
    Waiting,

    /** <summary>It could not be started, or crashed too often: only the user starts it again.</summary> */
    Failed,
}

/**
* <summary>
* A language server for a project, as the user is shown it.
* </summary>
* <param name="Definition">What describes it.</param>
* <param name="RootFolder">The project's root folder.</param>
* <param name="State">How it stands.</param>
* <param name="Problem">Why it does not run; null while it does.</param>
* <param name="Client">The running server; null while it does not run.</param>
*/
public sealed record LanguageServerStatus(LanguageServerDefinition Definition, string RootFolder, LanguageServerState State, string? Problem, LspClient? Client);

/**
* <summary>
* Runs the language servers. For each open file, and each server known for its file type, one
* server runs for each project. Used on the editor's loop.
* <para>
* No server is started in a workspace the user has not trusted: many run code of the project,
* such as its build scripts, to understand it.
* </para>
* </summary>
*/
public sealed partial class LanguageServerService : IAsyncDisposable
{
    /** <summary>How often a server may crash in <see cref="CrashPeriod"/> before it is left stopped.</summary> */
    public const int CrashLimit = 5;

    /** <summary>How long a server must run for its earlier crashes to be forgotten.</summary> */
    public static readonly TimeSpan CrashPeriod = TimeSpan.FromMinutes(3);

    /** <summary>How long after the first crash a server is started again; twice as long after each one more.</summary> */
    public static readonly TimeSpan FirstDelay = TimeSpan.FromSeconds(1);

    /** <summary>The servers known.</summary> */
    private readonly LanguageServerRegistry _registry;

    /** <summary>The open files.</summary> */
    private readonly BufferManager _buffers;

    /** <summary>The folders, and whether they are trusted.</summary> */
    private readonly IWorkspace _workspace;

    /** <summary>Finds the servers' programs.</summary> */
    private readonly IExecutableLocator _locator;

    /** <summary>Starts them.</summary> */
    private readonly IProcessStarter _starter;

    /** <summary>Takes the problems the servers find.</summary> */
    private readonly IDiagnostics _diagnostics;

    /** <summary>Takes what the names in the files are.</summary> */
    private readonly ISemanticTokens _tokens;

    /** <summary>Changes files, as servers ask.</summary> */
    private readonly IWorkspaceEditor _editor;

    /** <summary>Tells of servers that fail.</summary> */
    private readonly INotificationService _notifications;

    /** <summary>Where everything is done.</summary> */
    private readonly IEditorLoop _loop;

    /** <summary>Times the waits.</summary> */
    private readonly TimeProvider _time;

    /** <summary>Records what happens to servers.</summary> */
    private readonly ILogger<LanguageServerService> _logger;

    /** <summary>The subscriptions to the workspace's changes.</summary> */
    private readonly IDisposable[] _subscriptions;

    /** <summary>The servers in use, one for each server and project.</summary> */
    private readonly List<Session> _sessions = [];

    /** <summary>The open files that servers may be for.</summary> */
    private readonly Dictionary<EditorBuffer, Document> _documents = [];

    /** <summary>The servers being shut down.</summary> */
    private readonly List<Task> _stopping = [];

    /** <summary>Whether <see cref="Start"/> has run.</summary> */
    private bool _started;

    /** <summary>Whether it was disposed of.</summary> */
    private bool _disposed;

    /**
    * <summary>
    * Creates the service, which does nothing before <see cref="Start"/>.
    * </summary>
    * <param name="registry">The servers known.</param>
    * <param name="buffers">The open files.</param>
    * <param name="workspace">The folders, and whether they are trusted.</param>
    * <param name="locator">Finds the servers' programs.</param>
    * <param name="starter">Starts them.</param>
    * <param name="diagnostics">Takes the problems the servers find.</param>
    * <param name="tokens">Takes what the names in the files are.</param>
    * <param name="editor">Changes files, as servers ask.</param>
    * <param name="notifications">Tells of servers that fail.</param>
    * <param name="events">Tells of the workspace's changes.</param>
    * <param name="loop">Where everything is done.</param>
    * <param name="time">Times the waits.</param>
    * <param name="logger">Records what happens to servers.</param>
    */
    public LanguageServerService(
        LanguageServerRegistry registry,
        BufferManager buffers,
        IWorkspace workspace,
        IExecutableLocator locator,
        IProcessStarter starter,
        IDiagnostics diagnostics,
        ISemanticTokens tokens,
        IWorkspaceEditor editor,
        INotificationService notifications,
        IEventBus events,
        IEditorLoop loop,
        TimeProvider time,
        ILogger<LanguageServerService> logger)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(buffers);
        ArgumentNullException.ThrowIfNull(events);
        _registry = registry;
        _buffers = buffers;
        _workspace = workspace;
        _locator = locator;
        _starter = starter;
        _diagnostics = diagnostics;
        _tokens = tokens;
        _editor = editor;
        _notifications = notifications;
        _loop = loop;
        _time = time;
        _logger = logger;
        _subscriptions = [events.Subscribe<WorkspaceChanged>(_ => FollowAll()), events.Subscribe<WorkspaceTrustChanged>(_ => FollowAll())];
        _registry.Changed += OnServersChanged;
        _tokens.WantedChanged += OnTokensWanted;
        _buffers.Changed += OnBufferChanged;
    }

    /** <summary>The servers in use, or that would be if they were installed, in the order they were first needed.</summary> */
    public IReadOnlyList<LanguageServerStatus> Servers => [.. _sessions.Select(session => session.Status)];

    /** <summary>Whether the workspace waits for the user's trust, so no server runs.</summary> */
    public bool IsRestricted => _workspace is { IsWorkspace: true, IsTrusted: false };

    /**
    * <summary>
    * Starts the servers of the files open now, and follows the files from now on.
    * </summary>
    */
    public void Start()
    {
        _started = true;
        FollowAll();
    }

    /**
    * <summary>
    * Finds the servers for a file.
    * </summary>
    * <param name="buffer">The file's buffer.</param>
    * <returns>The servers, whatever their states.</returns>
    */
    public IReadOnlyList<LanguageServerStatus> GetServers(EditorBuffer buffer)
    {
        return _documents.TryGetValue(buffer, out Document? document) ? [.. document.Sessions.Select(session => session.Status)] : [];
    }

    /**
    * <summary>
    * Starts a server again: one that runs is shut down first, and one that failed gets
    * another chance.
    * </summary>
    * <param name="server">The server, as <see cref="Servers"/> gave it.</param>
    */
    public void Restart(LanguageServerStatus server)
    {
        ArgumentNullException.ThrowIfNull(server);
        if (_sessions.Find(session => session.Definition.Id == server.Definition.Id && session.RootFolder == server.RootFolder) is { } found)
        {
            Stop(found);
            found.Crashes = 0;
            Launch(found);
        }
    }

    /**
    * <summary>
    * Shuts every server down.
    * </summary>
    * <returns>A task that completes when they are gone, which takes a few seconds at most.</returns>
    */
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _registry.Changed -= OnServersChanged;
        _tokens.WantedChanged -= OnTokensWanted;
        _buffers.Changed -= OnBufferChanged;
        foreach (IDisposable subscription in _subscriptions)
        {
            subscription.Dispose();
        }

        foreach (Document document in _documents.Values)
        {
            document.Buffer.Text.Changed -= document.OnEdited;
        }

        _documents.Clear();
        foreach (Session session in _sessions)
        {
            Stop(session);
        }

        _sessions.Clear();
        await Task.WhenAll(_stopping).ConfigureAwait(false);
    }

    /**
    * <summary>
    * Follows a change to an open file.
    * </summary>
    * <param name="sender">The buffers.</param>
    * <param name="change">The change.</param>
    */
    private void OnBufferChanged(object? sender, BufferChange change)
    {
        if (!_started)
        {
            return;
        }

        switch (change.Kind)
        {
            case BufferChangeKind.Opened or BufferChangeKind.PathChanged or BufferChangeKind.FileTypeChanged:
                Follow(change.Buffer);
                break;

            case BufferChangeKind.Closed:
                Forget(change.Buffer);
                AskForShownTokens();
                break;
            case BufferChangeKind.Activated:
                AskForShownTokens();
                break;

            case BufferChangeKind.Saved when _documents.TryGetValue(change.Buffer, out Document? document):
                foreach (Session session in document.Sessions)
                {
                    session.Client?.SaveDocument(document.Uri, change.Buffer.Text.Current);
                    AskForDiagnostics(session, document, TimeSpan.Zero);
                }

                break;

            default:
                break;
        }
    }

    /**
    * <summary>
    * Follows changed definitions: servers no longer known, or turned off, stop, those that run
    * differently now are started again, and those with new settings are told.
    * </summary>
    * <param name="sender">The registry.</param>
    * <param name="e">Nothing.</param>
    */
    private void OnServersChanged(object? sender, EventArgs e)
    {
        if (!_started)
        {
            return;
        }

        foreach (Session session in _sessions)
        {
            if (_registry.Servers.FirstOrDefault(server => server.IsEnabled && server.Definition.Id == session.Definition.Id)?.Definition is not { } definition)
            {
                continue;
            }

            LanguageServerDefinition before = session.Definition;
            session.Definition = definition;
            if (LanguageServerRegistry.NeedsRestart(before, definition))
            {
                Stop(session);
                session.HasRun = false;
                session.Crashes = 0;
                Launch(session);
            }
            else if (!JsonNode.DeepEquals(before.Settings, definition.Settings))
            {
                session.Client?.SetSettings(definition.Settings);
            }
        }

        FollowAll();
    }

    /** <summary>Brings the servers of every open file up to date, and stops those no file may use any more.</summary> */
    private void FollowAll()
    {
        if (!_started || _disposed)
        {
            return;
        }

        foreach (EditorBuffer buffer in _buffers.Buffers)
        {
            Follow(buffer);
        }

        foreach (Session session in _sessions.Where(session => IsRestricted || !_registry.Servers.Any(server => server.IsEnabled && server.Definition.Id == session.Definition.Id)).ToArray())
        {
            Stop(session);
            _sessions.Remove(session);
        }
    }

    /**
    * <summary>
    * Brings the servers of one file up to date: opens it in those it needs now, and closes it
    * in the others.
    * </summary>
    * <param name="buffer">The file's buffer.</param>
    */
    private void Follow(EditorBuffer buffer)
    {
        LanguageServerDefinition[] wanted = buffer.Path is null || buffer.File.IsLarge || IsRestricted
            ? []
            : [.. _registry.Servers.Where(server => server.IsEnabled && server.Definition.Languages.Contains(buffer.FileType.Id, StringComparer.Ordinal)).Select(server => server.Definition)];
        if (wanted.Length == 0)
        {
            Forget(buffer);
            return;
        }

        string uri = DocumentUri.FromPath(buffer.Path!);
        if (_documents.TryGetValue(buffer, out Document? document) && (document.Uri != uri || document.LanguageId != buffer.FileType.Id))
        {
            // To a server, a file with another name or language is another document
            Forget(buffer);
            document = null;
        }

        if (document is null)
        {
            document = new Document(this, buffer, uri, buffer.FileType.Id);
            _documents.Add(buffer, document);
            buffer.Text.Changed += document.OnEdited;
        }

        Session[] sessions = [.. wanted.Select(definition => Find(definition, buffer.Path!))];
        foreach (Session session in document.Sessions.Except(sessions).ToArray())
        {
            document.Sessions.Remove(session);
            session.Client?.CloseDocument(document.Uri);
            ForgetDiagnostics(session, document);
            ForgetTokens(session, document);
        }

        foreach (Session session in sessions.Except(document.Sessions).ToArray())
        {
            document.Sessions.Add(session);
            if (session.Client is { } client)
            {
                client.OpenDocument(document.Uri, document.LanguageId, buffer.Text.Current);
                AskForDiagnostics(session, document, TimeSpan.Zero);
                AskForTokens(session, TimeSpan.Zero);
            }
            else if (session.State is null or LanguageServerState.NotInstalled)
            {
                // Its program may have been installed since the last file
                Launch(session);
            }
        }
    }

    /**
    * <summary>
    * Closes a file in its servers.
    * </summary>
    * <param name="buffer">The file's buffer.</param>
    */
    private void Forget(EditorBuffer buffer)
    {
        if (_documents.Remove(buffer, out Document? document))
        {
            buffer.Text.Changed -= document.OnEdited;
            foreach (Session session in document.Sessions)
            {
                session.Client?.CloseDocument(document.Uri);
                ForgetDiagnostics(session, document);
                ForgetTokens(session, document);
            }
        }
    }

    /**
    * <summary>
    * Finds the server for a file's project, or adds it, not started. A file outside the
    * workspace and any project, such as a library's header, is given to a server that runs
    * already.
    * </summary>
    * <param name="definition">What describes the server.</param>
    * <param name="path">The file's path.</param>
    * <returns>The server.</returns>
    */
    private Session Find(LanguageServerDefinition definition, string path)
    {
        string? root = ProjectRoot.Find(path, definition.RootMarkers, _workspace.Folders.Select(folder => folder.Path));
        Session? session = _sessions.Find(session => session.Definition.Id == definition.Id && (root is null || session.RootFolder == root));
        if (session is null)
        {
            session = new Session(definition, root ?? Path.GetDirectoryName(path)!);
            _sessions.Add(session);
        }

        return session;
    }

    /**
    * <summary>
    * Starts a server that does not run, and opens its files in it.
    * </summary>
    * <param name="session">The server.</param>
    */
    private void Launch(Session session)
    {
        if (_disposed)
        {
            return;
        }

        LanguageServerDefinition definition = session.Definition;
        if (_locator.Find(definition.Command) is null)
        {
            if (session.State != LanguageServerState.NotInstalled)
            {
                LogNotInstalled(definition.Id, definition.Command);
            }

            session.Set(LanguageServerState.NotInstalled, $"{definition.Command} was not found.");
            return;
        }

        LspClient client;
        try
        {
            client = LspClient.Start(definition, session.RootFolder, _starter, _notifications, _logger, OnDiagnostics, OnRefresh, OnApplyEditAsync, OnTokensRefresh);
        }
        catch (Exception exception) when (exception is IOException or Win32Exception or UnauthorizedAccessException)
        {
            Fail(session, exception.Message);
            return;
        }

        session.Client = client;
        session.StartedAt = _time.GetTimestamp();
        session.Set(LanguageServerState.Starting);
        foreach (Document document in _documents.Values.Where(document => document.Sessions.Contains(session)))
        {
            client.OpenDocument(document.Uri, document.LanguageId, document.Buffer.Text.Current);
        }

        _ = WatchAsync(session, client);
    }

    /**
    * <summary>
    * Follows a started server to its end, telling of each step on the editor's loop.
    * </summary>
    * <param name="session">The server.</param>
    * <param name="client">Its client.</param>
    * <returns>A task that completes when it has ended.</returns>
    */
    private async Task WatchAsync(Session session, LspClient client)
    {
        try
        {
            await client.Ready.ConfigureAwait(false);
            Post(session, client, () =>
            {
                session.HasRun = true;
                session.Set(LanguageServerState.Running);
                session.ReadDiagnosticOptions(client.Capabilities["diagnosticProvider"]);
                AskForAllDiagnostics(session);
                session.ReadTokenOptions(client.Capabilities["semanticTokensProvider"]);
                AskForTokens(session, TimeSpan.Zero);
            });
        }
        catch (LanguageServerException exception)
        {
            // One that exited is told below, once its exit code is known; one that refused to start, or did not answer, is stopped
            if (exception.Code == LanguageServerException.NotRunning)
            {
                await Task.WhenAny(client.Ended, Task.Delay(LspClient.StopLimit * 2)).ConfigureAwait(false);
            }

            if (!client.Ended.IsCompleted)
            {
                Post(session, client, () =>
                {
                    Stop(session);
                    Fail(session, exception.Message);
                });
                return;
            }
        }

        int code = await client.Ended.ConfigureAwait(false);
        string problem = $"It exited with code {code}{(client.LastError is { } line ? $": {line.TrimEnd('.')}" : string.Empty)}.";
        Post(session, client, () => OnCrashed(session, code, problem));
    }

    /**
    * <summary>
    * Does something on the editor's loop, if a server still has the client it was asked for.
    * </summary>
    * <param name="session">The server.</param>
    * <param name="client">The client.</param>
    * <param name="action">What to do.</param>
    */
    private void Post(Session session, LspClient client, Action action)
    {
        _loop.Post(() =>
        {
            if (!_disposed && session.Client == client)
            {
                action();
            }
        });
    }

    /**
    * <summary>
    * Has a server that ended by itself started again after a while, unless it did so too
    * often, or never ran: then it lacks something, and would only end again.
    * </summary>
    * <param name="session">The server.</param>
    * <param name="code">Its exit code.</param>
    * <param name="problem">What happened, for the user.</param>
    */
    private void OnCrashed(Session session, int code, string problem)
    {
        if (_time.GetElapsedTime(session.StartedAt) >= CrashPeriod)
        {
            session.Crashes = 0;
        }

        Stop(session);
        session.Crashes++;
        if (!session.HasRun || session.Crashes >= CrashLimit)
        {
            Fail(session, session.HasRun ? $"{problem} It did so {session.Crashes} times, so it is not started again." : problem);
            return;
        }

        TimeSpan delay = FirstDelay * Math.Pow(2, session.Crashes - 1);
        LogCrashed(session.Definition.Id, session.RootFolder, code, delay.TotalSeconds);
        session.Set(LanguageServerState.Waiting, problem);
        session.Timer = _time.CreateTimer(
            _ => _loop.Post(() =>
            {
                if (session.State == LanguageServerState.Waiting && _sessions.Contains(session))
                {
                    session.StopTimer();
                    Launch(session);
                }
            }),
            null,
            delay,
            Timeout.InfiniteTimeSpan);
    }

    /**
    * <summary>
    * Gives a server up, and tells the user.
    * </summary>
    * <param name="session">The server.</param>
    * <param name="problem">Why.</param>
    */
    private void Fail(Session session, string problem)
    {
        LogFailed(session.Definition.Id, session.RootFolder, problem);

        // One that never ran may be there in name only, as rustup's rust-analyzer is before its component is added
        if (!session.HasRun && session.Definition.InstallHint is { } hint)
        {
            problem = $"{problem} To install it: {hint}.";
        }

        session.Set(LanguageServerState.Failed, problem);
        _notifications.Post(NotificationSeverity.Warning, $"{session.Definition.Name} does not run: {problem} Tools > Language Servers starts it again.", "Language Servers");
    }

    /**
    * <summary>
    * Shuts a server down in the background, if it runs, and takes back its next start.
    * </summary>
    * <param name="session">The server.</param>
    */
    private void Stop(Session session)
    {
        session.StopTimer();
        ForgetDiagnostics(session);
        ForgetTokens(session);
        if (session.Client is { } client)
        {
            session.Client = null;
            _stopping.RemoveAll(task => task.IsCompleted);
            _stopping.Add(Task.Run(() => client.DisposeAsync().AsTask()));
        }
    }

    /**
    * <summary>Logs a server whose program was not found.</summary>
    * <param name="id">The server.</param>
    * <param name="command">The program.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "{Id} is not installed: {Command} was not found")]
    private partial void LogNotInstalled(string id, string command);

    /**
    * <summary>Logs a server that crashed.</summary>
    * <param name="id">The server.</param>
    * <param name="folder">Its root folder.</param>
    * <param name="code">Its exit code.</param>
    * <param name="seconds">When it is started again.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "{Id} in {Folder} exited with code {Code}; it is started again in {Seconds} s")]
    private partial void LogCrashed(string id, string folder, int code, double seconds);

    /**
    * <summary>Logs a server given up.</summary>
    * <param name="id">The server.</param>
    * <param name="folder">Its root folder.</param>
    * <param name="problem">Why.</param>
    */
    [LoggerMessage(Level = LogLevel.Error, Message = "{Id} in {Folder} does not run: {Problem}")]
    private partial void LogFailed(string id, string folder, string problem);

    /**
    * <summary>
    * An open file that has servers.
    * </summary>
    * <param name="service">What runs them.</param>
    * <param name="buffer">Its buffer.</param>
    * <param name="uri">Its address.</param>
    * <param name="languageId">Its language.</param>
    */
    private sealed class Document(LanguageServerService service, EditorBuffer buffer, string uri, string languageId)
    {
        /** <summary>Its buffer.</summary> */
        public EditorBuffer Buffer { get; } = buffer;

        /** <summary>Its address.</summary> */
        public string Uri { get; } = uri;

        /** <summary>Its path, which its buffer may have left since.</summary> */
        public string Path { get; } = buffer.Path!;

        /** <summary>Its language.</summary> */
        public string LanguageId { get; } = languageId;

        /** <summary>Its servers.</summary> */
        public List<Session> Sessions { get; } = [];

        /**
        * <summary>
        * Tells its servers of an edit.
        * </summary>
        * <param name="sender">The text.</param>
        * <param name="edit">The edit.</param>
        */
        public void OnEdited(object? sender, TextChangeSet edit)
        {
            foreach (Session session in Sessions)
            {
                session.Client?.ChangeDocument(Uri, edit);
                service.AskForDiagnostics(session, this, DiagnosticsDelay);
                service.AskForTokens(session, SemanticTokensDelay);
            }
        }
    }

    /**
    * <summary>
    * A server for one project, through its starts and crashes.
    * </summary>
    * <param name="definition">What describes it.</param>
    * <param name="rootFolder">The project's root folder.</param>
    */
    private sealed partial class Session(LanguageServerDefinition definition, string rootFolder)
    {
        /** <summary>What describes it.</summary> */
        public LanguageServerDefinition Definition { get; set; } = definition;

        /** <summary>The project's root folder.</summary> */
        public string RootFolder { get; } = rootFolder;

        /** <summary>How it stands; null before its first start.</summary> */
        public LanguageServerState? State { get; private set; }

        /** <summary>Why it does not run; null while it does.</summary> */
        public string? Problem { get; private set; }

        /** <summary>The running server; null while it does not run.</summary> */
        public LspClient? Client { get; set; }

        /** <summary>When it was last started.</summary> */
        public long StartedAt { get; set; }

        /** <summary>Whether it ever answered since it was added or its definition changed.</summary> */
        public bool HasRun { get; set; }

        /** <summary>How often it crashed lately.</summary> */
        public int Crashes { get; set; }

        /** <summary>Starts it again; null when it is not waiting.</summary> */
        public ITimer? Timer { get; set; }

        /** <summary>How it is shown.</summary> */
        public LanguageServerStatus Status => new(Definition, RootFolder, State ?? LanguageServerState.Starting, Problem, Client);

        /**
        * <summary>
        * Sets how it stands.
        * </summary>
        * <param name="state">The state.</param>
        * <param name="problem">Why it does not run; null when it does.</param>
        */
        public void Set(LanguageServerState state, string? problem = null)
        {
            State = state;
            Problem = problem;
        }

        /** <summary>Takes back its next start.</summary> */
        public void StopTimer()
        {
            Timer?.Dispose();
            Timer = null;
        }
    }
}

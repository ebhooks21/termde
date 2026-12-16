/**
* WorkspaceService.cs
* Author: Eric Hooks, 2026
* Purpose: Knows whether the folder termde opened is a workspace, reads and watches its
* workspace file, and decides from the user's trust whether the workspace's settings apply;
* it remembers the workspace among the recent ones, and makes a folder a workspace.
*/

using Microsoft.Extensions.Logging;
using Termde.Core.Configuration;
using Termde.Sdk.Context;
using Termde.Sdk.Events;
using Termde.Sdk.Notifications;
using Termde.Sdk.Threading;
using Termde.Sdk.Workspaces;

namespace Termde.Core.Workspaces;

/**
* <summary>
* The workspace termde opened. <see cref="Open"/> finds it when termde starts: the folder
* opened is a workspace when it has a <c>.termde/workspace.toml</c>. Its settings file applies
* only while the user trusts it, which they are asked the first time it opens (by
* <see cref="WorkspaceCommands"/>), and a workspace they made here is trusted from the start.
* Changes happen on the editor's loop thread, and are announced by
* <see cref="WorkspaceChanged"/> and <see cref="WorkspaceTrustChanged"/>.
* </summary>
*/
public sealed partial class WorkspaceService : IWorkspace, IDisposable
{
    /** <summary>Where notifications say they come from.</summary> */
    private const string NotificationSource = "Workspace";

    /** <summary>The most notifications posted for the workspace file at a time; the rest are counted.</summary> */
    private const int NotificationLimit = 10;

    /** <summary>The folder opened and the configuration files' names.</summary> */
    private readonly ConfigurationFiles _files;

    /** <summary>Lets the workspace's settings file apply, or not.</summary> */
    private readonly ConfigurationService _configuration;

    /** <summary>Remembers the user's answers about trust.</summary> */
    private readonly WorkspaceTrustStore _trust;

    /** <summary>Remembers the workspaces opened lately.</summary> */
    private readonly RecentWorkspaces _recent;

    /** <summary>Tells conditions whether a workspace is open and trusted.</summary> */
    private readonly IContextKeys _context;

    /** <summary>Announces changes.</summary> */
    private readonly IEventBus _events;

    /** <summary>Shows the workspace file's problems.</summary> */
    private readonly INotificationService _notifications;

    /** <summary>Where a changed workspace file is applied.</summary> */
    private readonly IEditorLoop _loop;

    /** <summary>Times the watcher's quiet period.</summary> */
    private readonly TimeProvider _time;

    /** <summary>Writes diagnostics to the log file.</summary> */
    private readonly ILogger<WorkspaceService> _logger;

    /** <summary>Numbers the reads of the workspace file, so an older read applied late is ignored.</summary> */
    private long _readCount;

    /** <summary>The number of the read applied last.</summary> */
    private long _appliedRead;

    /** <summary>The workspace file's text read last, to pass over changes that change nothing.</summary> */
    private string? _text;

    /** <summary>Watches the workspace file once <see cref="StartWatching"/> was called in a workspace.</summary> */
    private FileChangeWatcher? _watcher;

    /** <summary>True once <see cref="StartWatching"/> was called, so a folder made a workspace later is watched too.</summary> */
    private bool _watching;

    /**
    * <summary>
    * Creates the service; nothing is read until <see cref="Open"/>.
    * </summary>
    * <param name="files">The folder opened and the configuration files' names.</param>
    * <param name="configuration">Lets the workspace's settings file apply.</param>
    * <param name="trust">Remembers the answers about trust.</param>
    * <param name="recent">Remembers the workspaces opened lately.</param>
    * <param name="context">The context keys.</param>
    * <param name="events">Announces changes.</param>
    * <param name="notifications">Shows the workspace file's problems.</param>
    * <param name="loop">Where a changed workspace file is applied.</param>
    * <param name="time">Times the watcher's quiet period.</param>
    * <param name="logger">The log.</param>
    */
    public WorkspaceService(
        ConfigurationFiles files,
        ConfigurationService configuration,
        WorkspaceTrustStore trust,
        RecentWorkspaces recent,
        IContextKeys context,
        IEventBus events,
        INotificationService notifications,
        IEditorLoop loop,
        TimeProvider time,
        ILogger<WorkspaceService> logger)
    {
        _files = files;
        _configuration = configuration;
        _trust = trust;
        _recent = recent;
        _context = context;
        _events = events;
        _notifications = notifications;
        _loop = loop;
        _time = time;
        _logger = logger;
        Folder = files.WorkspaceFolder;
        Name = FolderName(Folder);
        Folders = [new WorkspaceFolder(Folder, Name)];
    }

    /** <inheritdoc/> */
    public string Folder { get; }

    /** <inheritdoc/> */
    public bool IsWorkspace { get; private set; }

    /** <inheritdoc/> */
    public string Name { get; private set; }

    /** <inheritdoc/> */
    public IReadOnlyList<WorkspaceFolder> Folders { get; private set; }

    /** <inheritdoc/> */
    public bool IsTrusted { get; private set; }

    /**
    * <summary>
    * Whether the user has yet to say if they trust the workspace: true in a workspace they
    * were never asked about, or did not answer (closing the question with Escape).
    * </summary>
    */
    public bool NeedsTrustAnswer { get; private set; }

    /** <summary>The workspace file: .termde/workspace.toml in the folder opened.</summary> */
    public string DefinitionFile => Path.Combine(Folder, WorkspaceDefinition.FileName);

    /** <summary>The workspace file's problems, found when it was read last.</summary> */
    public IReadOnlyList<ConfigurationProblem> Problems { get; private set; } = [];

    /**
    * <summary>
    * Finds out whether the folder opened is a workspace and, when it is, reads its file and
    * the user's answer about trusting it, so the workspace's settings file applies when it
    * is trusted. Called once at startup, before the configuration is loaded. In a plain
    * folder with a settings file of its own, a note says why that file does not apply.
    * </summary>
    */
    public void Open()
    {
        if (!File.Exists(DefinitionFile))
        {
            if (File.Exists(_files.WorkspaceFile))
            {
                _notifications.Post(
                    NotificationSeverity.Information,
                    $"{_files.Display(_files.WorkspaceFile)} does not apply, because {_files.Display(Folder)} is not a workspace: Workspace > Initialize Workspace makes it one.",
                    NotificationSource);
            }

            LogOpened(Folder, false, false);
            UpdateContextKeys();
            return;
        }

        IsWorkspace = true;
        ApplyDefinition(Read(Interlocked.Increment(ref _readCount)), announce: false);
        bool? answer = GetTrust();
        IsTrusted = answer == true;
        NeedsTrustAnswer = answer is null;
        _configuration.SetWorkspaceFileApplies(IsTrusted);
        LogOpened(Folder, true, IsTrusted);
        UpdateContextKeys();
    }

    /**
    * <summary>
    * Puts the workspace first among the recent ones; nothing in a plain folder. A list that
    * cannot be written is only logged: termde works without it.
    * </summary>
    */
    public void Remember()
    {
        if (!IsWorkspace)
        {
            return;
        }

        try
        {
            _recent.Add(Folder, Name);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogCannotRemember(_recent.File, exception.Message);
        }
    }

    /**
    * <summary>
    * Starts watching the workspace file, so a change to its name or folders applies at once;
    * in a plain folder, from when it is made a workspace.
    * </summary>
    */
    public void StartWatching()
    {
        _watching = true;
        if (IsWorkspace)
        {
            _watcher ??= new FileChangeWatcher([DefinitionFile], ConfigurationService.QuietPeriod, _time, Reload, _logger);
        }
    }

    /**
    * <summary>
    * Starts or stops trusting the workspace, and remembers the answer for the next time it
    * opens. Its settings file applies from now on when trusted, and stops applying when not.
    * An answer that cannot be written still holds until termde ends, and the user is told.
    * </summary>
    * <param name="trusted">Whether the user trusts the workspace.</param>
    * <exception cref="InvalidOperationException">The folder opened is not a workspace.</exception>
    */
    public void SetTrusted(bool trusted)
    {
        if (!IsWorkspace)
        {
            throw new InvalidOperationException($"{_files.Display(Folder)} is not a workspace.");
        }

        Store(trusted);
        NeedsTrustAnswer = false;
        if (trusted == IsTrusted)
        {
            return;
        }

        IsTrusted = trusted;
        _configuration.SetWorkspaceFileApplies(trusted);
        UpdateContextKeys();
        _events.Publish(new WorkspaceTrustChanged(trusted));
    }

    /**
    * <summary>
    * Leaves the question about trust unanswered for now, as when the user closes it with
    * Escape: the workspace stays restricted, and they are asked again the next time it opens.
    * </summary>
    */
    public void PostponeTrust()
    {
        NeedsTrustAnswer = false;
    }

    /**
    * <summary>
    * Makes the folder opened a workspace: writes a <c>.termde/workspace.toml</c> that sets
    * nothing yet (<see cref="WorkspaceDefinition.Template"/>), trusts it, since the user made
    * it, so its settings file applies, and puts it among the recent workspaces. A workspace
    * file made meanwhile by someone else is kept, not replaced.
    * </summary>
    * <exception cref="InvalidOperationException">The folder is a workspace already.</exception>
    * <exception cref="IOException">The file cannot be written.</exception>
    * <exception cref="UnauthorizedAccessException">The user may not write it.</exception>
    */
    public void Initialize()
    {
        if (IsWorkspace)
        {
            throw new InvalidOperationException($"{_files.Display(Folder)} is a workspace already.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(DefinitionFile)!);
        try
        {
            using FileStream stream = new(DefinitionFile, FileMode.CreateNew, FileAccess.Write);
            using StreamWriter writer = new(stream);
            writer.Write(WorkspaceDefinition.Template);
        }
        catch (IOException) when (File.Exists(DefinitionFile))
        {
            // Made meanwhile: opened as it is
        }

        IsWorkspace = true;
        ApplyDefinition(Read(Interlocked.Increment(ref _readCount)), announce: false);
        Store(true);
        IsTrusted = true;
        NeedsTrustAnswer = false;
        _configuration.SetWorkspaceFileApplies(true);
        LogInitialized(Folder);
        UpdateContextKeys();
        Remember();
        if (_watching)
        {
            StartWatching();
        }

        _events.Publish(new WorkspaceChanged());
        _events.Publish(new WorkspaceTrustChanged(true));
    }

    /**
    * <summary>
    * Reads the workspace file again on the calling thread and applies it on the editor's
    * loop. The watcher calls it after changes.
    * </summary>
    */
    public void Reload()
    {
        DefinitionRead read = Read(Interlocked.Increment(ref _readCount));
        _loop.Post(() => ApplyDefinition(read, announce: true));
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _watcher?.Dispose();
        _watcher = null;
    }

    /**
    * <summary>
    * Reads the workspace file.
    * </summary>
    * <param name="number">The number of this read.</param>
    * <returns>What was read.</returns>
    */
    private DefinitionRead Read(long number)
    {
        string location = _files.Display(DefinitionFile);
        try
        {
            if (!File.Exists(DefinitionFile))
            {
                return new DefinitionRead(number, null, null);
            }

            string text = File.ReadAllText(DefinitionFile);
            return new DefinitionRead(number, text, WorkspaceDefinition.Read(text, location, Folder, _files.Home, _files.Display));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ConfigurationProblem problem = new(NotificationSeverity.Error, location, $"The file cannot be read: {exception.Message} What it said last stays in effect.");
            return new DefinitionRead(number, null, new WorkspaceDefinition(false, null, [], [problem]));
        }
    }

    /**
    * <summary>
    * Applies what was read of the workspace file: its name and folders, and its problems as
    * notifications. A file that is not valid TOML, or cannot be read, changes nothing; a
    * file deleted while termde runs keeps the workspace as it was until termde starts again.
    * </summary>
    * <param name="read">What was read.</param>
    * <param name="announce">Whether to announce a change of the name or folders (not while opening).</param>
    */
    private void ApplyDefinition(DefinitionRead read, bool announce)
    {
        if (read.Number < _appliedRead || read.Definition is null || (_appliedRead > 0 && read.Text is not null && read.Text == _text))
        {
            return;
        }

        _appliedRead = read.Number;
        _text = read.Text;
        WorkspaceDefinition definition = read.Definition;
        Problems = definition.Problems;
        Notify(definition.Problems.Where(problem => problem.Severity != NotificationSeverity.Information).ToList());
        if (!definition.IsValid)
        {
            return;
        }

        string name = definition.Name ?? FolderName(Folder);
        IReadOnlyList<WorkspaceFolder> folders = definition.Folders.Count > 0 ? definition.Folders : [new WorkspaceFolder(Folder, name)];
        bool changed = name != Name || !folders.SequenceEqual(Folders);
        Name = name;
        Folders = folders;
        if (changed && announce)
        {
            LogChanged(Name, Folders.Count);
            _events.Publish(new WorkspaceChanged());
        }
    }

    /**
    * <summary>
    * Posts the workspace file's problems as notifications, at most
    * <see cref="NotificationLimit"/>.
    * </summary>
    * <param name="problems">The problems.</param>
    */
    private void Notify(List<ConfigurationProblem> problems)
    {
        foreach (ConfigurationProblem problem in problems.Take(NotificationLimit))
        {
            _notifications.Post(problem.Severity, $"{problem.Location}: {problem.Message}", NotificationSource);
        }

        if (problems.Count > NotificationLimit)
        {
            NotificationSeverity worst = problems.Skip(NotificationLimit).Max(problem => problem.Severity);
            _notifications.Post(worst, $"{_files.Display(DefinitionFile)} has {problems.Count - NotificationLimit} more problems: run termde --check-config to see them all.", NotificationSource);
        }
    }

    /**
    * <summary>
    * Reads the user's answer about trusting the workspace; a file that cannot be read counts
    * as no answer, so they are asked.
    * </summary>
    * <returns>The answer, or null.</returns>
    */
    private bool? GetTrust()
    {
        try
        {
            return _trust.GetTrust(Folder);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogCannotRemember(_trust.File, exception.Message);
            return null;
        }
    }

    /**
    * <summary>
    * Remembers an answer about trust; when it cannot be written, the user is told that it
    * holds only until termde ends.
    * </summary>
    * <param name="trusted">The answer.</param>
    */
    private void Store(bool trusted)
    {
        try
        {
            _trust.SetTrust(Folder, trusted);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogCannotRemember(_trust.File, exception.Message);
            _notifications.Post(
                NotificationSeverity.Warning,
                $"termde cannot remember whether you trust {Name}, so it holds only until termde ends: {exception.Message}",
                NotificationSource);
        }
    }

    /** <summary>Sets the context keys from the state.</summary> */
    private void UpdateContextKeys()
    {
        _context.SetValue(WorkspaceContextKeys.IsWorkspace, IsWorkspace);
        _context.SetValue(WorkspaceContextKeys.IsTrusted, IsWorkspace && IsTrusted);
    }

    /**
    * <summary>
    * Names a folder by its last part, or by its whole path for a root.
    * </summary>
    * <param name="folder">The folder.</param>
    * <returns>The name.</returns>
    */
    private static string FolderName(string folder)
    {
        string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(folder));
        return name.Length > 0 ? name : folder;
    }

    /**
    * <summary>Logs the folder opened.</summary>
    * <param name="folder">The folder.</param>
    * <param name="isWorkspace">Whether it is a workspace.</param>
    * <param name="isTrusted">Whether the user trusts it.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "Opened {Folder}: workspace {IsWorkspace}, trusted {IsTrusted}")]
    private partial void LogOpened(string folder, bool isWorkspace, bool isTrusted);

    /**
    * <summary>Logs a folder made a workspace.</summary>
    * <param name="folder">The folder.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "Made {Folder} a workspace")]
    private partial void LogInitialized(string folder);

    /**
    * <summary>Logs a changed workspace file.</summary>
    * <param name="name">The workspace's name.</param>
    * <param name="folders">How many folders it shows.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "The workspace file changed: {Name}, {Folders} folders")]
    private partial void LogChanged(string name, int folders);

    /**
    * <summary>Logs a state file that cannot be read or written.</summary>
    * <param name="file">The file.</param>
    * <param name="problem">Why.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "{File} cannot be read or written: {Problem}")]
    private partial void LogCannotRemember(string file, string problem);

    /**
    * <summary>
    * What one read of the workspace file found.
    * </summary>
    * <param name="Number">The number of the read.</param>
    * <param name="Text">The text, or null when the file does not exist or cannot be read.</param>
    * <param name="Definition">What it says; null when it does not exist.</param>
    */
    private sealed record DefinitionRead(long Number, string? Text, WorkspaceDefinition? Definition);
}

/**
* VersionControlService.cs
* Author: Eric Hooks, 2026
* Purpose: Follows the repositories the workspace's folders are in: finds them, and reads how
* they stand again whenever their files or they themselves may have changed.
*/

using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;
using Termde.Core.Buffers;
using Termde.Core.Files;
using Termde.Sdk.Configuration;
using Termde.Sdk.Events;
using Termde.Sdk.Input;
using Termde.Sdk.Threading;
using Termde.Sdk.VersionControl;
using Termde.Sdk.Workspaces;

namespace Termde.Core.VersionControl;

/**
* <summary>
* Keeps how the workspace's repositories stand. It belongs to the editor loop.
* </summary>
* <remarks>
* A repository's configuration can name programs its version control system runs, so in a
* workspace nothing is asked until the user trusts it. A plain folder is never trusted nor
* asked about: its repository is read, and the provider runs nothing the repository names.
* </remarks>
*/
public sealed partial class VersionControlService : IDisposable
{
    /** <summary>How long after a change the repositories are read, so changes made together are read once.</summary> */
    public static readonly TimeSpan RefreshDelay = TimeSpan.FromMilliseconds(200);

    /** <summary>How many times as long as the last reading took is waited before the next, so a big repository does not keep the machine busy.</summary> */
    private const int RestFactor = 3;

    /** <summary>How long changes in a watched folder are collected.</summary> */
    private static readonly TimeSpan WatchDelay = TimeSpan.FromMilliseconds(50);

    /** <summary>The version control systems.</summary> */
    private readonly IReadOnlyList<IVersionControlProvider> _providers;

    /** <summary>The folders, and whether they are trusted.</summary> */
    private readonly IWorkspace _workspace;

    /** <summary>The open files, which change their repository when saved.</summary> */
    private readonly BufferManager _buffers;

    /** <summary>The settings.</summary> */
    private readonly ISettings _settings;

    /** <summary>Where everything runs.</summary> */
    private readonly IEditorLoop _loop;

    /** <summary>Measures the waits.</summary> */
    private readonly TimeProvider _time;

    /** <summary>Writes what failed to the log file.</summary> */
    private readonly ILogger _logger;

    /** <summary>Tells of changes in the repositories' own folders and the workspace's.</summary> */
    private readonly FolderWatcher _watcher;

    /** <summary>What stops following the workspace, the settings, and the terminal's focus.</summary> */
    private readonly IDisposable[] _subscriptions;

    /** <summary>The repositories found, by the workspace folder each is of.</summary> */
    private readonly Dictionary<string, FollowedRepository> _found = new(FilePaths.Comparer);

    /** <summary>Gives up what is asked now; another once the folders, their trust, or the setting changed.</summary> */
    private CancellationTokenSource _asking = new();

    /** <summary>Ends the wait before the next reading; null for none.</summary> */
    private ITimer? _timer;

    /** <summary>How long the last reading took.</summary> */
    private TimeSpan _took;

    /** <summary>Whether the repositories are being read.</summary> */
    private bool _reading;

    /** <summary>Whether something changed since the reading under way began.</summary> */
    private bool _stale;

    /** <summary>Whether <see cref="Start"/> was called.</summary> */
    private bool _started;

    /** <summary>Whether <see cref="Dispose"/> has run.</summary> */
    private bool _disposed;

    /**
    * <summary>
    * Creates the service, which reads nothing before <see cref="Start"/>.
    * </summary>
    * <param name="providers">The version control systems, the first that knows a folder being the one that counts.</param>
    * <param name="workspace">The folders, and whether they are trusted.</param>
    * <param name="buffers">The open files.</param>
    * <param name="settings">The settings.</param>
    * <param name="events">Tells of changes of the workspace, the settings, and the focus.</param>
    * <param name="loop">Where everything runs.</param>
    * <param name="time">Measures the waits.</param>
    * <param name="logger">Writes what failed to the log file.</param>
    */
    public VersionControlService(
        IEnumerable<IVersionControlProvider> providers,
        IWorkspace workspace,
        BufferManager buffers,
        ISettings settings,
        IEventBus events,
        IEditorLoop loop,
        TimeProvider time,
        ILogger<VersionControlService> logger)
    {
        ArgumentNullException.ThrowIfNull(buffers);
        ArgumentNullException.ThrowIfNull(events);
        _providers = [.. providers];
        _workspace = workspace;
        _buffers = buffers;
        _settings = settings;
        _loop = loop;
        _time = time;
        _logger = logger;
        _watcher = new FolderWatcher(WatchDelay, time, changes => _loop.Post(() => OnFoldersChanged(changes)), logger);
        _subscriptions =
        [
            events.Subscribe<WorkspaceChanged>(_ => Reload()),
            events.Subscribe<WorkspaceTrustChanged>(_ => Reload()),
            events.Subscribe<ConfigurationChanged>(changed =>
            {
                if (changed.Keys.Contains(VersionControlSettings.Enabled.Key))
                {
                    Reload();
                }
            }),
            events.Subscribe<TerminalFocusChanged>(focus =>
            {
                if (focus.HasFocus)
                {
                    RefreshSoon();
                }
            }),
        ];
        _buffers.Changed += OnBufferChanged;
    }

    /** <summary>Raised on the loop when the repositories were read again, or are no longer followed.</summary> */
    public event EventHandler? Changed;

    /** <summary>The repositories, in the order of the workspace's folders.</summary> */
    public IReadOnlyList<FollowedRepository> Repositories => [.. _workspace.Folders.Select(folder => _found.GetValueOrDefault(folder.Path)).OfType<FollowedRepository>().Distinct()];

    /** <summary>Whether repositories are followed: the user wants it, and trusts the workspace, if it is one.</summary> */
    private bool IsAllowed => _started && !_disposed && _providers.Count > 0 && _workspace is not { IsWorkspace: true, IsTrusted: false } && _settings.GetValue(VersionControlSettings.Enabled);

    /** <summary>Starts following the repositories.</summary> */
    public void Start()
    {
        _loop.Post(() =>
        {
            _started = true;
            Refresh();
        });
    }

    /**
    * <summary>
    * Finds the repository a file or folder is in, the innermost of several.
    * </summary>
    * <param name="path">Its full path.</param>
    * <returns>The repository; null when it is in none that is followed.</returns>
    */
    public FollowedRepository? Find(string path)
    {
        return _found.Values.Where(found => FilePaths.IsAtOrBelow(path, found.Repository.Root)).MaxBy(found => found.Repository.Root.Length);
    }

    /** <summary>Reads the repositories again now, and looks for ones in the folders that had none.</summary> */
    public void Refresh()
    {
        _timer?.Dispose();
        _timer = null;
        _stale = true;
        if (!_reading && IsAllowed)
        {
            _ = ReadAsync();
        }
    }

    /** <summary>Reads the repositories again after a short wait, as something in them may have changed.</summary> */
    public void RefreshSoon()
    {
        if (_timer is not null || !IsAllowed)
        {
            return;
        }

        TimeSpan rest = _took * RestFactor;
        _timer = _time.CreateTimer(
            _ => _loop.Post(() =>
            {
                if (_timer is not null)
                {
                    Refresh();
                }
            }),
            null,
            rest > RefreshDelay ? rest : RefreshDelay,
            Timeout.InfiniteTimeSpan);
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _buffers.Changed -= OnBufferChanged;
        foreach (IDisposable subscription in _subscriptions)
        {
            subscription.Dispose();
        }

        _watcher.Dispose();
        _timer?.Dispose();
        _asking.Cancel();
        _asking.Dispose();
    }

    /** <summary>Forgets the repositories and finds them again, as the folders, their trust, or the setting changed.</summary> */
    private void Reload()
    {
        if (!_started || _disposed)
        {
            return;
        }

        _asking.Cancel();
        _asking.Dispose();
        _asking = new CancellationTokenSource();
        bool had = _found.Count > 0;
        _found.Clear();
        if (!IsAllowed)
        {
            Watch([]);
        }

        if (had)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }

        Refresh();
    }

    /**
    * <summary>
    * Reads how the repositories stand, until nothing changed meanwhile.
    * </summary>
    * <returns>A task that completes when they are read.</returns>
    */
    private async Task ReadAsync()
    {
        _reading = true;
        try
        {
            while (_stale && IsAllowed)
            {
                _stale = false;
                long started = _time.GetTimestamp();
                try
                {
                    await ReadOnceAsync(_asking.Token);
                }
                catch (OperationCanceledException)
                {
                    // The folders, their trust, or the setting changed: what is stale now is read anew
                }

                _took = _time.GetElapsedTime(started);
            }
        }
        finally
        {
            _reading = false;
        }
    }

    /**
    * <summary>
    * Finds the repositories not found yet, and reads how each stands.
    * </summary>
    * <param name="cancellationToken">Gives up.</param>
    * <returns>A task that completes when they are read.</returns>
    */
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A provider that fails leaves its repository unknown, and termde goes on.")]
    private async Task ReadOnceAsync(CancellationToken cancellationToken)
    {
        bool isTrusted = _workspace.IsTrusted;
        WorkspaceFolder[] folders = [.. _workspace.Folders];
        Dictionary<string, FollowedRepository> found = new(FilePaths.Comparer);
        foreach (WorkspaceFolder folder in folders)
        {
            FollowedRepository? before = _found.GetValueOrDefault(folder.Path);
            try
            {
                FollowedRepository? repository = before ?? await FindAsync(folder.Path, isTrusted, found.Values, cancellationToken);
                if (repository is null)
                {
                    continue;
                }

                // Two folders may be in one repository, which is read once
                if (found.Values.FirstOrDefault(other => FilePaths.Comparer.Equals(other.Repository.Root, repository.Repository.Root)) is { } same)
                {
                    found.Add(folder.Path, same);
                }
                else if (await repository.Provider.GetStatusAsync(repository.Repository, cancellationToken) is { } status)
                {
                    found.Add(folder.Path, new FollowedRepository(repository.Provider, repository.Repository, status));
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogCannotRead(folder.Path, exception.Message);
            }

            cancellationToken.ThrowIfCancellationRequested();
        }

        bool hadSome = _found.Count > 0;
        _found.Clear();
        foreach ((string folder, FollowedRepository repository) in found)
        {
            _found.Add(folder, repository);
        }

        Watch([.. folders.Select(folder => folder.Path).Concat(found.Values.SelectMany(repository => repository.Status.WatchedFolders))]);
        if (hadSome || found.Count > 0)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /**
    * <summary>
    * Finds the repository of a folder that had none.
    * </summary>
    * <param name="folder">The folder.</param>
    * <param name="isTrusted">Whether the user trusts it.</param>
    * <param name="known">Those found for the folders before it.</param>
    * <param name="cancellationToken">Gives up.</param>
    * <returns>The repository, not read yet; null for none.</returns>
    */
    private async Task<FollowedRepository?> FindAsync(string folder, bool isTrusted, IReadOnlyCollection<FollowedRepository> known, CancellationToken cancellationToken)
    {
        foreach (IVersionControlProvider provider in _providers)
        {
            if (await provider.FindAsync(folder, isTrusted, cancellationToken) is { } repository)
            {
                return known.FirstOrDefault(other => FilePaths.Comparer.Equals(other.Repository.Root, repository.Root))
                    ?? new FollowedRepository(provider, repository, new RepositoryStatus(new BranchStatus(null, null), [], []));
            }
        }

        return null;
    }

    /**
    * <summary>
    * Watches these folders and no others.
    * </summary>
    * <param name="folders">The folders.</param>
    */
    private void Watch(HashSet<string> folders)
    {
        foreach (string folder in _watcher.Folders.Where(folder => !folders.Contains(folder)))
        {
            _watcher.Unwatch(folder);
        }

        // All of them: no longer watching one ended the watches of those below it
        foreach (string folder in folders)
        {
            _watcher.Watch(folder);
        }
    }

    /**
    * <summary>
    * Reads the repositories again when a folder watched changed.
    * </summary>
    * <param name="changes">What changed.</param>
    */
    private void OnFoldersChanged(IReadOnlyList<FolderChange> changes)
    {
        // A lock comes before the change it is for, which is told too
        if (!_disposed && changes.Any(change => change.Name?.EndsWith(".lock", StringComparison.Ordinal) != true))
        {
            RefreshSoon();
        }
    }

    /**
    * <summary>
    * Reads the repositories again when an open file was saved, or changed on disk.
    * </summary>
    * <param name="sender">The buffers.</param>
    * <param name="change">What changed.</param>
    */
    private void OnBufferChanged(object? sender, BufferChange change)
    {
        if (change.Kind is BufferChangeKind.Saved or BufferChangeKind.DiskStateChanged or BufferChangeKind.PathChanged)
        {
            RefreshSoon();
        }
    }

    /**
    * <summary>Logs a folder whose repository cannot be read.</summary>
    * <param name="folder">The folder.</param>
    * <param name="problem">Why not.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "Cannot read the repository of {Folder}: {Problem}")]
    private partial void LogCannotRead(string folder, string problem);
}

/**
* FolderWatcher.cs
* Author: Eric Hooks, 2026
* Purpose: Watches what is in a changing set of folders, such as those the Explorer shows,
* and reports the changes in batches: an entry created, deleted, moved, or written, or a
* folder itself gone. On Linux one inotify instance watches every folder (findings/0027);
* elsewhere each folder gets a FileSystemWatcher, which does not cost instances there.
*/

using Microsoft.Extensions.Logging;
using Termde.Core.Platform.Unix;

namespace Termde.Core.Files;

/**
* <summary>
* A change in a watched folder.
* </summary>
* <param name="Folder">The watched folder, as it was added.</param>
* <param name="Name">The name of the entry that changed in it; null when the folder itself went (deleted or moved) or changes were lost, so anything in it may have changed.</param>
* <param name="IsWrite">True when the entry's file was only written, so the folder's entries are the same.</param>
*/
public sealed record FolderChange(string Folder, string? Name, bool IsWrite);

/**
* <summary>
* Watches folders for a <see cref="FolderWatcher"/>, each for its own entries, not its
* subfolders' entries. Reports changes on a thread of its own, each with the number of the
* watch it came from: a report may be on its way while the folder is unwatched and watched
* again, and the number tells it from the new watch's.
* </summary>
*/
internal interface IFolderWatchBackend : IDisposable
{
    /**
    * <summary>
    * Starts watching a folder.
    * </summary>
    * <param name="folder">The folder's full path.</param>
    * <param name="watch">The watch's number, reported with each change.</param>
    * <returns>Why it cannot be watched; null when it is, or already was.</returns>
    */
    string? Add(string folder, long watch);

    /**
    * <summary>
    * Stops watching a folder.
    * </summary>
    * <param name="folder">The folder's full path, as it was added.</param>
    */
    void Remove(string folder);
}

/**
* <summary>
* Watches a changing set of folders and reports what changed in them, a batch at a time: the
* first change starts a short delay, and every change until it ends goes in the same batch,
* so a busy folder is reported a few times a second, never held back for good. The callback
* runs on a timer thread.
* </summary>
*/
public sealed partial class FolderWatcher : IDisposable
{
    /** <summary>How long after the first change of a batch the batch is reported.</summary> */
    private readonly TimeSpan _delay;

    /** <summary>Runs with each batch.</summary> */
    private readonly Action<IReadOnlyList<FolderChange>> _changed;

    /** <summary>Records what cannot be watched.</summary> */
    private readonly ILogger _logger;

    /** <summary>Guards everything below.</summary> */
    private readonly Lock _gate = new();

    /** <summary>Ends a batch's delay.</summary> */
    private readonly ITimer _timer;

    /** <summary>Watches the folders.</summary> */
    private readonly IFolderWatchBackend _backend;

    /** <summary>The folders watched, each with its watch's number.</summary> */
    private readonly Dictionary<string, long> _folders = new(FilePaths.Comparer);

    /**
    * <summary>
    * Folders reported gone, or whose changes were lost, whose backend watch may be dead:
    * removed from the backend when next watched or unwatched, on the caller's thread rather
    * than the backend's.
    * </summary>
    */
    private readonly HashSet<string> _stale = new(FilePaths.Comparer);

    /** <summary>The changes of the batch under way, without repeats, in the order seen.</summary> */
    private readonly List<FolderChange> _pending = [];

    /** <summary>The changes of the batch under way, to leave repeats out.</summary> */
    private readonly HashSet<FolderChange> _seen = [];

    /** <summary>The number of the last watch made.</summary> */
    private long _lastWatch;

    /** <summary>Set once disposed.</summary> */
    private bool _disposed;

    /**
    * <summary>
    * Creates a watcher that watches nothing yet.
    * </summary>
    * <param name="delay">How long after the first change of a batch the batch is reported.</param>
    * <param name="time">Creates the delay's timer.</param>
    * <param name="changed">Runs with each batch, on a timer thread.</param>
    * <param name="logger">The log.</param>
    */
    public FolderWatcher(TimeSpan delay, TimeProvider time, Action<IReadOnlyList<FolderChange>> changed, ILogger logger)
        : this(delay, time, changed, logger, useInotify: OperatingSystem.IsLinux())
    {
    }

    /**
    * <summary>
    * Creates a watcher on the backend chosen, falling back to FileSystemWatcher when inotify
    * cannot start.
    * </summary>
    * <param name="delay">How long after the first change of a batch the batch is reported.</param>
    * <param name="time">Creates the delay's timer.</param>
    * <param name="changed">Runs with each batch, on a timer thread.</param>
    * <param name="logger">The log.</param>
    * <param name="useInotify">True for one inotify instance, false for a FileSystemWatcher per folder; tests try both.</param>
    */
    internal FolderWatcher(TimeSpan delay, TimeProvider time, Action<IReadOnlyList<FolderChange>> changed, ILogger logger, bool useInotify)
        : this(delay, time, changed, logger, report => CreateBackend(useInotify, report, logger))
    {
    }

    /**
    * <summary>
    * Creates a watcher on a backend given; tests give their own.
    * </summary>
    * <param name="delay">How long after the first change of a batch the batch is reported.</param>
    * <param name="time">Creates the delay's timer.</param>
    * <param name="changed">Runs with each batch, on a timer thread.</param>
    * <param name="logger">The log.</param>
    * <param name="backend">Makes the backend, given what it reports changes to.</param>
    */
    internal FolderWatcher(TimeSpan delay, TimeProvider time, Action<IReadOnlyList<FolderChange>> changed, ILogger logger, Func<Action<FolderChange, long>, IFolderWatchBackend> backend)
    {
        _delay = delay;
        _changed = changed;
        _logger = logger;
        _timer = time.CreateTimer(_ => OnDelayEnded(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _backend = backend(OnChange);
    }

    /** <summary>The folders watched, for tests.</summary> */
    internal IReadOnlyList<string> Folders
    {
        get
        {
            lock (_gate)
            {
                return [.. _folders.Keys];
            }
        }
    }

    /**
    * <summary>
    * Starts watching a folder's entries, unless it is watched already. A folder reported
    * gone is watched afresh, as when it was deleted and made again.
    * </summary>
    * <param name="folder">The folder's full path.</param>
    * <returns>False when it cannot be watched: it does not exist, or for another reason, which is logged.</returns>
    */
    public bool Watch(string folder)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_folders.ContainsKey(folder))
            {
                return true;
            }

            if (_stale.Remove(folder))
            {
                _backend.Remove(folder);
            }

            if (!Directory.Exists(folder))
            {
                return false;
            }

            long watch = ++_lastWatch;
            if (_backend.Add(folder, watch) is { } problem)
            {
                LogCannotWatch(folder, problem);
                return false;
            }

            _folders.Add(folder, watch);
            return true;
        }
    }

    /**
    * <summary>
    * Stops watching a folder, and every watched folder below it.
    * </summary>
    * <param name="folder">The folder's full path, as it was watched.</param>
    */
    public void Unwatch(string folder)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            foreach (string watched in _folders.Keys.Concat(_stale).Where(watched => FilePaths.IsAtOrBelow(watched, folder)).ToList())
            {
                _backend.Remove(watched);
                _folders.Remove(watched);
                _stale.Remove(watched);
            }
        }
    }

    /** <summary>Stops watching every folder; no batch is reported after this returns.</summary> */
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _folders.Clear();
            _stale.Clear();
            _pending.Clear();
            _seen.Clear();
        }

        // Outside the gate: the backend's thread may be waiting for it to report a change
        _backend.Dispose();
        _timer.Dispose();
    }

    /**
    * <summary>
    * Makes the backend: one inotify instance, or a FileSystemWatcher per folder when that is
    * asked for or inotify cannot start.
    * </summary>
    * <param name="useInotify">Whether to try inotify.</param>
    * <param name="changed">What the backend reports changes to.</param>
    * <param name="logger">The log.</param>
    * <returns>The backend.</returns>
    */
    private static IFolderWatchBackend CreateBackend(bool useInotify, Action<FolderChange, long> changed, ILogger logger)
    {
        if (useInotify && OperatingSystem.IsLinux())
        {
            try
            {
                return new InotifyWatchBackend(changed);
            }
            catch (IOException exception)
            {
                LogInotifyUnavailable(logger, exception);
            }
        }

        return new FileSystemWatchBackend(changed);
    }

    /**
    * <summary>
    * Adds a change to the batch under way, starting the batch's delay with its first change.
    * A folder reported gone, or whose changes were lost, is no longer counted as watched, so
    * the next <see cref="Watch"/> watches it afresh. A report from an earlier watch of the
    * folder is dropped: late, it would take the new watch for a dead one.
    * </summary>
    * <param name="change">The change.</param>
    * <param name="watch">The number of the watch it came from.</param>
    */
    private void OnChange(FolderChange change, long watch)
    {
        lock (_gate)
        {
            if (_disposed || !_folders.TryGetValue(change.Folder, out long current) || current != watch)
            {
                return;
            }

            if (change.Name is null)
            {
                _folders.Remove(change.Folder);
                _stale.Add(change.Folder);
            }

            if (!_seen.Add(change))
            {
                return;
            }

            _pending.Add(change);
            if (_pending.Count == 1)
            {
                _timer.Change(_delay, Timeout.InfiniteTimeSpan);
            }
        }
    }

    /**
    * <summary>
    * Reports the batch under way.
    * </summary>
    */
    private void OnDelayEnded()
    {
        FolderChange[] batch;
        lock (_gate)
        {
            if (_disposed || _pending.Count == 0)
            {
                return;
            }

            batch = [.. _pending];
            _pending.Clear();
            _seen.Clear();
        }

        _changed(batch);
    }

    /**
    * <summary>
    * Logs a folder that cannot be watched.
    * </summary>
    * <param name="folder">The folder.</param>
    * <param name="problem">Why.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "Cannot watch {Folder}: {Problem}")]
    private partial void LogCannotWatch(string folder, string problem);

    /**
    * <summary>
    * Logs that inotify could not start, so each folder gets a FileSystemWatcher.
    * </summary>
    * <param name="logger">The log.</param>
    * <param name="exception">Why.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "inotify is not available; watching each folder with a FileSystemWatcher")]
    private static partial void LogInotifyUnavailable(ILogger logger, Exception exception);

    /**
    * <summary>
    * A folder watch backend with a FileSystemWatcher per folder: on Windows and macOS, which
    * do not limit them as Linux limits inotify instances, and on Linux when inotify cannot
    * start.
    * </summary>
    * <param name="changed">Reports each change with its watch's number, on the watchers' threads.</param>
    */
    private sealed class FileSystemWatchBackend(Action<FolderChange, long> changed) : IFolderWatchBackend
    {
        /** <summary>Guards the watchers.</summary> */
        private readonly Lock _gate = new();

        /** <summary>Each folder's watcher.</summary> */
        private readonly Dictionary<string, FileSystemWatcher> _watchers = new(FilePaths.Comparer);

        /** <inheritdoc/> */
        public string? Add(string folder, long watch)
        {
            lock (_gate)
            {
                if (_watchers.ContainsKey(folder))
                {
                    return null;
                }

                try
                {
                    FileSystemWatcher watcher = new(folder)
                    {
                        IncludeSubdirectories = false,
                        NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite,
                    };
                    watcher.Created += (_, change) => changed(new FolderChange(folder, change.Name, false), watch);
                    watcher.Deleted += (_, change) => changed(new FolderChange(folder, change.Name, false), watch);
                    watcher.Changed += (_, change) => changed(new FolderChange(folder, change.Name, true), watch);
                    watcher.Renamed += (_, change) =>
                    {
                        changed(new FolderChange(folder, change.OldName, false), watch);
                        changed(new FolderChange(folder, change.Name, false), watch);
                    };
                    watcher.Error += (_, _) => changed(new FolderChange(folder, null, false), watch);
                    watcher.EnableRaisingEvents = true;
                    _watchers[folder] = watcher;
                    return null;
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
                {
                    return exception.Message;
                }
            }
        }

        /** <inheritdoc/> */
        public void Remove(string folder)
        {
            lock (_gate)
            {
                if (_watchers.Remove(folder, out FileSystemWatcher? watcher))
                {
                    watcher.Dispose();
                }
            }
        }

        /** <inheritdoc/> */
        public void Dispose()
        {
            lock (_gate)
            {
                foreach (FileSystemWatcher watcher in _watchers.Values)
                {
                    watcher.Dispose();
                }

                _watchers.Clear();
            }
        }
    }
}

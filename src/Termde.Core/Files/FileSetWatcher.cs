/**
* FileSetWatcher.cs
* Author: Eric Hooks, 2026
* Purpose: Watches the files open in the editor, a set that changes as files open and close,
* with one operating system watcher per folder rather than per file, and reports which
* files changed once they have been quiet for a moment.
*/

using Microsoft.Extensions.Logging;

namespace Termde.Core.Files;

/**
* <summary>
* Watches a changing set of files. Each file's folder is watched for its name, so a file
* replaced by a rename (as safe saves do) or deleted is seen too, and files in one folder
* share its watcher: on Linux every watcher takes one of the user's inotify instances, often
* limited to 128 (<c>fs.inotify.max_user_instances</c>). Changes are coalesced: the callback
* runs once nothing has changed for the quiet period, on a timer thread, with the files that
* changed. Files whose folder does not exist are not watched.
* </summary>
*/
internal sealed partial class FileSetWatcher : IDisposable
{
    /** <summary>How long the files must be quiet before the callback runs.</summary> */
    private readonly TimeSpan _quietPeriod;

    /** <summary>Runs with the files that changed.</summary> */
    private readonly Action<IReadOnlyList<string>> _changed;

    /** <summary>Records what is watched and watcher failures.</summary> */
    private readonly ILogger _logger;

    /** <summary>Guards everything below.</summary> */
    private readonly Lock _gate = new();

    /** <summary>Waits for the quiet period.</summary> */
    private readonly ITimer _timer;

    /** <summary>The watched folders, by path.</summary> */
    private readonly Dictionary<string, WatchedFolder> _folders = new(FilePaths.Comparer);

    /** <summary>The files that changed since the callback last ran.</summary> */
    private readonly HashSet<string> _pending = new(FilePaths.Comparer);

    /** <summary>Set once disposed.</summary> */
    private bool _disposed;

    /**
    * <summary>
    * Creates a watcher that watches nothing yet.
    * </summary>
    * <param name="quietPeriod">How long the files must be quiet before the callback runs.</param>
    * <param name="time">Creates the quiet period timer.</param>
    * <param name="changed">Runs with the files that changed, on a timer thread.</param>
    * <param name="logger">The log.</param>
    */
    public FileSetWatcher(TimeSpan quietPeriod, TimeProvider time, Action<IReadOnlyList<string>> changed, ILogger logger)
    {
        _quietPeriod = quietPeriod;
        _changed = changed;
        _logger = logger;
        _timer = time.CreateTimer(_ => OnQuiet(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /** <summary>The folders that have an operating system watcher, for tests.</summary> */
    internal int WatcherCount
    {
        get
        {
            lock (_gate)
            {
                return _folders.Values.Count(folder => folder.Watcher is not null);
            }
        }
    }

    /**
    * <summary>
    * Starts watching a file. A file added twice is watched until it is removed twice.
    * </summary>
    * <param name="path">The file's full path.</param>
    */
    public void Add(string path)
    {
        string folderPath = Path.GetDirectoryName(path) ?? path;
        string name = Path.GetFileName(path);
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!_folders.TryGetValue(folderPath, out WatchedFolder? folder))
            {
                folder = new WatchedFolder(folderPath);
                _folders.Add(folderPath, folder);
                Arm(folder);
            }

            folder.Names[name] = folder.Names.GetValueOrDefault(name) + 1;
        }
    }

    /**
    * <summary>
    * Stops watching a file; a folder's watcher stops with its last file.
    * </summary>
    * <param name="path">The file's full path, as it was added.</param>
    */
    public void Remove(string path)
    {
        string folderPath = Path.GetDirectoryName(path) ?? path;
        string name = Path.GetFileName(path);
        lock (_gate)
        {
            if (_disposed || !_folders.TryGetValue(folderPath, out WatchedFolder? folder) || !folder.Names.TryGetValue(name, out int count))
            {
                return;
            }

            if (count > 1)
            {
                folder.Names[name] = count - 1;
                return;
            }

            folder.Names.Remove(name);
            if (folder.Names.Count == 0)
            {
                folder.Watcher?.Dispose();
                _folders.Remove(folderPath);
            }
        }
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            foreach (WatchedFolder folder in _folders.Values)
            {
                folder.Watcher?.Dispose();
            }

            _folders.Clear();
        }

        _timer.Dispose();
    }

    /**
    * <summary>
    * Starts a folder's watcher. Called under the gate.
    * </summary>
    * <param name="folder">The folder.</param>
    */
    private void Arm(WatchedFolder folder)
    {
        folder.Watcher?.Dispose();
        folder.Watcher = null;
        folder.Failed = false;
        if (!Directory.Exists(folder.Path))
        {
            return;
        }

        try
        {
            FileSystemWatcher watcher = new(folder.Path)
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.CreationTime | NotifyFilters.Attributes,
            };
            watcher.Changed += (_, change) => OnEvent(folder, change.Name);
            watcher.Created += (_, change) => OnEvent(folder, change.Name);
            watcher.Deleted += (_, change) => OnEvent(folder, change.Name);
            watcher.Renamed += (_, change) =>
            {
                OnEvent(folder, change.Name);
                OnEvent(folder, change.OldName);
            };
            watcher.Error += (_, failure) => OnError(folder, failure.GetException());
            watcher.EnableRaisingEvents = true;
            folder.Watcher = watcher;
            LogWatching(folder.Path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            LogCannotWatch(folder.Path, exception);
        }
    }

    /**
    * <summary>
    * Marks a watched file changed and restarts the quiet period.
    * </summary>
    * <param name="folder">The folder the event came from.</param>
    * <param name="name">The name the event is about.</param>
    */
    private void OnEvent(WatchedFolder folder, string? name)
    {
        lock (_gate)
        {
            if (!_disposed && name is not null && folder.Names.ContainsKey(name))
            {
                _pending.Add(Path.Combine(folder.Path, name));
                _timer.Change(_quietPeriod, Timeout.InfiniteTimeSpan);
            }
        }
    }

    /**
    * <summary>
    * Handles a watcher failure (its folder deleted, or too many events to keep up with):
    * every file in the folder may have changed, and the folder is watched again after the
    * quiet period.
    * </summary>
    * <param name="folder">The folder whose watcher failed.</param>
    * <param name="exception">The failure.</param>
    */
    private void OnError(WatchedFolder folder, Exception exception)
    {
        LogWatcherFailed(folder.Path, exception);
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            folder.Failed = true;
            foreach (string name in folder.Names.Keys)
            {
                _pending.Add(Path.Combine(folder.Path, name));
            }

            _timer.Change(_quietPeriod, Timeout.InfiniteTimeSpan);
        }
    }

    /**
    * <summary>
    * Watches failed folders again, then runs the callback with the files that changed.
    * </summary>
    */
    private void OnQuiet()
    {
        string[] changed;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            foreach (WatchedFolder folder in _folders.Values.Where(folder => folder.Failed))
            {
                Arm(folder);
            }

            changed = [.. _pending];
            _pending.Clear();
        }

        if (changed.Length == 0)
        {
            return;
        }

        try
        {
            _changed(changed);
        }
        catch (Exception exception)
        {
            LogCallbackFailed(exception);
        }
    }

    /**
    * <summary>Logs a folder being watched.</summary>
    * <param name="folder">The folder.</param>
    */
    [LoggerMessage(Level = LogLevel.Debug, Message = "Watching {Folder} for changes to open files")]
    private partial void LogWatching(string folder);

    /**
    * <summary>Logs a folder that cannot be watched.</summary>
    * <param name="folder">The folder.</param>
    * <param name="exception">Why.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "Cannot watch {Folder} for changes to open files")]
    private partial void LogCannotWatch(string folder, Exception exception);

    /**
    * <summary>Logs a watcher failure.</summary>
    * <param name="folder">The folder.</param>
    * <param name="exception">The failure.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "The watcher of {Folder} failed; watching it again")]
    private partial void LogWatcherFailed(string folder, Exception exception);

    /**
    * <summary>Logs a failing callback.</summary>
    * <param name="exception">The failure.</param>
    */
    [LoggerMessage(Level = LogLevel.Error, Message = "Handling changed open files failed")]
    private partial void LogCallbackFailed(Exception exception);

    /**
    * <summary>
    * A folder with watched files.
    * </summary>
    * <param name="path">The folder's path.</param>
    */
    private sealed class WatchedFolder(string path)
    {
        /** <summary>The folder's path.</summary> */
        public string Path { get; } = path;

        /** <summary>The watched files' names, with how many times each was added.</summary> */
        public Dictionary<string, int> Names { get; } = new(FilePaths.Comparer);

        /** <summary>The operating system watcher, or null when the folder cannot be watched.</summary> */
        public FileSystemWatcher? Watcher { get; set; }

        /** <summary>Whether the watcher failed and must be started again.</summary> */
        public bool Failed { get; set; }
    }
}

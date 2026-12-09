/**
* FileChangeWatcher.cs
* Author: Eric Hooks, 2026
* Purpose: Watches a few files, which may not exist yet, and calls back once things have been
* quiet for a moment after any of them was created, changed, replaced, or deleted.
*/

using Microsoft.Extensions.Logging;

namespace Termde.Core.Configuration;

/**
* <summary>
* Watches files through the operating system's change notifications, without polling. A
* file's folder is watched for the file's name, so editors that save by writing a new file
* and renaming it over the old one are seen too; when the folder does not exist yet, its
* nearest existing ancestor is watched for the next missing folder. Changes are coalesced:
* the callback runs once the files have been quiet for the quiet period, on a timer thread.
* </summary>
*/
internal sealed partial class FileChangeWatcher : IDisposable
{
    /** <summary>The files, as full paths.</summary> */
    private readonly string[] _files;

    /** <summary>How long the files must be quiet before the callback runs.</summary> */
    private readonly TimeSpan _quietPeriod;

    /** <summary>Runs after the quiet period.</summary> */
    private readonly Action _changed;

    /** <summary>Records what is watched and watcher failures.</summary> */
    private readonly ILogger _logger;

    /** <summary>Guards the watchers and the disposed flag.</summary> */
    private readonly Lock _gate = new();

    /** <summary>Waits for the quiet period.</summary> */
    private readonly ITimer _timer;

    /** <summary>One watcher per file, or null where nothing could be watched.</summary> */
    private readonly FileSystemWatcher?[] _watchers;

    /** <summary>Set once disposed.</summary> */
    private bool _disposed;

    /**
    * <summary>
    * Starts watching.
    * </summary>
    * <param name="files">The files.</param>
    * <param name="quietPeriod">How long the files must be quiet before the callback runs.</param>
    * <param name="time">Creates the quiet period timer.</param>
    * <param name="changed">Runs after changes, on a timer thread.</param>
    * <param name="logger">The log.</param>
    */
    public FileChangeWatcher(IEnumerable<string> files, TimeSpan quietPeriod, TimeProvider time, Action changed, ILogger logger)
    {
        _files = [.. files.Select(Path.GetFullPath)];
        _quietPeriod = quietPeriod;
        _changed = changed;
        _logger = logger;
        _watchers = new FileSystemWatcher?[_files.Length];
        _timer = time.CreateTimer(_ => OnQuiet(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        lock (_gate)
        {
            for (int index = 0; index < _files.Length; index++)
            {
                Arm(index);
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
            for (int index = 0; index < _watchers.Length; index++)
            {
                _watchers[index]?.Dispose();
                _watchers[index] = null;
            }
        }

        _timer.Dispose();
    }

    /**
    * <summary>
    * Finds what to watch for a file: its folder, or the nearest existing ancestor of the
    * folder, and the name in it that matters.
    * </summary>
    * <param name="file">The file.</param>
    * <returns>The folder to watch and the name to look for, or null when no ancestor exists.</returns>
    */
    internal static (string Folder, string Name)? FindWatchTarget(string file)
    {
        string name = Path.GetFileName(file);
        string? folder = Path.GetDirectoryName(file);
        while (folder is not null && !Directory.Exists(folder))
        {
            name = Path.GetFileName(folder);
            folder = Path.GetDirectoryName(folder);
        }

        return folder is null ? null : (folder, name);
    }

    /**
    * <summary>
    * Replaces a file's watcher with one for where the file is now. Called under the gate.
    * </summary>
    * <param name="index">The file's index.</param>
    */
    private void Arm(int index)
    {
        _watchers[index]?.Dispose();
        _watchers[index] = null;
        if (FindWatchTarget(_files[index]) is not { } target)
        {
            return;
        }

        try
        {
            FileSystemWatcher watcher = new(target.Folder)
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.CreationTime,
            };
            watcher.Changed += (_, change) => OnEvent(change.Name, target.Name);
            watcher.Created += (_, change) => OnEvent(change.Name, target.Name);
            watcher.Deleted += (_, change) => OnEvent(change.Name, target.Name);
            watcher.Renamed += (_, change) =>
            {
                OnEvent(change.Name, target.Name);
                OnEvent(change.OldName, target.Name);
            };
            watcher.Error += (_, failure) => OnError(failure.GetException());
            watcher.EnableRaisingEvents = true;
            _watchers[index] = watcher;
            LogWatching(_files[index], target.Folder, target.Name);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            LogCannotWatch(_files[index], exception);
        }
    }

    /**
    * <summary>
    * Restarts the quiet period when an event concerns a watched name.
    * </summary>
    * <param name="name">The name the event is about.</param>
    * <param name="watched">The name watched.</param>
    */
    private void OnEvent(string? name, string watched)
    {
        if (string.Equals(name, watched, StringComparison.Ordinal))
        {
            Restart();
        }
    }

    /**
    * <summary>
    * Handles a watcher failure (such as its folder being deleted or too many events): logs
    * it and re-arms all watchers after the quiet period.
    * </summary>
    * <param name="exception">The failure.</param>
    */
    private void OnError(Exception exception)
    {
        LogWatcherFailed(exception);
        Restart();
    }

    /**
    * <summary>
    * Starts or restarts the quiet period.
    * </summary>
    */
    private void Restart()
    {
        lock (_gate)
        {
            if (!_disposed)
            {
                _timer.Change(_quietPeriod, Timeout.InfiniteTimeSpan);
            }
        }
    }

    /**
    * <summary>
    * Re-arms the watchers, since folders may have appeared or gone, then runs the callback.
    * </summary>
    */
    private void OnQuiet()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            for (int index = 0; index < _files.Length; index++)
            {
                Arm(index);
            }
        }

        try
        {
            _changed();
        }
        catch (Exception exception)
        {
            LogCallbackFailed(exception);
        }
    }

    /**
    * <summary>Logs what is watched for a file.</summary>
    * <param name="file">The file.</param>
    * <param name="folder">The folder watched.</param>
    * <param name="name">The name looked for in it.</param>
    */
    [LoggerMessage(Level = LogLevel.Debug, Message = "Watching {File} through {Folder} for {Name}")]
    private partial void LogWatching(string file, string folder, string name);

    /**
    * <summary>Logs a file that cannot be watched.</summary>
    * <param name="file">The file.</param>
    * <param name="exception">Why.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "Cannot watch {File} for changes")]
    private partial void LogCannotWatch(string file, Exception exception);

    /**
    * <summary>Logs a watcher failure.</summary>
    * <param name="exception">The failure.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "A file watcher failed; watching again")]
    private partial void LogWatcherFailed(Exception exception);

    /**
    * <summary>Logs a failing callback.</summary>
    * <param name="exception">The failure.</param>
    */
    [LoggerMessage(Level = LogLevel.Error, Message = "Handling changed files failed")]
    private partial void LogCallbackFailed(Exception exception);
}

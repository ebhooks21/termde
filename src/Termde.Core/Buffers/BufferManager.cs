/**
* BufferManager.cs
* Author: Eric Hooks, 2026
* Purpose: The buffers the editor has open: numbered for good, in most-recently-used order,
* opened from files or untitled, saved with the save settings in effect, and closed; the
* queries the close and quit logic asks about unsaved changes; reloading, in the encoding
* found or one the user chose, and changing the encoding or line ending the next save writes;
* and the files watched, so a change made on disk reloads an unmodified buffer and asks the
* user about a modified one. Each change to a buffer, down to its file becoming read-only or
* its encoding or line ending changing, is reported.
*/

using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;
using Termde.Core.Files;
using Termde.Core.Text;
using Termde.Sdk.Configuration;
using Termde.Sdk.Events;
using Termde.Sdk.Input;
using Termde.Sdk.Notifications;
using Termde.Sdk.Text;
using Termde.Sdk.Threading;

namespace Termde.Core.Buffers;

/**
* <summary>
* What happened to a buffer.
* </summary>
*/
public enum BufferChangeKind
{
    /** <summary>It was opened or created.</summary> */
    Opened,

    /** <summary>It was closed.</summary> */
    Closed,

    /** <summary>It became the most recently used.</summary> */
    Activated,

    /** <summary>It was saved under another path, so its name changed.</summary> */
    PathChanged,

    /** <summary>It became modified, or stopped being modified.</summary> */
    ModifiedChanged,

    /** <summary>Its file on disk changed, was deleted, or is in sync again.</summary> */
    DiskStateChanged,

    /** <summary>Its file became read-only or writable, or its encoding or line ending changed.</summary> */
    PropertiesChanged,
}

/**
* <summary>
* A change to the open buffers.
* </summary>
* <param name="Buffer">The buffer.</param>
* <param name="Kind">What happened to it.</param>
*/
public sealed record BufferChange(EditorBuffer Buffer, BufferChangeKind Kind);

/**
* <summary>
* Keeps the open buffers. Use it on the editor loop: changes found on disk are posted there.
* Handlers of <see cref="Changed"/> must not edit buffers, as it can be raised while a buffer
* reports an edit.
* </summary>
*/
public sealed partial class BufferManager : IDisposable
{
    /** <summary>How long files must be quiet on disk before they are checked.</summary> */
    public static readonly TimeSpan QuietPeriod = TimeSpan.FromMilliseconds(150);

    /** <summary>Where the settings come from.</summary> */
    private readonly ISettings _settings;

    /** <summary>Tells the user about files changed, deleted, or read with warnings.</summary> */
    private readonly INotificationService _notifications;

    /** <summary>Where work found on other threads runs.</summary> */
    private readonly IEditorLoop _loop;

    /** <summary>Records what happens to files.</summary> */
    private readonly ILogger _logger;

    /** <summary>Watches the open files.</summary> */
    private readonly FileSetWatcher _watcher;

    /** <summary>Ends the subscriptions to the terminal's focus and the settings.</summary> */
    private readonly IDisposable[] _subscriptions;

    /** <summary>The open buffers, by number.</summary> */
    private readonly List<EditorBuffer> _buffers = [];

    /** <summary>The open buffers, found by number.</summary> */
    private readonly Dictionary<int, EditorBuffer> _byId = [];

    /** <summary>The open buffers, the most recently used first.</summary> */
    private readonly List<EditorBuffer> _recent = [];

    /** <summary>The open buffers with files, by path with symbolic links resolved.</summary> */
    private readonly Dictionary<string, EditorBuffer> _byPath = new(FilePaths.Comparer);

    /** <summary>The number the next buffer gets.</summary> */
    private int _nextId = 1;

    /** <summary>Whether the manager was disposed.</summary> */
    private bool _disposed;

    /**
    * <summary>
    * Creates the manager, with no buffers open.
    * </summary>
    * <param name="settings">The settings: the file settings and the undo limit.</param>
    * <param name="notifications">Tells the user about files.</param>
    * <param name="events">Where the terminal's focus and setting changes are published.</param>
    * <param name="loop">Where changes found on disk are handled.</param>
    * <param name="time">Times the quiet period of the file watcher.</param>
    * <param name="logger">The log.</param>
    */
    public BufferManager(ISettings settings, INotificationService notifications, IEventBus events, IEditorLoop loop, TimeProvider time, ILogger<BufferManager> logger)
    {
        ArgumentNullException.ThrowIfNull(events);
        _settings = settings;
        _notifications = notifications;
        _loop = loop;
        _logger = logger;
        _watcher = new FileSetWatcher(QuietPeriod, time, paths => _loop.Post(() => Check(paths)), logger);
        _subscriptions =
        [
            events.Subscribe<TerminalFocusChanged>(focus =>
            {
                if (focus.HasFocus)
                {
                    _loop.Post(CheckAll);
                }
            }),
            events.Subscribe<ConfigurationChanged>(change =>
            {
                if (change.Keys.Contains(BufferSettings.UndoLimit.Key))
                {
                    _loop.Post(ApplyUndoLimit);
                }
            }),
        ];
    }

    /** <summary>Raised when a buffer opens, closes, becomes the most recent, is renamed, or its modified flag or disk state changes.</summary> */
    public event EventHandler<BufferChange>? Changed;

    /** <summary>The open buffers, by number (Vim's <c>:ls</c>).</summary> */
    public IReadOnlyList<EditorBuffer> Buffers => _buffers;

    /** <summary>The open buffers, the most recently used first.</summary> */
    public IReadOnlyList<EditorBuffer> RecentlyUsed => _recent;

    /** <summary>Whether any buffer has unsaved changes, so quitting must ask.</summary> */
    public bool HasUnsavedChanges => _buffers.Exists(buffer => buffer.IsModified);

    /**
    * <summary>
    * Lists the buffers with unsaved changes, by number, for the close and quit questions.
    * </summary>
    * <returns>The buffers.</returns>
    */
    public IReadOnlyList<EditorBuffer> GetUnsaved()
    {
        return [.. _buffers.Where(buffer => buffer.IsModified)];
    }

    /**
    * <summary>
    * Finds an open buffer by number.
    * </summary>
    * <param name="id">The number.</param>
    * <param name="buffer">The buffer.</param>
    * <returns>True when one is open with that number.</returns>
    */
    public bool TryGet(int id, [NotNullWhen(true)] out EditorBuffer? buffer)
    {
        return _byId.TryGetValue(id, out buffer);
    }

    /**
    * <summary>
    * Finds the buffer open for a file, through symbolic links too.
    * </summary>
    * <param name="path">The file.</param>
    * <returns>The buffer, or null.</returns>
    */
    public EditorBuffer? Find(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return _byPath.GetValueOrDefault(KeyOf(Path.GetFullPath(path)));
    }

    /**
    * <summary>
    * Opens a file, or the buffer already open for it, and makes it the most recently used. A
    * file that does not exist yet opens as an empty buffer that saving creates. The file's
    * warnings (an encoding it was not valid in, mixed line endings) are posted as notifications.
    * </summary>
    * <param name="path">The file.</param>
    * <param name="allowBinary">Whether to open a file that looks binary.</param>
    * <returns>The buffer.</returns>
    * <exception cref="NotTextFileException">The file looks binary and <paramref name="allowBinary"/> is false.</exception>
    * <exception cref="TextTooLongException">The text is longer than a buffer holds.</exception>
    * <exception cref="IOException">The path is a folder, or the file cannot be read.</exception>
    * <exception cref="UnauthorizedAccessException">The user may not read the file.</exception>
    */
    public EditorBuffer Open(string path, bool allowBinary = false)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ObjectDisposedException.ThrowIf(_disposed, this);
        string full = Path.GetFullPath(path);
        string key = KeyOf(full);
        if (_byPath.TryGetValue(key, out EditorBuffer? open))
        {
            Activate(open);
            return open;
        }

        if (Directory.Exists(full))
        {
            throw new IOException($"{full} is a folder, not a file.");
        }

        TextFileOptions options = TextFileOptions.FromSettings(_settings) with { AllowBinary = allowBinary };
        TextFile file = File.Exists(full) ? TextFile.Open(full, options) : TextFile.CreateNew(full, options);
        EditorBuffer buffer = Add(file, key);
        LogOpened(buffer.Id, full, file.Encoding.DisplayName);
        PostWarnings(buffer);
        return buffer;
    }

    /**
    * <summary>
    * Creates an untitled buffer, named with the lowest number no open untitled buffer has, and
    * makes it the most recently used.
    * </summary>
    * <returns>The buffer.</returns>
    */
    public EditorBuffer CreateUntitled()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return Add(TextFile.CreateNew(null, TextFileOptions.FromSettings(_settings)), key: null);
    }

    /**
    * <summary>
    * Makes a buffer the most recently used, as showing it in an editor does.
    * </summary>
    * <param name="buffer">The buffer.</param>
    */
    public void Activate(EditorBuffer buffer)
    {
        CheckOpen(buffer);
        if (_recent[0] != buffer)
        {
            _recent.Remove(buffer);
            _recent.Insert(0, buffer);
            Raise(buffer, BufferChangeKind.Activated);
        }
    }

    /**
    * <summary>
    * Saves a buffer to its file, and marks its file in sync with it.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <param name="overwrite">Whether to save over changes made on disk since it was read or saved.</param>
    * <param name="cancellationToken">Stops waiting for an earlier save.</param>
    * <returns>A task that completes when the file is saved.</returns>
    * <exception cref="InvalidOperationException">The buffer is untitled; save it with <see cref="SaveAsAsync"/>.</exception>
    * <exception cref="FileChangedOnDiskException">The file changed on disk and <paramref name="overwrite"/> is false.</exception>
    * <exception cref="UnencodableTextException">The encoding cannot hold a character.</exception>
    * <exception cref="UnauthorizedAccessException">The file is read-only.</exception>
    * <exception cref="IOException">The file cannot be written.</exception>
    */
    public async Task SaveAsync(EditorBuffer buffer, bool overwrite = false, CancellationToken cancellationToken = default)
    {
        CheckOpen(buffer);
        FileProperties before = FileProperties.Of(buffer);
        FollowSaveSettings(buffer);
        await buffer.File.SaveAsync(overwrite, cancellationToken);
        LogSaved(buffer.Id, buffer.Path!);
        SetDiskState(buffer, DiskState.InSync);
        RaiseIfChanged(buffer, before);
    }

    /**
    * <summary>
    * Saves a buffer under another path, which becomes its file. An existing file there is
    * replaced (ask first); one open in another buffer is refused.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <param name="path">The new path.</param>
    * <param name="cancellationToken">Stops waiting for an earlier save.</param>
    * <returns>A task that completes when the file is saved.</returns>
    * <exception cref="InvalidOperationException">Another buffer has the file open.</exception>
    * <exception cref="UnencodableTextException">The encoding cannot hold a character.</exception>
    * <exception cref="UnauthorizedAccessException">The file is read-only.</exception>
    * <exception cref="IOException">The file cannot be written.</exception>
    */
    public async Task SaveAsAsync(EditorBuffer buffer, string path, CancellationToken cancellationToken = default)
    {
        CheckOpen(buffer);
        ArgumentException.ThrowIfNullOrEmpty(path);
        string full = Path.GetFullPath(path);
        string key = KeyOf(full);
        if (_byPath.TryGetValue(key, out EditorBuffer? other) && other != buffer)
        {
            throw new InvalidOperationException($"{other.Name} is open in buffer {other.Id}; close it before saving over it.");
        }

        // The new path is taken before the save, so opening it meanwhile finds this buffer
        string? oldKey = buffer.Key;
        string? oldPath = buffer.Path;
        FileProperties before = FileProperties.Of(buffer);
        _byPath[key] = buffer;
        FollowSaveSettings(buffer);
        try
        {
            await buffer.File.SaveAsAsync(full, cancellationToken);
        }
        catch
        {
            if (!FilePaths.Comparer.Equals(key, oldKey))
            {
                _byPath.Remove(key);
            }

            throw;
        }

        if (oldKey is not null && !FilePaths.Comparer.Equals(key, oldKey))
        {
            _byPath.Remove(oldKey);
        }

        if (oldPath is not null)
        {
            _watcher.Remove(oldPath);
        }

        _watcher.Add(full);
        buffer.Key = key;
        LogSaved(buffer.Id, full);
        SetDiskState(buffer, DiskState.InSync);
        if (!FilePaths.Comparer.Equals(full, oldPath))
        {
            Raise(buffer, BufferChangeKind.PathChanged);
        }

        RaiseIfChanged(buffer, before);
    }

    /**
    * <summary>
    * Reads a buffer's file again, as the user chose after it changed on disk, or to revert
    * it: one edit that can be undone, after which the buffer is saved and in sync.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <param name="encoding">An encoding to read it in, over .editorconfig's charset and the settings, as Reopen with Encoding does; null to find it as when it was opened.</param>
    * <exception cref="InvalidOperationException">The buffer is untitled, or being saved.</exception>
    * <exception cref="IOException">The file cannot be read, or no longer exists.</exception>
    * <exception cref="UnauthorizedAccessException">The user may not read the file.</exception>
    */
    public void Reload(EditorBuffer buffer, FileEncoding? encoding = null)
    {
        CheckOpen(buffer);
        FileProperties before = FileProperties.Of(buffer);
        buffer.File.Reload(encoding);
        LogReloaded(buffer.Id, buffer.Path!);
        PostWarnings(buffer);
        SetDiskState(buffer, DiskState.InSync);
        RaiseIfChanged(buffer, before);
    }

    /**
    * <summary>
    * Changes the encoding a buffer's next save writes, as Save with Encoding does before it
    * saves. The text is not changed, so the buffer is not marked modified.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <param name="encoding">The encoding, with whether it has a byte order mark.</param>
    */
    public void ChangeEncoding(EditorBuffer buffer, FileEncoding encoding)
    {
        CheckOpen(buffer);
        ArgumentNullException.ThrowIfNull(encoding);
        FileProperties before = FileProperties.Of(buffer);
        buffer.File.Encoding = encoding;
        RaiseIfChanged(buffer, before);
    }

    /**
    * <summary>
    * Changes the line ending a buffer's next save writes. The buffer is modified until it is
    * saved (<see cref="TextFile.ChangeLineEnding"/>).
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <param name="lineEnding">The line ending.</param>
    * <returns>False when the buffer already has that line ending.</returns>
    */
    public bool ChangeLineEnding(EditorBuffer buffer, LineEnding lineEnding)
    {
        CheckOpen(buffer);
        FileProperties before = FileProperties.Of(buffer);
        bool changed = buffer.File.ChangeLineEnding(lineEnding);
        RaiseIfChanged(buffer, before);
        return changed;
    }

    /**
    * <summary>
    * Keeps a buffer's text after its file changed on disk, as the user chose: the next save
    * overwrites the file, and the buffer stays modified until then.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <exception cref="InvalidOperationException">The buffer is untitled.</exception>
    */
    public void KeepChanges(EditorBuffer buffer)
    {
        CheckOpen(buffer);
        buffer.File.KeepChanges();
        SetDiskState(buffer, DiskState.InSync);
    }

    /**
    * <summary>
    * Closes a buffer: its file is disposed and no longer watched. Its number is not reused.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <param name="discardChanges">Whether to close it with unsaved changes, which are lost (Vim's <c>:bd!</c>).</param>
    * <exception cref="InvalidOperationException">It has unsaved changes and <paramref name="discardChanges"/> is false, or it is being saved.</exception>
    */
    public void Close(EditorBuffer buffer, bool discardChanges = false)
    {
        CheckOpen(buffer);
        if (buffer.IsModified && !discardChanges)
        {
            throw new InvalidOperationException($"{buffer.Name} has unsaved changes.");
        }

        if (buffer.File.IsSaving)
        {
            throw new InvalidOperationException($"{buffer.Name} is being saved.");
        }

        _buffers.Remove(buffer);
        _byId.Remove(buffer.Id);
        _recent.Remove(buffer);
        if (buffer.Key is not null)
        {
            _byPath.Remove(buffer.Key);
            _watcher.Remove(buffer.Path!);
        }

        buffer.History.Changed -= OnHistoryChanged;
        buffer.File.Dispose();
        buffer.IsClosed = true;
        LogClosed(buffer.Id, buffer.Name);
        Raise(buffer, BufferChangeKind.Closed);
    }

    /**
    * <summary>
    * Checks every buffer's file on disk, as when the terminal regains focus (Vim's
    * <c>:checktime</c>): an unmodified buffer whose file changed is reloaded, a modified one is
    * marked <see cref="DiskState.Changed"/> for the user to choose, and one whose file was
    * deleted is marked <see cref="DiskState.Deleted"/> and stays open, modified.
    * </summary>
    */
    public void CheckAll()
    {
        if (!_disposed)
        {
            foreach (EditorBuffer buffer in _buffers.ToList())
            {
                Check(buffer);
            }
        }
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (IDisposable subscription in _subscriptions)
        {
            subscription.Dispose();
        }

        _watcher.Dispose();
        foreach (EditorBuffer buffer in _buffers)
        {
            buffer.History.Changed -= OnHistoryChanged;
            buffer.File.Dispose();
            buffer.IsClosed = true;
        }

        _buffers.Clear();
        _byId.Clear();
        _recent.Clear();
        _byPath.Clear();
    }

    /**
    * <summary>
    * The path a file is known by: its full path with symbolic links resolved, so a file
    * opened through a link and directly is one buffer.
    * </summary>
    * <param name="full">The file's full path.</param>
    * <returns>The path.</returns>
    */
    private static string KeyOf(string full)
    {
        try
        {
            return SafeFileWriter.ResolveTarget(full);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A link that loops, or one in a folder that cannot be read: known by its own path
            return full;
        }
    }

    /**
    * <summary>
    * Adds a buffer for a file and makes it the most recently used.
    * </summary>
    * <param name="file">The file.</param>
    * <param name="key">The path it is known by, or null while untitled.</param>
    * <returns>The buffer.</returns>
    */
    private EditorBuffer Add(TextFile file, string? key)
    {
        int untitled = 0;
        if (key is null)
        {
            HashSet<int> taken = [.. _buffers.Where(buffer => buffer.IsUntitled).Select(buffer => buffer.UntitledNumber)];
            untitled = Enumerable.Range(1, taken.Count + 1).First(number => !taken.Contains(number));
        }

        EditorBuffer buffer = new(_nextId++, file, untitled) { Key = key };
        file.History.Limit = (int)_settings.GetValue(BufferSettings.UndoLimit);
        file.History.Changed += OnHistoryChanged;
        buffer.ReportedModified = buffer.IsModified;
        _buffers.Add(buffer);
        _byId.Add(buffer.Id, buffer);
        _recent.Insert(0, buffer);
        if (key is not null)
        {
            _byPath.Add(key, buffer);
            _watcher.Add(file.Path!);
        }

        Raise(buffer, BufferChangeKind.Opened);
        return buffer;
    }

    /**
    * <summary>
    * Checks the buffers of files that changed on disk.
    * </summary>
    * <param name="paths">The files, as watched.</param>
    */
    private void Check(IReadOnlyList<string> paths)
    {
        HashSet<string> changed = new(paths, FilePaths.Comparer);
        foreach (EditorBuffer buffer in _buffers.Where(buffer => buffer.Path is not null && changed.Contains(buffer.Path)).ToList())
        {
            Check(buffer);
        }
    }

    /**
    * <summary>
    * Checks one buffer's file on disk and acts on what changed.
    * </summary>
    * <param name="buffer">The buffer.</param>
    */
    private void Check(EditorBuffer buffer)
    {
        // A save under way decides the disk state when it ends
        if (buffer.IsClosed || buffer.Path is null || buffer.File.IsSaving)
        {
            return;
        }

        DiskChange change;
        FileProperties before = FileProperties.Of(buffer);
        try
        {
            change = buffer.File.CheckDisk();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogCannotCheck(buffer.Path, exception);
            return;
        }

        // Checking reads whether the file is read-only; a reload reports its own changes
        RaiseIfChanged(buffer, before);

        switch (change)
        {
            case DiskChange.None:
                // A deleted file put back as it was: in sync again, though the text stays modified
                SetDiskState(buffer, DiskState.InSync);
                break;

            case DiskChange.Deleted when buffer.DiskState != DiskState.Deleted:
                buffer.History.ClearSavePoint();
                SetDiskState(buffer, DiskState.Deleted);
                LogDeleted(buffer.Id, buffer.Path);
                _notifications.Post(NotificationSeverity.Warning, $"{buffer.Name} was deleted on disk; it stays open, and saving writes it again.", buffer.Path);
                break;

            case DiskChange.Changed when buffer.DiskState != DiskState.Changed:
                if (buffer.IsModified)
                {
                    // The user is asked what to do (DiskChangeConfirmation), so nothing is posted
                    SetDiskState(buffer, DiskState.Changed);
                    LogConflict(buffer.Id, buffer.Path);
                }
                else
                {
                    ReloadChanged(buffer);
                }

                break;
        }
    }

    /**
    * <summary>
    * Gives a buffer's file the save settings in effect now, whenever its file was opened:
    * whether saving trims trailing whitespace and adds a final line break.
    * </summary>
    * <param name="buffer">The buffer about to be saved.</param>
    */
    private void FollowSaveSettings(EditorBuffer buffer)
    {
        buffer.File.Options = buffer.File.Options with
        {
            TrimTrailingWhitespace = _settings.GetValue(FileSettings.TrimTrailingWhitespace),
            InsertFinalNewline = _settings.GetValue(FileSettings.InsertFinalNewline),
        };
    }

    /**
    * <summary>
    * Reloads an unmodified buffer whose file changed on disk; if the file cannot be read,
    * the buffer keeps its text and the user is told.
    * </summary>
    * <param name="buffer">The buffer.</param>
    */
    private void ReloadChanged(EditorBuffer buffer)
    {
        try
        {
            Reload(buffer);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or TextTooLongException)
        {
            LogCannotReload(buffer.Path!, exception);
            SetDiskState(buffer, DiskState.Changed);
            _notifications.Post(NotificationSeverity.Warning, $"{buffer.Name} changed on disk, but it cannot be read again, so it keeps its text: {exception.Message}", buffer.Path);
        }
    }

    /**
    * <summary>
    * Posts a buffer's file warnings as notifications.
    * </summary>
    * <param name="buffer">The buffer.</param>
    */
    private void PostWarnings(EditorBuffer buffer)
    {
        foreach (string warning in buffer.File.Warnings)
        {
            _notifications.Post(NotificationSeverity.Warning, warning, buffer.Path);
        }
    }

    /**
    * <summary>
    * Sets every buffer's undo limit from the setting.
    * </summary>
    */
    private void ApplyUndoLimit()
    {
        int limit = (int)_settings.GetValue(BufferSettings.UndoLimit);
        foreach (EditorBuffer buffer in _buffers)
        {
            buffer.History.Limit = limit;
        }
    }

    /**
    * <summary>
    * Reports a buffer whose modified flag changed.
    * </summary>
    * <param name="sender">The buffer's history.</param>
    * <param name="args">Nothing.</param>
    */
    private void OnHistoryChanged(object? sender, EventArgs args)
    {
        EditorBuffer? buffer = _buffers.Find(buffer => buffer.History == sender);
        if (buffer is not null && buffer.IsModified != buffer.ReportedModified)
        {
            buffer.ReportedModified = buffer.IsModified;
            Raise(buffer, BufferChangeKind.ModifiedChanged);
        }
    }

    /**
    * <summary>
    * Sets a buffer's disk state, reporting a change.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <param name="state">The state.</param>
    */
    private void SetDiskState(EditorBuffer buffer, DiskState state)
    {
        if (buffer.DiskState != state)
        {
            buffer.DiskState = state;
            Raise(buffer, BufferChangeKind.DiskStateChanged);
        }
    }

    /**
    * <summary>
    * Reports a buffer whose file became read-only or writable, or whose encoding or line
    * ending changed.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <param name="before">Its file's properties before.</param>
    */
    private void RaiseIfChanged(EditorBuffer buffer, FileProperties before)
    {
        if (!buffer.IsClosed && FileProperties.Of(buffer) != before)
        {
            Raise(buffer, BufferChangeKind.PropertiesChanged);
        }
    }

    /**
    * <summary>
    * Raises <see cref="Changed"/>.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <param name="kind">What happened to it.</param>
    */
    private void Raise(EditorBuffer buffer, BufferChangeKind kind)
    {
        Changed?.Invoke(this, new BufferChange(buffer, kind));
    }

    /**
    * <summary>
    * Checks that a buffer is open in this manager.
    * </summary>
    * <param name="buffer">The buffer.</param>
    */
    private void CheckOpen(EditorBuffer buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (buffer.IsClosed || !_byId.TryGetValue(buffer.Id, out EditorBuffer? open) || open != buffer)
        {
            throw new ArgumentException($"Buffer {buffer.Id} is not open.", nameof(buffer));
        }
    }

    /**
    * <summary>Logs a file opened.</summary>
    * <param name="id">The buffer's number.</param>
    * <param name="path">The file.</param>
    * <param name="encoding">Its encoding.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "Opened buffer {Id}: {Path} ({Encoding})")]
    private partial void LogOpened(int id, string path, string encoding);

    /**
    * <summary>Logs a buffer saved.</summary>
    * <param name="id">The buffer's number.</param>
    * <param name="path">The file.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "Saved buffer {Id}: {Path}")]
    private partial void LogSaved(int id, string path);

    /**
    * <summary>Logs a buffer reloaded.</summary>
    * <param name="id">The buffer's number.</param>
    * <param name="path">The file.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "Reloaded buffer {Id} from {Path}")]
    private partial void LogReloaded(int id, string path);

    /**
    * <summary>Logs a buffer closed.</summary>
    * <param name="id">The buffer's number.</param>
    * <param name="name">Its name.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "Closed buffer {Id}: {Name}")]
    private partial void LogClosed(int id, string name);

    /**
    * <summary>Logs a file deleted on disk.</summary>
    * <param name="id">The buffer's number.</param>
    * <param name="path">The file.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "The file of buffer {Id} was deleted: {Path}")]
    private partial void LogDeleted(int id, string path);

    /**
    * <summary>Logs a file changed on disk while its buffer had unsaved changes.</summary>
    * <param name="id">The buffer's number.</param>
    * <param name="path">The file.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "The file of buffer {Id} changed on disk while it had unsaved changes: {Path}")]
    private partial void LogConflict(int id, string path);

    /**
    * <summary>Logs a file that cannot be checked.</summary>
    * <param name="path">The file.</param>
    * <param name="exception">Why.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "Cannot check {Path} on disk")]
    private partial void LogCannotCheck(string path, Exception exception);

    /**
    * <summary>Logs a changed file that cannot be read again.</summary>
    * <param name="path">The file.</param>
    * <param name="exception">Why.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "Cannot reload {Path}")]
    private partial void LogCannotReload(string path, Exception exception);
}

/**
* <summary>
* The properties of a buffer's file that the status bar shows, compared before and after
* something that can change them.
* </summary>
* <param name="IsReadOnly">Whether the user may not write the file.</param>
* <param name="Encoding">The encoding the next save writes.</param>
* <param name="LineEnding">The line ending the next save writes.</param>
*/
internal readonly record struct FileProperties(bool IsReadOnly, FileEncoding Encoding, LineEnding LineEnding)
{
    /**
    * <summary>
    * Reads a buffer's file's properties.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <returns>The properties.</returns>
    */
    public static FileProperties Of(EditorBuffer buffer)
    {
        return new FileProperties(buffer.File.IsReadOnly, buffer.File.Encoding, buffer.Text.LineEnding);
    }
}

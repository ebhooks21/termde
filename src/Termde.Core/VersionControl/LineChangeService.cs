/**
* LineChangeService.cs
* Author: Eric Hooks, 2026
* Purpose: Compares the file shown with what version control has of it, as it is shown, edited,
* and its repository read, and gives its buffer the lines that differ.
*/

using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;
using Termde.Core.Buffers;
using Termde.Core.Editors;
using Termde.Core.Files;
using Termde.Core.Text;
using Termde.Sdk.Configuration;
using Termde.Sdk.Events;
using Termde.Sdk.Syntax;
using Termde.Sdk.Text;
using Termde.Sdk.Threading;
using Termde.Sdk.VersionControl;

namespace Termde.Core.VersionControl;

/**
* <summary>
* Keeps the changed lines of the open files. It belongs to the editor loop. Make it before any
* editor, so it hears of each edit before the editors that draw it.
* </summary>
*/
public sealed partial class LineChangeService : IDisposable
{
    /** <summary>How long after an edit the file is compared again.</summary> */
    public static readonly TimeSpan CompareDelay = TimeSpan.FromMilliseconds(150);

    /** <summary>The buffers.</summary> */
    private readonly BufferManager _buffers;

    /** <summary>The repositories.</summary> */
    private readonly VersionControlService _repositories;

    /** <summary>The settings.</summary> */
    private readonly ISettings _settings;

    /** <summary>Where everything but the comparing runs.</summary> */
    private readonly IEditorLoop _loop;

    /** <summary>Measures the wait.</summary> */
    private readonly TimeProvider _time;

    /** <summary>Writes what failed to the log file.</summary> */
    private readonly ILogger _logger;

    /** <summary>What stops following the settings.</summary> */
    private readonly IDisposable _subscription;

    /** <summary>The buffers followed.</summary> */
    private readonly Dictionary<EditorBuffer, Compared> _followed = [];

    /** <summary>Whether <see cref="Dispose"/> has run.</summary> */
    private bool _disposed;

    /**
    * <summary>
    * Creates the service and follows the buffers open now.
    * </summary>
    * <param name="buffers">The buffers.</param>
    * <param name="repositories">The repositories.</param>
    * <param name="settings">The settings.</param>
    * <param name="events">Tells of changed settings.</param>
    * <param name="loop">Where everything but the comparing runs.</param>
    * <param name="time">Measures the wait.</param>
    * <param name="logger">Writes what failed to the log file.</param>
    */
    public LineChangeService(BufferManager buffers, VersionControlService repositories, ISettings settings, IEventBus events, IEditorLoop loop, TimeProvider time, ILogger<LineChangeService> logger)
    {
        ArgumentNullException.ThrowIfNull(buffers);
        ArgumentNullException.ThrowIfNull(repositories);
        ArgumentNullException.ThrowIfNull(events);
        _buffers = buffers;
        _repositories = repositories;
        _settings = settings;
        _loop = loop;
        _time = time;
        _logger = logger;
        foreach (EditorBuffer buffer in buffers.Buffers)
        {
            Follow(buffer);
        }

        _buffers.Changed += OnBufferChanged;
        _repositories.Changed += OnRepositoriesChanged;
        _subscription = events.Subscribe<ConfigurationChanged>(OnConfigurationChanged);
    }

    /** <summary>The buffer shown; null for none.</summary> */
    private EditorBuffer? Shown => _buffers.RecentlyUsed is [{ } shown, ..] ? shown : null;

    /** <inheritdoc/> */
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _subscription.Dispose();
        _buffers.Changed -= OnBufferChanged;
        _repositories.Changed -= OnRepositoriesChanged;
        foreach (EditorBuffer buffer in _followed.Keys.ToArray())
        {
            Unfollow(buffer);
        }
    }

    /**
    * <summary>
    * Follows buffers as they open and close, and reads what the one shown is compared with.
    * </summary>
    * <param name="sender">The buffers.</param>
    * <param name="change">What changed.</param>
    */
    private void OnBufferChanged(object? sender, BufferChange change)
    {
        switch (change.Kind)
        {
            case BufferChangeKind.Opened:
                Follow(change.Buffer);
                break;
            case BufferChangeKind.Closed:
                Unfollow(change.Buffer);
                break;
            case BufferChangeKind.PathChanged or BufferChangeKind.FileTypeChanged:
                Forget(change.Buffer);
                break;
            case BufferChangeKind.Activated:
                break;
            default:
                return;
        }

        Load();
    }

    /**
    * <summary>
    * Reads what the file shown is compared with again, as it may have been staged, committed,
    * or another branch checked out.
    * </summary>
    * <param name="sender">The repositories.</param>
    * <param name="e">Nothing.</param>
    */
    private void OnRepositoriesChanged(object? sender, EventArgs e)
    {
        Load();
    }

    /**
    * <summary>
    * Takes the marks away, or brings them back, as the setting says.
    * </summary>
    * <param name="changed">The settings that changed.</param>
    */
    private void OnConfigurationChanged(ConfigurationChanged changed)
    {
        if (!changed.Keys.Contains(EditorSettings.ChangeMarks.Key))
        {
            return;
        }

        foreach (EditorBuffer buffer in _followed.Keys.Where(buffer => !IsWanted(buffer)).ToArray())
        {
            Forget(buffer);
        }

        Load();
    }

    /**
    * <summary>
    * Tells whether the user wants a file's changed lines marked.
    * </summary>
    * <param name="buffer">The file.</param>
    * <returns>True when they do.</returns>
    */
    private bool IsWanted(EditorBuffer buffer)
    {
        return _settings.GetValue(EditorSettings.ChangeMarks, buffer.FileType);
    }

    /**
    * <summary>
    * Follows a buffer's edits.
    * </summary>
    * <param name="buffer">The buffer.</param>
    */
    private void Follow(EditorBuffer buffer)
    {
        Compared compared = new();
        compared.OnEdited = (_, changes) =>
        {
            buffer.Changes?.Apply(changes);
            if (compared.Base is not null)
            {
                CompareSoon(buffer, compared);
            }
        };
        _followed.Add(buffer, compared);
        buffer.Text.Changed += compared.OnEdited;
    }

    /**
    * <summary>
    * Stops following a buffer.
    * </summary>
    * <param name="buffer">The buffer.</param>
    */
    private void Unfollow(EditorBuffer buffer)
    {
        Forget(buffer);
        if (_followed.Remove(buffer, out Compared? compared))
        {
            buffer.Text.Changed -= compared.OnEdited;
        }
    }

    /**
    * <summary>
    * Forgets what a buffer is compared with.
    * </summary>
    * <param name="buffer">The buffer.</param>
    */
    private void Forget(EditorBuffer buffer)
    {
        if (!_followed.TryGetValue(buffer, out Compared? compared))
        {
            return;
        }

        compared.Loads++;
        compared.Timer?.Dispose();
        compared.Timer = null;
        compared.Bytes = null;
        compared.Base = null;
        Show(buffer, null);
    }

    /** <summary>Reads what the file shown is compared with.</summary> */
    private void Load()
    {
        if (_disposed || Shown is not { } buffer || !_followed.TryGetValue(buffer, out Compared? compared))
        {
            return;
        }

        if (buffer.Path is not { } path || !IsWanted(buffer) || _repositories.Find(path) is not { } repository || repository.GetChange(path) == FileChangeKind.Untracked)
        {
            Forget(buffer);
            return;
        }

        _ = LoadAsync(buffer, compared, repository, path);
    }

    /**
    * <summary>
    * Reads what a file is compared with, and compares it.
    * </summary>
    * <param name="buffer">The file's buffer.</param>
    * <param name="compared">What it is compared with.</param>
    * <param name="repository">Its repository.</param>
    * <param name="path">Its path.</param>
    * <returns>A task that completes when it is compared.</returns>
    */
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A file that cannot be compared has no marks, and termde goes on.")]
    private async Task LoadAsync(EditorBuffer buffer, Compared compared, FollowedRepository repository, string path)
    {
        int load = ++compared.Loads;
        FileEncoding encoding = buffer.File.Encoding;
        byte[]? bytes = null;
        IReadOnlyList<string>? lines = null;
        try
        {
            bytes = await repository.Provider.GetFileAsync(repository.Repository, path, FileVersion.Staged, CancellationToken.None);
            if (bytes is not null && compared.Bytes is { } last && compared.Base is not null && last.AsSpan().SequenceEqual(bytes))
            {
                (bytes, lines) = (last, compared.Base);
            }
            else if (bytes is not null)
            {
                lines = await Task.Run(() => LinesOf(bytes, encoding));
            }
        }
        catch (Exception exception)
        {
            LogCannotCompare(path, exception.Message);
        }

        // Another was asked for since, or the file closed
        if (_disposed || compared.Loads != load)
        {
            return;
        }

        if (lines is null)
        {
            Forget(buffer);
            return;
        }

        bool isNew = !ReferenceEquals(lines, compared.Base);
        compared.Bytes = bytes;
        compared.Base = lines;
        if (isNew || buffer.Changes is null)
        {
            await CompareAsync(buffer, compared);
        }
    }

    /**
    * <summary>
    * Compares a file again once typing pauses.
    * </summary>
    * <param name="buffer">The file's buffer.</param>
    * <param name="compared">What it is compared with.</param>
    */
    private void CompareSoon(EditorBuffer buffer, Compared compared)
    {
        compared.Timer?.Dispose();
        ITimer? timer = null;
        timer = _time.CreateTimer(
            _ => _loop.Post(() =>
            {
                // Another wait may have begun since
                if (timer is not null && compared.Timer == timer)
                {
                    timer.Dispose();
                    compared.Timer = null;
                    _ = CompareAsync(buffer, compared);
                }
            }),
            null,
            CompareDelay,
            Timeout.InfiniteTimeSpan);
        compared.Timer = timer;
    }

    /**
    * <summary>
    * Compares a file on another thread, and shows the lines that differ unless it was edited meanwhile.
    * </summary>
    * <param name="buffer">The file's buffer.</param>
    * <param name="compared">What it is compared with.</param>
    * <returns>A task that completes when it is compared.</returns>
    */
    private async Task CompareAsync(EditorBuffer buffer, Compared compared)
    {
        if (compared.Base is not { } lines)
        {
            return;
        }

        TextSnapshot text = buffer.Text.Current;
        IReadOnlyList<LineHunk> hunks = await Task.Run(() => LineDiff.Compare(lines, LinesOf(text)));
        if (!_disposed && ReferenceEquals(compared.Base, lines) && ReferenceEquals(buffer.Text.Current, text))
        {
            Show(buffer, new LineChanges(text, hunks));
        }
    }

    /**
    * <summary>
    * Gives a buffer its changed lines and has it drawn.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <param name="changes">The lines; null for none known.</param>
    */
    private static void Show(EditorBuffer buffer, LineChanges? changes)
    {
        if (buffer.Changes is null && changes is null)
        {
            return;
        }

        buffer.Changes = changes;
        buffer.RaiseHighlightingChanged(new SyntaxLinesChanged(0, int.MaxValue));
    }

    /**
    * <summary>
    * Reads the lines of a file's bytes, in the encoding its buffer has.
    * </summary>
    * <param name="bytes">The bytes.</param>
    * <param name="encoding">The encoding.</param>
    * <returns>The lines; null when they are not text.</returns>
    */
    private static string[]? LinesOf(byte[] bytes, FileEncoding encoding)
    {
        try
        {
            using MemoryStream stream = new(bytes);
            return LinesOf(TextFileReader.Read(stream, new TextFileReadOptions { Encoding = encoding }).Buffer.Current);
        }
        catch (NotTextFileException)
        {
            return null;
        }
    }

    /**
    * <summary>
    * Reads a text's lines.
    * </summary>
    * <param name="text">The text.</param>
    * <returns>The lines, without their breaks.</returns>
    */
    private static string[] LinesOf(TextSnapshot text)
    {
        return text.GetText().Split('\n');
    }

    /**
    * <summary>Logs a file that cannot be compared.</summary>
    * <param name="path">The file.</param>
    * <param name="problem">Why not.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "Cannot compare {Path} with its repository: {Problem}")]
    private partial void LogCannotCompare(string path, string problem);

    /** <summary>What a buffer is compared with.</summary> */
    private sealed class Compared
    {
        /** <summary>Hears of the buffer's edits.</summary> */
        public EventHandler<TextChangeSet>? OnEdited { get; set; }

        /** <summary>The file as version control has it; null while not read.</summary> */
        public byte[]? Bytes { get; set; }

        /** <summary>Its lines; null while not read.</summary> */
        public IReadOnlyList<string>? Base { get; set; }

        /** <summary>Counts the times it was read or forgotten, to drop an answer that came too late.</summary> */
        public int Loads { get; set; }

        /** <summary>Ends the wait before comparing again; null for none.</summary> */
        public ITimer? Timer { get; set; }
    }
}

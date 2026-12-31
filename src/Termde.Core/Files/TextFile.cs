/**
* TextFile.cs
* Author: Eric Hooks, 2026
* Purpose: A file open for editing: its buffer and undo history, and how it is stored on disk
* (encoding, byte order mark, line ending), so saving writes it back as it was, and how its
* text is indented. Saves are atomic, run off the editor loop, refuse read-only files and
* files changed on disk since, apply the whitespace edits .editorconfig or the options ask
* for, and mark the history saved; reloading a file changed on disk, or reopening it in
* another encoding, is an edit that can be undone, changing its line ending leaves it
* modified until it is saved, and holding it keeps it still while it is moved on disk.
*/

using Termde.Core.Text;
using Termde.Sdk.Text;
using IOPath = System.IO.Path;

namespace Termde.Core.Files;

/**
* <summary>
* A file open for editing. Use it on the editor loop: saving waits for the disk on another
* thread and comes back to the caller's context to mark the history saved.
* </summary>
*/
public sealed class TextFile : IDisposable
{
    /** <summary>Lets one save, or one hold, run at a time.</summary> */
    private readonly SemaphoreSlim _saving = new(1, 1);

    /** <summary>Whether the file on disk was as last read or saved when the hold under way began.</summary> */
    private bool _heldInSync;

    /** <summary>What the file looked like on disk when it was last read or saved; null when it never was.</summary> */
    private FileStamp? _stamp;

    /** <summary>Whether the file was disposed.</summary> */
    private bool _disposed;

    /**
    * <summary>
    * Creates an open file.
    * </summary>
    * <param name="path">The file's full path, or null for a file never saved.</param>
    * <param name="buffer">The text.</param>
    * <param name="encoding">The encoding to save in.</param>
    * <param name="options">How files are opened and saved.</param>
    * <param name="editorConfig">The file's .editorconfig properties.</param>
    */
    private TextFile(string? path, TextBuffer buffer, FileEncoding encoding, TextFileOptions options, EditorConfigProperties editorConfig)
    {
        Path = path;
        Buffer = buffer;
        History = new UndoHistory(buffer);
        Encoding = encoding;
        Options = options;
        EditorConfig = editorConfig;
    }

    /** <summary>The file's full path, or null for a file never saved.</summary> */
    public string? Path { get; private set; }

    /** <summary>The file's name for messages: its file name, or "Untitled".</summary> */
    public string DisplayName => Path is null ? "Untitled" : IOPath.GetFileName(Path);

    /** <summary>The text. Reloading changes it in place, so it stays the same buffer.</summary> */
    public TextBuffer Buffer { get; }

    /** <summary>The undo history of the text.</summary> */
    public UndoHistory History { get; }

    /** <summary>The encoding the next save writes, with whether it has a byte order mark; changing it does not mark the file modified.</summary> */
    public FileEncoding Encoding
    {
        get;
        set => field = value ?? throw new ArgumentNullException(nameof(value));
    }

    /** <summary>The file's .editorconfig properties, or none when they are turned off.</summary> */
    public EditorConfigProperties EditorConfig { get; private set; }

    /**
    * <summary>
    * How the file is read and saved. A change applies from the next reload or save, so the
    * owner can keep it in step with the settings.
    * </summary>
    */
    public TextFileOptions Options
    {
        get;
        set => field = value ?? throw new ArgumentNullException(nameof(value));
    }

    /** <summary>How the text was indented when the file was last read; null for a new file, or one without indented lines.</summary> */
    public DetectedIndentation? Indentation { get; private set; }

    /** <summary>Whether the user may not write the file, as of when it was last read, saved, or checked.</summary> */
    public bool IsReadOnly { get; private set; }

    /** <summary>Whether the file is at least the large-file size, so features that read the whole text leave it alone.</summary> */
    public bool IsLarge { get; private set; }

    /** <summary>What the user should know about how the file was read: an encoding it was not valid in, or mixed line endings.</summary> */
    public IReadOnlyList<string> Warnings { get; private set; } = [];

    /** <summary>Whether the text differs from what was last read or saved.</summary> */
    public bool IsModified => History.IsModified;

    /** <summary>Whether a save is under way, or the file is held while it is moved (<see cref="HoldAsync"/>).</summary> */
    public bool IsBusy => _saving.CurrentCount == 0;

    /**
    * <summary>
    * Opens a file: reads it in its encoding, with the encoding, line ending, and indentation
    * its .editorconfig gives.
    * </summary>
    * <param name="path">The file.</param>
    * <param name="options">How files are opened and saved.</param>
    * <returns>The open file.</returns>
    * <exception cref="FileNotFoundException">The file does not exist.</exception>
    * <exception cref="NotTextFileException">The file looks binary and <see cref="TextFileOptions.AllowBinary"/> is not set.</exception>
    * <exception cref="TextTooLongException">The text is longer than a buffer holds.</exception>
    * <exception cref="IOException">The file cannot be read, or is a pipe, a socket, or a device.</exception>
    * <exception cref="UnauthorizedAccessException">The user may not read the file.</exception>
    */
    public static TextFile Open(string path, TextFileOptions options)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(options);
        string full = IOPath.GetFullPath(path);
        EditorConfigProperties editorConfig = options.UseEditorConfig ? Files.EditorConfig.Resolve(full) : EditorConfigProperties.Empty;
        FileRead read = Read(full, options, editorConfig);
        TextFile file = new(full, read.Result.Buffer, read.SaveEncoding, options, editorConfig);
        file.Loaded(read, editorConfig);
        return file;
    }

    /**
    * <summary>
    * Creates a file that is not on disk yet, in the encoding and line ending of new files.
    * </summary>
    * <param name="path">Where it will be saved, or null for an untitled file.</param>
    * <param name="options">How files are opened and saved.</param>
    * <returns>The new file, empty.</returns>
    */
    public static TextFile CreateNew(string? path, TextFileOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        string? full = path is null ? null : IOPath.GetFullPath(path);
        EditorConfigProperties editorConfig = full is not null && options.UseEditorConfig ? Files.EditorConfig.Resolve(full) : EditorConfigProperties.Empty;
        TextBuffer buffer = new(editorConfig.EndOfLine ?? options.LineEnding);
        return new TextFile(full, buffer, editorConfig.Charset ?? options.Encoding ?? FileEncoding.Utf8, options, editorConfig);
    }

    /**
    * <summary>
    * Saves the text to the file: makes the edits .editorconfig asks for (trailing whitespace,
    * the final line break) as one step that can be undone, checks the encoding can hold every
    * character, writes the file atomically on another thread, then marks the history saved
    * with the text written, even if editing went on meanwhile. One save runs at a time.
    * </summary>
    * <param name="overwrite">Whether to save over changes made on disk since the file was read or saved.</param>
    * <param name="evenReadOnly">Whether to replace the file when it is read-only, which it stays.</param>
    * <param name="cancellationToken">Stops waiting for an earlier save; a write under way finishes.</param>
    * <returns>A task that completes when the file is saved.</returns>
    * <exception cref="InvalidOperationException">The file has no path; save it with <see cref="SaveAsAsync"/>.</exception>
    * <exception cref="FileChangedOnDiskException">The file changed on disk and <paramref name="overwrite"/> is false.</exception>
    * <exception cref="UnencodableTextException">The encoding cannot hold a character; nothing was written.</exception>
    * <exception cref="UnauthorizedAccessException">The file is read-only, or its folder cannot be written.</exception>
    * <exception cref="IOException">The file cannot be written.</exception>
    */
    public Task SaveAsync(bool overwrite = false, bool evenReadOnly = false, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return Path is null
            ? throw new InvalidOperationException("The file has no path yet; save it with SaveAsAsync.")
            : SaveAsync(newPath: null, overwrite, evenReadOnly, cancellationToken);
    }

    /**
    * <summary>
    * Saves the text to another file, which becomes this file's path. The other file's
    * .editorconfig applies, and an existing file there is replaced: ask before calling.
    * </summary>
    * <param name="path">The new path.</param>
    * <param name="cancellationToken">Stops waiting for an earlier save; a write under way finishes.</param>
    * <returns>A task that completes when the file is saved.</returns>
    * <exception cref="UnencodableTextException">The encoding cannot hold a character; nothing was written.</exception>
    * <exception cref="UnauthorizedAccessException">The file is read-only, or its folder cannot be written.</exception>
    * <exception cref="IOException">The file cannot be written.</exception>
    */
    public Task SaveAsAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ObjectDisposedException.ThrowIf(_disposed, this);
        return SaveAsync(IOPath.GetFullPath(path), overwrite: true, evenReadOnly: false, cancellationToken);
    }

    /**
    * <summary>
    * Writes lines of the text to another file, which this one has nothing to do with after
    * that. They are written as they are, in this file's encoding and with its line endings;
    * when they are not all of the text, the last one ends with a line break too.
    * </summary>
    * <param name="path">The other file; one that is there is replaced: ask before calling.</param>
    * <param name="firstLine">The first line, from 0.</param>
    * <param name="lastLine">The last line.</param>
    * <param name="evenReadOnly">Whether to replace it when it is read-only.</param>
    * <returns>A task that completes when the file is written.</returns>
    * <exception cref="UnencodableTextException">The encoding cannot hold a character; nothing was written.</exception>
    * <exception cref="UnauthorizedAccessException">The other file is read-only, or its folder cannot be written.</exception>
    * <exception cref="IOException">The other file cannot be written.</exception>
    */
    public Task WriteCopyAsync(string path, int firstLine, int lastLine, bool evenReadOnly = false)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ObjectDisposedException.ThrowIf(_disposed, this);
        (TextSnapshot text, FileEncoding encoding, LineEnding lineEnding) = (Buffer.Current, Encoding, Buffer.LineEnding);
        return Task.Run(() =>
        {
            if (firstLine > 0 || lastLine < text.LineCount - 1)
            {
                int start = text.GetLineStart(firstLine);
                text = TextBuffer.FromText(text.GetText(start, text.GetLineStart(lastLine) + text.GetLineLength(lastLine) - start) + "\n").Current;
            }

            TextFileWriter.CheckEncodable(text, encoding);
            SafeFileWriter.Write(path, stream => TextFileWriter.Write(stream, text, encoding, lineEnding), evenReadOnly);
        });
    }

    /**
    * <summary>
    * Holds the file still while it is moved or deleted on disk: once a save under way ends,
    * the next ones wait, the file counts as busy, and it is not checked or reloaded until the
    * hold is disposed. A save that waited goes to the path the file has then.
    * </summary>
    * <param name="cancellationToken">Stops waiting for a save under way.</param>
    * <returns>The hold, which gives the file its new path.</returns>
    */
    public async Task<TextFileHold> HoldAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        await _saving.WaitAsync(cancellationToken);
        _heldInSync = Path is not null && _stamp is not null && FileStamp.Read(Path) == _stamp;
        return new TextFileHold(this);
    }

    /**
    * <summary>
    * Checks whether the file changed on disk since it was read or saved, and whether it is
    * read-only now. A save or a move under way is not a change.
    * </summary>
    * <returns>How it changed.</returns>
    */
    public DiskChange CheckDisk()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (Path is null || _stamp is null || IsBusy)
        {
            return DiskChange.None;
        }

        FileStamp? current = FileStamp.Read(Path);
        IsReadOnly = current is not null && SafeFileWriter.IsReadOnly(SafeFileWriter.ResolveTarget(Path));
        return current is null ? DiskChange.Deleted : current != _stamp ? DiskChange.Changed : DiskChange.None;
    }

    /**
    * <summary>
    * Reads the file again, as after it changed on disk: its encoding, line ending, and
    * .editorconfig are read again, and the text becomes the file's, as one edit that can be
    * undone (only the part between the common start and end is reported as changed), marked
    * saved in the same change of the history, so the text never counts as modified on the way.
    * </summary>
    * <exception cref="InvalidOperationException">The file has no path, or a save or a move is under way.</exception>
    * <exception cref="NotTextFileException">The file looks binary now.</exception>
    * <exception cref="IOException">The file cannot be read, or no longer exists.</exception>
    * <exception cref="UnauthorizedAccessException">The user may not read the file.</exception>
    */
    public void Reload()
    {
        Reload(encoding: null);
    }

    /**
    * <summary>
    * Reads the file again in an encoding the user chose, as Reopen with Encoding does, over
    * .editorconfig's charset and the settings; a byte order mark still decides, and bytes not
    * valid in the encoding are read in the fallback one, with a warning. Otherwise as
    * <see cref="Reload()"/>: one edit that can be undone, after which the file is saved.
    * </summary>
    * <param name="encoding">The encoding; null to find it as when the file was opened.</param>
    * <exception cref="InvalidOperationException">The file has no path, or a save or a move is under way.</exception>
    * <exception cref="NotTextFileException">The file looks binary now.</exception>
    * <exception cref="IOException">The file cannot be read, or no longer exists.</exception>
    * <exception cref="UnauthorizedAccessException">The user may not read the file.</exception>
    */
    public void Reload(FileEncoding? encoding)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        string path = Path ?? throw new InvalidOperationException("The file has no path, so there is nothing to reload.");
        if (IsBusy)
        {
            throw new InvalidOperationException("The file is being saved or moved; reload it after that.");
        }

        EditorConfigProperties editorConfig = Options.UseEditorConfig ? Files.EditorConfig.Resolve(path) : EditorConfigProperties.Empty;
        FileRead read = Read(path, Options, editorConfig, encoding);
        TextSnapshot incoming = read.Result.Buffer.Current;
        List<ChangeRange> ranges = ChangeRanges.Between(Buffer.Current, incoming);
        Buffer.LineEnding = read.Result.Buffer.LineEnding;
        Encoding = read.SaveEncoding;
        Loaded(read, editorConfig);

        // One step that ends saved, so the text never counts as modified on the way
        History.RecordSaved(() =>
        {
            if (ranges.Count > 0)
            {
                Buffer.Restore(incoming, [.. ranges.Select(range => new RestoreRange(range.OldStart, range.OldEnd, range.NewStart, range.NewEnd))]);
            }
        });
    }

    /**
    * <summary>
    * Changes the line ending the next save writes. The text then differs from the file, so
    * it counts as modified until it is saved, even after undoing back to the last save; the
    * change itself is not a step of the history.
    * </summary>
    * <param name="lineEnding">The line ending.</param>
    * <returns>False when the file already has that line ending.</returns>
    */
    public bool ChangeLineEnding(LineEnding lineEnding)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (Buffer.LineEnding == lineEnding)
        {
            return false;
        }

        Buffer.LineEnding = lineEnding;
        History.ClearSavePoint();
        return true;
    }

    /**
    * <summary>
    * Keeps the text after the file changed on disk, instead of reloading it: the file as it
    * is now becomes what the next save checks against, so that save overwrites it without
    * <see cref="FileChangedOnDiskException"/>, and the text counts as modified until then,
    * because it is not what the file holds. A change on disk after this is noticed again.
    * </summary>
    * <exception cref="InvalidOperationException">The file has no path.</exception>
    */
    public void KeepChanges()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        string path = Path ?? throw new InvalidOperationException("The file has no path, so it has nothing on disk to keep changes over.");
        _stamp = FileStamp.Read(path);
        History.ClearSavePoint();
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            History.Dispose();
            _saving.Dispose();
        }
    }

    /**
    * <summary>
    * Takes the path the file was moved to while held (<see cref="TextFileHold.MoveTo"/>).
    * </summary>
    * <param name="path">The new full path.</param>
    */
    internal void Moved(string path)
    {
        Path = IOPath.GetFullPath(path);
        EditorConfig = Options.UseEditorConfig ? Files.EditorConfig.Resolve(Path) : EditorConfigProperties.Empty;

        // Another file system can keep times less exactly, which is not a change of the file
        if (_heldInSync)
        {
            _stamp = FileStamp.Read(Path) ?? _stamp;
        }
    }

    /**
    * <summary>
    * Lets the saves that waited go on as a hold ends (<see cref="TextFileHold.Dispose"/>).
    * </summary>
    */
    internal void EndHold()
    {
        if (!_disposed)
        {
            _saving.Release();
        }
    }

    /**
    * <summary>
    * Reads a file into a new buffer, with the encoding and line ending its .editorconfig gives.
    * </summary>
    * <param name="path">The file's full path.</param>
    * <param name="options">How files are opened.</param>
    * <param name="editorConfig">The file's .editorconfig properties.</param>
    * <param name="chosen">An encoding the user chose, over .editorconfig's charset and the options'; null for none.</param>
    * <returns>What was read.</returns>
    * <exception cref="IOException">The file is a pipe, a socket, or a device, or cannot be read.</exception>
    */
    private static FileRead Read(string path, TextFileOptions options, EditorConfigProperties editorConfig, FileEncoding? chosen = null)
    {
        // Opening a pipe waits for a program to write to it, which would stop the editor
        if (SpecialFiles.IsSpecial(path))
        {
            throw new IOException("It is a pipe, a socket, or a device, not a file with text.");
        }

        // The stamp is taken first, so a write while reading shows as a change afterwards
        FileStamp stamp = FileStamp.Read(path) ?? throw new FileNotFoundException($"{path} does not exist.", path);
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        TextFileReadResult result = TextFileReader.Read(stream, new TextFileReadOptions
        {
            Encoding = chosen ?? editorConfig.Charset ?? options.Encoding,
            FallbackEncoding = options.FallbackEncoding,
            FallbackLineEnding = options.LineEnding,
            AllowBinary = options.AllowBinary,
        });

        // .editorconfig's line ending and charset are what saving writes; a file read in the
        // fallback encoding keeps it, as its bytes are not valid in the charset
        if (editorConfig.EndOfLine is { } lineEnding)
        {
            result.Buffer.LineEnding = lineEnding;
        }

        FileEncoding saveEncoding = result.UsedFallbackEncoding || chosen is not null ? result.Encoding : editorConfig.Charset ?? result.Encoding;
        return new FileRead(result, saveEncoding, stamp, stream.Length, DetectedIndentation.Detect(result.Buffer.Current));
    }

    /**
    * <summary>
    * Takes in what reading the file found.
    * </summary>
    * <param name="read">What was read.</param>
    * <param name="editorConfig">The file's .editorconfig properties.</param>
    */
    private void Loaded(FileRead read, EditorConfigProperties editorConfig)
    {
        _stamp = read.Stamp;
        EditorConfig = editorConfig;
        IsLarge = read.Length >= Options.LargeFileSize;
        Indentation = read.Indentation;
        IsReadOnly = SafeFileWriter.IsReadOnly(SafeFileWriter.ResolveTarget(Path!));
        List<string> warnings = [];
        TextFileReadResult result = read.Result;
        if (result.UsedFallbackEncoding)
        {
            string reason = result.LooksBinary ? "looks binary" : $"is not valid {result.InvalidEncoding?.DisplayName ?? "text"}";
            warnings.Add($"{DisplayName} {reason}, so it was opened as {result.Encoding.DisplayName}, which keeps every byte as it is.");
        }

        if (result.Buffer.MixedLineEndings)
        {
            warnings.Add($"{DisplayName} has mixed line endings; saving writes them all as {Describe(read.Result.Buffer.LineEnding)}.");
        }

        Warnings = warnings;
    }

    /**
    * <summary>
    * Saves the text to the file's path, or to a new one.
    * </summary>
    * <param name="newPath">The new full path, whose .editorconfig then applies; null for the file's own.</param>
    * <param name="overwrite">Whether to save over changes made on disk.</param>
    * <param name="evenReadOnly">Whether to replace the file when it is read-only.</param>
    * <param name="cancellationToken">Stops waiting for an earlier save.</param>
    * <returns>A task that completes when the file is saved.</returns>
    */
    private async Task SaveAsync(string? newPath, bool overwrite, bool evenReadOnly, CancellationToken cancellationToken)
    {
        await _saving.WaitAsync(cancellationToken);
        try
        {
            // Read now: the file may have moved while the save waited
            string path = newPath ?? Path!;
            bool moving = newPath is not null;
            EditorConfigProperties editorConfig = !moving ? EditorConfig : Options.UseEditorConfig ? Files.EditorConfig.Resolve(path) : EditorConfigProperties.Empty;
            FileEncoding encoding = moving ? editorConfig.Charset ?? Encoding : Encoding;
            LineEnding lineEnding = moving ? editorConfig.EndOfLine ?? Buffer.LineEnding : Buffer.LineEnding;
            if (!overwrite && FileStamp.Read(path) is { } current && current != _stamp)
            {
                throw new FileChangedOnDiskException($"{DisplayName} changed on disk since it was opened or saved; reload it, or save again to overwrite the changes.");
            }

            // .editorconfig wins over the options, even when it says false
            List<TextEdit> edits = SaveEdits.Get(Buffer.Current, editorConfig.TrimTrailingWhitespace ?? Options.TrimTrailingWhitespace, editorConfig.InsertFinalNewline ?? Options.InsertFinalNewline);
            if (edits.Count > 0)
            {
                using UndoTransaction cleanUp = History.Begin();
                Buffer.Edit(edits);
            }

            // Checking and writing read the whole text, so they run off the editor loop
            TextSnapshot snapshot = Buffer.Current;
            FileStamp? stamp = await Task.Run(
                () =>
                {
                    TextFileWriter.CheckEncodable(snapshot, encoding);
                    SafeFileWriter.Write(path, stream => TextFileWriter.Write(stream, snapshot, encoding, lineEnding), evenReadOnly);
                    return FileStamp.Read(path);
                },
                CancellationToken.None);

            History.MarkSaved(snapshot);
            _stamp = stamp;
            Path = path;
            EditorConfig = editorConfig;
            Encoding = encoding;
            Buffer.LineEnding = lineEnding;
            IsReadOnly = evenReadOnly && SafeFileWriter.IsReadOnly(SafeFileWriter.ResolveTarget(path));
        }
        finally
        {
            _saving.Release();
        }
    }

    /**
    * <summary>
    * Names a line ending for messages.
    * </summary>
    * <param name="lineEnding">The line ending.</param>
    * <returns>LF, CRLF, or CR.</returns>
    */
    private static string Describe(LineEnding lineEnding)
    {
        return lineEnding switch
        {
            LineEnding.CrLf => "CRLF",
            LineEnding.Cr => "CR",
            _ => "LF",
        };
    }

    /**
    * <summary>
    * What reading a file found.
    * </summary>
    * <param name="Result">The text and how it was stored.</param>
    * <param name="SaveEncoding">The encoding saving writes.</param>
    * <param name="Stamp">The file's stamp from before it was read.</param>
    * <param name="Length">Its length in bytes.</param>
    * <param name="Indentation">How its text is indented.</param>
    */
    private sealed record FileRead(TextFileReadResult Result, FileEncoding SaveEncoding, FileStamp Stamp, long Length, DetectedIndentation? Indentation);
}

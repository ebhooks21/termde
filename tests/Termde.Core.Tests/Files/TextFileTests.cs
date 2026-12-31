/**
* TextFileTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for open files: opening and saving back byte for byte, warnings, binary
* and large files, .editorconfig on open and save, the save options where it does not say,
* the indentation found on reading, saving while editing goes on, changes made on disk,
* reloading as an edit that can be undone, reopening in an encoding chosen, changing the
* line ending, read-only files, pipes and devices refused, characters the encoding cannot
* hold, new files, and saving under another name.
*/

using System.Diagnostics;
using System.Text;
using Termde.Core.Files;
using Termde.Core.Text;
using Termde.Sdk.Text;

namespace Termde.Core.Tests.Files;

/**
* <summary>
* Tests for <see cref="TextFile"/>.
* </summary>
*/
public sealed class TextFileTests : IDisposable
{
    /** <summary>A folder for the test's files, with an .editorconfig marked root so none above it applies.</summary> */
    private readonly string _folder = Directory.CreateTempSubdirectory("termde-file-").FullName;

    /** <summary>Options that read the test's .editorconfig, with LF for new files on every system.</summary> */
    private readonly TextFileOptions _options = new() { LineEnding = LineEnding.Lf };

    /**
    * <summary>
    * Creates the test's folder.
    * </summary>
    */
    public TextFileTests()
    {
        WriteText(".editorconfig", "root = true\n");
    }

    /**
    * <summary>
    * A file opens in its encoding and line ending, and saves back byte for byte after edits
    * that were undone.
    * </summary>
    */
    [Fact]
    public async Task FilesSaveBackByteForByte()
    {
        byte[] bytes = [0xEF, 0xBB, 0xBF, .. "café\r\nline two\r\n"u8];
        string path = WriteBytes("a.txt", bytes);
        using TextFile file = TextFile.Open(path, _options);

        Assert.Equal(FileEncoding.Utf8Bom, file.Encoding);
        Assert.Equal(LineEnding.CrLf, file.Buffer.LineEnding);
        Assert.Equal("café\nline two\n", file.Buffer.Current.GetText());
        Assert.Empty(file.Warnings);
        Assert.False(file.IsModified);
        Assert.False(file.IsReadOnly);
        Assert.False(file.IsLarge);

        file.Buffer.Insert(0, "x");
        Assert.True(file.IsModified);
        file.History.Undo();
        await file.SaveAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(bytes, File.ReadAllBytes(path));
        Assert.False(file.IsModified);
    }

    /**
    * <summary>
    * A file that is not valid UTF-8 opens in the fallback encoding with a warning, and saves
    * back byte for byte; mixed line endings are warned about too.
    * </summary>
    */
    [Fact]
    public async Task FilesThatAreNotUtf8OpenWithWarnings()
    {
        byte[] bytes = [.. "na"u8, 0xEF, 0x76, .. "e\r\nmostly\r\nmixed\n"u8];
        string path = WriteBytes("a.txt", bytes);
        using TextFile file = TextFile.Open(path, _options);

        Assert.Equal(FileEncoding.Windows1252, file.Encoding);
        Assert.Equal(
            ["a.txt is not valid UTF-8, so it was opened as Windows-1252, which keeps every byte as it is.", "a.txt has mixed line endings; saving writes them all as CRLF."],
            file.Warnings);

        await file.SaveAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal([.. "na"u8, 0xEF, 0x76, .. "e\r\nmostly\r\nmixed\r\n"u8], File.ReadAllBytes(path));
    }

    /**
    * <summary>
    * Binary files are refused unless allowed, and missing files are not found.
    * </summary>
    */
    [Fact]
    public void BinaryFilesAreRefused()
    {
        string path = WriteBytes("a.bin", [0x7F, (byte)'E', (byte)'L', (byte)'F', 0x02, 0x00, 0x00, 0x01, 0xFF]);

        Assert.Throws<NotTextFileException>(() => TextFile.Open(path, _options));
        using TextFile file = TextFile.Open(path, _options with { AllowBinary = true });
        Assert.Equal(["a.bin looks binary, so it was opened as Windows-1252, which keeps every byte as it is."], file.Warnings);
        Assert.Throws<FileNotFoundException>(() => TextFile.Open(Path.Combine(_folder, "missing.txt"), _options));
    }

    /**
    * <summary>
    * A pipe, or a link to one, is refused at once rather than waited for until a program
    * writes to it, which would freeze the editor; so is a device, and saving over a pipe.
    * </summary>
    */
    [Fact]
    public async Task PipesAndDevicesAreRefused()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "File types are read on Linux.");
        CancellationToken cancel = TestContext.Current.CancellationToken;
        string pipe = Path.Combine(_folder, "pipe");
        using (Process mkfifo = Process.Start("mkfifo", [pipe]))
        {
            await mkfifo.WaitForExitAsync(cancel);
        }

        string link = Path.Combine(_folder, "link");
        File.CreateSymbolicLink(link, pipe);

        foreach (string path in new[] { pipe, link, "/dev/zero" })
        {
            IOException refused = await Assert.ThrowsAsync<IOException>(() => Task.Run(() => TextFile.Open(path, _options), cancel).WaitAsync(TimeSpan.FromSeconds(30), cancel));
            Assert.Equal("It is a pipe, a socket, or a device, not a file with text.", refused.Message);
        }

        using TextFile file = TextFile.Open(WriteText("a.txt", "a"), _options);
        await Assert.ThrowsAsync<IOException>(() => file.SaveAsAsync(pipe, cancel).WaitAsync(TimeSpan.FromSeconds(30), cancel));
        Assert.Equal("a.txt", file.DisplayName);
    }

    /**
    * <summary>
    * A file at least the large-file size opens in large-file mode.
    * </summary>
    */
    [Fact]
    public void LargeFilesAreMarked()
    {
        string path = WriteText("a.txt", "0123456789");

        using TextFile small = TextFile.Open(path, _options with { LargeFileSize = 11 });
        using TextFile large = TextFile.Open(path, _options with { LargeFileSize = 10 });

        Assert.False(small.IsLarge);
        Assert.True(large.IsLarge);
    }

    /**
    * <summary>
    * .editorconfig's charset and line ending decide how the file saves, and saving trims
    * trailing whitespace and adds the final line break as one step that can be undone.
    * </summary>
    */
    [Fact]
    public async Task EditorConfigAppliesOnSave()
    {
        WriteText("sub/.editorconfig", "[*.txt]\ncharset = utf-8-bom\nend_of_line = crlf\ntrim_trailing_whitespace = true\ninsert_final_newline = true\nindent_style = tab\n");
        string path = WriteText("sub/a.txt", "one  \ntwo\t");
        using TextFile file = TextFile.Open(path, _options);

        Assert.Equal(FileEncoding.Utf8Bom, file.Encoding);
        Assert.Equal(LineEnding.CrLf, file.Buffer.LineEnding);
        Assert.Equal(IndentStyle.Tab, file.EditorConfig.IndentStyle);
        await file.SaveAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal([0xEF, 0xBB, 0xBF, .. "one\r\ntwo\r\n"u8], File.ReadAllBytes(path));
        Assert.False(file.IsModified);
        file.History.Undo();
        Assert.Equal("one  \ntwo\t", file.Buffer.Current.GetText());
        Assert.True(file.IsModified);
    }

    /**
    * <summary>
    * The options trim trailing whitespace and add the final line break where .editorconfig
    * does not say, its false winning over them, and a change of the options applies from
    * the next save.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task TheOptionsCleanUpWhereEditorConfigDoesNotSay()
    {
        WriteText("sub/.editorconfig", "[keep.txt]\ntrim_trailing_whitespace = false\ninsert_final_newline = false\n");
        string path = WriteText("sub/a.txt", "one  \ntwo");
        string kept = WriteText("sub/keep.txt", "one  \ntwo");
        using TextFile file = TextFile.Open(path, _options);
        using TextFile keep = TextFile.Open(kept, _options with { TrimTrailingWhitespace = true, InsertFinalNewline = true });

        await file.SaveAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("one  \ntwo"u8.ToArray(), File.ReadAllBytes(path));
        file.Options = file.Options with { TrimTrailingWhitespace = true, InsertFinalNewline = true };
        await file.SaveAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("one\ntwo\n"u8.ToArray(), File.ReadAllBytes(path));

        await keep.SaveAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("one  \ntwo"u8.ToArray(), File.ReadAllBytes(kept));
    }

    /**
    * <summary>
    * Reading a file finds how its text is indented, again when it is reloaded; a new file
    * has no indentation to find.
    * </summary>
    */
    [Fact]
    public void ReadingAFileFindsItsIndentation()
    {
        string path = WriteText("indented.txt", "a\n\tb\n");
        using TextFile file = TextFile.Open(path, _options);
        Assert.Equal(new DetectedIndentation(IndentStyle.Tab, null), file.Indentation);

        File.WriteAllText(path, "a\n  b\n");
        file.Reload();
        Assert.Equal(new DetectedIndentation(IndentStyle.Space, 2), file.Indentation);

        using TextFile created = TextFile.CreateNew(null, _options);
        Assert.Null(created.Indentation);
    }

    /**
    * <summary>
    * With .editorconfig turned off, files open and save as they are.
    * </summary>
    */
    [Fact]
    public async Task EditorConfigCanBeTurnedOff()
    {
        WriteText("sub/.editorconfig", "[*]\nend_of_line = crlf\ntrim_trailing_whitespace = true\n");
        string path = WriteText("sub/a.txt", "one  \n");
        using TextFile file = TextFile.Open(path, _options with { UseEditorConfig = false });

        await file.SaveAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Empty(file.EditorConfig.Values);
        Assert.Equal("one  \n"u8.ToArray(), File.ReadAllBytes(path));
    }

    /**
    * <summary>
    * Editing that goes on while a save writes the file is not saved, so the file stays
    * modified; the history is marked with the text written.
    * </summary>
    */
    [Fact]
    public void EditsDuringASaveStayModified()
    {
        string path = WriteText("a.txt", "abc");
        using TextFile file = TextFile.Open(path, _options);
        file.Buffer.Insert(3, "d");
        TestLoop loop = new();

        Task save = loop.Run(() =>
        {
            Task saving = file.SaveAsync(cancellationToken: TestContext.Current.CancellationToken);
            file.Buffer.Insert(4, "e");
            return saving;
        });

        Assert.Equal("abcd", File.ReadAllText(path));
        Assert.True(save.IsCompletedSuccessfully);
        Assert.True(file.IsModified);
        file.History.Undo();
        Assert.Equal("abcd", file.Buffer.Current.GetText());
        Assert.False(file.IsModified);
    }

    /**
    * <summary>
    * A file changed on disk is noticed, and saving refuses to overwrite it unless asked.
    * </summary>
    */
    [Fact]
    public async Task ChangesOnDiskAreNotOverwritten()
    {
        string path = WriteText("a.txt", "mine");
        using TextFile file = TextFile.Open(path, _options);
        Assert.Equal(DiskChange.None, file.CheckDisk());

        File.WriteAllText(path, "someone else's");

        Assert.Equal(DiskChange.Changed, file.CheckDisk());
        FileChangedOnDiskException exception = await Assert.ThrowsAsync<FileChangedOnDiskException>(() => file.SaveAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("a.txt changed on disk since it was opened or saved; reload it, or save again to overwrite the changes.", exception.Message);
        Assert.Equal("someone else's", File.ReadAllText(path));

        await file.SaveAsync(overwrite: true, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("mine", File.ReadAllText(path));
        Assert.Equal(DiskChange.None, file.CheckDisk());
    }

    /**
    * <summary>
    * A file deleted on disk is noticed, and saving writes it again.
    * </summary>
    */
    [Fact]
    public async Task DeletedFilesAreSavedAgain()
    {
        string path = WriteText("a.txt", "keep me");
        using TextFile file = TextFile.Open(path, _options);

        File.Delete(path);

        Assert.Equal(DiskChange.Deleted, file.CheckDisk());
        await file.SaveAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("keep me", File.ReadAllText(path));
    }

    /**
    * <summary>
    * Reloading takes the file's text as one edit that reports only what differs, marks the
    * file saved in the same change of its history, so it never counts as modified on the way,
    * and can be undone.
    * </summary>
    */
    [Fact]
    public void ReloadingIsAnEditThatCanBeUndone()
    {
        string path = WriteText("a.txt", "one\ntwo\nthree\n");
        using TextFile file = TextFile.Open(path, _options);
        TextBuffer buffer = file.Buffer;
        List<TextChange> changes = [];
        buffer.Changed += (_, set) => changes.AddRange(set.Changes);
        List<bool> modified = [];
        file.History.Changed += (_, _) => modified.Add(file.IsModified);
        File.WriteAllText(path, "one\n2\nthree\n");

        file.Reload();

        Assert.Same(buffer, file.Buffer);
        Assert.Equal("one\n2\nthree\n", buffer.Current.GetText());
        TextChange change = Assert.Single(changes);
        Assert.Equal((4, "two", "2"), (change.Offset, change.RemovedText, change.InsertedText));
        Assert.Equal([false], modified);
        Assert.False(file.IsModified);
        Assert.Equal(DiskChange.None, file.CheckDisk());

        file.History.Undo();

        Assert.Equal("one\ntwo\nthree\n", buffer.Current.GetText());
        Assert.True(file.IsModified);
    }

    /**
    * <summary>
    * Reloading reads the encoding and line ending again, and changes nothing when the text is the same.
    * </summary>
    */
    [Fact]
    public void ReloadingReadsTheFormatAgain()
    {
        string path = WriteText("a.txt", "a\nb");
        using TextFile file = TextFile.Open(path, _options);
        WriteBytes("a.txt", [0xFF, 0xFE, .. Encoding.Unicode.GetBytes("a\r\nb")]);

        file.Reload();

        Assert.Equal(FileEncoding.Utf16LE, file.Encoding);
        Assert.Equal(LineEnding.CrLf, file.Buffer.LineEnding);
        Assert.False(file.History.CanUndo);
        Assert.False(file.IsModified);
    }

    /**
    * <summary>
    * Reopening in an encoding the user chose reads the bytes in it, as an edit that can be
    * undone, and saving writes it; a byte order mark still decides, and reopening without
    * one finds the encoding again.
    * </summary>
    */
    [Fact]
    public void ReopeningReadsTheFileInTheEncodingChosen()
    {
        string path = WriteText("a.txt", "café");
        using TextFile file = TextFile.Open(path, _options);

        file.Reload(FileEncoding.Latin1);
        Assert.Equal(("cafÃ©", FileEncoding.Latin1, false), (file.Buffer.Current.GetText(), file.Encoding, file.IsModified));
        Assert.NotNull(file.History.Undo());
        Assert.Equal("café", file.Buffer.Current.GetText());

        file.Reload(encoding: null);
        Assert.Equal(("café", FileEncoding.Utf8), (file.Buffer.Current.GetText(), file.Encoding));

        WriteBytes("a.txt", [0xEF, 0xBB, 0xBF, .. "café"u8]);
        file.Reload(FileEncoding.Latin1);
        Assert.Equal(("café", FileEncoding.Utf8Bom), (file.Buffer.Current.GetText(), file.Encoding));
    }

    /**
    * <summary>
    * Changing the line ending leaves the file modified, even after undoing back to the save,
    * until a save writes it.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task ChangingTheLineEndingIsSavedNext()
    {
        string path = WriteText("a.txt", "a\nb");
        using TextFile file = TextFile.Open(path, _options);

        Assert.True(file.ChangeLineEnding(LineEnding.CrLf));
        Assert.False(file.ChangeLineEnding(LineEnding.CrLf));
        Assert.True(file.IsModified);
        file.Buffer.Insert(0, "x");
        file.History.Undo();
        Assert.True(file.IsModified);

        await file.SaveAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("a\r\nb"u8.ToArray(), File.ReadAllBytes(path));
        Assert.False(file.IsModified);
    }

    /**
    * <summary>
    * Keeping the text over a change on disk leaves the file modified, lets the next save
    * overwrite the change without asking, and notices the next change.
    * </summary>
    */
    [Fact]
    public async Task KeptChangesOverwriteTheDisk()
    {
        string path = WriteText("a.txt", "mine");
        using TextFile file = TextFile.Open(path, _options);
        file.Buffer.Insert(4, "!");
        File.WriteAllText(path, "someone else's");

        file.KeepChanges();

        Assert.Equal(DiskChange.None, file.CheckDisk());
        Assert.True(file.IsModified);
        file.History.Undo();
        Assert.True(file.IsModified);
        File.WriteAllText(path, "a third version");
        Assert.Equal(DiskChange.Changed, file.CheckDisk());
        file.KeepChanges();
        await file.SaveAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("mine", File.ReadAllText(path));
        Assert.False(file.IsModified);
        using TextFile untitled = TextFile.CreateNew(null, _options);
        Assert.Throws<InvalidOperationException>(untitled.KeepChanges);
    }

    /**
    * <summary>
    * A save under way shows, and reloading waits for it to end.
    * </summary>
    */
    [Fact]
    public void SavesUnderWayShow()
    {
        string path = WriteText("a.txt", "abc");
        using TextFile file = TextFile.Open(path, _options);
        TestLoop loop = new();

        loop.Run(() =>
        {
            // A write that ends before the save waits for it leaves nothing under way to see, so another is started
            Task saving = file.SaveAsync(cancellationToken: TestContext.Current.CancellationToken);
            for (int attempt = 0; attempt < 1000 && saving.IsCompleted; attempt++)
            {
                saving = file.SaveAsync(cancellationToken: TestContext.Current.CancellationToken);
            }

            Assert.True(file.IsBusy);
            Assert.Throws<InvalidOperationException>(file.Reload);
            Assert.Equal(DiskChange.None, file.CheckDisk());
            return saving;
        });

        Assert.False(file.IsBusy);
    }

    /**
    * <summary>
    * A read-only file is marked so, and saving it is refused.
    * </summary>
    */
    [Fact]
    public async Task ReadOnlyFilesAreNotSaved()
    {
        string path = WriteText("a.txt", "locked");
        SafeFileWriterTests.MakeReadOnly(path);
        using TextFile file = TextFile.Open(path, _options);
        Assert.SkipUnless(file.IsReadOnly, "The user can write any file, as root can.");
        file.Buffer.Insert(0, "un");

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => file.SaveAsync(cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal("locked", File.ReadAllText(path));
        Assert.True(file.IsModified);
    }

    /**
    * <summary>
    * Text the encoding cannot hold is not saved, and the file keeps its contents.
    * </summary>
    */
    [Fact]
    public async Task UnencodableTextIsNotSaved()
    {
        string path = WriteText("a.txt", "price");
        using TextFile file = TextFile.Open(path, _options);
        file.Encoding = FileEncoding.Latin1;
        file.Buffer.Insert(5, " €5");

        UnencodableTextException exception = await Assert.ThrowsAsync<UnencodableTextException>(() => file.SaveAsync(cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal(6, exception.Offset);
        Assert.Equal("price", File.ReadAllText(path));
        Assert.True(file.IsModified);
    }

    /**
    * <summary>
    * An untitled file saves only under a name, in the encoding and line ending of new files,
    * and that name's .editorconfig applies.
    * </summary>
    */
    [Fact]
    public async Task UntitledFilesSaveUnderAName()
    {
        WriteText("crlf/.editorconfig", "[*]\nend_of_line = crlf\n");
        using TextFile file = TextFile.CreateNew(null, _options with { Encoding = FileEncoding.Utf16BE });
        file.Buffer.Insert(0, "a\nb");

        Assert.Null(file.Path);
        Assert.Equal("Untitled", file.DisplayName);
        Assert.True(file.IsModified);
        await Assert.ThrowsAsync<InvalidOperationException>(() => file.SaveAsync(cancellationToken: TestContext.Current.CancellationToken));

        string path = Path.Combine(_folder, "crlf", "new.txt");
        await file.SaveAsAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(path, file.Path);
        Assert.Equal("new.txt", file.DisplayName);
        Assert.False(file.IsModified);
        Assert.Equal(LineEnding.CrLf, file.Buffer.LineEnding);
        Assert.Equal([0xFE, 0xFF, .. Encoding.BigEndianUnicode.GetBytes("a\r\nb")], File.ReadAllBytes(path));
    }

    /**
    * <summary>
    * A new file named for a path takes that path's .editorconfig, and is not saved over a
    * file someone else created there meanwhile.
    * </summary>
    */
    [Fact]
    public async Task NewFilesDoNotOverwriteFilesCreatedSince()
    {
        WriteText("latin/.editorconfig", "[*]\ncharset = latin1\nend_of_line = cr\n");
        string path = Path.Combine(_folder, "latin", "new.txt");
        using TextFile file = TextFile.CreateNew(path, _options);
        file.Buffer.Insert(0, "é\n");

        Assert.Equal(FileEncoding.Latin1, file.Encoding);
        Assert.Equal(LineEnding.Cr, file.Buffer.LineEnding);
        await file.SaveAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal([0xE9, 0x0D], File.ReadAllBytes(path));

        using TextFile other = TextFile.CreateNew(Path.Combine(_folder, "other.txt"), _options);
        WriteText("other.txt", "theirs");
        await Assert.ThrowsAsync<FileChangedOnDiskException>(() => other.SaveAsync(cancellationToken: TestContext.Current.CancellationToken));
    }

    /**
    * <summary>
    * A disposed file cannot be saved.
    * </summary>
    */
    [Fact]
    public async Task DisposedFilesCannotBeSaved()
    {
        TextFile file = TextFile.CreateNew(Path.Combine(_folder, "a.txt"), _options);
        file.Dispose();
        file.Dispose();

        await Assert.ThrowsAsync<ObjectDisposedException>(() => file.SaveAsync(cancellationToken: TestContext.Current.CancellationToken));
    }

    /**
    * <summary>
    * Removes the test's files.
    * </summary>
    */
    public void Dispose()
    {
        foreach (string file in Directory.EnumerateFiles(_folder, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(_folder, recursive: true);
    }

    /**
    * <summary>
    * Writes text to a file under the test's folder.
    * </summary>
    * <param name="path">The file, relative to the folder.</param>
    * <param name="text">Its text, in UTF-8.</param>
    * <returns>The file's full path.</returns>
    */
    private string WriteText(string path, string text)
    {
        return WriteBytes(path, Encoding.UTF8.GetBytes(text));
    }

    /**
    * <summary>
    * Writes bytes to a file under the test's folder.
    * </summary>
    * <param name="path">The file, relative to the folder.</param>
    * <param name="bytes">Its bytes.</param>
    * <returns>The file's full path.</returns>
    */
    private string WriteBytes(string path, byte[] bytes)
    {
        string file = Path.Combine(_folder, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, bytes);
        return file;
    }

    /**
    * <summary>
    * A single-threaded context, as the editor loop is: work posted to it runs on the test's
    * thread, so continuations after a save's write never race the test's edits.
    * </summary>
    */
    private sealed class TestLoop : SynchronizationContext
    {
        /** <summary>The work posted and not yet run.</summary> */
        private readonly Queue<(SendOrPostCallback Callback, object? State)> _posted = [];

        /** <inheritdoc/> */
        public override void Post(SendOrPostCallback d, object? state)
        {
            lock (_posted)
            {
                _posted.Enqueue((d, state));
                Monitor.Pulse(_posted);
            }
        }

        /**
        * <summary>
        * Starts work on this context and runs what it posts until its task completes.
        * </summary>
        * <param name="start">Starts the work.</param>
        * <returns>The work's task, completed.</returns>
        */
        public Task Run(Func<Task> start)
        {
            SynchronizationContext? previous = Current;
            SetSynchronizationContext(this);
            try
            {
                Task task = start();
                while (!task.IsCompleted)
                {
                    (SendOrPostCallback Callback, object? State) work;
                    lock (_posted)
                    {
                        while (_posted.Count == 0)
                        {
                            Monitor.Wait(_posted);
                        }

                        work = _posted.Dequeue();
                    }

                    work.Callback(work.State);
                }

                return task;
            }
            finally
            {
                SetSynchronizationContext(previous);
            }
        }
    }
}

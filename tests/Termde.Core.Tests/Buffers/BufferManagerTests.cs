/**
* BufferManagerTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the buffer manager: numbers that are never reused, most-recently-used
* order, untitled names, opening files (again, through links, new, folders, binary, with
* warnings), unsaved-changes queries and closing, the modified flag, the undo limit setting,
* saving and saving under another name (with the save settings in effect), files changed or
* deleted on disk, found by checks, by the terminal regaining focus, and by the file watcher,
* files and folders moved or deleted by termde, which their buffers follow or close with, and
* changes to a file's properties (read-only, encoding, line ending, by the disk or by
* the user, and reopening in an encoding), and file types, detected as a buffer's path and
* text change, or chosen.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Termde.Core.Buffers;
using Termde.Core.Configuration;
using Termde.Core.Events;
using Termde.Core.Files;
using Termde.Core.FileTypes;
using Termde.Core.Notifications;
using Termde.Core.Tests.Files;
using Termde.Sdk.Configuration;
using Termde.Sdk.FileTypes;
using Termde.Sdk.Input;
using Termde.Sdk.Notifications;
using Termde.Sdk.Text;
using Termde.Sdk.Threading;

namespace Termde.Core.Tests.Buffers;

/**
* <summary>
* Tests for <see cref="BufferManager"/>.
* </summary>
*/
public sealed class BufferManagerTests : IDisposable
{
    /** <summary>A folder for the test's files, with an .editorconfig marked root so none above it applies.</summary> */
    private readonly string _folder = Directory.CreateTempSubdirectory("termde-buffers-").FullName;

    /** <summary>The event bus.</summary> */
    private readonly EventBus _events = new(NullLogger<EventBus>.Instance);

    /** <summary>The settings, with the file and buffer settings registered.</summary> */
    private readonly Settings _settings = new();

    /** <summary>The loop, run by the test.</summary> */
    private readonly ManualLoop _loop = new();

    /** <summary>The notifications posted.</summary> */
    private readonly NotificationService _notifications;

    /** <summary>The manager.</summary> */
    private readonly BufferManager _manager;

    /** <summary>The changes the manager reported, as "id kind".</summary> */
    private readonly List<string> _changes = [];

    /**
    * <summary>
    * Creates the manager over the test's folder, with time that only the test moves.
    * </summary>
    */
    public BufferManagerTests()
    {
        File.WriteAllText(Path.Combine(_folder, ".editorconfig"), "root = true\n");
        foreach (SettingDefinition setting in new FileSettings().GetSettings().Concat(new BufferSettings().GetSettings()))
        {
            _settings.Register(setting);
        }

        _notifications = new NotificationService(_events, TimeProvider.System, NullLogger<NotificationService>.Instance);
        _manager = Create(new FakeTimeProvider());
    }

    /**
    * <summary>
    * Buffers are numbered from 1 in the order they open, and numbers are never reused.
    * </summary>
    */
    [Fact]
    public void NumbersAreNeverReused()
    {
        EditorBuffer a = _manager.Open(Write("a.txt", "a"));
        EditorBuffer b = _manager.CreateUntitled();
        EditorBuffer c = _manager.Open(Write("c.txt", "c"));

        _manager.Close(b);
        EditorBuffer d = _manager.CreateUntitled();

        Assert.Equal([1, 2, 3, 4], new[] { a, b, c, d }.Select(buffer => buffer.Id));
        Assert.Equal([a, c, d], _manager.Buffers);
        Assert.True(_manager.TryGet(3, out EditorBuffer? found));
        Assert.Same(c, found);
        Assert.False(_manager.TryGet(2, out _));
        Assert.True(b.IsClosed);
        Assert.Equal("3 c.txt", c.ToString());
    }

    /**
    * <summary>
    * Opening, creating, and activating make a buffer the most recently used.
    * </summary>
    */
    [Fact]
    public void RecentlyUsedComesFirst()
    {
        EditorBuffer a = _manager.Open(Write("a.txt", "a"));
        EditorBuffer b = _manager.Open(Write("b.txt", "b"));
        EditorBuffer c = _manager.CreateUntitled();
        Assert.Equal([c, b, a], _manager.RecentlyUsed);
        _changes.Clear();

        _manager.Activate(a);
        _manager.Activate(a);

        Assert.Equal([a, c, b], _manager.RecentlyUsed);
        Assert.Equal(["1 Activated"], _changes);
        Assert.Same(b, _manager.Open(b.Path!));
        Assert.Equal([b, a, c], _manager.RecentlyUsed);
        _manager.Close(b);
        Assert.Equal([a, c], _manager.RecentlyUsed);
    }

    /**
    * <summary>
    * Untitled buffers take the lowest number no open untitled buffer has.
    * </summary>
    */
    [Fact]
    public void UntitledBuffersAreNumbered()
    {
        EditorBuffer first = _manager.CreateUntitled();
        EditorBuffer second = _manager.CreateUntitled();
        _manager.Close(first);
        EditorBuffer third = _manager.CreateUntitled();

        Assert.Equal(["Untitled-2", "Untitled-1"], new[] { second, third }.Select(buffer => buffer.Name));
        Assert.True(third.IsUntitled);
        Assert.Null(third.Path);
        Assert.False(third.IsModified);
    }

    /**
    * <summary>
    * A file open already, also through a symbolic link, opens as the same buffer.
    * </summary>
    */
    [Fact]
    public void FilesOpenOnce()
    {
        string path = Write("a.txt", "a");
        EditorBuffer buffer = _manager.Open(path);

        Assert.Same(buffer, _manager.Open(Path.Combine(_folder, ".", "a.txt")));
        Assert.Same(buffer, _manager.Find(path));
        Assert.Null(_manager.Find(Path.Combine(_folder, "b.txt")));
        if (!OperatingSystem.IsWindows())
        {
            string link = Path.Combine(_folder, "link.txt");
            File.CreateSymbolicLink(link, path);
            Assert.Same(buffer, _manager.Open(link));
        }

        Assert.Single(_manager.Buffers);
    }

    /**
    * <summary>
    * A file that does not exist opens empty, and saving creates it; a folder is refused.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task MissingFilesOpenEmpty()
    {
        string path = Path.Combine(_folder, "new.txt");
        EditorBuffer buffer = _manager.Open(path);

        Assert.Equal(string.Empty, buffer.Text.Current.GetText());
        Assert.False(buffer.IsModified);
        buffer.Text.Insert(0, "hello");
        await _manager.SaveAsync(buffer, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("hello", File.ReadAllText(path));
        Assert.Throws<IOException>(() => _manager.Open(_folder));
    }

    /**
    * <summary>
    * A binary file opens only when allowed, and a file's warnings are posted as notifications.
    * </summary>
    */
    [Fact]
    public void BinaryFilesAndWarnings()
    {
        string binary = Path.Combine(_folder, "a.bin");
        File.WriteAllBytes(binary, [0x01, 0x00, 0x02, 0x00, 0x00, 0x03]);

        Assert.Throws<NotTextFileException>(() => _manager.Open(binary));
        Assert.Empty(_manager.Buffers);
        _manager.Open(binary, allowBinary: true);
        _manager.Open(Write("mixed.txt", "a\r\nb\r\nc\n"));

        Assert.Equal(
            ["a.bin looks binary, so it was opened as Windows-1252, which keeps every byte as it is.", "mixed.txt has mixed line endings; saving writes them all as CRLF."],
            _notifications.Recent.Select(notification => notification.Message));
        Assert.All(_notifications.Recent, notification => Assert.Equal(NotificationSeverity.Warning, notification.Severity));
        Assert.Equal(Path.Combine(_folder, "mixed.txt"), _notifications.Recent[^1].Source);
    }

    /**
    * <summary>
    * The unsaved-changes queries list modified buffers, and closing one needs discarding its changes.
    * </summary>
    */
    [Fact]
    public void UnsavedChangesAreKnown()
    {
        EditorBuffer a = _manager.Open(Write("a.txt", "a"));
        EditorBuffer b = _manager.CreateUntitled();
        EditorBuffer c = _manager.Open(Write("c.txt", "c"));
        Assert.False(_manager.HasUnsavedChanges);

        c.Text.Insert(0, "x");
        b.Text.Insert(0, "y");

        Assert.True(_manager.HasUnsavedChanges);
        Assert.Equal([b, c], _manager.GetUnsaved());
        InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => _manager.Close(c));
        Assert.Equal("c.txt has unsaved changes.", refused.Message);
        _manager.Close(c, discardChanges: true);
        _manager.Close(a);
        Assert.Equal([b], _manager.GetUnsaved());
        Assert.Throws<ArgumentException>(() => _manager.Close(a));
        Assert.Throws<ArgumentException>(() => _manager.Activate(c));
    }

    /**
    * <summary>
    * Becoming modified and saved again is reported, as are opening and closing.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task ChangesAreReported()
    {
        EditorBuffer buffer = _manager.Open(Write("a.txt", "a"));
        buffer.Text.Insert(0, "x");
        buffer.Text.Insert(0, "y");
        buffer.History.Undo();
        buffer.History.Undo();
        buffer.Text.Insert(0, "z");
        await _manager.SaveAsync(buffer, cancellationToken: TestContext.Current.CancellationToken);
        _manager.Close(buffer);

        Assert.Equal(["1 Opened", "1 ModifiedChanged", "1 ModifiedChanged", "1 ModifiedChanged", "1 ModifiedChanged", "1 Saved", "1 Closed"], _changes);
    }

    /**
    * <summary>
    * Each buffer's undo history keeps the steps the setting says, also after it changes.
    * </summary>
    */
    [Fact]
    public void TheUndoLimitComesFromTheSetting()
    {
        _settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object> { ["editor.undo-limit"] = 5L });
        EditorBuffer buffer = _manager.Open(Write("a.txt", "a"));
        Assert.Equal(5, buffer.History.Limit);

        _settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object> { ["editor.undo-limit"] = 7L });
        _events.Publish(new ConfigurationChanged(["editor.undo-limit"]));
        _events.Publish(new ConfigurationChanged(["files.encoding"]));
        Assert.Equal(5, buffer.History.Limit);
        _loop.RunAll();

        Assert.Equal(7, buffer.History.Limit);
        Assert.False(new BufferSettings().GetSettings().Single().TryConvert(0L, out _, out string problem));
        Assert.Equal("must be between 1 and 100000 steps", problem);
    }

    /**
    * <summary>
    * Saving under another name moves the buffer to the new path; a path open in another
    * buffer is refused.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task SavingUnderAnotherName()
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        EditorBuffer untitled = _manager.CreateUntitled();
        EditorBuffer other = _manager.Open(Write("other.txt", "other"));
        untitled.Text.Insert(0, "text");
        string first = Path.Combine(_folder, "first.txt");
        _changes.Clear();

        InvalidOperationException refused = await Assert.ThrowsAsync<InvalidOperationException>(() => _manager.SaveAsAsync(untitled, other.Path!, cancel));
        Assert.Equal("other.txt is open in buffer 2; close it before saving over it.", refused.Message);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _manager.SaveAsync(untitled, cancellationToken: cancel));
        await _manager.SaveAsAsync(untitled, first, cancel);

        Assert.Equal("first.txt", untitled.Name);
        Assert.Same(untitled, _manager.Find(first));
        Assert.Equal(["1 ModifiedChanged", "1 PathChanged", "1 Saved"], _changes);

        string second = Path.Combine(_folder, "second.txt");
        await _manager.SaveAsAsync(untitled, second, cancel);
        Assert.Null(_manager.Find(first));
        Assert.Same(untitled, _manager.Find(second));
        Assert.Same(untitled, _manager.Open(second));
        Assert.Equal("text", File.ReadAllText(second));
    }

    /**
    * <summary>
    * A buffer without unsaved changes whose file changed on disk is reloaded, as an edit
    * that can be undone, and is never reported modified on the way.
    * </summary>
    */
    [Fact]
    public void UnmodifiedBuffersReload()
    {
        string path = Write("a.txt", "one");
        EditorBuffer buffer = _manager.Open(path);
        File.WriteAllText(path, "two");
        _changes.Clear();

        _manager.CheckAll();

        Assert.Empty(_changes);
        Assert.Equal("two", buffer.Text.Current.GetText());
        Assert.Equal(DiskState.InSync, buffer.DiskState);
        Assert.False(buffer.IsModified);
        Assert.Empty(_notifications.Recent);
        buffer.History.Undo();
        Assert.Equal("one", buffer.Text.Current.GetText());
        Assert.True(buffer.IsModified);
    }

    /**
    * <summary>
    * A buffer with unsaved changes whose file changed on disk waits for the user, who can
    * reload it; nothing is posted, since the user is asked (DiskChangeConfirmation).
    * </summary>
    */
    [Fact]
    public void ModifiedBuffersAskToReload()
    {
        string path = Write("a.txt", "one");
        EditorBuffer buffer = _manager.Open(path);
        buffer.Text.Insert(3, "!");
        File.WriteAllText(path, "two");
        _changes.Clear();

        _manager.CheckAll();
        _manager.CheckAll();

        Assert.Equal("one!", buffer.Text.Current.GetText());
        Assert.Equal(DiskState.Changed, buffer.DiskState);
        Assert.Equal(["1 DiskStateChanged"], _changes);
        Assert.Empty(_notifications.Recent);

        _manager.Reload(buffer);

        Assert.Equal("two", buffer.Text.Current.GetText());
        Assert.Equal(DiskState.InSync, buffer.DiskState);
        Assert.False(buffer.IsModified);
    }

    /**
    * <summary>
    * A file that becomes read-only or writable, or comes back from disk with another line
    * ending, is reported once; a check that finds nothing new reports nothing.
    * </summary>
    */
    [Fact]
    public void FilePropertyChangesAreReported()
    {
        string path = Write("a.txt", "one\n");
        EditorBuffer buffer = _manager.Open(path);
        _changes.Clear();

        _manager.CheckAll();
        Assert.Empty(_changes);

        File.WriteAllText(path, "one\r\ntwo\r\n");
        _manager.CheckAll();
        Assert.Equal(LineEnding.CrLf, buffer.Text.LineEnding);
        Assert.Equal(["1 PropertiesChanged"], _changes);

        SafeFileWriterTests.MakeReadOnly(path);
        Assert.SkipUnless(SafeFileWriter.IsReadOnly(path), "The user can write any file, as root can.");
        _changes.Clear();
        _manager.CheckAll();
        _manager.CheckAll();
        Assert.True(buffer.File.IsReadOnly);
        Assert.Equal(["1 PropertiesChanged"], _changes);
    }

    /**
    * <summary>
    * Changing the encoding or the line ending the next save writes, and reopening in an
    * encoding, are reported as changes to the file's properties; a new line ending marks the
    * buffer modified, and the same one changes nothing.
    * </summary>
    */
    [Fact]
    public void EncodingsAndLineEndingsChosenAreReported()
    {
        string path = Write("a.txt", "café\n");
        EditorBuffer buffer = _manager.Open(path);
        _changes.Clear();

        _manager.ChangeEncoding(buffer, FileEncoding.Utf8Bom);
        _manager.ChangeEncoding(buffer, FileEncoding.Utf8Bom);
        Assert.Equal(["1 PropertiesChanged"], _changes);
        Assert.False(buffer.IsModified);

        _changes.Clear();
        Assert.True(_manager.ChangeLineEnding(buffer, LineEnding.CrLf));
        Assert.False(_manager.ChangeLineEnding(buffer, LineEnding.CrLf));
        Assert.Equal(["1 ModifiedChanged", "1 PropertiesChanged"], _changes);

        _changes.Clear();
        _manager.Reload(buffer, FileEncoding.Latin1);
        Assert.Equal(("cafÃ©\n", FileEncoding.Latin1, LineEnding.Lf), (buffer.Text.Current.GetText(), buffer.File.Encoding, buffer.Text.LineEnding));
        Assert.Contains("1 PropertiesChanged", _changes);
        Assert.False(buffer.IsModified);
    }

    /**
    * <summary>
    * A user who keeps their changes over a file changed on disk saves over it without
    * being asked again.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task KeptChangesSaveOverTheDisk()
    {
        string path = Write("a.txt", "one");
        EditorBuffer buffer = _manager.Open(path);
        buffer.Text.Insert(3, "!");
        File.WriteAllText(path, "two");
        _manager.CheckAll();

        _manager.KeepChanges(buffer);
        _manager.CheckAll();

        Assert.Equal(DiskState.InSync, buffer.DiskState);
        Assert.True(buffer.IsModified);
        await _manager.SaveAsync(buffer, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("one!", File.ReadAllText(path));
        Assert.False(buffer.IsModified);
    }

    /**
    * <summary>
    * Saving, and saving under another name, follow the save settings in effect when they
    * run, not when the file was opened.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task SavingFollowsTheSaveSettingsInEffect()
    {
        string path = Write("a.txt", "one  \ntwo");
        EditorBuffer buffer = _manager.Open(path);
        _settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object> { [FileSettings.TrimTrailingWhitespace.Key] = true, [FileSettings.InsertFinalNewline.Key] = true });

        await _manager.SaveAsync(buffer, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("one\ntwo\n", File.ReadAllText(path));

        buffer.Text.Insert(0, "zero \n");
        _settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object> { [FileSettings.InsertFinalNewline.Key] = true });
        string other = Path.Combine(_folder, "b.txt");
        await _manager.SaveAsAsync(buffer, other, TestContext.Current.CancellationToken);
        Assert.Equal("zero \none\ntwo\n", File.ReadAllText(other));
    }

    /**
    * <summary>
    * A buffer's file type is detected as it opens, without a change of its own reported, and
    * again whenever its path or text could say otherwise: saving under another name, saving a
    * #! line into a file without an extension, reloading, and moving.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task FileTypesFollowThePathAndText()
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        EditorBuffer untitled = _manager.CreateUntitled();
        EditorBuffer makefile = _manager.Open(Write("Makefile", "all:\n"));
        Assert.Equal(("plaintext", FileTypeSource.None), (untitled.FileType.Id, untitled.FileTypeSource));
        Assert.Equal(("makefile", FileTypeSource.FileName), (makefile.FileType.Id, makefile.FileTypeSource));
        Assert.Equal(["1 Opened", "2 Opened"], _changes);

        _changes.Clear();
        untitled.Text.Insert(0, "#!/usr/bin/env python3\n");
        await _manager.SaveAsAsync(untitled, Path.Combine(_folder, "tool"), cancel);
        Assert.Equal(("python", FileTypeSource.Shebang), (untitled.FileType.Id, untitled.FileTypeSource));
        Assert.Contains("1 FileTypeChanged", _changes);

        _changes.Clear();
        string script = Write("run", "echo hi\n");
        EditorBuffer run = _manager.Open(script);
        Assert.Equal("plaintext", run.FileType.Id);
        run.Text.Insert(0, "#!/bin/sh\n");
        await _manager.SaveAsync(run, cancellationToken: cancel);
        Assert.Equal("shellscript", run.FileType.Id);

        File.WriteAllText(script, "#!/usr/bin/perl\n");
        _manager.Reload(run);
        Assert.Equal("perl", run.FileType.Id);

        string target = Path.Combine(_folder, "GNUmakefile.md");
        await _manager.MoveAsync(makefile.Path!, target, () =>
        {
            File.Move(makefile.Path!, target);
            return Task.CompletedTask;
        });
        Assert.Equal(("markdown", FileTypeSource.Extension), (makefile.FileType.Id, makefile.FileTypeSource));
        Assert.Equal(3, _changes.Count(change => change.EndsWith(" FileTypeChanged", StringComparison.Ordinal)));
    }

    /**
    * <summary>
    * A file type chosen stays whatever happens to the path, until detection is asked for
    * again; choosing reports a change only for another type, and only an open buffer's type
    * can be chosen.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task AChosenFileTypeStays()
    {
        Assert.True(FileTypeRegistry.BuiltIn.TryGet("python", out FileTypeDefinition? python));
        EditorBuffer buffer = _manager.Open(Write("a.txt", "text"));
        _changes.Clear();

        _manager.SetFileType(buffer, python);
        _manager.SetFileType(buffer, python);
        Assert.Equal(("python", FileTypeSource.Chosen), (buffer.FileType.Id, buffer.FileTypeSource));
        Assert.Equal(["1 FileTypeChanged"], _changes);

        await _manager.SaveAsAsync(buffer, Path.Combine(_folder, "b.md"), TestContext.Current.CancellationToken);
        Assert.Equal("python", buffer.FileType.Id);

        _manager.SetFileType(buffer, null);
        Assert.Equal(("markdown", FileTypeSource.Extension), (buffer.FileType.Id, buffer.FileTypeSource));
        _manager.Close(buffer);
        Assert.Throws<ArgumentException>(() => _manager.SetFileType(buffer, python));
    }

    /**
    * <summary>
    * Once the associations change, the open buffers' file types are detected again, on the
    * loop, except a type chosen.
    * </summary>
    */
    [Fact]
    public void AssociationsChangingDetectAgain()
    {
        FileTypeRegistry fileTypes = FileTypeRegistry.BuiltIn;
        using BufferManager manager = Create(new FakeTimeProvider(), fileTypes);
        EditorBuffer header = manager.Open(Write("a.h", "int a;"));
        EditorBuffer chosen = manager.Open(Write("b.h", "int b;"));
        Assert.True(fileTypes.TryGet("cpp", out FileTypeDefinition? cpp));
        manager.SetFileType(chosen, cpp);
        Assert.Equal("cpp", header.FileType.Id);

        fileTypes.SetAssociations(ConfigurationLayer.User, [new FileAssociation("*.h", "c")]);
        Assert.Equal("cpp", header.FileType.Id);
        _loop.RunAll();
        Assert.Equal(("c", FileTypeSource.Association), (header.FileType.Id, header.FileTypeSource));
        Assert.Equal(("cpp", FileTypeSource.Chosen), (chosen.FileType.Id, chosen.FileTypeSource));
    }

    /**
    * <summary>
    * The save settings follow the buffer's file type: its own values, then those for every
    * file.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task SavingFollowsTheSaveSettingsForTheFileType()
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        string text = Write("a.txt", "a  \nb");
        string markdown = Write("a.md", "a  \nb");
        _settings.SetLayer(
            ConfigurationLayer.User,
            new Dictionary<string, object> { [FileSettings.TrimTrailingWhitespace.Key] = true },
            new Dictionary<string, IReadOnlyDictionary<string, object>> { ["markdown"] = new Dictionary<string, object> { [FileSettings.TrimTrailingWhitespace.Key] = false, [FileSettings.InsertFinalNewline.Key] = true } });

        await _manager.SaveAsync(_manager.Open(text), cancellationToken: cancel);
        await _manager.SaveAsync(_manager.Open(markdown), cancellationToken: cancel);
        Assert.Equal("a\nb", File.ReadAllText(text));
        Assert.Equal("a  \nb\n", File.ReadAllText(markdown));
    }

    /**
    * <summary>
    * A buffer whose file was deleted stays open, modified, and saving writes the file again.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task DeletedFilesStayOpenModified()
    {
        string path = Write("a.txt", "keep");
        EditorBuffer buffer = _manager.Open(path);
        File.Delete(path);

        _manager.CheckAll();
        _manager.CheckAll();

        Assert.Equal(DiskState.Deleted, buffer.DiskState);
        Assert.True(buffer.IsModified);
        Assert.Equal([buffer], _manager.GetUnsaved());
        Notification notice = Assert.Single(_notifications.Recent);
        Assert.Equal("a.txt was deleted on disk; it stays open, and saving writes it again.", notice.Message);

        await _manager.SaveAsync(buffer, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("keep", File.ReadAllText(path));
        Assert.Equal(DiskState.InSync, buffer.DiskState);
        Assert.False(buffer.IsModified);
    }

    /**
    * <summary>
    * A changed file that can no longer be read keeps the buffer's text, and the user is told.
    * </summary>
    */
    [Fact]
    public void UnreadableChangesKeepTheText()
    {
        string path = Write("a.txt", "text");
        EditorBuffer buffer = _manager.Open(path);
        File.WriteAllBytes(path, [0x01, 0x00, 0x02, 0x00, 0x00, 0x03, 0x04]);

        _manager.CheckAll();

        Assert.Equal("text", buffer.Text.Current.GetText());
        Assert.Equal(DiskState.Changed, buffer.DiskState);
        Assert.StartsWith("a.txt changed on disk, but it cannot be read again, so it keeps its text: ", Assert.Single(_notifications.Recent).Message, StringComparison.Ordinal);
    }

    /**
    * <summary>
    * The terminal regaining focus checks the files, on the loop.
    * </summary>
    */
    [Fact]
    public void RegainingFocusChecksTheFiles()
    {
        string path = Write("a.txt", "one");
        EditorBuffer buffer = _manager.Open(path);
        File.WriteAllText(path, "two");

        _events.Publish(new TerminalFocusChanged(false));
        _loop.RunAll();
        Assert.Equal("one", buffer.Text.Current.GetText());
        _events.Publish(new TerminalFocusChanged(true));
        Assert.Equal("one", buffer.Text.Current.GetText());
        _loop.RunAll();

        Assert.Equal("two", buffer.Text.Current.GetText());
    }

    /**
    * <summary>
    * The file watcher finds a change on disk and has it checked on the loop.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task TheWatcherFindsChanges()
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        using BufferManager manager = Create(TimeProvider.System);
        string path = Write("a.txt", "one");
        EditorBuffer buffer = manager.Open(path);

        File.WriteAllText(path, "two");

        for (int attempt = 0; attempt < 100 && buffer.Text.Current.GetText() != "two"; attempt++)
        {
            await Task.Delay(100, cancel);
            _loop.RunAll();
        }

        Assert.Equal("two", buffer.Text.Current.GetText());
    }

    /**
    * <summary>
    * The buffers of the files in a folder follow it when it moves, with their unsaved changes
    * and undo history, and others stay; they save to the new place, and are found and watched
    * there.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task BuffersFollowAFolderThatMoves()
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        using BufferManager manager = Create(TimeProvider.System);
        EditorBuffer a = manager.Open(Write("src/a.txt", "a"));
        EditorBuffer b = manager.Open(Write("src/deep/b.txt", "b"));
        EditorBuffer beside = manager.Open(Write("src.txt", "beside"));
        a.Text.Insert(1, "!");
        string source = Path.Combine(_folder, "src");
        string target = Path.Combine(_folder, "lib");
        Assert.Equal([a, b], manager.FindAtOrBelow(source));
        _changes.Clear();

        await manager.MoveAsync(source, target, () => Task.Run(() => Directory.Move(source, target), cancel));

        Assert.Equal((Path.Combine(target, "a.txt"), Path.Combine(target, "deep", "b.txt"), Path.Combine(_folder, "src.txt")), (a.Path, b.Path, beside.Path));
        Assert.Equal(["1 PathChanged", "2 PathChanged"], _changes);
        Assert.Equal((true, false, DiskState.InSync, "a!"), (a.IsModified, b.IsModified, a.DiskState, a.Text.Current.GetText()));
        Assert.Same(a, manager.Open(a.Path!));
        Assert.Null(manager.Find(Path.Combine(source, "a.txt")));

        manager.CheckAll();
        Assert.Equal((DiskState.InSync, DiskState.InSync), (a.DiskState, b.DiskState));
        await manager.SaveAsync(a, cancellationToken: cancel);
        Assert.Equal("a!", File.ReadAllText(Path.Combine(target, "a.txt")));
        Assert.False(Directory.Exists(source));
        a.History.Undo();
        Assert.Equal("a", a.Text.Current.GetText());

        File.WriteAllText(b.Path!, "changed on disk");
        for (int attempt = 0; attempt < 100 && b.Text.Current.GetText() == "b"; attempt++)
        {
            await Task.Delay(100, cancel);
            _loop.RunAll();
        }

        Assert.Equal("changed on disk", b.Text.Current.GetText());
        Assert.Empty(_notifications.Recent);
    }

    /**
    * <summary>
    * While a file moves, its buffer is held: a save waits and goes to the new place, what the
    * disk says is not acted on, and the buffer cannot close.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task ASaveWaitsForAMove()
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        string source = Write("a.txt", "a");
        string target = Path.Combine(_folder, "b.txt");
        EditorBuffer buffer = _manager.Open(source);
        buffer.Text.Insert(1, "!");
        TaskCompletionSource moved = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task move = _manager.MoveAsync(source, target, () =>
        {
            File.Move(source, target);
            return moved.Task;
        });

        Task save = _manager.SaveAsync(buffer, cancellationToken: cancel);
        _manager.CheckAll();
        Assert.Equal((DiskState.InSync, true), (buffer.DiskState, buffer.File.IsBusy));
        InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => _manager.Close(buffer, discardChanges: true));
        Assert.Equal("a.txt is being saved or moved.", refused.Message);
        Assert.False(save.IsCompleted);

        moved.SetResult();
        await move;
        await save;
        Assert.Equal(("a!", false, false), (File.ReadAllText(target), File.Exists(source), buffer.IsModified));
        Assert.Equal(target, buffer.Path);
    }

    /**
    * <summary>
    * A move that fails leaves the buffers where they are, and finds what changed on disk
    * meanwhile; one to a path another buffer has open is refused before anything moves.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task AMoveThatFailsChangesNothing()
    {
        string source = Write("a.txt", "a");
        EditorBuffer buffer = _manager.Open(source);
        EditorBuffer missing = _manager.Open(Path.Combine(_folder, "lib", "new.txt"));

        IOException failure = await Assert.ThrowsAsync<IOException>(() => _manager.MoveAsync(source, Path.Combine(_folder, "b.txt"), () =>
        {
            File.WriteAllText(source, "written meanwhile");
            throw new IOException("no room");
        }));
        Assert.Equal("no room", failure.Message);
        Assert.Equal((source, "written meanwhile", false), (buffer.Path, buffer.Text.Current.GetText(), buffer.File.IsBusy));

        InvalidOperationException refused = await Assert.ThrowsAsync<InvalidOperationException>(() => _manager.MoveAsync(source, Path.Combine(_folder, "lib"), () => throw new InvalidOperationException("moved")));
        Assert.Equal($"new.txt is open in buffer {missing.Id}; close it first.", refused.Message);
    }

    /**
    * <summary>
    * The new folder's .editorconfig applies to a file moved into it, as to its indentation,
    * while its encoding and line ending stay as the file has them.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task AMovedFileFollowsItsNewEditorConfig()
    {
        string source = Write("a.txt", "a  \nb");
        Write("lib/.editorconfig", "[*]\nindent_size = 7\nend_of_line = crlf\ncharset = utf-16le\ntrim_trailing_whitespace = true\n");
        string target = Path.Combine(_folder, "lib", "a.txt");
        EditorBuffer buffer = _manager.Open(source);

        await _manager.MoveAsync(source, target, () =>
        {
            File.Move(source, target);
            return Task.CompletedTask;
        });

        Assert.Equal((7, LineEnding.Lf, FileEncoding.Utf8), (buffer.File.EditorConfig.IndentSize, buffer.Text.LineEnding, buffer.File.Encoding));
        await _manager.SaveAsync(buffer, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("a\nb"u8.ToArray(), File.ReadAllBytes(target));
    }

    /**
    * <summary>
    * Deleting a folder closes the buffers of its files, except one with unsaved changes,
    * which stays open, marked deleted, and saves its file again, its folder made again too. A
    * deletion that fails closes nothing.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task DeletingClosesBuffersWithoutChanges()
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        EditorBuffer kept = _manager.Open(Write("src/kept.txt", "kept"));
        EditorBuffer closed = _manager.Open(Write("src/closed.txt", "closed"));
        EditorBuffer beside = _manager.Open(Write("beside.txt", "beside"));
        kept.Text.Insert(0, "un");
        string folder = Path.Combine(_folder, "src");

        await Assert.ThrowsAsync<IOException>(() => _manager.DeleteAsync(folder, () => throw new IOException("in use")));
        Assert.Equal([kept, closed, beside], _manager.Buffers);

        await _manager.DeleteAsync(folder, () =>
        {
            Directory.Delete(folder, recursive: true);
            return Task.CompletedTask;
        });

        Assert.Equal([kept, beside], _manager.Buffers);
        Assert.Equal((DiskState.Deleted, true, "unkept"), (kept.DiskState, kept.IsModified, kept.Text.Current.GetText()));
        Assert.Equal("kept.txt was deleted on disk; it stays open, and saving writes it again.", Assert.Single(_notifications.Recent).Message);
        await _manager.SaveAsync(kept, cancellationToken: cancel);
        Assert.Equal("unkept", File.ReadAllText(Path.Combine(folder, "kept.txt")));
    }

    /**
    * <summary>
    * Disposing the manager closes every buffer.
    * </summary>
    */
    [Fact]
    public void DisposingClosesEveryBuffer()
    {
        BufferManager manager = Create(new FakeTimeProvider());
        EditorBuffer buffer = manager.Open(Write("a.txt", "a"));
        buffer.Text.Insert(0, "unsaved");

        manager.Dispose();
        manager.Dispose();

        Assert.True(buffer.IsClosed);
        Assert.Empty(manager.Buffers);
        Assert.Throws<ObjectDisposedException>(manager.CreateUntitled);
    }

    /**
    * <summary>
    * Closes the buffers and removes the test's files.
    * </summary>
    */
    public void Dispose()
    {
        _manager.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    /**
    * <summary>
    * Creates a manager over the test's settings, events, and loop.
    * </summary>
    * <param name="time">The time its watcher uses.</param>
    * <param name="fileTypes">The file types; null for the built-in ones.</param>
    * <returns>The manager.</returns>
    */
    private BufferManager Create(TimeProvider time, FileTypeRegistry? fileTypes = null)
    {
        BufferManager manager = new(_settings, _notifications, _events, _loop, time, NullLogger<BufferManager>.Instance, fileTypes);
        manager.Changed += (_, change) => _changes.Add($"{change.Buffer.Id} {change.Kind}");
        return manager;
    }

    /**
    * <summary>
    * Writes a file in the test's folder, making the folders on its way.
    * </summary>
    * <param name="name">The file's name, or its path from the folder.</param>
    * <param name="text">Its text.</param>
    * <returns>Its full path.</returns>
    */
    private string Write(string name, string text)
    {
        string path = Path.Combine(_folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    /**
    * <summary>
    * An editor loop that keeps posted work until the test runs it.
    * </summary>
    */
    private sealed class ManualLoop : IEditorLoop
    {
        /** <summary>The work posted, in order.</summary> */
        private readonly List<Action> _posted = [];

        /** <inheritdoc/> */
        public void Post(Action work)
        {
            lock (_posted)
            {
                _posted.Add(work);
            }
        }

        /**
        * <summary>
        * Runs and forgets the work posted, in order.
        * </summary>
        */
        public void RunAll()
        {
            Action[] work;
            lock (_posted)
            {
                work = [.. _posted];
                _posted.Clear();
            }

            foreach (Action item in work)
            {
                item();
            }
        }
    }
}

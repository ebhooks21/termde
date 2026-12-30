/**
* FileCommandsTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the file commands with the standard preset's keys: Ctrl+N and Ctrl+S with
* Save As's prompt and its checks, replacing a file, Ctrl+O's pick list that completes paths,
* the question before opening a binary file, closing a tab and quitting with unsaved changes
* (each asked once however often its key is pressed), saving over a file changed on disk,
* saving a read-only file, saving in an encoding that cannot hold the text, reverting,
* reopening in an encoding, changing the line ending, changing the file type, and the
* commands that need an editor shown.
*/

using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Termde.Core.Buffers;
using Termde.Core.Commands;
using Termde.Core.Configuration;
using Termde.Core.Context;
using Termde.Core.Editors;
using Termde.Core.Events;
using Termde.Core.Files;
using Termde.Core.FileTypes;
using Termde.Core.Keymaps;
using Termde.Core.Notifications;
using Termde.Core.Tests.Files;
using Termde.Core.Themes;
using Termde.Core.Views;
using Termde.Sdk.Commands;
using Termde.Sdk.Configuration;
using Termde.Sdk.Events;
using Termde.Sdk.Input;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Keys;
using Termde.Sdk.Text;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.Editors;

/**
* <summary>
* Tests for <see cref="FileCommands"/>, <see cref="FileActions"/>, and the questions on close
* and quit.
* </summary>
*/
public sealed class FileCommandsTests : IDisposable
{
    /** <summary>The workspace folder, with an .editorconfig marked root so none above it applies.</summary> */
    private readonly string _folder = Directory.CreateTempSubdirectory("termde-files-").FullName;

    /** <summary>The event bus.</summary> */
    private readonly EventBus _events = new(NullLogger<EventBus>.Instance);

    /** <summary>The context keys.</summary> */
    private readonly ContextKeys _context;

    /** <summary>The settings, with the file, buffer, and editor settings registered.</summary> */
    private readonly Settings _settings = new();

    /** <summary>The commands.</summary> */
    private readonly CommandRegistry _registry = new();

    /** <summary>Runs commands.</summary> */
    private readonly CommandDispatcher _dispatcher;

    /** <summary>Presses keys.</summary> */
    private readonly KeyInput _keys;

    /** <summary>Fills the preset layer with the standard preset.</summary> */
    private readonly PresetLayer _preset;

    /** <summary>The notifications, where failures are reported.</summary> */
    private readonly NotificationService _notifications;

    /** <summary>The loop the work runs on, and the context awaits come back to.</summary> */
    private readonly TestEditorLoop _loop = new();

    /** <summary>The buffers.</summary> */
    private readonly BufferManager _buffers;

    /** <summary>The workbench, in an 80 by 24 window.</summary> */
    private readonly Workbench _workbench;

    /** <summary>Keeps the buffers and the editors in step, asking before closing a modified tab.</summary> */
    private readonly EditorService _service;

    /** <summary>How many times quitting was asked for.</summary> */
    private int _quits;

    /** <summary>What the file commands do.</summary> */
    private readonly FileActions _actions;

    /**
    * <summary>
    * Creates the workbench with the editor, editing, tab, dialog, menu, file, and
    * application commands, their default bindings and the standard preset's, and the
    * buffers, in an 80 by 24 window.
    * </summary>
    */
    public FileCommandsTests()
    {
        File.WriteAllText(Path.Combine(_folder, ".editorconfig"), "root = true\n");
        _context = new ContextKeys(_events);
        foreach (SettingDefinition setting in new FileSettings().GetSettings().Concat(new BufferSettings().GetSettings()).Concat(new EditorSettings().GetSettings()))
        {
            _settings.Register(setting);
        }

        FakeTimeProvider time = new();
        _notifications = new NotificationService(_events, time, NullLogger<NotificationService>.Instance);
        Keymap keymap = new(_registry, _events, NullLogger<Keymap>.Instance);
        _dispatcher = new CommandDispatcher(_registry, _context, _notifications, _events, NullLogger<CommandDispatcher>.Instance);
        _keys = new KeyInput(keymap, _dispatcher, _context, _events, _settings, NullLogger<KeyInput>.Instance);
        ConfigurationFiles files = new(Path.Combine(_folder, "config.toml"), _folder, "/home/user");
        _workbench = new Workbench(_loop, _events, _context, _notifications, keymap, _registry, _dispatcher, new ThemeService([new WorkbenchThemeTokens()], _events), _settings, files, time);
        _buffers = new BufferManager(_settings, _notifications, _events, _loop, time, NullLogger<BufferManager>.Instance);
        FileActions actions = new(_buffers, _workbench, _workbench, _notifications, files, _loop);
        _actions = actions;
        _service = new EditorService(_buffers, _workbench, _notifications, actions);

        object[] contributors = [new EditorCommands(_workbench), new EditingCommands(_workbench), new TabCommands(_workbench), new DialogCommands(_workbench), new MenuCommands(_workbench), new FileCommands(_workbench, actions, _workbench), new ApplicationCommands(_events, actions)];
        foreach (ICommandContributor contributor in contributors.OfType<ICommandContributor>())
        {
            foreach (CommandDefinition command in contributor.GetCommands())
            {
                _registry.Register(command);
            }
        }

        keymap.SetLayer(KeymapLayer.Default, contributors.OfType<IKeyBindingContributor>().SelectMany(contributor => contributor.GetKeyBindings()));
        _preset = new PresetLayer(contributors.OfType<IPresetKeyBindingContributor>(), keymap, _settings, _events, NullLogger<PresetLayer>.Instance);
        _preset.Apply();
        _events.Subscribe<QuitRequested>(_ => _quits++);
        _workbench.SetWindowSize(80, 24);
    }

    /** <summary>The open dialog.</summary> */
    private DialogView Dialog => _workbench.Current.Dialog ?? throw new InvalidOperationException("No dialog is open.");

    /**
    * <summary>
    * Ctrl+N opens an untitled buffer; Ctrl+S asks for its path, which must name a file in a
    * folder that exists and not one another tab has open, and saves it there from the
    * workspace folder.
    * </summary>
    */
    [Fact]
    public void CtrlNAndCtrlSSaveANewFile()
    {
        string other = Write("other.txt", "x");
        Assert.NotNull(Open(other));
        Press("ctrl+n");
        Editor editor = _workbench.ActiveEditor!;
        Assert.Equal("Untitled-1", editor.Buffer.Name);
        Type("hello");

        Press("ctrl+s");
        Assert.Equal(("Save As", DialogKind.TextPrompt), (Dialog.Title, Dialog.Kind));
        Assert.Equal("Untitled-1.txt", Dialog.Field!.Text);
        Assert.True(Dialog.Field.IsPlaceholder);
        Press("enter");
        Assert.Equal("Enter the file's path.", Error());

        Paste("missing/a.txt");
        Assert.Equal("The folder missing does not exist.", Error());
        Clear();
        Paste("other.txt");
        Assert.Equal("other.txt is open in another tab; close it first.", Error());
        Clear();
        Directory.CreateDirectory(Path.Combine(_folder, "notes"));
        Paste("notes");
        Assert.Equal("notes is a folder; add the file's name.", Error());
        Paste("/today.txt");
        Assert.Null(Error());
        Press("enter");

        string path = Path.Combine(_folder, "notes", "today.txt");
        _loop.Until(() => File.Exists(path) && !editor.Buffer.IsModified);
        Assert.Equal(("hello", path, "today.txt"), (File.ReadAllText(path), editor.Buffer.Path, editor.Buffer.Name));
        Assert.Null(_workbench.Current.Dialog);

        // Saving a file with a path asks nothing
        Type("!");
        Press("ctrl+s");
        _loop.Until(() => !editor.Buffer.IsModified);
        Assert.Equal("hello!", File.ReadAllText(path));
    }

    /**
    * <summary>
    * Save As over a file that exists asks first: Cancel leaves both alone, and Replace
    * saves over it, the buffer taking its path.
    * </summary>
    */
    [Fact]
    public void SaveAsReplacesAFileOnlyWhenTold()
    {
        string path = Write("a.txt", "a");
        string taken = Write("b.txt", "b");
        Editor editor = Open(path)!;

        Run(FileCommands.SaveAsId);
        Assert.Equal("a.txt", Dialog.Field!.Text);
        Clear();
        Paste("b.txt");
        Press("enter");
        Assert.Equal(("Replace File", "b.txt already exists. Replace it?"), (Dialog.Title, Message()));
        Press("enter");
        Assert.Null(_workbench.Current.Dialog);
        Assert.Equal(("b", path), (File.ReadAllText(taken), editor.Buffer.Path));

        Run(FileCommands.SaveAsId);
        Clear();
        Paste("b.txt");
        Press("enter");
        PressButton(FileActions.ConfirmButton);
        _loop.Until(() => editor.Buffer.Path == taken);
        Assert.Equal("a", File.ReadAllText(taken));
    }

    /**
    * <summary>
    * A file opened in the active tab takes the place of the file the tab shows, whose buffer
    * stays open with its unsaved changes, without a tab, and shows them again when it is
    * opened again; a file open already comes to the top in its own tab. With no tab open, or
    * a binary file opened anyway, the placement holds too.
    * </summary>
    */
    [Fact]
    public void AFileOpenedInTheActiveTabTakesItsPlace()
    {
        string a = Write("a.txt", "a");
        string b = Write("b.txt", "b");
        string c = Write("c.txt", "c");
        string bin = Path.Combine(_folder, "bin.dat");
        File.WriteAllBytes(bin, [0, 1, 2, 0, 65]);
        _loop.Run(() => Assert.True(_actions.OpenFile(a, EditorPlacement.ActiveTab)));
        Assert.Equal(["a.txt"], Tabs());
        _loop.Run(() => Assert.True(_actions.OpenFile(b)));
        Type("x");
        EditorBuffer changed = _workbench.ActiveEditor!.Buffer;

        _loop.Run(() => Assert.True(_actions.OpenFile(c, EditorPlacement.ActiveTab)));
        Assert.Equal(["a.txt", "c.txt"], Tabs());
        Assert.Equal(c, _workbench.ActiveEditor?.Buffer.Path);
        Assert.False(changed.IsClosed);
        Assert.Equal([changed], _buffers.GetUnsaved());

        _loop.Run(() => Assert.True(_actions.OpenFile(b, EditorPlacement.ActiveTab)));
        Assert.Equal(["a.txt", "b.txt"], Tabs());
        Assert.Equal("xb", _workbench.ActiveEditor?.Text.GetText());
        Assert.NotNull(_buffers.Find(c));

        _loop.Run(() => Assert.True(_actions.OpenFile(a, EditorPlacement.ActiveTab)));
        Assert.Equal(["a.txt", "b.txt"], Tabs());
        Assert.Equal(a, _workbench.ActiveEditor?.Buffer.Path);

        _loop.Run(() => Assert.False(_actions.OpenFile(bin, EditorPlacement.ActiveTab)));
        Assert.Equal("Binary File", Dialog.Title);
        Press("left");
        Press("enter");
        Assert.Equal(["bin.dat", "b.txt"], Tabs());
    }

    /**
    * <summary>
    * The tab strip's titles, in order.
    * </summary>
    * <returns>The titles.</returns>
    */
    private string[] Tabs()
    {
        return [.. (_workbench.Current.Editor.Tabs?.Tabs ?? []).Select(tab => tab.Title)];
    }

    /**
    * <summary>
    * Ctrl+O lists the folder of the file shown, folders first; Tab completes a folder, whose
    * entries follow, hidden ones only once a dot is typed, and Enter opens the file chosen.
    * </summary>
    */
    [Fact]
    public void CtrlOCompletesPathsAndOpens()
    {
        Write("src/core/deep.txt", "deep");
        Write("src/main.txt", "main");
        Write("src/.hidden", "h");
        Write("README.md", "readme");
        Editor readme = Open(Path.Combine(_folder, "README.md"))!;

        Press("ctrl+o");
        Assert.Equal(("Open File", DialogKind.PickList), (Dialog.Title, Dialog.Kind));
        Assert.Equal(["src/", "README.md"], Items());

        Paste("sr");
        Press("tab");
        Assert.Equal("src/", Dialog.Field!.Text);
        Assert.Equal(["core/", "main.txt"], Items());
        Paste(".");
        Assert.Equal([".hidden", "main.txt"], Items());
        Press("backspace");
        Press("down");
        Press("enter");
        Editor main = _workbench.ActiveEditor!;
        Assert.NotSame(readme, main);
        Assert.Equal(("main.txt", "main"), (main.Buffer.Name, main.Text.GetText()));

        // From a file in src, the list starts in src
        Press("ctrl+o");
        Assert.Equal("src/", Dialog.Field!.Text);
        Press("enter");
        Assert.Equal("src/core/", Dialog.Field!.Text);
        Press("enter");
        Assert.Equal("deep.txt", _workbench.ActiveEditor!.Buffer.Name);
    }

    /**
    * <summary>
    * A file that looks binary is asked about: Cancel leaves it closed, and Open Anyway opens
    * it as text.
    * </summary>
    */
    [Fact]
    public void ABinaryFileIsAskedAbout()
    {
        string path = Path.Combine(_folder, "data.bin");
        File.WriteAllBytes(path, [0, 1, 2, 0, 65]);

        Press("ctrl+o");
        Paste("data");
        Press("enter");
        Assert.Equal("Binary File", Dialog.Title);
        Press("enter");
        Assert.Empty(_workbench.Editors);

        Press("ctrl+o");
        Paste("data");
        Press("enter");
        PressButton(FileActions.ConfirmButton);
        Assert.Equal("data.bin", _workbench.ActiveEditor?.Buffer.Name);
    }

    /**
    * <summary>
    * Ctrl+W on a buffer with unsaved changes asks: Cancel keeps it, Save saves and closes it,
    * and Don't Save closes it and loses them. A buffer without changes closes at once.
    * </summary>
    */
    [Fact]
    public void ClosingATabWithUnsavedChangesAsks()
    {
        string a = Write("a.txt", "a");
        string b = Write("b.txt", "b");
        Open(a);
        Type("1");
        Open(b);
        Type("2");

        Press("ctrl+w");
        Assert.Equal(("Unsaved Changes", "b.txt has unsaved changes. Save them before closing?"), (Dialog.Title, Message()));
        Assert.Equal(["[ Save ]", "[ Don't Save ]", "[ Cancel ]"], Dialog.Buttons.Select(button => button.Text));
        PressButton(FileActions.CancelButton);
        Assert.Equal(2, _workbench.Editors.Count);

        Press("ctrl+w");
        Press("enter");
        _loop.Until(() => _workbench.Editors.Count == 1);
        Assert.Equal("2b", File.ReadAllText(b));

        Press("ctrl+w");
        PressButton(FileActions.DontSaveButton);
        Assert.Empty(_workbench.Editors);
        Assert.Equal("a", File.ReadAllText(a));

        Open(a);
        Press("ctrl+w");
        Assert.Null(_workbench.Current.Dialog);
        Assert.Empty(_workbench.Editors);
    }

    /**
    * <summary>
    * Quitting without unsaved changes quits at once. With some, it lists them and asks:
    * Cancel stays, Don't Save quits, and Save All saves each, asking an untitled buffer's
    * path, and quits only when all are saved.
    * </summary>
    */
    [Fact]
    public void QuittingWithUnsavedChangesAsks()
    {
        Run(ApplicationCommands.QuitId);
        Assert.Equal(1, _quits);

        string a = Write("a.txt", "a");
        Open(a);
        Type("1");
        Press("ctrl+n");
        Type("new");
        Run(ApplicationCommands.QuitId);
        Assert.Equal("2 files have unsaved changes: a.txt and Untitled-1. Save them before quitting?", Message());
        Assert.Equal("[ Save All ]", Dialog.Buttons[0].Text);
        PressButton(FileActions.CancelButton);
        Assert.Equal(1, _quits);

        // Save All asks for the untitled buffer's path; Escape there stays
        Run(ApplicationCommands.QuitId);
        Press("enter");
        _loop.Until(() => _workbench.Current.Dialog?.Title == "Save As");
        Press("escape");
        _loop.Until(() => _workbench.Current.Dialog is null && File.ReadAllText(a) == "1a");
        Assert.Equal(1, _quits);

        Run(ApplicationCommands.QuitId);
        Assert.Equal("Untitled-1 has unsaved changes. Save them before quitting?", Message());
        Press("enter");
        Paste("new.txt");
        Press("enter");
        _loop.Until(() => _quits == 2);
        Assert.Equal("new", File.ReadAllText(Path.Combine(_folder, "new.txt")));

        Type("!");
        Run(ApplicationCommands.QuitId);
        PressButton(FileActions.DontSaveButton);
        Assert.Equal(3, _quits);
    }

    /**
    * <summary>
    * Ctrl+W, Ctrl+Q, and Ctrl+S on an untitled buffer, each pressed twice before its question
    * opens, as with a key held down, ask once.
    * </summary>
    */
    [Fact]
    public void AKeyPressedTwiceAsksOnce()
    {
        Press("ctrl+n");
        Type("x");
        foreach (string key in new[] { "ctrl+w", "ctrl+q", "ctrl+s" })
        {
            _loop.Run(() =>
            {
                _keys.Press(KeyChord.Parse(key));
                _keys.Press(KeyChord.Parse(key));
            });
            Assert.NotNull(_workbench.Current.Dialog);
            Press("escape");
            Assert.Null(_workbench.Current.Dialog);
        }

        Assert.Equal((1, 0), (_workbench.Editors.Count, _quits));
    }

    /**
    * <summary>
    * Saving a file changed on disk since asks: Cancel leaves both, Reload takes the disk's
    * text, and Overwrite saves over it.
    * </summary>
    */
    [Fact]
    public void SavingOverAChangeOnDiskAsks()
    {
        string path = Write("a.txt", "one");
        Editor editor = Open(path)!;
        Type("1");
        File.WriteAllText(path, "two");

        Press("ctrl+s");
        _loop.Until(() => _workbench.Current.Dialog is not null);
        Assert.Equal("File Changed on Disk", Dialog.Title);
        Assert.Equal("[ Cancel ]", Dialog.Buttons.Single(button => button.IsSelected).Text);
        Press("enter");
        Assert.Equal(("1one", "two"), (editor.Text.GetText(), File.ReadAllText(path)));

        Press("ctrl+s");
        _loop.Until(() => _workbench.Current.Dialog is not null);
        PressButton(FileActions.OverwriteButton);
        _loop.Until(() => !editor.Buffer.IsModified);
        Assert.Equal("1one", File.ReadAllText(path));

        Type("2");
        File.WriteAllText(path, "three");
        Press("ctrl+s");
        _loop.Until(() => _workbench.Current.Dialog is not null);
        PressButton(FileActions.ReloadButton);
        Assert.Equal(("three", false), (editor.Text.GetText(), editor.Buffer.IsModified));
    }

    /**
    * <summary>
    * Saving a read-only file offers Save As: Cancel leaves it, and Save As saves the text
    * under the path entered, the buffer taking it.
    * </summary>
    */
    [Fact]
    public void SavingAReadOnlyFileOffersSaveAs()
    {
        string path = Write("locked.txt", "locked");
        SafeFileWriterTests.MakeReadOnly(path);
        Editor editor = Open(path)!;
        Assert.SkipUnless(editor.Buffer.File.IsReadOnly, "The user can write any file, as root can.");
        Type("un");

        Press("ctrl+s");
        _loop.Until(() => _workbench.Current.Dialog is not null);
        Assert.Equal(("Read-Only File", "locked.txt is read-only, so it cannot be saved. Save it under another path?"), (Dialog.Title, Message()));
        PressButton(FileActions.CancelButton);
        Assert.Null(_workbench.Current.Dialog);

        Press("ctrl+s");
        _loop.Until(() => _workbench.Current.Dialog is not null);
        Press("enter");
        Assert.Equal(("Save As", "locked.txt"), (Dialog.Title, Dialog.Field!.Text));
        Clear();
        Paste("unlocked.txt");
        Press("enter");
        string other = Path.Combine(_folder, "unlocked.txt");
        _loop.Until(() => !editor.Buffer.IsModified);
        Assert.Equal(("locked", "unlocked", other), (File.ReadAllText(path), File.ReadAllText(other), editor.Buffer.Path));
    }

    /**
    * <summary>
    * Save with Encoding saves in the encoding chosen; one that cannot hold the text offers
    * UTF-8, and when that is refused the buffer keeps its encoding.
    * </summary>
    */
    [Fact]
    public void SavingInAnEncodingThatCannotHoldTheTextOffersUtf8()
    {
        string path = Write("a.txt", "café");
        Editor editor = Open(path)!;

        Run(FileCommands.SaveWithEncodingId);
        Assert.Equal(["UTF-8  current", "UTF-8 with BOM"], Items().Take(2));
        Paste("8859-1");
        Assert.Equal("ISO-8859-1", Items()[0]);
        Press("enter");
        _loop.Until(() => File.ReadAllBytes(path).Length == 4);
        Assert.Equal([0x63, 0x61, 0x66, 0xE9], File.ReadAllBytes(path));
        Assert.Equal(FileEncoding.Latin1, editor.Buffer.File.Encoding);

        Type("日");
        Press("ctrl+s");
        _loop.Until(() => _workbench.Current.Dialog is not null);
        Assert.Equal("Cannot Save in ISO-8859-1", Dialog.Title);
        Assert.StartsWith("a.txt has a character ISO-8859-1 cannot hold, '日', at line 1, column 1.", Message(), StringComparison.Ordinal);
        PressButton(FileActions.CancelButton);
        Assert.True(editor.Buffer.IsModified);

        Run(FileCommands.SaveWithEncodingId);
        Paste("8859-1");
        Press("enter");
        _loop.Until(() => _workbench.Current.Dialog is not null);
        PressButton(FileActions.CancelButton);
        Assert.Equal(FileEncoding.Latin1, editor.Buffer.File.Encoding);

        Press("ctrl+s");
        _loop.Until(() => _workbench.Current.Dialog is not null);
        PressButton(FileActions.Utf8Button);
        _loop.Until(() => !editor.Buffer.IsModified);
        Assert.Equal("日café", File.ReadAllText(path, Encoding.UTF8));
        Assert.Equal(FileEncoding.Utf8, editor.Buffer.File.Encoding);
    }

    /**
    * <summary>
    * Revert reads the file again as an edit Undo takes back, Reopen with Encoding reads it
    * in the encoding chosen, and Change Line Ending makes the next save write the one chosen;
    * an untitled buffer has nothing to revert.
    * </summary>
    */
    [Fact]
    public void RevertReopenAndChangeTheLineEnding()
    {
        string path = Write("a.txt", "café\nx");
        Editor editor = Open(path)!;
        Type("1");

        Run(FileCommands.RevertId);
        Assert.Equal(("café\nx", false), (editor.Text.GetText(), editor.Buffer.IsModified));
        Press("ctrl+z");
        Assert.Equal("1café\nx", editor.Text.GetText());
        Run(FileCommands.RevertId);

        Run(FileCommands.ReopenWithEncodingId);
        Paste("8859-1");
        Press("enter");
        Assert.Equal(("cafÃ©\nx", FileEncoding.Latin1), (editor.Text.GetText(), editor.Buffer.File.Encoding));

        Run(FileCommands.ChangeLineEndingId);
        Assert.Equal(["LF  current", "CRLF  Windows", "CR  old Mac OS"], Items());
        Press("down");
        Press("enter");
        Assert.Equal((LineEnding.CrLf, true), (editor.Buffer.Text.LineEnding, editor.Buffer.IsModified));
        Press("ctrl+s");
        _loop.Until(() => !editor.Buffer.IsModified);
        Assert.Equal("café\r\nx"u8.ToArray(), File.ReadAllBytes(path));

        Press("ctrl+n");
        Run(FileCommands.RevertId);
        Assert.Equal("Untitled-1 has no file to read again: it was never saved.", _notifications.Recent[^1].Message);
    }

    /**
    * <summary>
    * Change File Type lists Auto Detect, saying what decided the type in effect, then every
    * file type by name with its id, found by either; the type chosen stays through Save As,
    * shows in the status bar and the context key, and Auto Detect takes it back.
    * </summary>
    */
    [Fact]
    public void ChangeTheFileType()
    {
        string path = Write("notes.txt", "a\n");
        Editor editor = Open(path)!;
        Assert.Equal("plaintext", _context.GetValue(Workbench.EditorFileTypeKey));

        Run(FileCommands.ChangeFileTypeId);
        Assert.Equal(["Auto Detect  current: nothing tells, so plain text", "Batch  bat", "C  c"], Items()[..3]);
        Paste("cpp");
        Assert.Equal("C++  cpp", Items()[0]);
        Clear();
        Paste("shellscript");
        Assert.Equal("Shell Script  shellscript", Items()[0]);
        Press("enter");
        Assert.Equal(("shellscript", FileTypeSource.Chosen), (editor.Buffer.FileType.Id, editor.Buffer.FileTypeSource));
        Assert.Equal("shellscript", _context.GetValue(Workbench.EditorFileTypeKey));
        Assert.Contains("Shell Script", _workbench.Current.StatusBar.Items.Select(item => item.Text));

        Run(FileCommands.ChangeFileTypeId);
        Assert.Equal("Auto Detect  detect from the file's name and text", Items()[0]);
        Paste("shell");
        Assert.Contains("Shell Script  shellscript, current", Items());
        Clear();
        Press("enter");
        Assert.Equal(("plaintext", FileTypeSource.None), (editor.Buffer.FileType.Id, editor.Buffer.FileTypeSource));

        Run(FileCommands.ChangeFileTypeId);
        Press("escape");
        Assert.Equal("plaintext", editor.Buffer.FileType.Id);
    }

    /**
    * <summary>
    * The commands on the file shown apply only while the editor area shows an editor; New,
    * Open, and Save All always apply.
    * </summary>
    */
    [Fact]
    public void TheFileCommandsNeedAnEditor()
    {
        Assert.Equal(false, _context.GetValue(Workbench.ActiveEditorKey));
        Assert.Equal(CommandOutcome.Disabled, Execute(FileCommands.SaveId));
        Assert.Equal(CommandOutcome.Succeeded, Execute(FileCommands.SaveAllId));
        Press("ctrl+n");
        Assert.Equal(true, _context.GetValue(Workbench.ActiveEditorKey));
        Press("f10");
        Assert.Equal((false, true), (_context.GetValue(Workbench.EditorFocusKey), _context.GetValue(Workbench.ActiveEditorKey)));
        Press("escape");
        Press("ctrl+s");
        Assert.Equal("Save As", Dialog.Title);
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _preset.Dispose();
        _service.Dispose();
        _workbench.Dispose();
        _buffers.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    /**
    * <summary>
    * Writes a file under the workspace folder, making its folders.
    * </summary>
    * <param name="path">The file, from the workspace folder.</param>
    * <param name="text">Its text, in UTF-8.</param>
    * <returns>Its full path.</returns>
    */
    private string Write(string path, string text)
    {
        string full = Path.Combine(_folder, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
        return full;
    }

    /**
    * <summary>
    * Opens a file in an editor, as the command line does.
    * </summary>
    * <param name="path">The file.</param>
    * <returns>The editor.</returns>
    */
    private Editor? Open(string path)
    {
        Editor? editor = null;
        _loop.Run(() => editor = _service.Open(path));
        return editor;
    }

    /**
    * <summary>
    * Presses keys, then runs the work they posted.
    * </summary>
    * <param name="keys">The keys, such as "ctrl+s".</param>
    */
    private void Press(params string[] keys)
    {
        foreach (string key in keys)
        {
            _loop.Run(() => _keys.Press(KeyChord.Parse(key)));
        }
    }

    /**
    * <summary>
    * Types text, a character at a time, into the editor or the dialog that has the keyboard.
    * </summary>
    * <param name="text">The text.</param>
    */
    private void Type(string text)
    {
        foreach (Rune rune in text.EnumerateRunes())
        {
            _loop.Run(() => _keys.Press(new KeyChord(rune.ToString())));
        }
    }

    /**
    * <summary>
    * Pastes text, as the terminal's bracketed paste does.
    * </summary>
    * <param name="text">The text.</param>
    */
    private void Paste(string text)
    {
        _loop.Run(() => _events.Publish(new TextPasted(text)));
    }

    /**
    * <summary>
    * Deletes the open dialog's text.
    * </summary>
    */
    private void Clear()
    {
        Press("end");
        while (Dialog.Field is { IsPlaceholder: false })
        {
            Press("backspace");
        }
    }

    /**
    * <summary>
    * Runs a command, as the menus and the command palette do, then the work it posted.
    * </summary>
    * <param name="id">The command's id.</param>
    */
    private void Run(string id)
    {
        Assert.Equal(CommandOutcome.Succeeded, Execute(id));
    }

    /**
    * <summary>
    * Runs a command for the user, then the work it posted.
    * </summary>
    * <param name="id">The command's id.</param>
    * <returns>How it started: a command waiting for an answer counts as succeeded.</returns>
    */
    private CommandOutcome Execute(string id)
    {
        CommandOutcome outcome = CommandOutcome.Succeeded;
        _loop.Run(() =>
        {
            Task<CommandResult> running = _dispatcher.ExecuteAsync(id, source: CommandSource.Menu);
            if (running.IsCompleted)
            {
                outcome = running.Result.Outcome;
            }
        });
        return outcome;
    }

    /**
    * <summary>
    * Clicks a button of the open confirmation.
    * </summary>
    * <param name="id">The button's id.</param>
    */
    private void PressButton(string id)
    {
        DialogButtonView button = Dialog.Buttons.Single(button => button.Id == id);
        _loop.Run(() =>
        {
            _workbench.HandleMouse(new MouseEvent(MouseAction.Press, MouseButton.Left, button.Column, button.Row, KeyModifiers.None));
            _workbench.HandleMouse(new MouseEvent(MouseAction.Release, MouseButton.Left, button.Column, button.Row, KeyModifiers.None));
        });
    }

    /**
    * <summary>
    * The open dialog's message.
    * </summary>
    * <returns>Its lines, joined by spaces.</returns>
    */
    private string Message()
    {
        return string.Join(' ', Dialog.Lines.Where(line => line.Text.Spans.All(span => span.Style != StyleTokens.DialogBorder)).Select(line => line.Text.Text));
    }

    /**
    * <summary>
    * What is wrong with the open prompt's text.
    * </summary>
    * <returns>The error; null for none.</returns>
    */
    private string? Error()
    {
        return Dialog.Lines.Select(line => line.Text).FirstOrDefault(text => text.Spans.Any(span => span.Style == StyleTokens.Error))?.Text;
    }

    /**
    * <summary>
    * The open pick list's rows.
    * </summary>
    * <returns>Their text.</returns>
    */
    private List<string> Items()
    {
        return [.. Dialog.Items.Select(item => item.Text.Text)];
    }
}

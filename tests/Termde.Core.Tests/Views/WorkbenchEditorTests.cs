/**
* WorkbenchEditorTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the workbench's editors: opening files in editors through the editor
* service (again, several, and files that cannot be opened), the most recently used buffer,
* the editor's keys and context keys, a text view over an editor, the mouse in an editor, the
* text cursor in the snapshot, resizing, settings changes, and closing buffers; typing and
* pasting into the editor with the focus, the standard preset's keys, double clicks, and Go
* to Line, and selection mode.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Termde.Core.Buffers;
using Termde.Core.Commands;
using Termde.Core.Configuration;
using Termde.Core.Context;
using Termde.Core.Editors;
using Termde.Core.Events;
using Termde.Core.Files;
using Termde.Core.Keymaps;
using Termde.Core.Notifications;
using Termde.Core.Themes;
using Termde.Core.Views;
using Termde.Sdk.Commands;
using Termde.Sdk.Configuration;
using Termde.Sdk.Input;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Keys;
using Termde.Sdk.Notifications;
using Termde.Sdk.Text;
using Termde.Sdk.Threading;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.Views;

/**
* <summary>
* Tests for the editors part of <see cref="Workbench"/>, <see cref="EditorCommands"/>,
* <see cref="EditingCommands"/>, and <see cref="EditorService"/>.
* </summary>
*/
public sealed class WorkbenchEditorTests : IDisposable
{
    /** <summary>A folder for the test's files, with an .editorconfig marked root so none above it applies.</summary> */
    private readonly string _folder = Directory.CreateTempSubdirectory("termde-editors-").FullName;

    /** <summary>The event bus.</summary> */
    private readonly EventBus _events = new(NullLogger<EventBus>.Instance);

    /** <summary>The context keys.</summary> */
    private readonly ContextKeys _context;

    /** <summary>The settings, with the editor settings registered.</summary> */
    private readonly Settings _settings = new();

    /** <summary>The commands.</summary> */
    private readonly CommandRegistry _registry = new();

    /** <summary>Runs commands.</summary> */
    private readonly CommandDispatcher _dispatcher;

    /** <summary>The clock, which only the tests move.</summary> */
    private readonly FakeTimeProvider _time = new();

    /** <summary>Fills the preset layer with the standard preset.</summary> */
    private readonly PresetLayer _preset;

    /** <summary>The key bindings.</summary> */
    private readonly Keymap _keymap;

    /** <summary>Presses keys.</summary> */
    private readonly KeyInput _keys;

    /** <summary>The notifications posted.</summary> */
    private readonly NotificationService _notifications;

    /** <summary>The buffers.</summary> */
    private readonly BufferManager _buffers;

    /** <summary>The workbench under test, in an 80 by 24 window.</summary> */
    private readonly Workbench _workbench;

    /** <summary>Opens files in editors.</summary> */
    private readonly EditorService _service;

    /**
    * <summary>
    * Creates the workbench with the view, layout, editor, and editing commands, their
    * default bindings and the standard preset's, the buffers, and the editor service, in an
    * 80 by 24 window.
    * </summary>
    */
    public WorkbenchEditorTests()
    {
        File.WriteAllText(Path.Combine(_folder, ".editorconfig"), "root = true\n");
        _context = new ContextKeys(_events);
        foreach (SettingDefinition setting in new FileSettings().GetSettings().Concat(new BufferSettings().GetSettings()).Concat(new EditorSettings().GetSettings()))
        {
            _settings.Register(setting);
        }

        _notifications = new NotificationService(_events, _time, NullLogger<NotificationService>.Instance);
        _keymap = new Keymap(_registry, _events, NullLogger<Keymap>.Instance);
        _dispatcher = new CommandDispatcher(_registry, _context, _notifications, _events, NullLogger<CommandDispatcher>.Instance);
        _keys = new KeyInput(_keymap, _dispatcher, _context, _events, _settings, NullLogger<KeyInput>.Instance);
        ImmediateLoop loop = new();
        _workbench = new Workbench(loop, _events, _context, _notifications, _keymap, _registry, _dispatcher, new ThemeService([new WorkbenchThemeTokens()], _events), _settings, new ConfigurationFiles(Path.Combine(_folder, "config.toml"), _folder, "/home"), _time);
        _buffers = new BufferManager(_settings, _notifications, _events, loop, _time, NullLogger<BufferManager>.Instance);
        _service = new EditorService(_buffers, _workbench, _notifications);

        List<KeyBindingDefinition> bindings = [];
        object[] contributors = [new WorkbenchCommands(_workbench), new LayoutCommands(_workbench), new EditorCommands(_workbench), new EditingCommands(_workbench), new TabCommands(_workbench)];
        foreach (object contributor in contributors)
        {
            foreach (CommandDefinition command in ((ICommandContributor)contributor).GetCommands())
            {
                _registry.Register(command);
            }

            bindings.AddRange(((IKeyBindingContributor)contributor).GetKeyBindings());
        }

        _keymap.SetLayer(KeymapLayer.Default, bindings);
        _preset = new PresetLayer(contributors.OfType<IPresetKeyBindingContributor>(), _keymap, _settings, _events, NullLogger<PresetLayer>.Instance);
        _preset.Apply();
        _workbench.SetWindowSize(80, 24);
    }

    /** <summary>The editor area's text, below its title row.</summary> */
    private CellRectangle Content => _workbench.Current.Layout.Editor.Content;

    /**
    * <summary>
    * Opening a file shows it in an editor with the focus, makes its buffer the most recently
    * used, and puts a blinking bar cursor after the gutter on its first line.
    * </summary>
    */
    [Fact]
    public void OpeningFileShowsEditor()
    {
        Assert.Empty(_keymap.GetDiagnostics());
        _workbench.Focus(WorkbenchRegion.SidePanel);

        Editor? editor = _service.Open(Write("a.txt", "first\nsecond"));

        Assert.NotNull(editor);
        Assert.Same(editor, _workbench.ActiveEditor);
        EditorView view = Assert.IsType<EditorView>(_workbench.Current.Editor.ActiveView);
        Assert.Equal(("a.txt", 2, "first"), (view.Title, view.LineCount, view.Rows[0].Text.Text));
        Assert.Equal(WorkbenchRegion.Editor, _workbench.Current.Focus);
        Assert.Same(editor.Buffer, _buffers.RecentlyUsed[0]);
        Assert.Equal(new CursorView(Content.X + view.GutterWidth, Content.Y, CursorShape.Bar, Blinking: true), _workbench.Current.Cursor);
        Assert.Equal(true, _context.GetValue(Workbench.EditorTextFocusKey));
        Assert.Equal(false, _context.GetValue(Workbench.TextViewFocusKey));
    }

    /**
    * <summary>
    * A file open already shows in its own editor, brought back on top, and its buffer
    * becomes the most recently used again.
    * </summary>
    */
    [Fact]
    public void OpeningAgainReusesEditor()
    {
        Editor first = _service.Open(Write("a.txt", "a"))!;
        Editor second = _service.Open(Write("b.txt", "b"))!;
        Assert.Equal([first, second], _workbench.Editors);

        Assert.Same(first, _service.Open(first.Buffer.Path!));

        Assert.Equal([second, first], _workbench.Editors);
        Assert.Same(first.Buffer, _buffers.RecentlyUsed[0]);
        Assert.Equal("a.txt", _workbench.Current.Editor.ActiveView!.Title);
    }

    /**
    * <summary>
    * A folder or a binary file is reported as an error and opens nothing.
    * </summary>
    */
    [Fact]
    public void FilesThatCannotOpenAreReported()
    {
        string binary = Path.Combine(_folder, "data.bin");
        File.WriteAllBytes(binary, [0, 1, 2, 0, 0, 0, 3]);

        Assert.Null(_service.Open(_folder));
        Assert.Null(_service.Open(binary));

        Assert.Null(_workbench.Current.Editor.ActiveView);
        Assert.Equal(2, _notifications.Recent.Count(notification => notification.Severity == NotificationSeverity.Error));
        Assert.Contains(_notifications.Recent, notification => notification.Message.StartsWith($"Cannot open {binary}: The file looks binary", StringComparison.Ordinal));
    }

    /**
    * <summary>
    * The arrows, End, and Ctrl+End move the editor's cursor, and the title's position and the
    * snapshot's cursor follow.
    * </summary>
    */
    [Fact]
    public void KeysMoveCursor()
    {
        _service.Open(Write("a.txt", "first\nsecond\nthird"));

        Press("down", "end", "left");

        EditorView view = Assert.IsType<EditorView>(_workbench.Current.Editor.ActiveView);
        Assert.Equal(new TextPosition(1, 5), view.Cursor);
        Assert.Equal((Content.X + view.GutterWidth + 5, Content.Y + 1), (_workbench.Current.Cursor!.Column, _workbench.Current.Cursor.Row));

        Press("ctrl+end");
        Assert.Equal(new TextPosition(2, 5), Assert.IsType<EditorView>(_workbench.Current.Editor.ActiveView).Cursor);
    }

    /**
    * <summary>
    * A text view over an editor takes the keys and hides the cursor until it is closed.
    * </summary>
    */
    [Fact]
    public void TextViewOverEditorTakesKeys()
    {
        _service.Open(Write("a.txt", "first\nsecond"));
        _workbench.OpenTextView("test.view", "Test", [.. Enumerable.Range(0, 50).Select(line => StyledLine.Plain($"line {line}"))]);

        Assert.Equal(false, _context.GetValue(Workbench.EditorTextFocusKey));
        Assert.Equal(true, _context.GetValue(Workbench.TextViewFocusKey));
        Assert.Null(_workbench.Current.Cursor);
        Assert.Null(_workbench.ActiveEditor);
        Press("down");
        Assert.Equal(1, _workbench.Current.Editor.ActiveView!.TopLine);

        Press("escape");
        Press("down");
        Assert.Equal(new TextPosition(1, 0), Assert.IsType<EditorView>(_workbench.Current.Editor.ActiveView).Cursor);
        Assert.NotNull(_workbench.Current.Cursor);
    }

    /**
    * <summary>
    * Clicking in the editor places the cursor and gives it the focus, dragging selects, and
    * the wheel scrolls it without moving the cursor.
    * </summary>
    */
    [Fact]
    public void MouseClicksDragsAndScrolls()
    {
        Editor editor = _service.Open(Write("a.txt", string.Join('\n', Enumerable.Range(0, 100).Select(line => $"line {line}"))))!;
        _workbench.Focus(WorkbenchRegion.SidePanel);
        int text = Content.X + editor.Build().GutterWidth;

        Mouse(MouseAction.Press, MouseButton.Left, text + 2, Content.Y + 1);
        Assert.Equal(WorkbenchRegion.Editor, _workbench.Current.Focus);
        Assert.Equal(new TextPosition(1, 2), editor.Text.GetPosition(editor.Selections.Primary.Active));

        Mouse(MouseAction.Drag, MouseButton.Left, text + 4, Content.Y + 2);
        Mouse(MouseAction.Release, MouseButton.Left, text + 4, Content.Y + 2);
        Mouse(MouseAction.Drag, MouseButton.Left, text, Content.Y);
        Assert.Equal(new Selection(editor.Text.GetOffset(new TextPosition(1, 2)), editor.Text.GetOffset(new TextPosition(2, 4))), editor.Selections.Primary);

        Mouse(MouseAction.Press, MouseButton.WheelDown, text, Content.Y);
        Assert.Equal(Workbench.WheelLines, _workbench.Current.Editor.ActiveView!.TopLine);
        Assert.Equal(new TextPosition(2, 4), editor.Text.GetPosition(editor.Selections.Primary.Active));
    }

    /**
    * <summary>
    * The cursor shows only while the editor area has the focus, in the shape the settings
    * give, and a change to an editor setting makes a new snapshot.
    * </summary>
    */
    [Fact]
    public void CursorFollowsFocusAndSettings()
    {
        _service.Open(Write("a.txt", "text"));

        _workbench.Focus(WorkbenchRegion.SidePanel);
        Assert.Null(_workbench.Current.Cursor);
        Assert.Equal(false, _context.GetValue(Workbench.EditorTextFocusKey));

        _workbench.Focus(WorkbenchRegion.Editor);
        _settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object>
        {
            [EditorSettings.CursorStyle.Key] = EditorSettings.UnderlineCursor,
            [EditorSettings.CursorBlink.Key] = false,
            [EditorSettings.LineNumbersSetting.Key] = EditorSettings.NoNumbers,
        });
        long version = _workbench.Current.Version;
        _events.Publish(new ConfigurationChanged([EditorSettings.CursorStyle.Key]));

        Assert.True(_workbench.Current.Version > version);
        Assert.Equal(new CursorView(Content.X + Editor.SignColumnWidth, Content.Y, CursorShape.Underline, Blinking: false), _workbench.Current.Cursor);
    }

    /**
    * <summary>
    * A smaller window gives the editor fewer rows, and moving the cursor scrolls it in them.
    * </summary>
    */
    [Fact]
    public void ResizingSizesEditor()
    {
        Editor editor = _service.Open(Write("a.txt", string.Join('\n', Enumerable.Range(0, 100).Select(line => $"line {line}"))))!;

        _workbench.SetWindowSize(80, 12);
        Assert.Equal(Content.Height, Assert.IsType<EditorView>(_workbench.Current.Editor.ActiveView).Rows.Count);

        for (int line = 0; line < Content.Height; line++)
        {
            Press("down");
        }

        Assert.True(editor.TopLine > 0);
        Assert.InRange(_workbench.Current.Cursor!.Row, Content.Y, Content.Bottom - 1);
    }

    /**
    * <summary>
    * Closing a buffer closes its editor, and the editor under it becomes the most recently
    * used.
    * </summary>
    */
    [Fact]
    public void ClosingBufferClosesEditor()
    {
        Editor first = _service.Open(Write("a.txt", "a"))!;
        Editor second = _service.Open(Write("b.txt", "b"))!;
        _buffers.Activate(second.Buffer);

        _buffers.Close(second.Buffer);

        Assert.Equal([first], _workbench.Editors);
        Assert.Same(first, _workbench.ActiveEditor);
        Assert.Same(first.Buffer, _buffers.RecentlyUsed[0]);
        Assert.Throws<ObjectDisposedException>(() => second.MoveCursor(CursorMove.Down));
    }

    /**
    * <summary>
    * Keys without a binding type their text into the editor with the focus, at once, in
    * order with the keys bound to editing commands, and pasted text goes in as pasted; while
    * another region has the focus or a menu is open, neither reaches the editor.
    * </summary>
    */
    [Fact]
    public void TypingAndPastingGoToTheEditorWithTheFocus()
    {
        Editor editor = _service.Open(Write("a.txt", "ab"))!;

        Press("x", "space", "y", "enter", "backspace");
        Assert.Equal("x yab", editor.Text.GetText());
        _events.Publish(new TextPasted("1\r\n2"));
        Press("tab");
        Assert.Equal(("x y1\n2   ab", Selection.Caret(9)), (editor.Text.GetText(), editor.Selections.Primary));
        Assert.True(editor.Buffer.IsModified);

        _workbench.Focus(WorkbenchRegion.SidePanel);
        Press("z");
        _events.Publish(new TextPasted("z"));
        _workbench.Focus(WorkbenchRegion.Editor);
        Assert.True(_workbench.OpenMenu(Menus.File));
        Press("z");
        _events.Publish(new TextPasted("z"));
        _workbench.CloseMenu();
        Assert.Equal("x y1\n2   ab", editor.Text.GetText());
    }

    /**
    * <summary>
    * The standard preset selects with Shift, moves by word with Ctrl+Up and Ctrl+Down,
    * outdents, selects all, undoes and redoes, and closes the tab with Ctrl+W.
    * </summary>
    */
    [Fact]
    public void TheStandardPresetEdits()
    {
        Editor editor = _service.Open(Write("a.txt", "    foo bar\nbaz"))!;

        Press("ctrl+down");
        Assert.Equal(Selection.Caret(7), editor.Selections.Primary);
        Press("ctrl+down");
        Assert.Equal(Selection.Caret(11), editor.Selections.Primary);
        Press("ctrl+up", "shift+right", "shift+end");
        Assert.Equal((8, 11), (editor.Selections.Primary.Anchor, editor.Selections.Primary.Active));
        Press("ctrl+up", "ctrl+up");
        Assert.Equal(Selection.Caret(4), editor.Selections.Primary);
        Press("shift+tab");
        Assert.Equal(("foo bar\nbaz", Selection.Caret(0)), (editor.Text.GetText(), editor.Selections.Primary));

        Press("ctrl+a", "x");
        Assert.Equal("x", editor.Text.GetText());
        Press("ctrl+z");
        Assert.Equal(("foo bar\nbaz", new Selection(0, 11)), (editor.Text.GetText(), editor.Selections.Primary));
        Press("ctrl+z", "ctrl+y", "ctrl+y");
        Assert.Equal("x", editor.Text.GetText());

        // Back at the text as saved, the tab closes without a question
        Press("ctrl+z", "ctrl+z");
        Assert.False(editor.Buffer.IsModified);
        Press("ctrl+w");
        Assert.Empty(_workbench.Editors);
    }

    /**
    * <summary>
    * Ctrl+6, which most terminals send as ctrl+^, starts selection mode, which the status bar
    * shows before the file; moves then select, by word too, and Ctrl+6 again keeps the
    * selection; Escape cancels it.
    * </summary>
    */
    [Fact]
    public void SelectionModeSelectsByWord()
    {
        Editor editor = _service.Open(Write("a.txt", "foo bar baz"))!;

        Press("ctrl+^");
        StatusItemView mode = _workbench.Current.StatusBar.Items[0];
        Assert.Equal((Workbench.ModeSegmentId, Workbench.SelectingText, StyleTokens.StatusBarMode), (mode.Id, mode.Text, mode.Style));
        Assert.Equal(Workbench.FileSegmentId, _workbench.Current.StatusBar.Items[1].Id);
        Press("ctrl+down", "ctrl+down");
        Assert.Equal(new Selection(0, 7), editor.Selections.Primary);
        Press("ctrl+6");
        Assert.DoesNotContain(_workbench.Current.StatusBar.Items, item => item.Id == Workbench.ModeSegmentId);
        Assert.Equal(new Selection(0, 7), editor.Selections.Primary);

        Press("ctrl+6", "ctrl+up", "escape");
        Assert.Equal((Selection.Caret(4), false), (editor.Selections.Primary, editor.IsSelecting));
    }

    /**
    * <summary>
    * A second click on the same cell soon after the first selects the word there; a third
    * click, a click elsewhere, or one later, places the cursor.
    * </summary>
    */
    [Fact]
    public void DoubleClicksSelectAWord()
    {
        Editor editor = _service.Open(Write("a.txt", "foo bar baz"))!;
        int text = Content.X + editor.Build().GutterWidth;

        Click(text + 5);
        Assert.Equal(Selection.Caret(5), editor.Selections.Primary);
        _time.Advance(Workbench.DoubleClickTime);
        Click(text + 5);
        Assert.Equal(new Selection(4, 7), editor.Selections.Primary);
        Click(text + 5);
        Assert.Equal(Selection.Caret(5), editor.Selections.Primary);

        Click(text + 9);
        Assert.Equal(Selection.Caret(9), editor.Selections.Primary);
        _time.Advance(Workbench.DoubleClickTime + TimeSpan.FromMilliseconds(1));
        Click(text + 9);
        Assert.Equal(Selection.Caret(9), editor.Selections.Primary);
    }

    /**
    * <summary>
    * Go to Line asks for a line, refuses one past the last, and puts the cursor at the line
    * and column given; an empty answer goes nowhere, and arguments skip the question.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task GoToLineAsksForALine()
    {
        Editor editor = _service.Open(Write("a.txt", string.Join('\n', Enumerable.Range(0, 30).Select(line => $"line {line}"))))!;

        Task<CommandResult> run = _dispatcher.ExecuteAsync(EditingCommands.GoToLineId, cancellationToken: TestContext.Current.CancellationToken);
        DialogView dialog = _workbench.Current.Dialog!;
        Assert.Equal(EditingCommands.GoToLineTitle, dialog.Title);
        string message = string.Join(' ', dialog.Lines.Select(line => line.Text.Text.Trim()));
        Assert.Contains("Type a line from 1 to 30,", message, StringComparison.Ordinal);
        Assert.Contains("The cursor is at 1:1.", message, StringComparison.Ordinal);
        _events.Publish(new TextPasted("40"));
        Assert.Contains(_workbench.Current.Dialog!.Lines, line => line.Text.Text == "There are only 30 lines.");
        Assert.False(_workbench.AcceptDialog());
        Assert.True(_workbench.CancelDialog());
        Assert.True((await run).Succeeded);
        Assert.Equal(Selection.Caret(0), editor.Selections.Primary);

        run = _dispatcher.ExecuteAsync(EditingCommands.GoToLineId, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(_workbench.AcceptDialog());
        Assert.True((await run).Succeeded);
        Assert.Equal(Selection.Caret(0), editor.Selections.Primary);

        run = _dispatcher.ExecuteAsync(EditingCommands.GoToLineId, cancellationToken: TestContext.Current.CancellationToken);
        _events.Publish(new TextPasted("12:3"));
        Assert.True(_workbench.AcceptDialog());
        Assert.True((await run).Succeeded);
        Assert.Equal(new TextPosition(11, 2), editor.Text.GetPosition(editor.Selections.Primary.Active));

        Assert.True((await _dispatcher.ExecuteAsync(EditingCommands.GoToLineId, CommandArguments.Empty.With(EditingCommands.LineParameter, 5L).With(EditingCommands.ColumnParameter, 4L), cancellationToken: TestContext.Current.CancellationToken)).Succeeded);
        Assert.Null(_workbench.Current.Dialog);
        Assert.Equal(new TextPosition(4, 3), editor.Text.GetPosition(editor.Selections.Primary.Active));
    }

    /**
    * <summary>
    * An answer to Go to Line after its editor closed goes nowhere.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task GoToLineAfterItsEditorClosedGoesNowhere()
    {
        Editor editor = _service.Open(Write("a.txt", "a\nb"))!;
        Task<CommandResult> run = _dispatcher.ExecuteAsync(EditingCommands.GoToLineId, cancellationToken: TestContext.Current.CancellationToken);

        _buffers.Close(editor.Buffer);
        _events.Publish(new TextPasted("2"));

        Assert.True(_workbench.AcceptDialog());
        Assert.True((await run).Succeeded);
        Assert.Empty(_workbench.Editors);
    }

    /**
    * <summary>
    * Ends the service, the workbench, and the buffers, and deletes the test's folder.
    * </summary>
    */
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
    * Writes a file in the test's folder.
    * </summary>
    * <param name="name">The file's name.</param>
    * <param name="text">Its text.</param>
    * <returns>Its full path.</returns>
    */
    private string Write(string name, string text)
    {
        string path = Path.Combine(_folder, name);
        File.WriteAllText(path, text);
        return path;
    }

    /**
    * <summary>
    * Presses keys, one after another.
    * </summary>
    * <param name="keys">The keys, such as "down".</param>
    */
    private void Press(params string[] keys)
    {
        foreach (string key in keys)
        {
            _keys.Press(KeyChord.Parse(key));
        }
    }

    /**
    * <summary>
    * Clicks the left button on the editor's first row of text.
    * </summary>
    * <param name="column">The column.</param>
    */
    private void Click(int column)
    {
        Mouse(MouseAction.Press, MouseButton.Left, column, Content.Y);
        Mouse(MouseAction.Release, MouseButton.Left, column, Content.Y);
    }

    /**
    * <summary>
    * Sends the workbench a mouse event.
    * </summary>
    * <param name="action">What happened.</param>
    * <param name="button">The button.</param>
    * <param name="column">The column.</param>
    * <param name="row">The row.</param>
    */
    private void Mouse(MouseAction action, MouseButton button, int column, int row)
    {
        _workbench.HandleMouse(new MouseEvent(action, button, column, row, KeyModifiers.None));
    }

    /**
    * <summary>
    * A loop that runs posted work at once, on the caller's thread.
    * </summary>
    */
    private sealed class ImmediateLoop : IEditorLoop
    {
        /** <inheritdoc/> */
        public void Post(Action work)
        {
            work();
        }
    }
}

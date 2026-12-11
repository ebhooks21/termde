/**
* WorkbenchFindTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the workbench's find bar: Ctrl+F opening it with the word or the selection,
* finding as the query is typed and edited, Enter, F3, and Shift+F3, Escape closing it before
* the selection, the toggles and their keys (Alt+W and Alt+R before the menus'), replacing
* with Ctrl+H, Enter, and the buttons, Tab through its parts, the mouse on it, pasting into it,
* its context keys, where it and the cursor are drawn, and when it shows.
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
using Termde.Sdk.Text;
using Termde.Sdk.Threading;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.Views;

/**
* <summary>
* Tests for the find part of <see cref="Workbench"/>, <see cref="FindBar"/>, and
* <see cref="FindCommands"/>.
* </summary>
*/
public sealed class WorkbenchFindTests : IDisposable
{
    /** <summary>The text the tests find in.</summary> */
    private const string Text = "one two one\nthree one";

    /** <summary>A folder for the test's files, with an .editorconfig marked root so none above it applies.</summary> */
    private readonly string _folder = Directory.CreateTempSubdirectory("termde-find-").FullName;

    /** <summary>The event bus.</summary> */
    private readonly EventBus _events = new(NullLogger<EventBus>.Instance);

    /** <summary>The context keys.</summary> */
    private readonly ContextKeys _context;

    /** <summary>The settings, with the editor settings registered.</summary> */
    private readonly Settings _settings = new();

    /** <summary>The commands.</summary> */
    private readonly CommandRegistry _registry = new();

    /** <summary>Fills the preset layer with the standard preset.</summary> */
    private readonly PresetLayer _preset;

    /** <summary>Presses keys.</summary> */
    private readonly KeyInput _keys;

    /** <summary>The buffers.</summary> */
    private readonly BufferManager _buffers;

    /** <summary>The workbench under test, in an 80 by 24 window.</summary> */
    private readonly Workbench _workbench;

    /** <summary>Opens files in editors.</summary> */
    private readonly EditorService _service;

    /**
    * <summary>
    * Creates the workbench with the editor, editing, menu, and find commands, their default
    * bindings and the standard preset's, the buffers, and the editor service, in an 80 by
    * 24 window.
    * </summary>
    */
    public WorkbenchFindTests()
    {
        File.WriteAllText(Path.Combine(_folder, ".editorconfig"), "root = true\n");
        _context = new ContextKeys(_events);
        foreach (SettingDefinition setting in new FileSettings().GetSettings().Concat(new BufferSettings().GetSettings()).Concat(new EditorSettings().GetSettings()))
        {
            _settings.Register(setting);
        }

        FakeTimeProvider time = new();
        NotificationService notifications = new(_events, time, NullLogger<NotificationService>.Instance);
        Keymap keymap = new(_registry, _events, NullLogger<Keymap>.Instance);
        CommandDispatcher dispatcher = new(_registry, _context, notifications, _events, NullLogger<CommandDispatcher>.Instance);
        _keys = new KeyInput(keymap, dispatcher, _context, _events, _settings, NullLogger<KeyInput>.Instance);
        ImmediateLoop loop = new();
        _workbench = new Workbench(loop, _events, _context, notifications, keymap, _registry, dispatcher, new ThemeService([new WorkbenchThemeTokens()], _events), _settings, new ConfigurationFiles(Path.Combine(_folder, "config.toml"), _folder, "/home"), time);
        _buffers = new BufferManager(_settings, notifications, _events, loop, time, NullLogger<BufferManager>.Instance);
        _service = new EditorService(_buffers, _workbench, notifications);

        // In the host's order: the menus' bindings, then the find bar's, which come first where both apply
        List<KeyBindingDefinition> bindings = [];
        object[] contributors = [new WorkbenchCommands(_workbench), new LayoutCommands(_workbench), new EditorCommands(_workbench), new EditingCommands(_workbench), new TabCommands(_workbench), new MenuCommands(_workbench), new FindCommands(_workbench)];
        foreach (object contributor in contributors)
        {
            foreach (CommandDefinition command in ((ICommandContributor)contributor).GetCommands())
            {
                _registry.Register(command);
            }

            if (contributor is IKeyBindingContributor bound)
            {
                bindings.AddRange(bound.GetKeyBindings());
            }
        }

        keymap.SetLayer(KeymapLayer.Default, bindings);
        _preset = new PresetLayer(contributors.OfType<IPresetKeyBindingContributor>(), keymap, _settings, _events, NullLogger<PresetLayer>.Instance);
        _preset.Apply();
        _workbench.SetWindowSize(80, 24);
    }

    /** <summary>The editor area's text, below its title row.</summary> */
    private CellRectangle Content => _workbench.Current.Layout.Editor.Content;

    /** <summary>The find bar as last drawn.</summary> */
    private FindBarView Bar => _workbench.Current.Editor.Find ?? throw new InvalidOperationException("The find bar is not drawn.");

    /**
    * <summary>
    * Ctrl+F opens the bar across the editor area's last two rows, under a line saying which
    * match is selected; what to find is the word at the cursor, selected so typing replaces
    * it, and the keyboard is in its field.
    * </summary>
    */
    [Fact]
    public void CtrlFOpensTheBarWithTheWordAtTheCursor()
    {
        Editor editor = Open();
        Assert.Null(_workbench.Current.Editor.Find);

        Press("ctrl+f");
        Assert.Equal(("one", true), (_workbench.FindBar.Query.Text, _workbench.FindBar.Query.IsAllSelected));
        Assert.Equal(new Selection(0, 3), editor.Selections.Primary);

        CellRectangle content = Content;
        FindBarView bar = Bar;
        Assert.Equal(new CellRectangle(content.X, content.Bottom - 2, content.Width, 2), bar.Bounds);
        Assert.Equal(" 1 of 3 ", Status());

        // A space, the label, the field, then the toggles and the close button
        FindFieldView field = Assert.Single(bar.Fields);
        Assert.Equal(("query", "Find", content.X + 1, content.X + FindBar.LabelWidth, bar.Bounds.Y + 1, "one", true), (field.Id, field.Label, field.LabelColumn, field.Column, field.Row, field.Text, field.IsSelected));
        Assert.Equal(content.Right - 17, field.Column + field.Width);
        Assert.Equal(["matchCase", "wholeWord", "regex", "close"], bar.Buttons.Select(button => button.Id));
        Assert.Equal([" Aa ", " ab ", " .* ", " × "], bar.Buttons.Select(button => button.Text));
        Assert.Equal(field.Column + field.Width + 1, bar.Buttons[0].Column);
        Assert.All(bar.Buttons, button => Assert.False(button.IsSelected));
        Assert.Equal(new CursorView(field.Column + 3, field.Row, CursorShape.Bar, true), _workbench.Current.Cursor);

        Assert.Equal(true, _context.GetValue(Workbench.FindOpenKey));
        Assert.Equal(true, _context.GetValue(Workbench.FindFocusKey));
        Assert.Equal("query", _context.GetValue(Workbench.FindPartKey));
        Assert.Equal(true, _context.GetValue(Workbench.FindFieldFocusKey));
        Assert.Equal(false, _context.GetValue(Workbench.EditorTextFocusKey));
    }

    /**
    * <summary>
    * The editor gives the bar its last rows: two to find, three to replace, and none once it
    * closes.
    * </summary>
    */
    [Fact]
    public void TheEditorGivesTheBarItsLastRows()
    {
        Open(string.Concat(Enumerable.Repeat("line\n", 50)));
        int rows = Content.Height;
        Assert.Equal(rows, Rows());
        Press("ctrl+f");
        Assert.Equal(rows - 2, Rows());
        Press("ctrl+h");
        Assert.Equal(rows - 3, Rows());
        Press("escape");
        Assert.Equal(rows, Rows());
    }

    /**
    * <summary>
    * Typing in the field finds as the query changes, from the match selected, and never
    * reaches the editor's text; Enter selects the next match, going around.
    * </summary>
    */
    [Fact]
    public void TypingFindsAsTheQueryChanges()
    {
        Editor editor = Open();
        Press("ctrl+f", "t");
        Assert.Equal(("t", new Selection(4, 5)), (_workbench.FindBar.Query.Text, editor.Selections.Primary));
        Press("h");
        Assert.Equal(new Selection(12, 14), editor.Selections.Primary);
        Press("backspace");
        Assert.Equal(new Selection(12, 13), editor.Selections.Primary);
        Assert.Equal(" 2 of 2 ", Status());
        Press("enter");
        Assert.Equal(new Selection(4, 5), editor.Selections.Primary);
        Press("left", "x", "home", "delete", "end", "right", "y");
        Assert.Equal("ty", _workbench.FindBar.Query.Text);
        Assert.Equal(" No results ", Status());
        Assert.Equal(StyleTokens.Warning, Bar.Status.Spans[0].Style);
        Assert.Equal(new Selection(4, 5), editor.Selections.Primary);
        Assert.Equal(Text, editor.Text.GetText());
        Assert.False(editor.Buffer.IsModified);
    }

    /**
    * <summary>
    * Escape in the field closes the bar and gives the keyboard back to the editor, keeping
    * the match selected; the editor gets its rows back. With the keyboard in the editor and
    * the bar open, Escape closes the bar before it cancels the selection.
    * </summary>
    */
    [Fact]
    public void EscapeClosesTheBarBeforeTheSelection()
    {
        Editor editor = Open();
        Press("ctrl+f", "escape");
        Assert.False(_workbench.FindBar.IsOpen);
        Assert.Null(_workbench.Current.Editor.Find);
        Assert.Equal(new Selection(0, 3), editor.Selections.Primary);
        Assert.Equal(true, _context.GetValue(Workbench.EditorTextFocusKey));
        Assert.Equal(false, _context.GetValue(Workbench.FindOpenKey));

        Press("ctrl+f");
        Click(Content.X + 10, Content.Y + 1);
        Assert.True(_workbench.FindBar.IsOpen);
        Assert.Equal(true, _context.GetValue(Workbench.EditorTextFocusKey));
        Assert.Equal(false, _context.GetValue(Workbench.FindFocusKey));
        editor.SetSelections(SelectionSet.Of(new Selection(0, 3)));
        Press("escape");
        Assert.False(_workbench.FindBar.IsOpen);
        Assert.Equal(new Selection(0, 3), editor.Selections.Primary);
        Press("escape");
        Assert.Equal(Selection.Caret(3), editor.Selections.Primary);
    }

    /**
    * <summary>
    * F3 and Shift+F3 find the next and previous match with the keyboard left in the editor;
    * with the bar closed, they open it without the keyboard, finding the word at the cursor.
    * </summary>
    */
    [Fact]
    public void F3FindsWithTheKeyboardInTheEditor()
    {
        Editor editor = Open();
        editor.SetSelections(SelectionSet.Caret(9));

        Press("f3");
        Assert.True(_workbench.FindBar.IsOpen);
        Assert.False(_workbench.FindBar.HasFocus);
        Assert.Equal(("one", new Selection(18, 21)), (_workbench.FindBar.Query.Text, editor.Selections.Primary));
        Assert.Equal(true, _context.GetValue(Workbench.EditorTextFocusKey));
        Press("f3");
        Assert.Equal(new Selection(0, 3), editor.Selections.Primary);
        Press("shift+f3", "shift+f3");
        Assert.Equal(new Selection(8, 11), editor.Selections.Primary);

        // Typing goes to the editor, and the matches follow its text
        Press("x");
        Assert.Equal("one two x\nthree one", editor.Text.GetText());
        Assert.Equal(" ? of 2 ", Status());
    }

    /**
    * <summary>
    * The toggles flip with Alt+C, Alt+W, and Alt+R while the keyboard is in the bar, rather
    * than opening the Workspace and Run menus, and with Enter and Space on the toggle Tab
    * moves to; each finds again.
    * </summary>
    */
    [Fact]
    public void TheTogglesFlipWithTheirKeys()
    {
        Editor editor = Open("One one oneself");
        Press("ctrl+f", "o", "n", "e");
        Assert.Equal(" 1 of 3 ", Status());

        Press("alt+c");
        Assert.True(_workbench.FindBar.MatchCase);
        Assert.Equal((" 1 of 2 ", new Selection(4, 7)), (Status(), editor.Selections.Primary));
        Press("alt+w");
        Assert.True(_workbench.FindBar.WholeWord);
        Assert.Null(_workbench.Current.MenuBar.Menu);
        Assert.Equal(" 1 of 1 ", Status());
        Press("alt+r");
        Assert.True(_workbench.FindBar.IsRegex);
        Assert.Null(_workbench.Current.MenuBar.Menu);
        Assert.True(Bar.Buttons.Take(3).All(button => button.IsOn == true));

        Press("tab");
        Assert.Equal(("matchCase", true), (_context.GetValue(Workbench.FindPartKey), Bar.Buttons[0].IsSelected));
        Assert.Equal(Bar.Buttons[0].Column + 1, _workbench.Current.Cursor?.Column);
        Press("space");
        Assert.False(_workbench.FindBar.MatchCase);
        Press("enter");
        Assert.True(_workbench.FindBar.MatchCase);
        Press("tab", "tab", "enter", "tab");
        Assert.False(_workbench.FindBar.IsRegex);
        Assert.Equal("query", _context.GetValue(Workbench.FindPartKey));
        Press("shift+tab");
        Assert.Equal("regex", _context.GetValue(Workbench.FindPartKey));

        // A regular expression that is not valid says why on the bar's line
        Press("shift+tab", "shift+tab", "shift+tab", "alt+r", "(");
        Assert.Equal(StyleTokens.Error, Bar.Status.Spans[0].Style);
        Assert.Contains("Not enough )'s", Status(), StringComparison.Ordinal);

        // With the keyboard in the editor, Alt+W opens the Workspace menu
        Press("escape", "alt+w");
        Assert.Equal(Menus.Workspace, _workbench.Current.MenuBar.Menu?.Id);
    }

    /**
    * <summary>
    * Ctrl+H shows the replacement's row with the keyboard in it; Enter there replaces the
    * selected match and selects the next, and Replace All, which Tab reaches, replaces the
    * rest as one undo step.
    * </summary>
    */
    [Fact]
    public void CtrlHReplaces()
    {
        Editor editor = Open();
        Press("ctrl+h");
        Assert.True(_workbench.FindBar.ShowsReplace);
        Assert.Equal("replacement", _context.GetValue(Workbench.FindPartKey));
        FindBarView bar = Bar;
        Assert.Equal(Content.Bottom - 3, bar.Bounds.Y);
        Assert.Equal(["query", "replacement"], bar.Fields.Select(field => field.Id));
        Assert.Equal("Replace", bar.Fields[1].Label);
        Assert.Equal(["replace", "replaceAll"], bar.Buttons.Skip(4).Select(button => button.Id));
        Assert.Equal(bar.Buttons[0].Column, bar.Buttons[4].Column);

        Press("1", "enter");
        Assert.Equal(("1 two one\nthree one", new Selection(6, 9)), (editor.Text.GetText(), editor.Selections.Primary));
        Press("tab", "tab", "enter");
        Assert.Equal("1 two 1\nthree 1", editor.Text.GetText());
        Assert.Equal(" No results ", Status());
        Assert.True(editor.Undo());
        Assert.Equal("1 two one\nthree one", editor.Text.GetText());

        // Ctrl+F leaves replacing, and Ctrl+H with nothing to find puts the keyboard in the query
        Press("ctrl+f");
        Assert.False(_workbench.FindBar.ShowsReplace);
        Assert.Equal(Content.Bottom - 2, Bar.Bounds.Y);
        Press("backspace", "ctrl+h");
        Assert.Equal("query", _context.GetValue(Workbench.FindPartKey));
    }

    /**
    * <summary>
    * A click in a field puts the keyboard there at the cell, a toggle flips, the buttons
    * press, the close button closes the bar, and a click in the editor's text gives the
    * keyboard back to the editor with the bar left open.
    * </summary>
    */
    [Fact]
    public void TheMouseWorksTheBar()
    {
        Editor editor = Open();
        Press("ctrl+h", "1");
        FindBarView bar = Bar;

        Click(bar.Fields[0].Column + 1, bar.Fields[0].Row);
        Assert.Equal(("query", 1, false), (_context.GetValue(Workbench.FindPartKey), _workbench.FindBar.Query.Cursor, _workbench.FindBar.Query.IsAllSelected));
        Click(bar.Buttons[0].Column, bar.Buttons[0].Row);
        Assert.True(_workbench.FindBar.MatchCase);
        Click(bar.Buttons[4].Column + 2, bar.Buttons[4].Row);
        Assert.Equal("1 two one\nthree one", editor.Text.GetText());
        Click(bar.Buttons[5].Column + 2, bar.Buttons[5].Row);
        Assert.Equal("1 two 1\nthree 1", editor.Text.GetText());

        Click(Content.X + 10, Content.Y);
        Assert.Equal((true, false), (_workbench.FindBar.IsOpen, _workbench.FindBar.HasFocus));
        Assert.Equal(true, _context.GetValue(Workbench.EditorTextFocusKey));
        Click(bar.Fields[1].Column, bar.Fields[1].Row);
        Assert.Equal("replacement", _context.GetValue(Workbench.FindPartKey));
        Click(bar.Buttons[3].Column + 1, bar.Buttons[3].Row);
        Assert.False(_workbench.FindBar.IsOpen);
    }

    /**
    * <summary>
    * Pasted text goes into the field the keyboard is in, its line breaks made spaces and
    * without its last one, and finds.
    * </summary>
    */
    [Fact]
    public void PastingGoesIntoTheField()
    {
        Editor editor = Open();
        Press("ctrl+f");
        _events.Publish(new TextPasted("three\r\n"));
        Assert.Equal(("three", new Selection(12, 17)), (_workbench.FindBar.Query.Text, editor.Selections.Primary));
        Assert.True(_workbench.PasteIntoFind("\nx"));
        Assert.Equal("three x", _workbench.FindBar.Query.Text);
        Assert.Equal(Text, editor.Text.GetText());

        Press("escape");
        Assert.False(_workbench.PasteIntoFind("y"));
    }

    /**
    * <summary>
    * What to find comes from a selection within a line, escaped for a regular expression;
    * a selection over lines, or a cursor away from a word, keeps the last query.
    * </summary>
    */
    [Fact]
    public void WhatToFindComesFromTheSelection()
    {
        Editor editor = Open("a.b two\nx  y");
        editor.SetSelections(SelectionSet.Of(new Selection(0, 3)));
        Press("ctrl+f", "alt+r", "escape");
        editor.SetSelections(SelectionSet.Of(new Selection(4, 7)));
        Press("ctrl+f");
        Assert.Equal("two", _workbench.FindBar.Query.Text);
        Press("escape");
        editor.SetSelections(SelectionSet.Of(new Selection(0, 3)));
        Press("ctrl+f");
        Assert.Equal("a\\.b", _workbench.FindBar.Query.Text);
        Press("escape");
        editor.SetSelections(SelectionSet.Of(new Selection(0, 9)));
        Press("ctrl+f");
        Assert.Equal("a\\.b", _workbench.FindBar.Query.Text);
        Press("escape");
        editor.SetSelections(SelectionSet.Caret(10));
        Press("ctrl+f");
        Assert.Equal("a\\.b", _workbench.FindBar.Query.Text);

        // Ctrl+F with the keyboard in the bar selects the query again, rather than taking the match
        Press("right", "ctrl+f");
        Assert.True(_workbench.FindBar.Query.IsAllSelected);
        Assert.Equal("a\\.b", _workbench.FindBar.Query.Text);
    }

    /**
    * <summary>
    * The bar shows only over an editor: a text view on top hides it, and it comes back with
    * the editor; it closes with the last editor. A narrow editor area leaves the labels out.
    * </summary>
    */
    [Fact]
    public void TheBarShowsOverEditorsOnly()
    {
        Open();
        Press("ctrl+f");
        _workbench.OpenTextView("view", "View", [StyledLine.Plain("text")]);
        Assert.Null(_workbench.Current.Editor.Find);
        Assert.Equal(false, _context.GetValue(Workbench.FindOpenKey));
        Press("escape");
        Assert.NotNull(_workbench.Current.Editor.Find);

        _workbench.SetWindowSize(40, 24);
        Assert.Equal(string.Empty, Bar.Fields[0].Label);
        Assert.Equal(Content.X + 1, Bar.Fields[0].Column);
        _workbench.SetWindowSize(80, 24);

        Press("ctrl+w");
        Assert.Empty(_workbench.Editors);
        Assert.False(_workbench.FindBar.IsOpen);
        Open();
        Assert.Null(_workbench.Current.Editor.Find);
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
    * Opens a file of some text in an editor, with the cursor at its start.
    * </summary>
    * <param name="text">The text.</param>
    * <returns>The editor.</returns>
    */
    private Editor Open(string text = Text)
    {
        string path = Path.Combine(_folder, $"{Guid.NewGuid():N}.txt");
        File.WriteAllText(path, text);
        return _service.Open(path) ?? throw new InvalidOperationException("The file did not open.");
    }

    /**
    * <summary>
    * The rows the editor the editor area shows draws.
    * </summary>
    * <returns>The rows.</returns>
    */
    private int Rows()
    {
        return ((EditorView)_workbench.Current.Editor.ActiveView!).Rows.Count;
    }

    /**
    * <summary>
    * What the find bar's line says.
    * </summary>
    * <returns>Its text.</returns>
    */
    private string Status()
    {
        return string.Concat(Bar.Status.Spans.Select(span => span.Text));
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
    * Clicks the left button on a cell.
    * </summary>
    * <param name="column">The column.</param>
    * <param name="row">The row.</param>
    */
    private void Click(int column, int row)
    {
        _workbench.HandleMouse(new MouseEvent(MouseAction.Press, MouseButton.Left, column, row, KeyModifiers.None));
        _workbench.HandleMouse(new MouseEvent(MouseAction.Release, MouseButton.Left, column, row, KeyModifiers.None));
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

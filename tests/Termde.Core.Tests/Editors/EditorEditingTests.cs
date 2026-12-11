/**
* EditorEditingTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for editing in an editor: typing and pasting at every cursor, how typing
* merges into undo steps, new lines and deleting by grapheme cluster, indenting and outdenting
* with spaces or tabs, undo and redo putting back the selections, selecting all and a word,
* moving by word, selection mode, and going to a line.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Termde.Core.Buffers;
using Termde.Core.Configuration;
using Termde.Core.Editors;
using Termde.Core.Events;
using Termde.Core.Files;
using Termde.Core.Notifications;
using Termde.Sdk.Configuration;
using Termde.Sdk.Text;
using Termde.Sdk.Threading;

namespace Termde.Core.Tests.Editors;

/**
* <summary>
* Tests for the editing part of <see cref="Editor"/>.
* </summary>
*/
public sealed class EditorEditingTests : IDisposable
{
    /** <summary>The cells before an editor's text: the sign column, three digits, and a space, and one more.</summary> */
    private const int Gutter = 6;

    /** <summary>A thumbs up with a skin tone: one cluster of four code units.</summary> */
    private const string ThumbsUp = "\U0001F44D\U0001F3FD";

    /** <summary>The settings, with the file, buffer, and editor settings registered.</summary> */
    private readonly Settings _settings = new();

    /** <summary>The buffers.</summary> */
    private readonly BufferManager _buffers;

    /** <summary>The values set in the user layer.</summary> */
    private readonly Dictionary<string, object> _user = [];

    /** <summary>The editors the test made, disposed at its end.</summary> */
    private readonly List<Editor> _editors = [];

    /**
    * <summary>
    * Registers the settings and creates the buffer manager.
    * </summary>
    */
    public EditorEditingTests()
    {
        foreach (SettingDefinition setting in new FileSettings().GetSettings().Concat(new BufferSettings().GetSettings()).Concat(new EditorSettings().GetSettings()))
        {
            _settings.Register(setting);
        }

        EventBus events = new(NullLogger<EventBus>.Instance);
        NotificationService notifications = new(events, TimeProvider.System, NullLogger<NotificationService>.Instance);
        _buffers = new BufferManager(_settings, notifications, events, new ImmediateLoop(), TimeProvider.System, NullLogger<BufferManager>.Instance);
    }

    /**
    * <summary>
    * Typing puts the text at every caret and in place of every selection, each cursor after
    * its text.
    * </summary>
    */
    [Fact]
    public void TypingReplacesEverySelection()
    {
        Editor editor = Create("ab\ncd");
        editor.SetSelections(new SelectionSet([Selection.Caret(1), new Selection(3, 5)]));

        editor.Type("x");

        Assert.Equal("axb\nx", editor.Text.GetText());
        Assert.Equal([Selection.Caret(2), Selection.Caret(5)], editor.Selections.Selections);
        editor.Type(string.Empty);
        Assert.Equal("axb\nx", editor.Text.GetText());
    }

    /**
    * <summary>
    * A run of typing is one undo step, broken before a space typed after a word and when the
    * cursor moves, even back to where the run ended.
    * </summary>
    */
    [Fact]
    public void TypingMergesIntoWordsUntilTheCursorMoves()
    {
        Editor editor = Create(string.Empty);
        int steps = editor.Buffer.History.UndoCount;

        TypeEach(editor, "hello  world");

        Assert.Equal(steps + 2, editor.Buffer.History.UndoCount);
        Assert.True(editor.Undo());
        Assert.Equal(("hello", Selection.Caret(5)), (editor.Text.GetText(), editor.Selections.Primary));
        Assert.True(editor.Undo());
        Assert.Equal(("", Selection.Caret(0)), (editor.Text.GetText(), editor.Selections.Primary));
        Assert.True(editor.Redo());
        Assert.True(editor.Redo());
        Assert.False(editor.Redo());
        Assert.Equal(("hello  world", Selection.Caret(12)), (editor.Text.GetText(), editor.Selections.Primary));

        steps = editor.Buffer.History.UndoCount;
        TypeEach(editor, "ab");
        editor.MoveCursor(CursorMove.Left);
        editor.MoveCursor(CursorMove.Right);
        TypeEach(editor, "c");
        Assert.Equal(steps + 2, editor.Buffer.History.UndoCount);
    }

    /**
    * <summary>
    * Pasted text goes in as one step, its line breaks made the buffer's.
    * </summary>
    */
    [Fact]
    public void PastedTextIsOneStep()
    {
        Editor editor = Create("ab");
        editor.SetSelections(SelectionSet.Caret(1));
        int steps = editor.Buffer.History.UndoCount;

        editor.InsertText("x\r\ny\rz");

        Assert.Equal(("ax\ny\nzb", Selection.Caret(6)), (editor.Text.GetText(), editor.Selections.Primary));
        Assert.Equal(steps + 1, editor.Buffer.History.UndoCount);
        editor.Undo();
        Assert.Equal(("ab", Selection.Caret(1)), (editor.Text.GetText(), editor.Selections.Primary));
    }

    /**
    * <summary>
    * Backspace and Delete take a whole grapheme cluster, or the selected text; a run of
    * either is one step; at the text's edges they do nothing. Enter breaks the line.
    * </summary>
    */
    [Fact]
    public void NewLinesAndDeletes()
    {
        Editor editor = Create("ab" + ThumbsUp + "c");
        editor.SetSelections(SelectionSet.Caret(6));
        int steps = editor.Buffer.History.UndoCount;

        editor.DeleteLeft();
        Assert.Equal(("abc", Selection.Caret(2)), (editor.Text.GetText(), editor.Selections.Primary));
        editor.DeleteLeft();
        editor.DeleteRight();
        Assert.Equal(("a", Selection.Caret(1)), (editor.Text.GetText(), editor.Selections.Primary));
        Assert.Equal(steps + 2, editor.Buffer.History.UndoCount);

        editor.DeleteRight();
        editor.SetSelections(SelectionSet.Caret(0));
        editor.DeleteLeft();
        Assert.Equal(("a", steps + 2), (editor.Text.GetText(), editor.Buffer.History.UndoCount));

        editor.SetSelections(SelectionSet.Caret(1));
        editor.NewLine();
        Assert.Equal(("a\n", Selection.Caret(2)), (editor.Text.GetText(), editor.Selections.Primary));

        editor.SetSelections(SelectionSet.Of(new Selection(2, 0)));
        editor.DeleteRight();
        Assert.Equal(("", Selection.Caret(0)), (editor.Text.GetText(), editor.Selections.Primary));
    }

    /**
    * <summary>
    * Tab at a caret inserts spaces to the next tab stop, or a tab; with a selection over
    * several lines it indents each line that has text, leaving out a last line the selection
    * only reaches the start of, and the selection grows to keep them whole.
    * </summary>
    */
    [Fact]
    public void TabIndentsToTheNextStopOrTheSelectedLines()
    {
        Editor editor = Create("a\n\nbc\nd");

        editor.SetSelections(SelectionSet.Caret(1));
        editor.Indent();
        Assert.Equal(("a   \n\nbc\nd", Selection.Caret(4)), (editor.Text.GetText(), editor.Selections.Primary));
        editor.Undo();

        editor.SetSelections(SelectionSet.Of(new Selection(0, 6)));
        editor.Indent();
        Assert.Equal(("    a\n\n    bc\nd", new Selection(0, 14)), (editor.Text.GetText(), editor.Selections.Primary));
        editor.Undo();
        Assert.Equal(("a\n\nbc\nd", new Selection(0, 6)), (editor.Text.GetText(), editor.Selections.Primary));

        Set(EditorSettings.InsertSpaces, false);
        editor.SetSelections(SelectionSet.Caret(1));
        editor.Indent();
        Assert.Equal(("a\t\n\nbc\nd", Selection.Caret(2)), (editor.Text.GetText(), editor.Selections.Primary));

        Set(EditorSettings.InsertSpaces, true);
        Set(EditorSettings.TabSize, 2L);
        editor.SetSelections(SelectionSet.Of(new Selection(0, 1)));
        editor.Indent();
        Assert.Equal(("  \t\n\nbc\nd", Selection.Caret(2)), (editor.Text.GetText(), editor.Selections.Primary));
    }

    /**
    * <summary>
    * Shift+Tab takes one level off each selected line, or the cursor's: a tab, or the
    * spaces back to the tab stop before.
    * </summary>
    */
    [Fact]
    public void ShiftTabOutdents()
    {
        Editor editor = Create("      a\n\tb\n  c\nd");

        editor.SetSelections(SelectionSet.Of(new Selection(0, 15)));
        editor.Outdent();
        Assert.Equal(("    a\nb\nc\nd", new Selection(0, 10)), (editor.Text.GetText(), editor.Selections.Primary));

        editor.SetSelections(SelectionSet.Caret(2));
        editor.Outdent();
        Assert.Equal(("a\nb\nc\nd", Selection.Caret(0)), (editor.Text.GetText(), editor.Selections.Primary));

        int steps = editor.Buffer.History.UndoCount;
        editor.Outdent();
        Assert.Equal(steps, editor.Buffer.History.UndoCount);
    }

    /**
    * <summary>
    * Undo puts back the selections from before the step and redo those from after it.
    * </summary>
    */
    [Fact]
    public void UndoAndRedoPutBackTheSelections()
    {
        Editor editor = Create("one two");
        editor.SelectAll();
        Assert.Equal(new Selection(0, 7), editor.Selections.Primary);

        editor.Type("x");
        Assert.True(editor.Undo());
        Assert.Equal(("one two", new Selection(0, 7)), (editor.Text.GetText(), editor.Selections.Primary));
        Assert.True(editor.Redo());
        Assert.Equal(("x", Selection.Caret(1)), (editor.Text.GetText(), editor.Selections.Primary));
        Assert.False(editor.Redo());
    }

    /**
    * <summary>
    * A double click selects the word under it, the run of symbols, or the spaces.
    * </summary>
    */
    [Fact]
    public void DoubleClicksSelectWords()
    {
        Editor editor = Create("foo  bar.baz");

        editor.SelectWordAt(Gutter + 5, 0);
        Assert.Equal(new Selection(5, 8), editor.Selections.Primary);
        editor.SelectWordAt(Gutter + 8, 0);
        Assert.Equal(new Selection(8, 9), editor.Selections.Primary);
        editor.SelectWordAt(Gutter + 3, 0);
        Assert.Equal(new Selection(3, 5), editor.Selections.Primary);
        editor.SelectWordAt(Gutter + 40, 0);
        Assert.Equal(new Selection(9, 12), editor.Selections.Primary);
    }

    /**
    * <summary>
    * Moving by word goes from the active end of a selection, and extends it when selecting.
    * </summary>
    */
    [Fact]
    public void WordMovesAndSelects()
    {
        Editor editor = Create("foo bar baz");

        editor.MoveCursor(CursorMove.WordRight);
        Assert.Equal(Selection.Caret(3), editor.Selections.Primary);
        editor.MoveCursor(CursorMove.WordRight, select: true);
        Assert.Equal(new Selection(3, 7), editor.Selections.Primary);
        editor.MoveCursor(CursorMove.WordLeft);
        Assert.Equal(Selection.Caret(4), editor.Selections.Primary);
        editor.MoveCursor(CursorMove.WordLeft, select: true);
        Assert.Equal(new Selection(4, 0), editor.Selections.Primary);
    }

    /**
    * <summary>
    * In selection mode every move extends the selections; toggling it off keeps them, and
    * an edit, an undo, a click, or cancelling ends it. Cancelling collapses each selection to
    * its cursor. Each change of the mode is raised.
    * </summary>
    */
    [Fact]
    public void SelectionModeExtendsEveryMove()
    {
        Editor editor = Create("foo bar baz");
        int changes = 0;
        editor.Changed += (_, _) => changes++;

        editor.ToggleSelecting();
        Assert.True(editor.IsSelecting);
        Assert.Equal(1, changes);
        editor.MoveCursor(CursorMove.WordRight);
        editor.MoveCursor(CursorMove.Right);
        Assert.Equal(new Selection(0, 4), editor.Selections.Primary);
        editor.ToggleSelecting();
        Assert.False(editor.IsSelecting);
        Assert.Equal(new Selection(0, 4), editor.Selections.Primary);
        editor.MoveCursor(CursorMove.Right);
        Assert.Equal(Selection.Caret(4), editor.Selections.Primary);

        editor.ToggleSelecting();
        editor.MoveCursor(CursorMove.WordRight);
        editor.Type("X");
        Assert.Equal(("foo X baz", false), (editor.Text.GetText(), editor.IsSelecting));

        editor.ToggleSelecting();
        editor.Undo();
        Assert.False(editor.IsSelecting);
        editor.ToggleSelecting();
        editor.Click(Gutter + 1, 0);
        Assert.False(editor.IsSelecting);

        editor.ToggleSelecting();
        editor.MoveCursor(CursorMove.LineEnd);
        editor.CancelSelection();
        Assert.Equal((Selection.Caret(11), false), (editor.Selections.Primary, editor.IsSelecting));
    }

    /**
    * <summary>
    * Going to a line puts a single cursor there, at a cell or the line's start, and brings
    * a line out of view to the editor's middle, or as near as the last line allows; a line
    * in view, clear of the scroll-off rows, stays where it is.
    * </summary>
    */
    [Fact]
    public void GoingToALineCentersIt()
    {
        Editor editor = Create(string.Join('\n', Enumerable.Range(0, 100).Select(line => $"line {line}")), height: 10);

        editor.GoTo(49);
        Assert.Equal((49, 0, 45), (Position(editor).Line, Position(editor).Column, editor.TopLine));
        editor.GoTo(50, 3);
        Assert.Equal((50, 3, 45), (Position(editor).Line, Position(editor).Column, editor.TopLine));
        editor.GoTo(500);
        Assert.Equal((99, 0, 90), (Position(editor).Line, Position(editor).Column, editor.TopLine));
        editor.GoTo(0);
        Assert.Equal(0, editor.TopLine);

        Editor tabs = Create("\tab\nc");
        tabs.GoTo(0, 5);
        Assert.Equal(Selection.Caret(2), tabs.Selections.Primary);
        tabs.GoTo(0, 2);
        Assert.Equal(Selection.Caret(0), tabs.Selections.Primary);
        tabs.GoTo(0, 50);
        Assert.Equal(Selection.Caret(3), tabs.Selections.Primary);
    }

    /**
    * <summary>
    * Disposes the editors and the buffers.
    * </summary>
    */
    public void Dispose()
    {
        foreach (Editor editor in _editors)
        {
            editor.Dispose();
        }

        _buffers.Dispose();
    }

    /**
    * <summary>
    * Where the editor's primary cursor is.
    * </summary>
    * <param name="editor">The editor.</param>
    * <returns>The position.</returns>
    */
    private static TextPosition Position(Editor editor)
    {
        return editor.Text.GetPosition(editor.Selections.Primary.Active);
    }

    /**
    * <summary>
    * Types text one character at a time, as keys do.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="text">The text.</param>
    */
    private static void TypeEach(Editor editor, string text)
    {
        foreach (char character in text)
        {
            editor.Type(character.ToString());
        }
    }

    /**
    * <summary>
    * Creates an editor of a new buffer holding some text, the cursor at its start.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="height">The editor's height.</param>
    * <returns>The editor.</returns>
    */
    private Editor Create(string text, int height = 10)
    {
        EditorBuffer buffer = _buffers.CreateUntitled();
        buffer.Text.Insert(0, text);
        Editor editor = new(buffer, _settings);
        _editors.Add(editor);
        editor.SetSize(40, height);
        editor.SetSelections(SelectionSet.Caret(0));
        return editor;
    }

    /**
    * <summary>
    * Sets a setting in the user layer, keeping the others set there.
    * </summary>
    * <typeparam name="T">The setting's type.</typeparam>
    * <param name="setting">The setting.</param>
    * <param name="value">Its value.</param>
    */
    private void Set<T>(Setting<T> setting, T value)
        where T : notnull
    {
        _user[setting.Key] = value;
        _settings.SetLayer(ConfigurationLayer.User, _user);
    }

    /**
    * <summary>
    * An editor loop that runs work at once.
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

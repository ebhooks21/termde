/**
* EditorTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the editor: its rows (the gutter with absolute, relative, or no line
* numbers; tabs, control characters, and wide characters at the edges; the current line and
* the selections), cursor moves and how the view follows them with scroll-off, pages,
* horizontal scrolling, soft wrap, the mouse (clicks, drags, and the wheel), edits, the tab
* size, and where the cursor shows.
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
using Termde.Sdk.Views;

namespace Termde.Core.Tests.Editors;

/**
* <summary>
* Tests for <see cref="Editor"/>.
* </summary>
*/
public sealed class EditorTests : IDisposable
{
    /** <summary>A folder for files with an .editorconfig, marked root so none above it applies.</summary> */
    private readonly string _folder = Directory.CreateTempSubdirectory("termde-editor-").FullName;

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
    public EditorTests()
    {
        File.WriteAllText(Path.Combine(_folder, ".editorconfig"), "root = true\n");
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
    * Each row has the sign column, the line's number right-aligned in three digits or more,
    * and a space; the cursor's line is highlighted and its number is in its own token; rows
    * stop where the text does.
    * </summary>
    */
    [Fact]
    public void RowsHaveGutterAndText()
    {
        Editor editor = Create("alpha\nbeta\ngamma", 30, 10);
        editor.MoveCursor(CursorMove.Down);

        EditorView view = editor.Build();

        Assert.Equal(6, view.GutterWidth);
        Assert.Equal(["    1 alpha", "    2 beta", "    3 gamma"], Rows(view));
        Assert.Equal([StyleTokens.Default, StyleTokens.EditorCurrentLine, StyleTokens.Default], view.Rows.Select(row => row.Highlight));
        Assert.Equal(StyleTokens.EditorLineNumber, view.Rows[0].Gutter.Spans[1].Style);
        Assert.Equal(StyleTokens.EditorLineNumberCurrent, view.Rows[1].Gutter.Spans[1].Style);
        Assert.Equal(new TextPosition(1, 0), view.Cursor);
        Assert.Equal(("editor." + editor.Buffer.Id, editor.Buffer.Name, 3, 0), (view.Id, view.Title, view.LineCount, view.TopLine));
    }

    /**
    * <summary>
    * The numbers take as many digits as the last line's.
    * </summary>
    */
    [Fact]
    public void GutterGrowsWithLineCount()
    {
        Editor editor = Create(string.Join('\n', Enumerable.Range(1, 1000).Select(line => $"l{line}")), 30, 3);

        editor.MoveCursor(CursorMove.DocumentEnd);

        Assert.Equal(7, editor.Build().GutterWidth);
        Assert.Equal("  1000 l1000", Rows(editor.Build())[^1]);
    }

    /**
    * <summary>
    * Relative numbers count from the cursor's line, which shows its own; with numbers off,
    * only the sign column is left.
    * </summary>
    */
    [Fact]
    public void LineNumbersFollowTheSetting()
    {
        Editor editor = Create("a\nb\nc\nd", 30, 10);
        editor.MoveCursor(CursorMove.Down);
        editor.MoveCursor(CursorMove.Down);

        Set(EditorSettings.LineNumbersSetting, EditorSettings.RelativeNumbers);
        Assert.Equal(["    2 a", "    1 b", "    3 c", "    1 d"], Rows(editor.Build()));

        Set(EditorSettings.LineNumbersSetting, EditorSettings.NoNumbers);
        EditorView view = editor.Build();
        Assert.Equal(2, view.GutterWidth);
        Assert.Equal(["  a", "  b", "  c", "  d"], Rows(view));
    }

    /**
    * <summary>
    * Tabs are spaces to the next tab stop, and control characters show in their notation
    * in their token.
    * </summary>
    */
    [Fact]
    public void TabsAndControlCharactersAreLaidOut()
    {
        Editor editor = Create("\tx\u0001y", 30, 5);
        editor.MoveCursor(CursorMove.LineEnd);

        EditorView view = editor.Build();
        EditorRow row = view.Rows[0];
        Assert.Equal((new TextPosition(0, 4), 8), (view.Cursor, view.CursorCell));

        Assert.Equal("    x^Ay", row.Text.Text);
        Assert.Equal([("    x", StyleTokens.Default), ("^A", StyleTokens.EditorControlCharacter), ("y", StyleTokens.Default)], Spans(row.Text));

        Set(EditorSettings.TabSize, 2L);
        Assert.Equal("  x^Ay", editor.Build().Rows[0].Text.Text);
    }

    /**
    * <summary>
    * A file's .editorconfig tab width wins over the setting.
    * </summary>
    */
    [Fact]
    public void EditorConfigTabWidthWins()
    {
        File.WriteAllText(Path.Combine(_folder, ".editorconfig"), "root = true\n\n[*]\ntab_width = 8\n");
        string path = Path.Combine(_folder, "tabs.txt");
        File.WriteAllText(path, "\tx");
        Editor editor = Track(new Editor(_buffers.Open(path), _settings));
        editor.SetSize(30, 5);

        Assert.Equal(8, editor.Options.TabSize);
        Assert.Equal("        x", editor.Build().Rows[0].Text.Text);
    }

    /**
    * <summary>
    * Selected text is in the selection's token, and a selected line break shows as a selected
    * space after the line.
    * </summary>
    */
    [Fact]
    public void SelectionsAreMarked()
    {
        Editor editor = Create("abc\ndef", 30, 5);
        editor.SetSelections(SelectionSet.Of(new Selection(1, 5)));

        EditorView view = editor.Build();

        Assert.Equal([("a", StyleTokens.Default), ("bc ", StyleTokens.EditorSelection)], Spans(view.Rows[0].Text));
        Assert.Equal([("d", StyleTokens.EditorSelection), ("ef", StyleTokens.Default)], Spans(view.Rows[1].Text));
        Assert.Equal(new TextPosition(1, 1), view.Cursor);
    }

    /**
    * <summary>
    * Left and Right move by characters, and without extending collapse a selection to the
    * side they name; with extending, they grow it.
    * </summary>
    */
    [Fact]
    public void LeftAndRightMoveAndCollapse()
    {
        Editor editor = Create("héllo", 30, 5);

        editor.MoveCursor(CursorMove.Right);
        editor.MoveCursor(CursorMove.Right, select: true);
        editor.MoveCursor(CursorMove.Right, select: true);
        Assert.Equal(new Selection(1, 3), editor.Selections.Primary);

        editor.MoveCursor(CursorMove.Left);
        Assert.Equal(Selection.Caret(1), editor.Selections.Primary);

        editor.SetSelections(SelectionSet.Of(new Selection(1, 3)));
        editor.MoveCursor(CursorMove.Right);
        Assert.Equal(Selection.Caret(3), editor.Selections.Primary);
    }

    /**
    * <summary>
    * Up and Down keep the cell they aim for through short lines; Home goes to the first
    * character that is not blank, then to the line's start; End goes to the line's end, and
    * Up and Down then keep to each line's end.
    * </summary>
    */
    [Fact]
    public void LineMovesFollowEditorConventions()
    {
        Editor editor = Create("    long line\nab\n  another line", 30, 10);
        editor.SetSelections(SelectionSet.Caret(10));

        editor.MoveCursor(CursorMove.Down);
        Assert.Equal(new TextPosition(1, 2), Position(editor));
        editor.MoveCursor(CursorMove.Down);
        Assert.Equal(new TextPosition(2, 10), Position(editor));

        editor.MoveCursor(CursorMove.LineStart);
        Assert.Equal(new TextPosition(2, 2), Position(editor));
        editor.MoveCursor(CursorMove.LineStart);
        Assert.Equal(new TextPosition(2, 0), Position(editor));
        editor.MoveCursor(CursorMove.LineStart);
        Assert.Equal(new TextPosition(2, 2), Position(editor));

        editor.MoveCursor(CursorMove.LineEnd);
        Assert.Equal(new TextPosition(2, 14), Position(editor));
        editor.MoveCursor(CursorMove.Up);
        Assert.Equal(new TextPosition(1, 2), Position(editor));
        editor.MoveCursor(CursorMove.Up);
        Assert.Equal(new TextPosition(0, 13), Position(editor));

        editor.MoveCursor(CursorMove.DocumentEnd, select: true);
        Assert.Equal(new Selection(13, editor.Text.Length), editor.Selections.Primary);
        editor.MoveCursor(CursorMove.DocumentStart);
        Assert.Equal(Selection.Caret(0), editor.Selections.Primary);
    }

    /**
    * <summary>
    * Moving the cursor scrolls the view to keep the scroll-off rows around it, and no more
    * than half the height counts.
    * </summary>
    */
    [Fact]
    public void ViewKeepsScrollOffAroundCursor()
    {
        Editor editor = Create(Lines(100), 30, 20);
        for (int line = 0; line < 14; line++)
        {
            editor.MoveCursor(CursorMove.Down);
        }

        Assert.Equal(0, editor.TopLine);
        editor.MoveCursor(CursorMove.Down);
        Assert.Equal(1, editor.TopLine);

        for (int line = 0; line < 10; line++)
        {
            editor.MoveCursor(CursorMove.Up);
        }

        Assert.Equal(0, editor.TopLine);
        Set(EditorSettings.ScrollOff, 50L);
        editor.SetSize(30, 4);
        editor.MoveCursor(CursorMove.Down);

        // Four rows keep one row, not 50, below the cursor: line 6 is on the third row
        Assert.Equal(new TextPosition(6, 0), Position(editor));
        Assert.Equal(4, editor.TopLine);
    }

    /**
    * <summary>
    * Near the end of the text, the view keeps no rows below the last line: Ctrl+End puts it
    * at the bottom.
    * </summary>
    */
    [Fact]
    public void ViewStopsAtTheLastLine()
    {
        Editor editor = Create(Lines(100), 30, 20);

        editor.MoveCursor(CursorMove.DocumentEnd);

        Assert.Equal(80, editor.TopLine);
        Assert.Equal((6 + "line 99".Length, 19), editor.GetCursorCell());

        editor.MoveCursor(CursorMove.Up);
        editor.MoveCursor(CursorMove.Up);
        editor.MoveCursor(CursorMove.Down);
        Assert.Equal(80, editor.TopLine);
    }

    /**
    * <summary>
    * Page Down and Page Up move the cursor and the view a page less one row, and the view
    * stops when the last line reaches the bottom.
    * </summary>
    */
    [Fact]
    public void PagesMoveCursorAndView()
    {
        Editor editor = Create(Lines(30), 30, 10);
        Set(EditorSettings.ScrollOff, 0L);

        editor.MoveCursor(CursorMove.PageDown);
        Assert.Equal((9, 9), (Position(editor).Line, editor.TopLine));

        editor.MoveCursor(CursorMove.PageDown);
        editor.MoveCursor(CursorMove.PageDown);
        Assert.Equal((27, 20), (Position(editor).Line, editor.TopLine));

        editor.MoveCursor(CursorMove.PageDown);
        Assert.Equal((29, 20), (Position(editor).Line, editor.TopLine));

        editor.MoveCursor(CursorMove.PageUp);
        Assert.Equal((20, 11), (Position(editor).Line, editor.TopLine));
    }

    /**
    * <summary>
    * Without soft wrap, the view scrolls sideways to show the cursor's cell, and every row
    * starts at the same cell; a wide character the left edge cuts shows as a space.
    * </summary>
    */
    [Fact]
    public void ViewScrollsSideways()
    {
        Editor editor = Create("0123456789abcdef\n漢字漢字漢字漢字漢字", 16, 5);

        editor.MoveCursor(CursorMove.LineEnd);

        Assert.Equal(7, editor.LeftCell);
        Assert.Equal(["    1 789abcdef", "    2  漢字漢字 "], Rows(editor.Build()));
        Assert.Equal((15, 0), editor.GetCursorCell());

        editor.MoveCursor(CursorMove.LineStart);
        Assert.Equal(0, editor.LeftCell);
        Assert.Equal((6, 0), editor.GetCursorCell());
    }

    /**
    * <summary>
    * With soft wrap, a long line takes more rows, breaking before a character that would not
    * fit; only its first row has a number, and the view scrolls by rows.
    * </summary>
    */
    [Fact]
    public void SoftWrapBreaksLongLines()
    {
        Set(EditorSettings.SoftWrap, true);
        Editor editor = Create("abcdefghijk\n漢字漢字漢字\nend", 12, 10);

        EditorView view = editor.Build();
        Assert.Equal(["    1 abcdef", "      ghijk", "    2 漢字漢", "      字漢字", "    3 end"], Rows(view));
        Assert.Equal(StyleTokens.EditorCurrentLine, view.Rows[1].Highlight);

        editor.SetSelections(SelectionSet.Caret(8));
        Assert.Equal((8, 1), editor.GetCursorCell());
        editor.MoveCursor(CursorMove.LineEnd);
        Assert.Equal((11, 1), editor.GetCursorCell());

        Assert.True(editor.ScrollRows(1));
        Assert.Equal((0, 1), (editor.TopLine, editor.TopRow));
        Assert.Equal("      ghijk", Rows(editor.Build())[0]);
        Assert.Equal((11, 0), editor.GetCursorCell());
    }

    /**
    * <summary>
    * A click places a caret on the cell's character, at the line's end right of the line,
    * at the row's start in the gutter, and at the text's end below the last line; a drag
    * extends it.
    * </summary>
    */
    [Fact]
    public void ClicksPlaceCursorAndDragsSelect()
    {
        Editor editor = Create("abc\n\tdef\nghi", 30, 10);

        editor.Click(8, 0);
        Assert.Equal(Selection.Caret(2), editor.Selections.Primary);
        editor.Click(20, 0);
        Assert.Equal(Selection.Caret(3), editor.Selections.Primary);
        editor.Click(8, 1);
        Assert.Equal(Selection.Caret(4), editor.Selections.Primary);
        editor.Click(1, 2);
        Assert.Equal(Selection.Caret(9), editor.Selections.Primary);
        editor.Click(7, 5);
        Assert.Equal(Selection.Caret(12), editor.Selections.Primary);

        editor.Click(7, 0);
        editor.DragTo(11, 1);
        Assert.Equal(new Selection(1, 6), editor.Selections.Primary);
    }

    /**
    * <summary>
    * Dragging above or below the view scrolls it a row at a time.
    * </summary>
    */
    [Fact]
    public void DragsOutsideScroll()
    {
        Editor editor = Create(Lines(50), 30, 10);
        editor.Click(6, 0);

        editor.DragTo(6, 12);
        editor.DragTo(6, 12);

        Assert.Equal(2, editor.TopLine);
        Assert.Equal(new TextPosition(11, 0), Position(editor));
        Assert.Equal(0, editor.Selections.Primary.Anchor);

        editor.DragTo(6, -1);
        Assert.Equal(1, editor.TopLine);
    }

    /**
    * <summary>
    * The wheel scrolls the view without moving the cursor, from the first line at the top to
    * the last, and the cursor hides while out of view.
    * </summary>
    */
    [Fact]
    public void WheelScrollsWithoutMovingCursor()
    {
        Editor editor = Create(Lines(20), 30, 5);

        Assert.False(editor.ScrollRows(-3));
        Assert.True(editor.ScrollRows(3));
        Assert.Equal(3, editor.TopLine);
        Assert.Null(editor.GetCursorCell());
        Assert.Equal(0, editor.Selections.Primary.Active);

        editor.ScrollRows(100);
        Assert.Equal(19, editor.TopLine);
        Assert.Single(editor.Build().Rows);

        editor.MoveCursor(CursorMove.Down);
        Assert.Equal(0, editor.TopLine);
    }

    /**
    * <summary>
    * Scrolling to a place puts its line at the top and its cell at the left edge without
    * moving the cursor, kept in the text. With soft wrap, the row of a long line waits for
    * the editor's width when it has none, as when termde starts again before it knows the
    * window's size, and there is no sideways scroll.
    * </summary>
    */
    [Fact]
    public void ScrollingToAPlaceKeepsTheCursor()
    {
        Editor editor = Create(Lines(20) + "\n" + new string('x', 60), 30, 5);
        editor.ScrollTo(12, 0, 4);
        Assert.Equal((12, 0, 4, 0), (editor.TopLine, editor.TopRow, editor.LeftCell, editor.Selections.Primary.Active));
        Assert.Equal("   13  12", Rows(editor.Build())[0]);
        editor.ScrollTo(500, 3, -2);
        Assert.Equal((20, 0, 0), (editor.TopLine, editor.TopRow, editor.LeftCell));

        Set(EditorSettings.SoftWrap, true);
        Editor wrapped = Track(new Editor(editor.Buffer, _settings));
        wrapped.ScrollTo(20, 2, 4);
        Assert.Equal((20, 2, 0), (wrapped.TopLine, wrapped.TopRow, wrapped.LeftCell));
        wrapped.SetSize(30, 5);
        Assert.Equal((20, 2), (wrapped.TopLine, wrapped.TopRow));
        wrapped.SetSize(70, 5);
        Assert.Equal((20, 0), (wrapped.TopLine, wrapped.TopRow));
    }

    /**
    * <summary>
    * A move raises <see cref="Editor.Changed"/> once; an edit raises it and keeps the view in
    * the text.
    * </summary>
    */
    [Fact]
    public void ChangesAreRaised()
    {
        Editor editor = Create(Lines(30), 30, 5);
        int changes = 0;
        editor.Changed += (_, _) => changes++;

        editor.MoveCursor(CursorMove.PageDown);
        Assert.Equal(1, changes);

        editor.ScrollRows(int.MaxValue);
        Assert.Equal(29, editor.TopLine);
        changes = 0;
        editor.Buffer.Text.Delete(10, editor.Buffer.Text.Current.Length - 10);

        Assert.True(changes > 0);
        Assert.Equal(editor.Text.LineCount - 1, editor.TopLine);
    }

    /**
    * <summary>
    * The cursor's shape and blinking come from the settings.
    * </summary>
    */
    [Fact]
    public void CursorStyleFollowsSettings()
    {
        Editor editor = Create("x", 30, 5);
        Assert.Equal((CursorShape.Bar, true), (editor.Options.CursorShape, editor.Options.CursorBlinking));

        Set(EditorSettings.CursorStyle, EditorSettings.BlockCursor);
        Set(EditorSettings.CursorBlink, false);

        Assert.Equal((CursorShape.Block, false), (editor.Options.CursorShape, editor.Options.CursorBlinking));
    }

    /**
    * <summary>
    * Disposes the editors, closes the buffers, and deletes the test's folder.
    * </summary>
    */
    public void Dispose()
    {
        foreach (Editor editor in _editors)
        {
            editor.Dispose();
        }

        _buffers.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    /**
    * <summary>
    * The rows as text: the gutter and the text of each.
    * </summary>
    * <param name="view">The editor's snapshot.</param>
    * <returns>The rows.</returns>
    */
    private static string[] Rows(EditorView view)
    {
        return [.. view.Rows.Select(row => row.Gutter.Text + row.Text.Text)];
    }

    /**
    * <summary>
    * A line's spans as text and token.
    * </summary>
    * <param name="line">The line.</param>
    * <returns>The spans.</returns>
    */
    private static (string Text, string Style)[] Spans(StyledLine line)
    {
        return [.. line.Spans.Select(span => (span.Text, span.Style))];
    }

    /**
    * <summary>
    * Numbered lines, "line 0" on.
    * </summary>
    * <param name="count">How many.</param>
    * <returns>The text.</returns>
    */
    private static string Lines(int count)
    {
        return string.Join('\n', Enumerable.Range(0, count).Select(line => $"line {line}"));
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
    * Creates an editor of a new buffer holding some text, at a size.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="width">The editor's width, gutter included.</param>
    * <param name="height">Its height.</param>
    * <returns>The editor.</returns>
    */
    private Editor Create(string text, int width, int height)
    {
        EditorBuffer buffer = _buffers.CreateUntitled();
        buffer.Text.Insert(0, text);
        Editor editor = Track(new Editor(buffer, _settings));
        editor.SetSize(width, height);
        return editor;
    }

    /**
    * <summary>
    * Keeps an editor to dispose at the test's end.
    * </summary>
    * <param name="editor">The editor.</param>
    * <returns>The editor.</returns>
    */
    private Editor Track(Editor editor)
    {
        _editors.Add(editor);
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

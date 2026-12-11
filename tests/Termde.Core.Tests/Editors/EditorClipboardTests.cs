/**
* EditorClipboardTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the text an editor copies and cuts (the selections, or the cursors' whole
* lines) and how it pastes (whole lines above the cursor's line, a line at each cursor, or
* the text at every selection), each edit one undo step.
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
* Tests for the clipboard part of <see cref="Editor"/>.
* </summary>
*/
public sealed class EditorClipboardTests : IDisposable
{
    /** <summary>The settings, with the file, buffer, and editor settings registered.</summary> */
    private readonly Settings _settings = new();

    /** <summary>The buffers.</summary> */
    private readonly BufferManager _buffers;

    /** <summary>The editors the test made, disposed at its end.</summary> */
    private readonly List<Editor> _editors = [];

    /**
    * <summary>
    * Registers the settings and creates the buffer manager.
    * </summary>
    */
    public EditorClipboardTests()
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
    * Copying takes the selected text, the selections joined by line breaks in the order of
    * the text; without a selection, each cursor's line whole, with a line break, even the
    * last line's. The text stays as it was.
    * </summary>
    */
    [Fact]
    public void CopyTakesTheSelectedTextOrTheLines()
    {
        Editor editor = Create("foo bar\nbaz");

        editor.SetSelections(SelectionSet.Of(new Selection(4, 0)));
        Assert.Equal(("foo ", false), (editor.Copy(out bool wholeLines), wholeLines));

        editor.SetSelections(new SelectionSet([new Selection(8, 11), new Selection(0, 3), Selection.Caret(5)]));
        Assert.Equal(("foo\nbaz", false), (editor.Copy(out wholeLines), wholeLines));

        editor.SetSelections(new SelectionSet([Selection.Caret(9), Selection.Caret(2), Selection.Caret(10)]));
        Assert.Equal(("foo bar\nbaz\n", true), (editor.Copy(out wholeLines), wholeLines));
        Assert.Equal("foo bar\nbaz", editor.Text.GetText());
    }

    /**
    * <summary>
    * Copying ends selection mode and keeps the selection, as nano's copy ends its mark.
    * </summary>
    */
    [Fact]
    public void CopyEndsSelectionMode()
    {
        Editor editor = Create("foo bar");
        editor.ToggleSelecting();
        editor.MoveCursor(CursorMove.WordRight);

        Assert.Equal("foo", editor.Copy(out _));
        Assert.False(editor.IsSelecting);
        Assert.Equal(new Selection(0, 3), editor.Selections.Primary);
    }

    /**
    * <summary>
    * Cutting deletes the selected text, or the cursors' lines with a line break: the one
    * after them, or at the end of the text the one before, so no empty line is left; the
    * cursor goes to the start of the line that takes their place. Each cut is one undo step.
    * </summary>
    */
    [Fact]
    public void CutDeletesTheSelectionOrTheLines()
    {
        Editor editor = Create("a\nb\nc");

        editor.SetSelections(SelectionSet.Of(new Selection(1, 4)));
        Assert.Equal(("\nb\n", false), (editor.Cut(out bool wholeLines), wholeLines));
        Assert.Equal(("ac", Selection.Caret(1)), (editor.Text.GetText(), editor.Selections.Primary));
        Assert.True(editor.Undo());
        Assert.Equal(("a\nb\nc", new Selection(1, 4)), (editor.Text.GetText(), editor.Selections.Primary));

        editor.SetSelections(SelectionSet.Caret(3));
        Assert.Equal(("b\n", true), (editor.Cut(out wholeLines), wholeLines));
        Assert.Equal(("a\nc", Selection.Caret(2)), (editor.Text.GetText(), editor.Selections.Primary));
        editor.Undo();

        editor.SetSelections(SelectionSet.Caret(5));
        Assert.Equal("c\n", editor.Cut(out _));
        Assert.Equal(("a\nb", Selection.Caret(2)), (editor.Text.GetText(), editor.Selections.Primary));
        editor.Undo();

        editor.SetSelections(new SelectionSet([Selection.Caret(0), Selection.Caret(2)]));
        Assert.Equal("a\nb\n", editor.Cut(out _));
        Assert.Equal(("c", Selection.Caret(0)), (editor.Text.GetText(), editor.Selections.Primary));

        Editor one = Create("abc");
        one.SetSelections(SelectionSet.Caret(1));
        Assert.Equal("abc\n", one.Cut(out _));
        Assert.Equal(string.Empty, one.Text.GetText());
    }

    /**
    * <summary>
    * A copy of whole lines pastes above the cursor's line, the cursor staying where it is in
    * its line; over selected text, it replaces it like any text.
    * </summary>
    */
    [Fact]
    public void WholeLinesPasteAboveTheLine()
    {
        Editor editor = Create("a\nbc");

        editor.SetSelections(SelectionSet.Caret(3));
        editor.Paste("x\n", wholeLines: true);
        Assert.Equal(("a\nx\nbc", Selection.Caret(5)), (editor.Text.GetText(), editor.Selections.Primary));
        Assert.True(editor.Undo());
        Assert.Equal(("a\nbc", Selection.Caret(3)), (editor.Text.GetText(), editor.Selections.Primary));

        editor.SetSelections(SelectionSet.Caret(2));
        editor.Paste("x\n", wholeLines: true);
        Assert.Equal(("a\nx\nbc", Selection.Caret(4)), (editor.Text.GetText(), editor.Selections.Primary));
        editor.Undo();

        editor.SetSelections(SelectionSet.Of(new Selection(0, 1)));
        editor.Paste("x\n", wholeLines: true);
        Assert.Equal(("x\n\nbc", Selection.Caret(2)), (editor.Text.GetText(), editor.Selections.Primary));
    }

    /**
    * <summary>
    * Text with a line for each of several cursors puts one line at each, a final line break
    * left out; other text goes in whole at every cursor. Any line break pastes as one.
    * </summary>
    */
    [Fact]
    public void ALineGoesToEachCursor()
    {
        Editor editor = Create("ab\ncd");
        editor.SetSelections(new SelectionSet([Selection.Caret(1), Selection.Caret(4)]));

        editor.Paste("1\r\n2\r\n");
        Assert.Equal("a1b\nc2d", editor.Text.GetText());
        Assert.Equal([Selection.Caret(2), Selection.Caret(6)], editor.Selections.Selections);
        editor.Undo();

        editor.Paste("1\r2\n3");
        Assert.Equal("a1\n2\n3b\nc1\n2\n3d", editor.Text.GetText());
        editor.Undo();

        editor.SetSelections(SelectionSet.Caret(1));
        editor.Paste("1\r2");
        Assert.Equal(("a1\n2b\ncd", Selection.Caret(4)), (editor.Text.GetText(), editor.Selections.Primary));
        editor.Paste(string.Empty);
        Assert.Equal("a1\n2b\ncd", editor.Text.GetText());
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
    * Creates an editor of a new buffer holding some text, the cursor at its start.
    * </summary>
    * <param name="text">The text.</param>
    * <returns>The editor.</returns>
    */
    private Editor Create(string text)
    {
        EditorBuffer buffer = _buffers.CreateUntitled();
        buffer.Text.Insert(0, text);
        Editor editor = new(buffer, _settings);
        _editors.Add(editor);
        editor.SetSize(40, 10);
        editor.SetSelections(SelectionSet.Caret(0));
        return editor;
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

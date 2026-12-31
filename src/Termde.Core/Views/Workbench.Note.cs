/**
* Workbench.Note.cs
* Author: Eric Hooks, 2026
* Purpose: The part of the workbench that shows a box of text by the cursor: lays it out over
* or under the text it is about, scrolls it, and closes it when its editor loses the keyboard.
*/

using Termde.Core.Editors;
using Termde.Sdk.Input;
using Termde.Sdk.Views;

namespace Termde.Core.Views;

/**
* <summary>
* A box of text by the cursor.
* </summary>
* <param name="Editor">The editor it is over.</param>
* <param name="Start">Where the text it is about starts, on the cursor's line and not after the cursor.</param>
* <param name="Lines">What it says, not yet wrapped.</param>
*/
public sealed record NotePopup(Editor Editor, int Start, IReadOnlyList<StyledLine> Lines);

/**
* <summary>
* The part of the <see cref="Workbench"/> that shows a box of text.
* </summary>
*/
public sealed partial class Workbench
{
    /** <summary>The most cells and rows of text in the box.</summary> */
    private const int NoteWidth = 76, NoteRows = 12;

    /** <summary>The cells of the box beside its text: the border and a space on each side.</summary> */
    private const int NotePadding = 4;

    /** <summary>The box; null for none.</summary> */
    private NotePopup? _note;

    /** <summary>Which of its lines is the first in view.</summary> */
    private int _noteTop;

    /** <summary>Whether it was closed because its editor lost the keyboard, which is not told yet.</summary> */
    private bool _noteClosed;

    /** <summary>Raised when the box closed because its editor lost the keyboard.</summary> */
    public event EventHandler? NoteClosed;

    /**
    * <summary>
    * Shows a box of text by the cursor, or closes it.
    * </summary>
    * <param name="popup">The box; null to close it.</param>
    */
    public void ShowNote(NotePopup? popup)
    {
        if (popup is null && _note is null)
        {
            return;
        }

        _note = popup;
        _noteTop = 0;
        Publish();
    }

    /**
    * <summary>
    * Scrolls the box.
    * </summary>
    * <param name="rows">How many rows down, or up when negative.</param>
    */
    public void ScrollNote(int rows)
    {
        if (_note is not null)
        {
            // Kept to the lines there are as it is laid out
            _noteTop += rows;
            Publish();
        }
    }

    /** <summary>Says that the box was closed, once the snapshot without it is published.</summary> */
    private void TellNoteClosed()
    {
        if (_noteClosed)
        {
            _noteClosed = false;
            NoteClosed?.Invoke(this, EventArgs.Empty);
        }
    }

    /**
    * <summary>
    * Lays the box out: over the cursor's row, so the text after it and the completions stay in
    * view, or under it where it fits only there.
    * </summary>
    * <param name="completion">The open completions, which it may not cover; null for none.</param>
    * <returns>The box; null when none is open, or there is no room for it.</returns>
    */
    private NoteView? BuildNote(CompletionView? completion)
    {
        if (_note is not { } popup)
        {
            return null;
        }

        if (popup.Editor != TypingEditor)
        {
            _note = null;
            _noteClosed = true;
            return null;
        }

        int cursor = popup.Editor.Selections.Primary.Active;
        int width = Math.Min(NoteWidth, _windowColumns - NotePadding);
        if (popup.Start > cursor || width < 1 || popup.Editor.GetCursorCell() is not { } cell)
        {
            return null;
        }

        StyledLine[] lines = [.. popup.Lines.SelectMany(line => WrapLine(line, width))];
        CellRectangle content = _layout.Editor.Content;
        int cursorRow = content.Y + cell.Row;
        int above = cursorRow - content.Y;
        int below = (_layout.StatusBar.IsShown ? _layout.StatusBar.Bounds.Y : _windowRows) - cursorRow - 1;
        int wanted = Math.Min(lines.Length, NoteRows) + 2;
        bool isAbove = above >= wanted || (above >= below && below < wanted);
        int height = Math.Min(wanted, isAbove ? above : below);
        if (height < 3)
        {
            return null;
        }

        int rows = height - 2;
        _noteTop = Math.Clamp(_noteTop, 0, lines.Length - rows);
        width = lines.Max(line => line.Spans.Sum(span => Measure(span.Text))) + NotePadding;
        int column = content.X + cell.Column - Measure(popup.Editor.Text.GetText(popup.Start, cursor - popup.Start));
        CellRectangle box = new(Math.Clamp(column, 0, _windowColumns - width), isAbove ? cursorRow - height : cursorRow + 1, width, height);

        // The completions are what is being typed: they stay, and the box waits
        return completion is not null && (Overlap(box, completion.Bounds) || (completion.Details is { } details && Overlap(box, details.Bounds)))
            ? null
            : new NoteView(box, lines[_noteTop..(_noteTop + rows)], _noteTop, lines.Length);
    }

    /**
    * <summary>
    * Whether two boxes share a cell.
    * </summary>
    * <param name="one">One.</param>
    * <param name="other">The other.</param>
    * <returns>True when they do.</returns>
    */
    private static bool Overlap(CellRectangle one, CellRectangle other)
    {
        return one.X < other.Right && other.X < one.Right && one.Y < other.Bottom && other.Y < one.Bottom;
    }

    /**
    * <summary>
    * Handles a press of the mouse in the box: the wheel scrolls it, and a click does nothing.
    * </summary>
    * <param name="mouse">The mouse.</param>
    * <returns>True when it was in the box.</returns>
    */
    private bool PressNote(MouseEvent mouse)
    {
        if (_current.Note is not { } view || !view.Bounds.Contains(mouse.Column, mouse.Row))
        {
            return false;
        }

        if (mouse.Button is MouseButton.WheelUp or MouseButton.WheelDown)
        {
            ScrollNote(mouse.Button == MouseButton.WheelUp ? -WheelLines : WheelLines);
        }

        return true;
    }
}

/**
* Editor.cs
* Author: Eric Hooks, 2026
* Purpose: An editor: one buffer shown in the editor area, with its own selections (kept by a
* SelectionTracker as the buffer is edited) and its own scroll position. The keyboard moves
* the cursor with TextMotions and WordMotions and the view follows it, keeping scroll-off rows
* around it; in selection mode every move extends the selections, as with Shift held. The
* mouse places the cursor, drags a selection, and scrolls. Editor.Editing.cs
* edits the text at every cursor, and Editor.View.cs lays the buffer out in rows and builds
* the snapshot the frontend draws.
*/

using Termde.Core.Buffers;
using Termde.Core.Text;
using Termde.Sdk.Configuration;
using Termde.Sdk.Syntax;
using Termde.Sdk.Text;

namespace Termde.Core.Editors;

/**
* <summary>
* Where a cursor move goes.
* </summary>
*/
public enum CursorMove
{
    /** <summary>One character left; to the start of a selection when it is not extended.</summary> */
    Left,

    /** <summary>One character right; to the end of a selection when it is not extended.</summary> */
    Right,

    /** <summary>One line up, toward the cell the cursor aims for.</summary> */
    Up,

    /** <summary>One line down, toward the cell the cursor aims for.</summary> */
    Down,

    /** <summary>To the line's first character that is not blank, or to its start when already there.</summary> */
    LineStart,

    /** <summary>To the line's end; moving up and down then keeps to each line's end.</summary> */
    LineEnd,

    /** <summary>A page of lines up, the view scrolling with it.</summary> */
    PageUp,

    /** <summary>A page of lines down, the view scrolling with it.</summary> */
    PageDown,

    /** <summary>To the start of the text.</summary> */
    DocumentStart,

    /** <summary>To the end of the text.</summary> */
    DocumentEnd,

    /** <summary>Back to the start of a word (<see cref="WordMotions.PreviousWordStart"/>).</summary> */
    WordLeft,

    /** <summary>On to the end of a word (<see cref="WordMotions.NextWordEnd"/>).</summary> */
    WordRight,
}

/**
* <summary>
* An editor of one buffer. Like its buffer, it belongs to the editor's loop thread.
* </summary>
*/
public sealed partial class Editor : IDisposable
{
    /** <summary>The settings, read each time they are needed, so changes apply at once.</summary> */
    private readonly ISettings _settings;

    /** <summary>The selections, kept in step with the buffer's edits.</summary> */
    private readonly SelectionTracker _tracker;

    /** <summary>The editor's width in cells, gutter included.</summary> */
    private int _width;

    /** <summary>The editor's height in rows.</summary> */
    private int _height;

    /** <summary>The line shown in the top row.</summary> */
    private int _topLine;

    /** <summary>With soft wrap, which of the top line's rows is the top row.</summary> */
    private int _topRow;

    /** <summary>Without soft wrap, the first cell of each line that is shown.</summary> */
    private int _leftCell;

    /** <summary>How many changes are in progress; <see cref="Changed"/> waits until none is.</summary> */
    private int _updating;

    /** <summary>Whether something changed while changes were in progress.</summary> */
    private bool _changedMeanwhile;

    /** <summary>Whether <see cref="Dispose"/> has run.</summary> */
    private bool _disposed;

    /**
    * <summary>
    * Creates an editor of a buffer with a caret at its start, scrolled to its top.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <param name="settings">The settings, for the editor options.</param>
    */
    public Editor(EditorBuffer buffer, ISettings settings)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(settings);
        Buffer = buffer;
        _settings = settings;

        // The tracker follows each edit before this editor hears of it, so its snapshot and selections always agree
        _tracker = new SelectionTracker(buffer.Text);
        _tracker.Changed += OnSelectionsChanged;
        buffer.Text.Changed += OnTextChanged;
        buffer.HighlightingChanged += OnHighlightingChanged;
    }

    /** <summary>Raised when what the editor shows changes: its text, selections, or scroll position.</summary> */
    public event EventHandler? Changed;

    /** <summary>The buffer.</summary> */
    public EditorBuffer Buffer { get; }

    /** <summary>Identifies the editor in the editor area: "editor." and the buffer's number.</summary> */
    public string Id => IdOf(Buffer);

    /** <summary>The selections.</summary> */
    public SelectionSet Selections => _tracker.Selections;

    /** <summary>The text the selections are in.</summary> */
    public ITextSnapshot Text => _tracker.Snapshot;

    /** <summary>The line shown in the top row.</summary> */
    public int TopLine => _topLine;

    /** <summary>With soft wrap, which of the top line's rows is the top row; 0 without.</summary> */
    public int TopRow => _topRow;

    /** <summary>Without soft wrap, the first cell of each line that is shown; 0 with.</summary> */
    public int LeftCell => _leftCell;

    /**
    * <summary>
    * Whether the editor is in selection mode: every cursor move extends the selections, as
    * with Shift held, so terminals that keep Shift's chords with Ctrl or Alt can still select
    * by word. An edit, an undo, a click, or any other change of the selections ends it.
    * </summary>
    */
    public bool IsSelecting { get; private set; }

    /** <summary>The options in effect: the settings for the buffer's file type, with the file's .editorconfig and its own indentation.</summary> */
    public EditorOptions Options => EditorSettings.Read(_settings, Buffer.FileType, Buffer.File.EditorConfig, Buffer.File.Indentation);

    /**
    * <summary>
    * The id of the editor of a buffer.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <returns>The id, such as "editor.3".</returns>
    */
    public static string IdOf(EditorBuffer buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        return $"editor.{buffer.Id}";
    }

    /**
    * <summary>
    * Sets the size the editor is shown at, keeping its scroll position in range.
    * </summary>
    * <param name="width">The columns, gutter included.</param>
    * <param name="height">The rows.</param>
    */
    public void SetSize(int width, int height)
    {
        width = Math.Max(0, width);
        height = Math.Max(0, height);
        if (width == _width && height == _height)
        {
            return;
        }

        Update(() =>
        {
            _width = width;
            _height = height;
            ClampScroll();
            NotifyChanged();
        });
    }

    /**
    * <summary>
    * Moves every cursor, or extends every selection, and scrolls the view so the primary
    * cursor shows with scroll-off rows around it.
    * </summary>
    * <param name="move">Where to.</param>
    * <param name="select">True to extend the selections instead of moving the cursors alone; in selection mode, and in Vim's Visual modes, they are extended anyway.</param>
    */
    public void MoveCursor(CursorMove move, bool select = false)
    {
        ThrowIfDisposed();
        EditorOptions options = Options;
        ITextSnapshot text = Text;
        int page = Math.Max(1, _height - 1);
        bool extend = select || IsSelecting || IsVisual;
        SelectionSet moved = Selections.Transform(selection => Move(text, selection, move, extend, options.TabSize, page));
        Update(() =>
        {
            // A page moves the view with the cursor, which stays in its row where it can
            if (move is CursorMove.PageUp or CursorMove.PageDown)
            {
                ScrollForPage(move == CursorMove.PageDown ? page : -page, options);
            }

            MoveTo(moved, keepSelecting: true);
            Reveal(options.ScrollOff, options);
        });
    }

    /**
    * <summary>
    * Starts selection mode, or stops it and keeps the selections, as releasing Shift would.
    * </summary>
    */
    public void ToggleSelecting()
    {
        ThrowIfDisposed();
        IsSelecting = !IsSelecting;
        NotifyChanged();
    }

    /**
    * <summary>
    * Stops selection mode and collapses every selection to its cursor, as Escape does.
    * </summary>
    */
    public void CancelSelection()
    {
        ThrowIfDisposed();
        SelectionSet collapsed = Selections.Transform(selection => selection.IsCaret ? selection : Selection.Caret(selection.Active));
        Update(() => MoveTo(collapsed));
    }

    /**
    * <summary>
    * Replaces the selections and scrolls the view so the primary cursor shows.
    * </summary>
    * <param name="selections">The selections, in <see cref="Text"/>.</param>
    * <exception cref="ArgumentOutOfRangeException">A selection is outside the text.</exception>
    */
    public void SetSelections(SelectionSet selections)
    {
        ThrowIfDisposed();
        EditorOptions options = Options;
        Update(() =>
        {
            MoveTo(selections);
            Reveal(options.ScrollOff, options);
        });
    }

    /**
    * <summary>
    * Scrolls the view to a place without moving the selections, as when termde starts again
    * where it was: the line at the top, which of its rows is at the top when soft wrap
    * breaks it, and the cell at the text's left edge. A place outside the text is brought
    * into it; the row waits for the editor to have a width, since rows depend on it.
    * </summary>
    * <param name="topLine">The line at the top, from zero.</param>
    * <param name="topRow">Which of its rows is at the top, from zero.</param>
    * <param name="leftCell">The cell at the text's left edge, from zero; none with soft wrap.</param>
    */
    public void ScrollTo(int topLine, int topRow, int leftCell)
    {
        ThrowIfDisposed();
        Update(() =>
        {
            (_topLine, _topRow, _leftCell) = (topLine, topRow, leftCell);
            ClampScroll();
            NotifyChanged();
        });
    }

    /**
    * <summary>
    * Places a single cursor at a cell of the editor, as a click does: on a character, before
    * it; right of a line's end, at its end; below the last line, at the text's end.
    * </summary>
    * <param name="column">The cell's column, from the editor's left edge (the gutter's).</param>
    * <param name="row">The cell's row, from the editor's top.</param>
    */
    public void Click(int column, int row)
    {
        ThrowIfDisposed();
        EditorOptions options = Options;
        Update(() =>
        {
            MoveTo(SelectionSet.Caret(OffsetAt(column, row, options)));
            Reveal(0, options);
        });
    }

    /**
    * <summary>
    * Extends the primary selection to a cell, as dragging the mouse does; above or below the
    * editor, it scrolls a row that way first.
    * </summary>
    * <param name="column">The cell's column, from the editor's left edge.</param>
    * <param name="row">The cell's row, from the editor's top; outside the editor to scroll.</param>
    */
    public void DragTo(int column, int row)
    {
        ThrowIfDisposed();
        if (_height == 0)
        {
            return;
        }

        EditorOptions options = Options;
        Update(() =>
        {
            if (row < 0)
            {
                ScrollRows(-1);
                row = 0;
            }
            else if (row >= _height)
            {
                ScrollRows(1);
                row = _height - 1;
            }

            int offset = OffsetAt(column, row, options);
            MoveTo(SelectionSet.Of(Selections.Primary.ExtendTo(offset)), keepSelecting: IsVisual);
            Reveal(0, options);
        });
    }

    /**
    * <summary>
    * Scrolls the view by rows without moving the cursor, as the mouse wheel does, from the
    * first line at the top to the last.
    * </summary>
    * <param name="count">How many rows; negative scrolls up.</param>
    * <returns>True when the view moved.</returns>
    */
    public bool ScrollRows(int count)
    {
        ThrowIfDisposed();
        EditorOptions options = Options;
        (int Line, int Row) top = Top(options);
        (int line, int row) = count switch
        {
            int.MinValue => (0, 0),
            int.MaxValue => LastRow(options),
            > 0 => Forward(top, count, options),
            _ => Backward(top, -count, options),
        };
        if ((line, row) == top)
        {
            return false;
        }

        Update(() =>
        {
            (_topLine, _topRow) = (line, row);
            NotifyChanged();
        });
        return true;
    }

    /**
    * <summary>
    * Raises <see cref="Changed"/> for a change the editor shows that happened outside it,
    * such as the buffer's name after it was saved under another.
    * </summary>
    */
    public void Refresh()
    {
        NotifyChanged();
    }

    /**
    * <summary>
    * Stops following the buffer's edits.
    * </summary>
    */
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Buffer.Text.Changed -= OnTextChanged;
        Buffer.HighlightingChanged -= OnHighlightingChanged;
        _tracker.Changed -= OnSelectionsChanged;
        _tracker.Dispose();
    }

    /**
    * <summary>
    * Moves one selection.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="selection">The selection.</param>
    * <param name="move">Where to.</param>
    * <param name="select">True to extend it.</param>
    * <param name="tabSize">The cells between tab stops.</param>
    * <param name="page">The lines of a page.</param>
    * <returns>The moved selection.</returns>
    */
    private static Selection Move(ITextSnapshot text, Selection selection, CursorMove move, bool select, int tabSize, int page)
    {
        int active = selection.Active;
        int? desired = null;
        int target;
        switch (move)
        {
            // Without extending, Left and Right first collapse a selection to the side they name
            case CursorMove.Left when !select && !selection.IsCaret:
                target = selection.Start;
                break;
            case CursorMove.Right when !select && !selection.IsCaret:
                target = selection.End;
                break;
            case CursorMove.Left:
                target = TextMotions.PreviousClusterBoundary(text, active);
                break;
            case CursorMove.Right:
                target = TextMotions.NextClusterBoundary(text, active);
                break;
            case CursorMove.Up or CursorMove.Down or CursorMove.PageUp or CursorMove.PageDown:
                int lines = move switch
                {
                    CursorMove.Up => -1,
                    CursorMove.Down => 1,
                    CursorMove.PageUp => -page,
                    _ => page,
                };
                VerticalMove vertical = TextMotions.MoveVertically(text, active, lines, selection.DesiredCell, tabSize);
                (target, desired) = (vertical.Offset, vertical.DesiredCell);
                break;
            case CursorMove.LineStart:
                int firstNonBlank = TextMotions.FirstNonBlank(text, active);
                target = active == firstNonBlank ? TextMotions.LineStart(text, active) : firstNonBlank;
                break;
            case CursorMove.LineEnd:
                // Up and Down then keep to each line's end, as in Vim and VS Code
                (target, desired) = (TextMotions.LineEnd(text, active), Selection.EndOfLine);
                break;
            case CursorMove.DocumentStart:
                target = 0;
                break;
            case CursorMove.WordLeft:
                target = WordMotions.PreviousWordStart(text, active);
                break;
            case CursorMove.WordRight:
                target = WordMotions.NextWordEnd(text, active);
                break;
            default:
                target = text.Length;
                break;
        }

        return select ? selection.ExtendTo(target, desired) : Selection.Caret(target, desired);
    }

    /**
    * <summary>
    * Scrolls the view by a page for Page Up or Page Down, not past the start, and down only as
    * far as puts the last line at the bottom.
    * </summary>
    * <param name="rows">The rows to scroll; negative scrolls up.</param>
    * <param name="options">The options in effect.</param>
    */
    private void ScrollForPage(int rows, EditorOptions options)
    {
        (int, int) top = Top(options);
        if (rows < 0)
        {
            (_topLine, _topRow) = Backward(top, -rows, options);
            return;
        }

        (int, int) lowest = Backward(LastRow(options), Math.Max(0, _height - 1), options);
        (int, int) next = Forward(top, rows, options);
        if (Compare(next, lowest) > 0)
        {
            next = Compare(top, lowest) > 0 ? top : lowest;
        }

        (_topLine, _topRow) = next;
    }

    /**
    * <summary>
    * Scrolls the view so the primary cursor shows with rows around it, and without soft wrap
    * so its cell shows. Near the end of the text, the rows below the cursor are the text's
    * last ones: the view does not scroll past the last line at the bottom.
    * </summary>
    * <param name="margin">The rows to keep above and below it; at most half the height counts.</param>
    * <param name="options">The options in effect.</param>
    */
    private void Reveal(int margin, EditorOptions options)
    {
        if (_height == 0)
        {
            return;
        }

        (int line, int row, int cell, _) = LocateCursor(options);
        int keep = Math.Clamp(margin, 0, (_height - 1) / 2);
        (int, int) current = Top(options);
        int rowsAbove = RowsBetween(current, (line, row), options);
        (int, int) top = current;
        if (rowsAbove < keep)
        {
            top = Backward((line, row), keep, options);
        }
        else if (rowsAbove > _height - 1 - keep)
        {
            // Not past the last line at the bottom, as in Vim and VS Code, unless the wheel put the view there
            top = Backward((line, row), _height - 1 - keep, options);
            (int, int) lowest = Backward(LastRow(options), _height - 1, options);
            if (Compare(top, lowest) > 0)
            {
                top = Compare(current, lowest) > 0 ? current : lowest;
            }
        }

        int textWidth = TextWidth(options);
        int left = _leftCell;
        if (!options.SoftWrap && textWidth > 0)
        {
            if (cell < left)
            {
                left = cell;
            }
            else if (cell >= left + textWidth)
            {
                left = cell - textWidth + 1;
            }
        }

        if (top != (_topLine, _topRow) || left != _leftCell)
        {
            (_topLine, _topRow) = top;
            _leftCell = left;
            NotifyChanged();
        }
    }

    /**
    * <summary>
    * Keeps the scroll position in the text after an edit or a resize: the top line in it,
    * the top row in that line's rows (once the editor has a width), and no sideways scroll
    * with soft wrap.
    * </summary>
    */
    private void ClampScroll()
    {
        EditorOptions options = Options;
        _topLine = Math.Clamp(_topLine, 0, Text.LineCount - 1);

        // Without a width, a wrapped line's rows are not known: its row stays until there is one
        _topRow = options.SoftWrap && TextWidth(options) == 0 ? Math.Max(0, _topRow) : Math.Clamp(_topRow, 0, RowCount(_topLine, options) - 1);
        _leftCell = options.SoftWrap ? 0 : Math.Max(0, _leftCell);
    }

    /**
    * <summary>
    * Runs a change, raising <see cref="Changed"/> once at the end if anything changed.
    * </summary>
    * <param name="change">The change.</param>
    */
    internal void Update(Action change)
    {
        _updating++;
        try
        {
            change();
        }
        catch
        {
            _updating--;
            throw;
        }

        EndUpdate();
    }

    /** <summary>Ends a change begun by counting <see cref="_updating"/> up, raising <see cref="Changed"/> after the outermost if anything changed.</summary> */
    private void EndUpdate()
    {
        _updating--;
        if (_updating == 0 && _changedMeanwhile)
        {
            _changedMeanwhile = false;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /**
    * <summary>
    * Records a change, raised at once unless a change is in progress.
    * </summary>
    */
    private void NotifyChanged()
    {
        if (_updating > 0)
        {
            _changedMeanwhile = true;
            return;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /**
    * <summary>
    * Passes on a change of the selections.
    * </summary>
    * <param name="sender">The tracker.</param>
    * <param name="change">The change.</param>
    */
    private void OnSelectionsChanged(object? sender, SelectionChange change)
    {
        NotifyChanged();
    }

    /**
    * <summary>
    * Keeps the scroll position, and the closing characters the editor added, in the edited
    * text, and passes the change on.
    * </summary>
    * <param name="sender">The buffer.</param>
    * <param name="changes">The edit.</param>
    */
    private void OnTextChanged(object? sender, TextChangeSet changes)
    {
        FollowAutoClosed(changes);
        Update(() =>
        {
            ClampScroll();
            NotifyChanged();
        });
    }

    /**
    * <summary>
    * Passes on a change of the highlighting of lines in view.
    * </summary>
    * <param name="sender">The buffer.</param>
    * <param name="lines">The lines.</param>
    */
    private void OnHighlightingChanged(object? sender, SyntaxLinesChanged lines)
    {
        if (lines.LastLine >= _topLine && lines.FirstLine <= _topLine + _height)
        {
            NotifyChanged();
        }
    }

    /**
    * <summary>
    * Throws when the editor was disposed.
    * </summary>
    * <exception cref="ObjectDisposedException">It was.</exception>
    */
    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }
}

/**
* Editor.Scrolling.cs
* Author: Eric Hooks, 2026
* Purpose: Scrolling as Vim's commands do it: by rows and by pages, telling the line the cursor
* goes to, and putting the cursor's row at the top, middle, or bottom of the view; and the lines
* in view, for the motions to them.
*/

namespace Termde.Core.Editors;

/**
* <summary>
* Where in the view a row can be put.
* </summary>
*/
public enum ViewPlace
{
    /** <summary>At the top.</summary> */
    Top,

    /** <summary>In the middle.</summary> */
    Middle,

    /** <summary>At the bottom.</summary> */
    Bottom,
}

/**
* <summary>
* The part of the <see cref="Editor"/> that scrolls with the cursor.
* </summary>
*/
public sealed partial class Editor
{
    /** <summary>The rows shown.</summary> */
    public int Height => _height;

    /**
    * <summary>
    * The lines in view, from the first to the last. A line of several rows counts when it
    * starts in view, or when it is the only one.
    * </summary>
    */
    public (int First, int Last) VisibleLines
    {
        get
        {
            EditorOptions options = Options;
            (int Line, int Row) top = Top(options);
            int last = Forward(top, Math.Max(0, _height - 1), options).Line;
            int first = top.Row > 0 && top.Line < last ? top.Line + 1 : top.Line;
            return (first, last);
        }
    }

    /**
    * <summary>
    * The line nearest to another that shows with scroll-off rows around it as the view is, so
    * going there does not scroll. At the text's start and end, no rows are kept.
    * </summary>
    * <param name="line">The line.</param>
    * <returns>The line to go to.</returns>
    */
    public int KeepInView(int line)
    {
        EditorOptions options = Options;
        int margin = Math.Clamp(options.ScrollOff, 0, Math.Max(0, _height - 1) / 2);
        (int Line, int Row) top = Top(options);
        (int Line, int Row) bottom = Forward(top, Math.Max(0, _height - 1), options);
        int first = top == (0, 0) ? 0 : Forward(top, margin, options).Line;
        int last = bottom == LastRow(options) ? bottom.Line : Backward(bottom, margin, options).Line;
        return Math.Clamp(line, first, Math.Max(first, last));
    }

    /**
    * <summary>
    * Scrolls by rows, down only until the last line is at the bottom, and tells the line as
    * many rows from the cursor's.
    * </summary>
    * <param name="rows">The rows; negative scrolls up.</param>
    * <returns>The line the cursor goes to; null when neither the view nor the cursor can move.</returns>
    */
    public int? ScrollByRows(int rows)
    {
        ThrowIfDisposed();
        EditorOptions options = Options;
        (int Line, int Row) top = Top(options);
        (int line, int row, _, _) = LocateCursor(options);
        (int Line, int Row) target;
        (int Line, int Row) next;
        if (rows < 0)
        {
            next = Backward(top, -rows, options);
            target = Backward((line, row), -rows, options);
        }
        else
        {
            (int, int) lowest = Backward(LastRow(options), Math.Max(0, _height - 1), options);
            next = Forward(top, rows, options);
            next = Compare(next, lowest) <= 0 ? next : Compare(top, lowest) > 0 ? top : lowest;
            target = Forward((line, row), rows, options);
        }

        if (next == top && target.Line == line)
        {
            return null;
        }

        ScrollTo(next.Line, next.Row, _leftCell);
        return KeepInView(target.Line);
    }

    /**
    * <summary>
    * Scrolls by pages, which share two rows, and tells the line at the top, or going up at
    * the bottom. Once the last line shows, the next page has it at the top.
    * </summary>
    * <param name="pages">The pages; negative scrolls up.</param>
    * <returns>The line the cursor goes to; null when there is nothing further that way.</returns>
    */
    public int? ScrollByPages(int pages)
    {
        ThrowIfDisposed();
        EditorOptions options = Options;
        (int Line, int Row) top = Top(options);
        (int Line, int Row) next = top;
        (int Line, int Row) last = LastRow(options);
        int rows = Math.Max(1, _height - 2);
        for (int page = Math.Abs(pages); page > 0; page--)
        {
            (int Line, int Row) from = next;
            next = pages < 0 ? Backward(from, rows, options)
                : RowsBetween(from, last, options) < _height ? last
                : Forward(from, rows, options);
            if (next == from)
            {
                break;
            }
        }

        if (next == top)
        {
            return null;
        }

        ScrollTo(next.Line, next.Row, _leftCell);
        return KeepInView(pages < 0 ? VisibleLines.Last : VisibleLines.First);
    }

    /**
    * <summary>
    * Scrolls so the primary cursor's row is at a place in the view, with scroll-off rows
    * between it and the edge.
    * </summary>
    * <param name="place">The place.</param>
    */
    public void ScrollCursorTo(ViewPlace place)
    {
        ThrowIfDisposed();
        EditorOptions options = Options;
        int margin = Math.Clamp(options.ScrollOff, 0, Math.Max(0, _height - 1) / 2);
        (int line, int row, _, _) = LocateCursor(options);
        (int Line, int Row) top;
        switch (place)
        {
            case ViewPlace.Top:
                top = Backward((line, row), margin, options);
                break;
            case ViewPlace.Middle:
                top = Backward((line, row), Math.Max(0, _height - 1) / 2, options);
                break;
            default:
                top = Backward((line, row), Math.Max(0, _height - 1 - margin), options);
                (int, int) lowest = Backward(LastRow(options), Math.Max(0, _height - 1), options);
                top = Compare(top, lowest) > 0 ? lowest : top;
                break;
        }

        ScrollTo(top.Line, top.Row, _leftCell);
    }
}

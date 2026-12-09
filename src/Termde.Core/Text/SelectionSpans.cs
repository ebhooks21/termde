/**
* SelectionSpans.cs
* Author: Eric Hooks, 2026
* Purpose: The text a selection covers, for the view to highlight and for commands to copy,
* delete, or change: the text between its ends, whole lines, or a rectangle of screen cells
* with a span on each line; exclusive as in standard editing, or inclusive as in Vim's
* Visual mode, which also covers the character under the cursor.
*/

using System.Buffers;
using Termde.Sdk.Text;

namespace Termde.Core.Text;

/**
* <summary>
* The rectangle a block selection covers: screen cells from <paramref name="StartCell"/> up
* to <paramref name="EndCell"/>, on every line from <paramref name="FirstLine"/> to
* <paramref name="LastLine"/>.
* </summary>
* <param name="FirstLine">The first line.</param>
* <param name="LastLine">The last line.</param>
* <param name="StartCell">The first cell covered.</param>
* <param name="EndCell">The cell after the last one covered; <see cref="int.MaxValue"/> when each line is covered to its end.</param>
*/
public readonly record struct BlockRange(int FirstLine, int LastLine, int StartCell, int EndCell)
{
    /** <summary>Whether each line is covered to its end, as after Vim's <c>$</c>.</summary> */
    public bool ToLineEnds => EndCell == int.MaxValue;
}

/**
* <summary>
* Finds the text selections cover.
* </summary>
*/
public static class SelectionSpans
{
    /**
    * <summary>
    * Gets the text a character or line selection covers. A character selection covers the
    * text between its ends, and when inclusive also the grapheme cluster after the last end
    * (the line break, at a line's end). A line selection covers its lines whole, with their
    * line breaks.
    * </summary>
    * <param name="text">The text the selection is in.</param>
    * <param name="selection">A character or line selection.</param>
    * <param name="inclusive">Whether the character after the last end is covered too, as in Vim's Visual mode.</param>
    * <returns>The span covered.</returns>
    * <exception cref="ArgumentException">The selection is a block selection, which covers a span on each line (see <see cref="GetSpans"/>).</exception>
    * <exception cref="ArgumentOutOfRangeException">An end of the selection is outside the text.</exception>
    */
    public static TextSpan GetSpan(ITextSnapshot text, Selection selection, bool inclusive)
    {
        CheckSelection(text, selection);
        switch (selection.Kind)
        {
            case SelectionKind.Character:
                int end = inclusive ? TextMotions.NextClusterBoundary(text, selection.End) : selection.End;
                return TextSpan.FromBounds(selection.Start, end);

            case SelectionKind.Line:
                int first = text.GetPosition(selection.Start).Line;
                int last = text.GetPosition(selection.End).Line;
                int after = last + 1 < text.LineCount ? text.GetLineStart(last + 1) : text.Length;
                return TextSpan.FromBounds(text.GetLineStart(first), after);

            default:
                throw new ArgumentException("A block selection covers a span on each of its lines.", nameof(selection));
        }
    }

    /**
    * <summary>
    * Gets the rectangle a block selection covers: the lines from one end to the other, and
    * the cells from the leftmost end to the rightmost. When inclusive, the grapheme clusters
    * at both ends are covered whole (one cell at a line's end); when the selection's desired
    * cell is <see cref="Selection.EndOfLine"/>, every line is covered to its end.
    * </summary>
    * <param name="text">The text the selection is in.</param>
    * <param name="selection">The selection; any kind is read as a block.</param>
    * <param name="inclusive">Whether the clusters at both ends are covered, as in Vim's Visual mode.</param>
    * <param name="tabSize">The cells between tab stops.</param>
    * <returns>The rectangle.</returns>
    * <exception cref="ArgumentOutOfRangeException">An end of the selection is outside the text, or the tab size is less than one.</exception>
    */
    public static BlockRange GetBlock(ITextSnapshot text, Selection selection, bool inclusive, int tabSize)
    {
        CheckSelection(text, selection);
        ArgumentOutOfRangeException.ThrowIfLessThan(tabSize, 1);
        int anchorLine = text.GetPosition(selection.Anchor).Line;
        int activeLine = text.GetPosition(selection.Active).Line;
        (int anchorCell, int anchorWidth) = GetCluster(text, selection.Anchor, tabSize);
        (int activeCell, int activeWidth) = GetCluster(text, selection.Active, tabSize);
        int endCell = selection.DesiredCell == Selection.EndOfLine
            ? int.MaxValue
            : inclusive ? Math.Max(anchorCell + anchorWidth, activeCell + activeWidth) : Math.Max(anchorCell, activeCell);
        return new BlockRange(Math.Min(anchorLine, activeLine), Math.Max(anchorLine, activeLine), Math.Min(anchorCell, activeCell), endCell);
    }

    /**
    * <summary>
    * Gets the text a block covers on one of its lines: every grapheme cluster with a cell in
    * the block, so a tab or wide character the block's edge cuts through is covered whole.
    * A line that ends before the block's first cell has an empty span at its end.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="block">The block.</param>
    * <param name="line">One of the block's lines.</param>
    * <param name="tabSize">The cells between tab stops.</param>
    * <returns>The span covered on the line.</returns>
    * <exception cref="ArgumentOutOfRangeException">The line is not one of the block's, or the tab size is less than one.</exception>
    */
    public static TextSpan GetBlockSpan(ITextSnapshot text, BlockRange block, int line, int tabSize)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfLessThan(line, block.FirstLine);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(line, block.LastLine);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(line, text.LineCount);
        ArgumentOutOfRangeException.ThrowIfLessThan(tabSize, 1);
        int lineStart = text.GetLineStart(line);
        int length = text.GetLineLength(line);
        char[] buffer = TextMotions.Read(text, lineStart, length);
        try
        {
            // The span runs from the first cluster that reaches the block's first cell to the last one that starts before its end
            int start = length;
            int end = length;
            bool started = false;
            foreach (CellCluster cluster in TextCells.Enumerate(buffer.AsSpan(0, length), tabSize))
            {
                if (!started && (cluster.Cell + cluster.Width > block.StartCell || cluster.Cell >= block.StartCell))
                {
                    start = end = cluster.Column;
                    started = true;
                }

                if (started)
                {
                    if (cluster.Cell >= block.EndCell)
                    {
                        break;
                    }

                    end = cluster.Column + cluster.Length;
                }
            }

            return TextSpan.FromBounds(lineStart + start, lineStart + end);
        }
        finally
        {
            ArrayPool<char>.Shared.Return(buffer);
        }
    }

    /**
    * <summary>
    * Gets the text a selection of any kind covers: one span for a character or line
    * selection (see <see cref="GetSpan"/>), one for each line of a block selection (see
    * <see cref="GetBlockSpan"/>), from the first line to the last. The spans of a block are
    * found as they are read, so a block over many lines costs only the lines read.
    * </summary>
    * <param name="text">The text the selection is in.</param>
    * <param name="selection">The selection.</param>
    * <param name="inclusive">Whether the character under the cursor is covered too, as in Vim's Visual mode.</param>
    * <param name="tabSize">The cells between tab stops.</param>
    * <returns>The spans, in the order of the text.</returns>
    * <exception cref="ArgumentOutOfRangeException">An end of the selection is outside the text, or the tab size is less than one.</exception>
    */
    public static IEnumerable<TextSpan> GetSpans(ITextSnapshot text, Selection selection, bool inclusive, int tabSize)
    {
        if (selection.Kind != SelectionKind.Block)
        {
            return [GetSpan(text, selection, inclusive)];
        }

        BlockRange block = GetBlock(text, selection, inclusive, tabSize);
        return Enumerable.Range(block.FirstLine, block.LastLine - block.FirstLine + 1).Select(line => GetBlockSpan(text, block, line, tabSize));
    }

    /**
    * <summary>
    * Gets the cell of the grapheme cluster at an offset and how many cells it takes: at
    * least one, so a cursor at a line's end, or on a character that takes no cells, still
    * covers a cell.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="offset">The offset.</param>
    * <param name="tabSize">The cells between tab stops.</param>
    * <returns>The cell and the width.</returns>
    */
    private static (int Cell, int Width) GetCluster(ITextSnapshot text, int offset, int tabSize)
    {
        int lineStart = TextMotions.LineStart(text, offset);
        int length = TextMotions.LineEnd(text, offset) - lineStart;
        int column = offset - lineStart;
        char[] buffer = TextMotions.Read(text, lineStart, length);
        try
        {
            int cell = 0;
            foreach (CellCluster cluster in TextCells.Enumerate(buffer.AsSpan(0, length), tabSize))
            {
                if (column < cluster.Column + cluster.Length)
                {
                    return (cluster.Cell, Math.Max(cluster.Width, 1));
                }

                cell = cluster.Cell + cluster.Width;
            }

            return (cell, 1);
        }
        finally
        {
            ArrayPool<char>.Shared.Return(buffer);
        }
    }

    /**
    * <summary>
    * Checks that both ends of a selection are in the text.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="selection">The selection.</param>
    * <exception cref="ArgumentOutOfRangeException">An end is outside the text.</exception>
    */
    private static void CheckSelection(ITextSnapshot text, Selection selection)
    {
        TextMotions.CheckOffset(text, selection.Anchor);
        TextMotions.CheckOffset(text, selection.Active);
    }
}

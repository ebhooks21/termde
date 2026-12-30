/**
* VimRange.cs
* Author: Eric Hooks, 2026
* Purpose: The text a Vim operator acts on: found from a motion, a count of lines, or a Visual
* selection, and the size of a Visual selection, so . can take as much again from where the
* cursor is.
*/

using Termde.Core.Editors;
using Termde.Core.Text;
using Termde.Sdk.Text;

namespace Termde.Core.Vim;

/**
* <summary>
* The text an operator acts on.
* </summary>
* <param name="Kind">Whether it is the text of one span, whole lines, or a block.</param>
* <param name="Origin">Where the cursor counts as being before the change, which undo returns it to: the start of the text, or for lines the place in the first one the cursor was at or would have moved to.</param>
* <param name="FirstLine">The first line.</param>
* <param name="LastLine">The last line.</param>
* <param name="Spans">The text: one span; for lines, from the first one's start to the last one's end, without its line break; for a block, a span on each line that reaches it, empty on one that ends where the block starts.</param>
*/
public sealed record VimRange(SelectionKind Kind, int Origin, int FirstLine, int LastLine, IReadOnlyList<TextSpan> Spans)
{
    /**
    * <summary>
    * The text between the cursor and where a motion ended. An exclusive motion whose text
    * ends at a line's first column takes no part of that line: the text ends with the line
    * before, and is whole lines when only blanks come before it, as in Vim
    * (:help exclusive-linewise).
    * </summary>
    * <param name="text">The text.</param>
    * <param name="kind">What the motion takes.</param>
    * <param name="cursor">The cursor.</param>
    * <param name="target">Where the motion ended.</param>
    * <param name="takesLineBreak">Whether the line break before that first column is taken all the same.</param>
    * <returns>The range.</returns>
    */
    public static VimRange Between(ITextSnapshot text, VimMotionKind kind, int cursor, int target, bool takesLineBreak)
    {
        int start = Math.Min(cursor, target);
        int end = Math.Max(cursor, target);
        if (kind == VimMotionKind.Linewise)
        {
            return Lines(text, start, text.GetPosition(end).Line);
        }

        int endLine = text.GetPosition(end).Line;
        if (kind == VimMotionKind.Exclusive && !takesLineBreak && end == text.GetLineStart(endLine) && endLine > text.GetPosition(start).Line)
        {
            return TextMotions.FirstNonBlank(text, start) >= start
                ? Lines(text, start, endLine - 1)
                : Characters(text, start, end - 1);
        }

        // The character at the end is taken too, but never a line's break
        if (kind == VimMotionKind.Inclusive && end < TextMotions.LineEnd(text, end))
        {
            end = TextMotions.NextClusterBoundary(text, end);
        }

        return Characters(text, start, end);
    }

    /**
    * <summary>
    * Whole lines, from the one an offset is on.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="origin">An offset on the first line.</param>
    * <param name="lastLine">The last line.</param>
    * <returns>The range.</returns>
    */
    public static VimRange Lines(ITextSnapshot text, int origin, int lastLine)
    {
        int first = text.GetPosition(origin).Line;
        int start = text.GetLineStart(first);
        return new VimRange(SelectionKind.Line, origin, first, lastLine, [TextSpan.FromBounds(start, text.GetLineStart(lastLine) + text.GetLineLength(lastLine))]);
    }

    /**
    * <summary>
    * What an editor's Visual selection covers.
    * </summary>
    * <param name="editor">The editor.</param>
    * <returns>The range.</returns>
    */
    public static VimRange Selected(Editor editor)
    {
        ArgumentNullException.ThrowIfNull(editor);
        ITextSnapshot text = editor.Text;
        Selection selection = editor.Selections.Primary;
        if (selection.Kind == SelectionKind.Line)
        {
            // Only a cursor above the line the selection starts from keeps its column
            bool above = text.GetPosition(selection.Active).Line < text.GetPosition(selection.Anchor).Line;
            int origin = above ? selection.Active : TextMotions.LineStart(text, selection.Start);
            return Lines(text, origin, text.GetPosition(selection.End).Line);
        }

        if (selection.Kind == SelectionKind.Block)
        {
            int tabSize = editor.Options.TabSize;
            BlockRange block = SelectionSpans.GetBlock(text, selection, inclusive: true, tabSize);
            return new VimRange(
                selection.Kind,
                SelectionSpans.GetBlockSpan(text, block, block.FirstLine, tabSize).Offset,
                block.FirstLine,
                block.LastLine,
                [.. Enumerable.Range(block.FirstLine, block.LastLine - block.FirstLine + 1).Where(line => WidthOf(text, line, tabSize) >= block.StartCell).Select(line => SelectionSpans.GetBlockSpan(text, block, line, tabSize))]);
        }

        SelectionSet covered = editor.CoveredSelections;
        TextSpan[] spans = [.. covered.Selections.Select(part => TextSpan.FromBounds(part.Start, part.End))];
        return new VimRange(selection.Kind, spans[0].Offset, text.GetPosition(selection.Start).Line, text.GetPosition(selection.End).Line, spans);
    }

    /**
    * <summary>
    * The whole lines d takes instead of a motion's text, when that spans lines and there are
    * only blanks before it and after it, as Vim's d does; otherwise this range.
    * </summary>
    * <param name="text">The text.</param>
    * <returns>The range.</returns>
    */
    public VimRange WidenedToLines(ITextSnapshot text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (Kind != SelectionKind.Character || FirstLine == LastLine)
        {
            return this;
        }

        int end = Spans[0].End;
        int blanks = end;
        int lineEnd = TextMotions.LineEnd(text, end);
        while (blanks < lineEnd && text[blanks] is ' ' or '\t')
        {
            blanks++;
        }

        return TextMotions.FirstNonBlank(text, Spans[0].Offset) >= Spans[0].Offset && blanks == lineEnd ? Lines(text, Origin, LastLine) : this;
    }

    /**
    * <summary>
    * How many cells a line's text takes.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="line">The line.</param>
    * <param name="tabSize">The cells between tab stops.</param>
    * <returns>The cells.</returns>
    */
    internal static int WidthOf(ITextSnapshot text, int line, int tabSize)
    {
        return TextMotions.GetCell(text, text.GetLineStart(line) + text.GetLineLength(line), tabSize);
    }

    /**
    * <summary>
    * The text of one span.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="start">Its start.</param>
    * <param name="end">Its end.</param>
    * <returns>The range.</returns>
    */
    private static VimRange Characters(ITextSnapshot text, int start, int end)
    {
        return new VimRange(SelectionKind.Character, start, text.GetPosition(start).Line, text.GetPosition(end).Line, [TextSpan.FromBounds(start, end)]);
    }
}

/**
* <summary>
* How much a Visual selection covers, to select as much again from the cursor.
* </summary>
* <param name="Kind">What it selects.</param>
* <param name="Lines">Its lines.</param>
* <param name="Width">For characters, the characters on its last line, from its start when it is one line; for a block, its cells.</param>
* <param name="ToLineEnd">Whether it reaches each line's end, as after $.</param>
*/
internal sealed record VimExtent(SelectionKind Kind, int Lines, int Width, bool ToLineEnd)
{
    /**
    * <summary>
    * Measures an editor's Visual selection.
    * </summary>
    * <param name="editor">The editor.</param>
    * <returns>How much it covers.</returns>
    */
    public static VimExtent Of(Editor editor)
    {
        ITextSnapshot text = editor.Text;
        Selection selection = editor.Selections.Primary;
        int first = text.GetPosition(selection.Start).Line;
        int last = text.GetPosition(selection.End).Line;
        int lines = last - first + 1;
        bool toLineEnd = selection.DesiredCell == Selection.EndOfLine;
        switch (selection.Kind)
        {
            case SelectionKind.Line:
                return new VimExtent(selection.Kind, lines, 0, false);
            case SelectionKind.Block:
                BlockRange block = SelectionSpans.GetBlock(text, selection, inclusive: true, editor.Options.TabSize);
                return new VimExtent(selection.Kind, lines, toLineEnd ? 1 : block.EndCell - block.StartCell, toLineEnd);
            default:
                int width = 1;
                for (int offset = lines == 1 ? selection.Start : text.GetLineStart(last); offset < selection.End; width++)
                {
                    offset = TextMotions.NextClusterBoundary(text, offset);
                }

                return new VimExtent(selection.Kind, lines, width, toLineEnd);
        }
    }

    /**
    * <summary>
    * Selects as much from a place, as far as the text goes. As in Vim, characters of one line
    * that the line does not have take its line break instead.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="start">Where from.</param>
    * <param name="tabSize">The cells between tab stops.</param>
    * <returns>The selection, for <see cref="Editor.SelectVisually"/>.</returns>
    */
    public Selection From(ITextSnapshot text, int start, int tabSize)
    {
        int line = Math.Min(text.GetPosition(start).Line + Lines - 1, text.LineCount - 1);
        int lineStart = text.GetLineStart(line);
        int lineEnd = lineStart + text.GetLineLength(line);
        int? desired = ToLineEnd ? Selection.EndOfLine : null;
        switch (Kind)
        {
            case SelectionKind.Line:
                return new Selection(start, lineStart, Kind);
            case SelectionKind.Block:
                return BlockFrom(text, start, line, tabSize) with { DesiredCell = desired };
            default:
                int active = Lines == 1 ? start : lineStart;
                for (int moved = 1; moved < Width && active < lineEnd; moved++)
                {
                    active = TextMotions.NextClusterBoundary(text, active);
                }

                // Of several lines, a shorter last one is taken up to its last character, not with its line break, unless $ asked for that
                active = ToLineEnd ? lineEnd : Lines == 1 ? active : Math.Min(active, VimMotions.LastCharacter(text, lineStart));
                return new Selection(start, active, Kind, desired);
        }
    }

    /**
    * <summary>
    * Selects a block as wide and as high from its top left, less the lines at its foot that
    * end before it starts, which nothing can be done to.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="start">The top left.</param>
    * <param name="lastLine">The last line it can reach.</param>
    * <param name="tabSize">The cells between tab stops.</param>
    * <returns>The selection.</returns>
    */
    private Selection BlockFrom(ITextSnapshot text, int start, int lastLine, int tabSize)
    {
        int first = text.GetPosition(start).Line;
        int left = TextMotions.GetCell(text, start, tabSize);
        int right = left + Width - 1;
        int last = lastLine;
        while (last > first && VimRange.WidthOf(text, last, tabSize) < left)
        {
            last--;
        }

        // The corners are characters, so the right side goes on whichever line has one there
        bool isLastWider = VimRange.WidthOf(text, last, tabSize) > right || VimRange.WidthOf(text, first, tabSize) <= right;
        int corner = TextMotions.MoveVertically(text, text.GetLineStart(isLastWider ? last : first), 0, right, tabSize).Offset;
        return isLastWider
            ? new Selection(start, corner, Kind)
            : new Selection(corner, TextMotions.MoveVertically(text, text.GetLineStart(last), 0, left, tabSize).Offset, Kind);
    }
}

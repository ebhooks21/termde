/**
* TextMotions.cs
* Author: Eric Hooks, 2026
* Purpose: Where a cursor goes when it moves by one character (a grapheme cluster), to a
* line's start, end, or first non-blank character, or up and down lines toward the screen
* cell it aims for: the moves standard and Vim editing share. Words, paragraphs, and the
* rest belong to the key maps that define them (Phases 4 and 7).
*/

using System.Buffers;
using System.Globalization;
using Termde.Sdk.Text;

namespace Termde.Core.Text;

/**
* <summary>
* Where a move up or down lines ends, and the cell later moves up and down aim for.
* </summary>
* <param name="Offset">Where the cursor goes.</param>
* <param name="DesiredCell">The cell to keep aiming for (see <see cref="Selection.DesiredCell"/>).</param>
*/
public readonly record struct VerticalMove(int Offset, int DesiredCell);

/**
* <summary>
* Cursor moves over a snapshot. Offsets are between grapheme clusters; a move from an
* offset inside a cluster goes to the edge of that cluster. A line break is a cluster of its
* own, so moving right at a line's end goes to the next line's start.
* </summary>
*/
public static class TextMotions
{
    /** <summary>How many characters around the cursor are read first to find a cluster boundary.</summary> */
    private const int FirstWindow = 64;

    /**
    * <summary>
    * Gets the end of the grapheme cluster at an offset: one character to the right.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="offset">Where the cursor is.</param>
    * <returns>The offset after the cluster; the text's length at its end.</returns>
    * <exception cref="ArgumentOutOfRangeException">The offset is outside the text.</exception>
    */
    public static int NextClusterBoundary(ITextSnapshot text, int offset)
    {
        CheckOffset(text, offset);
        if (offset == text.Length)
        {
            return offset;
        }

        // A line break, and an ASCII character followed by another (or a line break), is a cluster of its own
        char first = text[offset];
        if (first == '\n' || (first < '\x80' && (offset + 1 == text.Length || text[offset + 1] < '\x80')))
        {
            return offset + 1;
        }

        int lineEnd = LineEnd(text, offset);
        for (int window = FirstWindow; ; window *= 2)
        {
            int length = (int)Math.Min(window, (long)lineEnd - offset);
            char[] buffer = Read(text, offset, length);
            try
            {
                // A cluster that fills the window may go on past it, unless the line ends there
                int cluster = StringInfo.GetNextTextElementLength(buffer.AsSpan(0, length));
                if (cluster < length || offset + length == lineEnd)
                {
                    return offset + cluster;
                }
            }
            finally
            {
                ArrayPool<char>.Shared.Return(buffer);
            }
        }
    }

    /**
    * <summary>
    * Gets the start of the grapheme cluster before an offset: one character to the left.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="offset">Where the cursor is.</param>
    * <returns>The offset before the cluster; zero at the text's start.</returns>
    * <exception cref="ArgumentOutOfRangeException">The offset is outside the text.</exception>
    */
    public static int PreviousClusterBoundary(ITextSnapshot text, int offset)
    {
        CheckOffset(text, offset);
        if (offset == 0)
        {
            return 0;
        }

        // A line break is a cluster of its own, and so is an ASCII character after another or after a line break
        char last = text[offset - 1];
        if (last == '\n' || (last < '\x80' && (offset == 1 || text[offset - 2] < '\x80')))
        {
            return offset - 1;
        }

        int lineStart = LineStart(text, offset);
        for (int window = FirstWindow; ; window *= 2)
        {
            int start = (int)Math.Max(lineStart, (long)offset - window);
            int length = offset - start;
            char[] buffer = Read(text, start, length);
            try
            {
                // Clusters are found from a place that is surely a boundary: the line's start, or between two ASCII characters
                ReadOnlySpan<char> span = buffer.AsSpan(0, length);
                int position = start == lineStart ? 0 : FindAsciiBoundary(span);
                if (position >= 0)
                {
                    int boundary = position;
                    while (position < length)
                    {
                        boundary = position;
                        position += StringInfo.GetNextTextElementLength(span[position..]);
                    }

                    return start + boundary;
                }
            }
            finally
            {
                ArrayPool<char>.Shared.Return(buffer);
            }
        }
    }

    /**
    * <summary>
    * Gets the start of the line an offset is on.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="offset">The offset.</param>
    * <returns>The line's first offset.</returns>
    * <exception cref="ArgumentOutOfRangeException">The offset is outside the text.</exception>
    */
    public static int LineStart(ITextSnapshot text, int offset)
    {
        CheckOffset(text, offset);
        return text.GetLineStart(text.GetPosition(offset).Line);
    }

    /**
    * <summary>
    * Gets the end of the line an offset is on: before its line break.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="offset">The offset.</param>
    * <returns>The offset of the line's break, or the text's length on the last line.</returns>
    * <exception cref="ArgumentOutOfRangeException">The offset is outside the text.</exception>
    */
    public static int LineEnd(ITextSnapshot text, int offset)
    {
        CheckOffset(text, offset);
        int line = text.GetPosition(offset).Line;
        return text.GetLineStart(line) + text.GetLineLength(line);
    }

    /**
    * <summary>
    * Gets the first character of the line an offset is on that is not a space or a tab, for
    * Home in standard editing and <c>^</c> in Vim.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="offset">The offset.</param>
    * <returns>The offset of that character, or the line's end when the line is blank.</returns>
    * <exception cref="ArgumentOutOfRangeException">The offset is outside the text.</exception>
    */
    public static int FirstNonBlank(ITextSnapshot text, int offset)
    {
        CheckOffset(text, offset);
        int line = text.GetPosition(offset).Line;
        int position = text.GetLineStart(line);
        foreach (ReadOnlyMemory<char> chunk in text.GetChunks(position, text.GetLineLength(line)))
        {
            int blank = chunk.Span.IndexOfAnyExcept(' ', '\t');
            if (blank >= 0)
            {
                return position + blank;
            }

            position += chunk.Length;
        }

        return position;
    }

    /**
    * <summary>
    * Gets the screen cell an offset is at in its line, counted from zero.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="offset">The offset.</param>
    * <param name="tabSize">The cells between tab stops.</param>
    * <returns>The cell.</returns>
    * <exception cref="ArgumentOutOfRangeException">The offset is outside the text, or the tab size is less than one.</exception>
    */
    public static int GetCell(ITextSnapshot text, int offset, int tabSize)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(tabSize, 1);
        int start = LineStart(text, offset);
        char[] buffer = Read(text, start, offset - start);
        try
        {
            return TextCells.GetLineWidth(buffer.AsSpan(0, offset - start), tabSize);
        }
        finally
        {
            ArrayPool<char>.Shared.Return(buffer);
        }
    }

    /**
    * <summary>
    * Moves up or down lines toward a screen cell: to the grapheme cluster drawn over that
    * cell, such as a tab or wide character that covers it, or to the line's end when the line
    * is shorter. Moves past the first or last line stop there. The cell to aim for is kept,
    * so moving on through a short line returns to it.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="offset">Where the cursor is.</param>
    * <param name="lines">How many lines to move: down when positive, up when negative.</param>
    * <param name="desiredCell">The cell to aim for; null for the cursor's own, <see cref="Selection.EndOfLine"/> for each line's end.</param>
    * <param name="tabSize">The cells between tab stops.</param>
    * <returns>Where the cursor goes, and the cell to keep aiming for.</returns>
    * <exception cref="ArgumentOutOfRangeException">The offset is outside the text, the desired cell is negative, or the tab size is less than one.</exception>
    */
    public static VerticalMove MoveVertically(ITextSnapshot text, int offset, int lines, int? desiredCell, int tabSize)
    {
        CheckOffset(text, offset);
        ArgumentOutOfRangeException.ThrowIfLessThan(tabSize, 1);
        if (desiredCell is int desired)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(desired, nameof(desiredCell));
        }

        int cell = desiredCell ?? GetCell(text, offset, tabSize);
        int line = (int)Math.Clamp((long)text.GetPosition(offset).Line + lines, 0, text.LineCount - 1);
        int start = text.GetLineStart(line);
        int length = text.GetLineLength(line);
        if (cell == Selection.EndOfLine)
        {
            return new VerticalMove(start + length, cell);
        }

        char[] buffer = Read(text, start, length);
        try
        {
            return new VerticalMove(start + TextCells.GetColumn(buffer.AsSpan(0, length), cell, tabSize), cell);
        }
        finally
        {
            ArrayPool<char>.Shared.Return(buffer);
        }
    }

    /**
    * <summary>
    * Checks that an offset is in the text, from its start to its end.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="offset">The offset.</param>
    * <exception cref="ArgumentOutOfRangeException">The offset is outside the text.</exception>
    */
    internal static void CheckOffset(ITextSnapshot text, int offset)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(offset, text.Length);
    }

    /**
    * <summary>
    * Copies part of the text into a pooled buffer, to be returned to the pool after use.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="offset">Where the part starts.</param>
    * <param name="length">How long it is.</param>
    * <returns>A buffer that starts with the part.</returns>
    */
    internal static char[] Read(ITextSnapshot text, int offset, int length)
    {
        char[] buffer = ArrayPool<char>.Shared.Rent(Math.Max(length, 1));
        text.CopyTo(offset, buffer.AsSpan(0, length));
        return buffer;
    }

    /**
    * <summary>
    * Finds the last place in a span between two ASCII characters, which is always a grapheme
    * cluster boundary (buffers hold no carriage returns, the one exception).
    * </summary>
    * <param name="span">Part of a line.</param>
    * <returns>The index of the second character, or -1 when there is none.</returns>
    */
    private static int FindAsciiBoundary(ReadOnlySpan<char> span)
    {
        for (int index = span.Length - 1; index >= 1; index--)
        {
            if (span[index] < '\x80' && span[index - 1] < '\x80')
            {
                return index;
            }
        }

        return -1;
    }
}

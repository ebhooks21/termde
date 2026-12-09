/**
* TextChunk.cs
* Author: Eric Hooks, 2026
* Purpose: Storage for a text buffer's characters: arrays that pieces point into, each with
* the positions of its line breaks, so a piece knows its line breaks without scanning.
*/

namespace Termde.Core.Text;

/**
* <summary>
* Characters a piece table points into, with the positions of the line breaks ("\n") among
* them. Written characters never change, so pieces of old snapshots stay valid on any
* thread. A chunk is either sealed (text loaded or pasted, full from the start) or open for
* appending (typed text, added at its end until it is full). Only the buffer's owner thread
* appends; readers only read what pieces cover, which was written before the snapshot that
* holds the pieces was made.
* </summary>
*/
internal sealed class TextChunk
{
    /** <summary>The most characters a sealed chunk holds: loaded and pasted text is split into chunks of this size.</summary> */
    public const int MaxLength = 64 * 1024;

    /** <summary>How many characters a buffer's first chunk open for appending holds; each next one holds twice as many, up to <see cref="MaxAppendCapacity"/>.</summary> */
    public const int FirstAppendCapacity = 1024;

    /** <summary>The most characters a chunk open for appending holds.</summary> */
    public const int MaxAppendCapacity = 16 * 1024;

    /** <summary>The characters; only the first <see cref="_length"/> are written.</summary> */
    private readonly char[] _chars;

    /** <summary>The positions of the line breaks, ascending; only the first <see cref="_lineBreakCount"/> are written.</summary> */
    private readonly int[] _lineBreaks;

    /** <summary>How many characters are written.</summary> */
    private int _length;

    /** <summary>How many line breaks are written.</summary> */
    private int _lineBreakCount;

    /**
    * <summary>
    * Creates a chunk over arrays.
    * </summary>
    * <param name="chars">The characters.</param>
    * <param name="lineBreaks">The line break positions.</param>
    * <param name="length">How many characters are written.</param>
    * <param name="lineBreakCount">How many line breaks are written.</param>
    */
    private TextChunk(char[] chars, int[] lineBreaks, int length, int lineBreakCount)
    {
        _chars = chars;
        _lineBreaks = lineBreaks;
        _length = length;
        _lineBreakCount = lineBreakCount;
    }

    /** <summary>How many characters are written.</summary> */
    public int Length => _length;

    /** <summary>How many more characters fit.</summary> */
    public int Free => _chars.Length - _length;

    /**
    * <summary>
    * Creates a full chunk. The arrays become the chunk's own.
    * </summary>
    * <param name="chars">The characters, exactly as long as the text; line breaks are "\n".</param>
    * <param name="lineBreaks">The positions of the line breaks, ascending, exactly as many as there are.</param>
    * <returns>The chunk.</returns>
    */
    public static TextChunk Sealed(char[] chars, int[] lineBreaks)
    {
        return new TextChunk(chars, lineBreaks, chars.Length, lineBreaks.Length);
    }

    /**
    * <summary>
    * Creates an empty chunk to append typed text to. It never grows: when it is full, the
    * buffer starts another, so readers never see its arrays replaced.
    * </summary>
    * <param name="capacity">How many characters it holds; it has room for as many line breaks.</param>
    * <returns>The chunk.</returns>
    */
    public static TextChunk ForAppending(int capacity)
    {
        return new TextChunk(new char[capacity], new int[capacity], 0, 0);
    }

    /**
    * <summary>
    * Gets a written character.
    * </summary>
    * <param name="index">Its position.</param>
    * <returns>The character.</returns>
    */
    public char this[int index] => _chars[index];

    /**
    * <summary>
    * Gets written characters.
    * </summary>
    * <param name="start">Where they start.</param>
    * <param name="length">How many.</param>
    * <returns>The characters.</returns>
    */
    public ReadOnlySpan<char> GetSpan(int start, int length)
    {
        return _chars.AsSpan(start, length);
    }

    /**
    * <summary>
    * Gets written characters as memory, for readers that keep them.
    * </summary>
    * <param name="start">Where they start.</param>
    * <param name="length">How many.</param>
    * <returns>The characters.</returns>
    */
    public ReadOnlyMemory<char> GetMemory(int start, int length)
    {
        return _chars.AsMemory(start, length);
    }

    /**
    * <summary>
    * Gets the position of a line break.
    * </summary>
    * <param name="index">Which line break, counted from zero in the chunk.</param>
    * <returns>Its position in the chunk.</returns>
    */
    public int GetLineBreak(int index)
    {
        return _lineBreaks[index];
    }

    /**
    * <summary>
    * Finds the first line break at or after a position, among a run of the chunk's line
    * breaks (those of one piece).
    * </summary>
    * <param name="position">The position in the chunk.</param>
    * <param name="first">The index of the run's first line break.</param>
    * <param name="count">How many line breaks the run has.</param>
    * <returns>The index of the first line break of the run at or after the position, or
    * <c>first + count</c> when there is none.</returns>
    */
    public int FindLineBreak(int position, int first, int count)
    {
        // Binary search for the first break whose position is not less than the position
        int low = first;
        int high = first + count;
        while (low < high)
        {
            int middle = low + ((high - low) / 2);
            if (_lineBreaks[middle] < position)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    /**
    * <summary>
    * Appends text to a chunk open for appending.
    * </summary>
    * <param name="text">The text; line breaks are "\n". It must fit (<see cref="Free"/>).</param>
    * <returns>The piece that covers the text.</returns>
    */
    public Piece Append(ReadOnlySpan<char> text)
    {
        int start = _length;
        int firstLineBreak = _lineBreakCount;
        text.CopyTo(_chars.AsSpan(start));
        int position = start;
        ReadOnlySpan<char> rest = text;
        int index;
        while ((index = rest.IndexOf('\n')) >= 0)
        {
            position += index;
            _lineBreaks[_lineBreakCount++] = position;
            position++;
            rest = rest[(index + 1)..];
        }

        _length = start + text.Length;
        return new Piece(this, start, text.Length, firstLineBreak, _lineBreakCount - firstLineBreak);
    }
}

/**
* <summary>
* A run of characters in a chunk: the unit a piece table is made of. It knows which of the
* chunk's line breaks it holds, so it never scans its text for them.
* </summary>
* <param name="Chunk">Where the characters are.</param>
* <param name="Start">Where they start in the chunk.</param>
* <param name="Length">How many; never zero.</param>
* <param name="FirstLineBreak">The index, among the chunk's line breaks, of the first one at or after <paramref name="Start"/>.</param>
* <param name="LineBreakCount">How many line breaks the piece holds.</param>
*/
internal readonly record struct Piece(TextChunk Chunk, int Start, int Length, int FirstLineBreak, int LineBreakCount)
{
    /** <summary>Where the piece ends in the chunk.</summary> */
    public int End => Start + Length;

    /** <summary>The characters.</summary> */
    public ReadOnlySpan<char> Span => Chunk.GetSpan(Start, Length);

    /**
    * <summary>
    * Splits the piece in two.
    * </summary>
    * <param name="offset">Where, from the piece's start; more than zero and less than its length.</param>
    * <returns>The part before the offset and the part from it.</returns>
    */
    public (Piece Left, Piece Right) Split(int offset)
    {
        int split = Chunk.FindLineBreak(Start + offset, FirstLineBreak, LineBreakCount);
        int leftLineBreaks = split - FirstLineBreak;
        return (
            new Piece(Chunk, Start, offset, FirstLineBreak, leftLineBreaks),
            new Piece(Chunk, Start + offset, Length - offset, split, LineBreakCount - leftLineBreaks));
    }

    /**
    * <summary>
    * Counts the line breaks before an offset in the piece.
    * </summary>
    * <param name="offset">The offset from the piece's start, up to its length.</param>
    * <returns>How many of the piece's line breaks come before it.</returns>
    */
    public int CountLineBreaksBefore(int offset)
    {
        return Chunk.FindLineBreak(Start + offset, FirstLineBreak, LineBreakCount) - FirstLineBreak;
    }

    /**
    * <summary>
    * Gets the offset just after one of the piece's line breaks.
    * </summary>
    * <param name="index">Which line break, counted from zero in the piece.</param>
    * <returns>The offset from the piece's start.</returns>
    */
    public int OffsetAfterLineBreak(int index)
    {
        return Chunk.GetLineBreak(FirstLineBreak + index) - Start + 1;
    }

    /**
    * <summary>
    * Joins the piece with the piece that follows it in the same chunk.
    * </summary>
    * <param name="next">The next piece; it starts where this one ends.</param>
    * <returns>The joined piece.</returns>
    */
    public Piece Extend(Piece next)
    {
        return this with { Length = Length + next.Length, LineBreakCount = LineBreakCount + next.LineBreakCount };
    }
}

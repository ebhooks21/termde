/**
* TextLoader.cs
* Author: Eric Hooks, 2026
* Purpose: Turns text into the pieces of a piece table in one pass: every line ending
* ("\r\n", "\r", or "\n") becomes "\n", the line breaks are recorded as the characters are
* copied into chunks, and each kind of ending is counted so the buffer knows which one its
* file uses.
*/

using System.Buffers;
using Termde.Sdk.Text;

namespace Termde.Core.Text;

/**
* <summary>
* Builds sealed chunks from text given in any number of parts (as read from a file), so a
* line ending split between two parts is still one line break. Call <see cref="Append"/>
* for each part, then <see cref="Finish"/>.
* </summary>
*/
internal sealed class TextLoader
{
    /** <summary>The characters that end lines in files.</summary> */
    private static readonly SearchValues<char> LineEndingCharacters = SearchValues.Create("\r\n");

    /** <summary>The pieces of the sealed chunks so far.</summary> */
    private readonly List<Piece> _pieces = [];

    /** <summary>The size of the first chunk.</summary> */
    private readonly int _firstChunkSize;

    /** <summary>The line break positions of the chunk being filled; reused for every chunk.</summary> */
    private int[] _lineBreaks = [];

    /** <summary>The characters of the chunk being filled; empty until something is written.</summary> */
    private char[] _chars = [];

    /** <summary>How many characters the chunk being filled holds.</summary> */
    private int _length;

    /** <summary>How many line breaks the chunk being filled holds.</summary> */
    private int _lineBreakCount;

    /** <summary>The characters in the sealed chunks.</summary> */
    private long _sealedLength;

    /** <summary>Whether the last character appended was "\r", so a "\n" next is part of the same line ending.</summary> */
    private bool _afterCarriageReturn;

    /** <summary>How many "\n" endings were read.</summary> */
    public int LineFeeds { get; private set; }

    /** <summary>How many "\r\n" endings were read.</summary> */
    public int CarriageReturnLineFeeds { get; private set; }

    /** <summary>How many "\r" endings were read.</summary> */
    public int CarriageReturns { get; private set; }

    /**
    * <summary>
    * Creates a loader.
    * </summary>
    * <param name="lengthHint">The text's length when known, so short text gets a chunk of its own size.</param>
    */
    public TextLoader(int lengthHint = TextChunk.MaxLength)
    {
        _firstChunkSize = Math.Clamp(lengthHint, 1, TextChunk.MaxLength);
    }

    /** <summary>Whether more than one kind of line ending was read.</summary> */
    public bool MixedLineEndings => (LineFeeds > 0 ? 1 : 0) + (CarriageReturnLineFeeds > 0 ? 1 : 0) + (CarriageReturns > 0 ? 1 : 0) > 1;

    /**
    * <summary>
    * Changes every line ending in a text to "\n".
    * </summary>
    * <param name="text">The text.</param>
    * <returns>The text, or the same string when it has no "\r".</returns>
    */
    public static string NormalizeLineEndings(string text)
    {
        int first = text.IndexOf('\r', StringComparison.Ordinal);
        if (first < 0)
        {
            return text;
        }

        return string.Create(CountNormalized(text, first), (text, first), static (destination, state) =>
        {
            (string source, int start) = state;
            source.AsSpan(0, start).CopyTo(destination);
            int written = start;
            for (int index = start; index < source.Length; index++)
            {
                char character = source[index];
                if (character == '\r')
                {
                    destination[written++] = '\n';
                    if (index + 1 < source.Length && source[index + 1] == '\n')
                    {
                        index++;
                    }
                }
                else
                {
                    destination[written++] = character;
                }
            }
        });

        static int CountNormalized(string text, int first)
        {
            // Each "\r\n" becomes one character
            int length = text.Length;
            for (int index = first; index < text.Length - 1; index++)
            {
                if (text[index] == '\r' && text[index + 1] == '\n')
                {
                    length--;
                    index++;
                }
            }

            return length;
        }
    }

    /**
    * <summary>
    * The line ending most of the text's lines use.
    * </summary>
    * <param name="fallback">The ending when the text has no line breaks.</param>
    * <returns>The ending; a tie goes to "\n", then "\r\n".</returns>
    */
    public LineEnding GetLineEnding(LineEnding fallback)
    {
        if (LineFeeds == 0 && CarriageReturnLineFeeds == 0 && CarriageReturns == 0)
        {
            return fallback;
        }

        if (LineFeeds >= CarriageReturnLineFeeds && LineFeeds >= CarriageReturns)
        {
            return LineEnding.Lf;
        }

        return CarriageReturnLineFeeds >= CarriageReturns ? LineEnding.CrLf : LineEnding.Cr;
    }

    /**
    * <summary>
    * Adds the next part of the text.
    * </summary>
    * <param name="text">The part.</param>
    * <exception cref="InvalidOperationException">The text is longer than a buffer can hold (<see cref="int.MaxValue"/> characters).</exception>
    */
    public void Append(ReadOnlySpan<char> text)
    {
        while (!text.IsEmpty)
        {
            if (_afterCarriageReturn)
            {
                // "\r" was already written as a line break; a "\n" after it belongs to it
                _afterCarriageReturn = false;
                if (text[0] == '\n')
                {
                    CarriageReturns--;
                    CarriageReturnLineFeeds++;
                    text = text[1..];
                    continue;
                }
            }

            int index = text.IndexOfAny(LineEndingCharacters);
            WriteText(index < 0 ? text : text[..index]);
            if (index < 0)
            {
                return;
            }

            WriteLineBreak();
            if (text[index] == '\r')
            {
                CarriageReturns++;
                _afterCarriageReturn = true;
            }
            else
            {
                LineFeeds++;
            }

            text = text[(index + 1)..];
        }
    }

    /**
    * <summary>
    * Seals the last chunk and gives the pieces of the whole text.
    * </summary>
    * <returns>The pieces, one per chunk, in order; none for empty text.</returns>
    */
    public IReadOnlyList<Piece> Finish()
    {
        Seal();
        return _pieces;
    }

    /**
    * <summary>
    * Copies text without line endings into chunks.
    * </summary>
    * <param name="text">The text.</param>
    */
    private void WriteText(ReadOnlySpan<char> text)
    {
        while (!text.IsEmpty)
        {
            MakeRoom();
            int count = Math.Min(text.Length, _chars.Length - _length);
            text[..count].CopyTo(_chars.AsSpan(_length));
            _length += count;
            text = text[count..];
        }
    }

    /**
    * <summary>
    * Writes a line break and records its position.
    * </summary>
    */
    private void WriteLineBreak()
    {
        MakeRoom();
        _lineBreaks[_lineBreakCount++] = _length;
        _chars[_length++] = '\n';
    }

    /**
    * <summary>
    * Seals the chunk being filled when it is full, and starts a new one.
    * </summary>
    */
    private void MakeRoom()
    {
        if (_length < _chars.Length)
        {
            return;
        }

        Seal();
        int size = _pieces.Count == 0 ? _firstChunkSize : TextChunk.MaxLength;
        _chars = new char[size];
        if (_lineBreaks.Length < size)
        {
            _lineBreaks = new int[size];
        }
    }

    /**
    * <summary>
    * Turns the chunk being filled, unless it is empty, into a sealed chunk and its piece.
    * </summary>
    * <exception cref="InvalidOperationException">The text is longer than a buffer can hold.</exception>
    */
    private void Seal()
    {
        if (_length == 0)
        {
            return;
        }

        _sealedLength += _length;
        if (_sealedLength > int.MaxValue)
        {
            throw new InvalidOperationException($"The text is longer than {int.MaxValue:N0} characters, the most a buffer holds.");
        }

        // A chunk that is not full (the last one) gets an array of its own size
        char[] chars = _length == _chars.Length ? _chars : _chars.AsSpan(0, _length).ToArray();
        TextChunk chunk = TextChunk.Sealed(chars, _lineBreaks.AsSpan(0, _lineBreakCount).ToArray());
        _pieces.Add(new Piece(chunk, 0, chunk.Length, 0, _lineBreakCount));
        _chars = [];
        _length = 0;
        _lineBreakCount = 0;
    }
}

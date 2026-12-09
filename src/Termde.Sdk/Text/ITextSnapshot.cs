/**
* ITextSnapshot.cs
* Author: Eric Hooks, 2026
* Purpose: Read access to the text of a buffer as it was at one version. A snapshot never
* changes, so highlighting, language servers, search, and saving can read it on their own
* threads while the user keeps editing.
*/

namespace Termde.Sdk.Text;

/**
* <summary>
* The text of a buffer at one version. It never changes and is safe to read from any thread;
* taking one costs nothing, so code that works in the background keeps the snapshot it
* started with. Offsets and columns count UTF-16 code units; lines and columns count from
* zero. Line breaks are always "\n": the line ending of the buffer's file is applied only
* when the text is written out (<see cref="WriteTo"/>). The text has one line more than it
* has line breaks, so empty text has one empty line, and text ending in "\n" ends with an
* empty line.
* </summary>
*/
public interface ITextSnapshot
{
    /** <summary>The buffer's version this snapshot shows: zero when the buffer was created, one more after each edit.</summary> */
    long Version { get; }

    /** <summary>The length of the text in UTF-16 code units.</summary> */
    int Length { get; }

    /** <summary>The number of lines, at least one.</summary> */
    int LineCount { get; }

    /**
    * <summary>
    * Gets the character at an offset.
    * </summary>
    * <param name="offset">The offset, less than <see cref="Length"/>.</param>
    * <returns>The character.</returns>
    * <exception cref="ArgumentOutOfRangeException">The offset is outside the text.</exception>
    */
    char this[int offset] { get; }

    /**
    * <summary>
    * Gets the whole text.
    * </summary>
    * <returns>The text.</returns>
    */
    string GetText();

    /**
    * <summary>
    * Gets part of the text.
    * </summary>
    * <param name="offset">Where it starts.</param>
    * <param name="length">How many code units.</param>
    * <returns>The text.</returns>
    * <exception cref="ArgumentOutOfRangeException">The part is not inside the text.</exception>
    */
    string GetText(int offset, int length);

    /**
    * <summary>
    * Copies part of the text without making a string.
    * </summary>
    * <param name="offset">Where it starts.</param>
    * <param name="destination">Where to copy it; its length is how much is copied.</param>
    * <exception cref="ArgumentOutOfRangeException">The part is not inside the text.</exception>
    */
    void CopyTo(int offset, Span<char> destination);

    /**
    * <summary>
    * Gets part of the text as the pieces it is stored in, without copying, for code that
    * scans text (search, tokenizers).
    * </summary>
    * <param name="offset">Where it starts.</param>
    * <param name="length">How many code units.</param>
    * <returns>The pieces, in order, none empty.</returns>
    * <exception cref="ArgumentOutOfRangeException">The part is not inside the text.</exception>
    */
    IEnumerable<ReadOnlyMemory<char>> GetChunks(int offset, int length);

    /**
    * <summary>
    * Gets the offset where a line starts.
    * </summary>
    * <param name="line">The line.</param>
    * <returns>The offset.</returns>
    * <exception cref="ArgumentOutOfRangeException">There is no such line.</exception>
    */
    int GetLineStart(int line);

    /**
    * <summary>
    * Gets the length of a line, without its line break.
    * </summary>
    * <param name="line">The line.</param>
    * <returns>The length.</returns>
    * <exception cref="ArgumentOutOfRangeException">There is no such line.</exception>
    */
    int GetLineLength(int line);

    /**
    * <summary>
    * Gets the text of a line, without its line break.
    * </summary>
    * <param name="line">The line.</param>
    * <returns>The text.</returns>
    * <exception cref="ArgumentOutOfRangeException">There is no such line.</exception>
    */
    string GetLineText(int line);

    /**
    * <summary>
    * Converts an offset to a line and column.
    * </summary>
    * <param name="offset">The offset, up to <see cref="Length"/>.</param>
    * <returns>The position; an offset on a line break is the end of its line.</returns>
    * <exception cref="ArgumentOutOfRangeException">The offset is outside the text.</exception>
    */
    TextPosition GetPosition(int offset);

    /**
    * <summary>
    * Converts a line and column to an offset.
    * </summary>
    * <param name="position">The position; its column may be the line's length (its end), not more.</param>
    * <returns>The offset.</returns>
    * <exception cref="ArgumentOutOfRangeException">There is no such line, or the column is past its end.</exception>
    */
    int GetOffset(TextPosition position);

    /**
    * <summary>
    * Writes the text with a line ending in place of each "\n", as a file is saved.
    * </summary>
    * <param name="writer">Where to write.</param>
    * <param name="lineEnding">The line ending.</param>
    */
    void WriteTo(TextWriter writer, LineEnding lineEnding);
}

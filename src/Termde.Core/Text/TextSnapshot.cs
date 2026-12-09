/**
* TextSnapshot.cs
* Author: Eric Hooks, 2026
* Purpose: The text of a buffer at one version, read from the piece tree that version
* made. Nothing in it changes, so any thread may read it.
*/

using Termde.Sdk.Text;

namespace Termde.Core.Text;

/**
* <summary>
* The text of a <see cref="TextBuffer"/> at one version (see <see cref="ITextSnapshot"/>).
* Finding a character, a line, or a position is O(log n) in the number of pieces the text
* is stored in.
* </summary>
*/
public sealed class TextSnapshot : ITextSnapshot
{
    /**
    * <summary>
    * Creates a snapshot of a piece tree.
    * </summary>
    * <param name="root">The tree; null for empty text.</param>
    * <param name="version">The buffer's version.</param>
    */
    internal TextSnapshot(PieceNode? root, long version)
    {
        Root = root;
        Version = version;
    }

    /** <inheritdoc/> */
    public long Version { get; }

    /** <inheritdoc/> */
    public int Length => PieceTree.LengthOf(Root);

    /** <inheritdoc/> */
    public int LineCount => PieceTree.LineBreaksOf(Root) + 1;

    /** <summary>The piece tree.</summary> */
    internal PieceNode? Root { get; }

    /** <summary>How many pieces the text is stored in, for tests and diagnostics.</summary> */
    internal int PieceCount => Root?.PieceCount ?? 0;

    /** <inheritdoc/> */
    public char this[int offset]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(offset);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(offset, Length);
            return PieceTree.CharAt(Root!, offset);
        }
    }

    /** <inheritdoc/> */
    public string GetText()
    {
        return GetText(0, Length);
    }

    /** <inheritdoc/> */
    public string GetText(int offset, int length)
    {
        CheckRange(offset, length);
        if (length == 0)
        {
            return string.Empty;
        }

        return string.Create(length, (Root, offset), static (destination, state) => PieceTree.CopyTo(state.Root, state.offset, destination));
    }

    /** <inheritdoc/> */
    public void CopyTo(int offset, Span<char> destination)
    {
        CheckRange(offset, destination.Length);
        PieceTree.CopyTo(Root, offset, destination);
    }

    /** <inheritdoc/> */
    public IEnumerable<ReadOnlyMemory<char>> GetChunks(int offset, int length)
    {
        // Checked here, when called, rather than when the list is first read
        CheckRange(offset, length);
        return PieceTree.GetChunks(Root, offset, length);
    }

    /** <inheritdoc/> */
    public int GetLineStart(int line)
    {
        CheckLine(line);
        return PieceTree.LineStart(Root, line);
    }

    /** <inheritdoc/> */
    public int GetLineLength(int line)
    {
        CheckLine(line);
        return LineEnd(line) - PieceTree.LineStart(Root, line);
    }

    /** <inheritdoc/> */
    public string GetLineText(int line)
    {
        CheckLine(line);
        int start = PieceTree.LineStart(Root, line);
        return GetText(start, LineEnd(line) - start);
    }

    /** <inheritdoc/> */
    public TextPosition GetPosition(int offset)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(offset, Length);
        int line = PieceTree.CountLineBreaksBefore(Root, offset);
        return new TextPosition(line, offset - PieceTree.LineStart(Root, line));
    }

    /** <inheritdoc/> */
    public int GetOffset(TextPosition position)
    {
        CheckLine(position.Line);
        int start = PieceTree.LineStart(Root, position.Line);
        ArgumentOutOfRangeException.ThrowIfNegative(position.Column, nameof(position));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(position.Column, LineEnd(position.Line) - start, nameof(position));
        return start + position.Column;
    }

    /** <inheritdoc/> */
    public void WriteTo(TextWriter writer, LineEnding lineEnding)
    {
        ArgumentNullException.ThrowIfNull(writer);
        string ending = lineEnding.ToText();
        foreach (ReadOnlyMemory<char> chunk in PieceTree.GetChunks(Root, 0, Length))
        {
            if (lineEnding == LineEnding.Lf)
            {
                writer.Write(chunk.Span);
                continue;
            }

            // Each "\n" becomes the line ending
            ReadOnlySpan<char> rest = chunk.Span;
            int index;
            while ((index = rest.IndexOf('\n')) >= 0)
            {
                writer.Write(rest[..index]);
                writer.Write(ending);
                rest = rest[(index + 1)..];
            }

            writer.Write(rest);
        }
    }

    /**
    * <summary>
    * Describes the snapshot without its text, which may be large.
    * </summary>
    * <returns>The version, length, and line count.</returns>
    */
    public override string ToString()
    {
        return $"Version {Version}: {Length} characters, {LineCount} lines";
    }

    /**
    * <summary>
    * Gets the offset where a line ends, before its line break.
    * </summary>
    * <param name="line">The line, which exists.</param>
    * <returns>The offset.</returns>
    */
    private int LineEnd(int line)
    {
        return line + 1 < LineCount ? PieceTree.LineStart(Root, line + 1) - 1 : Length;
    }

    /**
    * <summary>
    * Checks that a line exists.
    * </summary>
    * <param name="line">The line.</param>
    * <exception cref="ArgumentOutOfRangeException">It does not.</exception>
    */
    private void CheckLine(int line)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(line);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(line, LineCount);
    }

    /**
    * <summary>
    * Checks that a part of the text is inside it.
    * </summary>
    * <param name="offset">Where the part starts.</param>
    * <param name="length">Its length.</param>
    * <exception cref="ArgumentOutOfRangeException">It is not.</exception>
    */
    private void CheckRange(int offset, int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(offset, Length - length);
    }
}

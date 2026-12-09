/**
* TextPosition.cs
* Author: Eric Hooks, 2026
* Purpose: Positions and ranges in text as lines and columns, the way editors, the status
* bar, and language servers name them.
*/

namespace Termde.Sdk.Text;

/**
* <summary>
* A position in text: a line and a column in it, both counted from zero. The column counts
* UTF-16 code units (.NET chars) from the start of the line, as language servers do by
* default; screen cells are another matter (tabs, wide characters), mapped by the core. The
* status bar shows both numbers from one.
* </summary>
* <param name="Line">The line, from zero.</param>
* <param name="Column">The column, from zero, in UTF-16 code units.</param>
*/
public readonly record struct TextPosition(int Line, int Column) : IComparable<TextPosition>
{
    /** <summary>The start of the text.</summary> */
    public static TextPosition Zero { get; }

    /**
    * <summary>
    * Compares positions: by line, then by column.
    * </summary>
    * <param name="other">The other position.</param>
    * <returns>Less than zero when this position comes first, zero when equal, more than zero when after.</returns>
    */
    public int CompareTo(TextPosition other)
    {
        return Line != other.Line ? Line.CompareTo(other.Line) : Column.CompareTo(other.Column);
    }

    /**
    * <summary>
    * Whether a position comes before another.
    * </summary>
    * <param name="left">The first position.</param>
    * <param name="right">The second position.</param>
    * <returns>True when the first comes before the second.</returns>
    */
    public static bool operator <(TextPosition left, TextPosition right)
    {
        return left.CompareTo(right) < 0;
    }

    /**
    * <summary>
    * Whether a position comes after another.
    * </summary>
    * <param name="left">The first position.</param>
    * <param name="right">The second position.</param>
    * <returns>True when the first comes after the second.</returns>
    */
    public static bool operator >(TextPosition left, TextPosition right)
    {
        return left.CompareTo(right) > 0;
    }

    /**
    * <summary>
    * Whether a position comes before another or is the same.
    * </summary>
    * <param name="left">The first position.</param>
    * <param name="right">The second position.</param>
    * <returns>True when the first does not come after the second.</returns>
    */
    public static bool operator <=(TextPosition left, TextPosition right)
    {
        return left.CompareTo(right) <= 0;
    }

    /**
    * <summary>
    * Whether a position comes after another or is the same.
    * </summary>
    * <param name="left">The first position.</param>
    * <param name="right">The second position.</param>
    * <returns>True when the first does not come before the second.</returns>
    */
    public static bool operator >=(TextPosition left, TextPosition right)
    {
        return left.CompareTo(right) >= 0;
    }

    /**
    * <summary>
    * The position as "line:column", counted from zero, for logs and test messages.
    * </summary>
    * <returns>The text.</returns>
    */
    public override string ToString()
    {
        return $"{Line}:{Column}";
    }
}

/**
* <summary>
* The text between two positions: from <paramref name="Start"/> up to, not including,
* <paramref name="End"/>.
* </summary>
* <param name="Start">Where the range starts.</param>
* <param name="End">Where it ends; never before the start.</param>
*/
public readonly record struct TextRange(TextPosition Start, TextPosition End)
{
    /** <summary>Whether the range holds no text.</summary> */
    public bool IsEmpty => Start == End;

    /**
    * <summary>
    * The range as "start-end", for logs and test messages.
    * </summary>
    * <returns>The text.</returns>
    */
    public override string ToString()
    {
        return $"{Start}-{End}";
    }
}

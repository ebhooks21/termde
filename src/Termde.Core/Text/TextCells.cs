/**
* TextCells.cs
* Author: Eric Hooks, 2026
* Purpose: Maps the columns of a line (UTF-16 code units) to terminal cells and back,
* grapheme cluster by grapheme cluster: tabs reach the next tab stop, East Asian wide
* characters and emoji take two cells, combining marks and joiners take none, and control
* characters take the cells of the notation they are shown in (caret or hexadecimal).
*/

using System.Globalization;
using Wcwidth;

namespace Termde.Core.Text;

/**
* <summary>
* What a grapheme cluster on screen is.
* </summary>
*/
public enum CellClusterKind
{
    /** <summary>Text, drawn as itself.</summary> */
    Text,

    /** <summary>A tab, which reaches the next tab stop.</summary> */
    Tab,

    /** <summary>A control character, shown in caret (^A) or hexadecimal (&lt;85&gt;) notation.</summary> */
    Control,
}

/**
* <summary>
* One grapheme cluster of a line: what the user sees as one character, such as "e" with an
* accent, or an emoji made of several joined ones.
* </summary>
* <param name="Column">Where it starts in the line, in UTF-16 code units.</param>
* <param name="Length">How many code units it has.</param>
* <param name="Cell">The first cell it takes, counted from zero.</param>
* <param name="Width">How many cells it takes; zero for characters that do not show on their own.</param>
* <param name="Kind">What it is.</param>
*/
public readonly record struct CellCluster(int Column, int Length, int Cell, int Width, CellClusterKind Kind);

/**
* <summary>
* Maps columns to terminal cells and back. Widths come from the Wcwidth library at the
* version Spectre.Tui uses, and clusters from .NET's grapheme segmentation (Unicode
* UAX #29) as Spectre.Tui splits them, so the cells counted here are the cells the
* renderer draws.
* </summary>
*/
public static class TextCells
{
    /**
    * <summary>
    * Lists the grapheme clusters of a line with their cells.
    * </summary>
    * <param name="line">The line, without its line break.</param>
    * <param name="tabSize">The cells between tab stops, at least one.</param>
    * <returns>The clusters, in order.</returns>
    * <exception cref="ArgumentOutOfRangeException">The tab size is less than one.</exception>
    */
    public static CellClusterEnumerator Enumerate(ReadOnlySpan<char> line, int tabSize)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(tabSize, 1);
        return new CellClusterEnumerator(line, tabSize);
    }

    /**
    * <summary>
    * Gets the cell a column is drawn at: the first cell of its grapheme cluster, also when
    * the column is inside the cluster.
    * </summary>
    * <param name="line">The line, without its line break.</param>
    * <param name="column">The column, up to the line's length (its end).</param>
    * <param name="tabSize">The cells between tab stops.</param>
    * <returns>The cell.</returns>
    * <exception cref="ArgumentOutOfRangeException">The column is outside the line, or the tab size is less than one.</exception>
    */
    public static int GetCell(ReadOnlySpan<char> line, int column, int tabSize)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(column, line.Length);
        int end = 0;
        foreach (CellCluster cluster in Enumerate(line, tabSize))
        {
            if (column < cluster.Column + cluster.Length)
            {
                return cluster.Cell;
            }

            end = cluster.Cell + cluster.Width;
        }

        return end;
    }

    /**
    * <summary>
    * Gets the column at a cell: the start of the grapheme cluster drawn over it, such as
    * the wide character or tab whose second cell it is. Clusters that take no cells are
    * never at a cell.
    * </summary>
    * <param name="line">The line, without its line break.</param>
    * <param name="cell">The cell, from zero.</param>
    * <param name="tabSize">The cells between tab stops.</param>
    * <returns>The column; the line's length for a cell past its end.</returns>
    * <exception cref="ArgumentOutOfRangeException">The cell is negative, or the tab size is less than one.</exception>
    */
    public static int GetColumn(ReadOnlySpan<char> line, int cell, int tabSize)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(cell);
        foreach (CellCluster cluster in Enumerate(line, tabSize))
        {
            if (cell < cluster.Cell + cluster.Width)
            {
                return cluster.Column;
            }
        }

        return line.Length;
    }

    /**
    * <summary>
    * Gets how many cells a line takes.
    * </summary>
    * <param name="line">The line, without its line break.</param>
    * <param name="tabSize">The cells between tab stops.</param>
    * <returns>The cells.</returns>
    * <exception cref="ArgumentOutOfRangeException">The tab size is less than one.</exception>
    */
    public static int GetLineWidth(ReadOnlySpan<char> line, int tabSize)
    {
        return GetCell(line, line.Length, tabSize);
    }

    /**
    * <summary>
    * Gets how many cells a grapheme cluster of text takes, as the renderer draws it.
    * </summary>
    * <param name="cluster">The cluster: one character, or a character with what combines with it.</param>
    * <returns>0, 1, or 2 for most clusters; more for a few emoji sequences.</returns>
    */
    public static int MeasureCluster(ReadOnlySpan<char> cluster)
    {
        if (cluster.Length == 1)
        {
            char character = cluster[0];
            return character is >= ' ' and < '\x7f' ? 1 : Math.Max(0, UnicodeCalculator.GetWidth(character));
        }

        // As the renderer measures it: the cluster as a string, so joined emoji count once
        return Math.Max(0, UnicodeCalculator.GetWidth(cluster.ToString()));
    }

    /**
    * <summary>
    * Gets how a control character is shown: "^@" to "^_" and "^?" for the C0 controls and
    * Delete, as Vim shows them, and "&lt;80&gt;" to "&lt;9f&gt;" for the C1 controls.
    * </summary>
    * <param name="character">The control character.</param>
    * <returns>The notation, whose length is its width in cells.</returns>
    * <exception cref="ArgumentOutOfRangeException">The character is not a control character.</exception>
    */
    public static string GetControlNotation(char character)
    {
        if (character < ' ' || character == '\x7f')
        {
            return $"^{(char)(character ^ 0x40)}";
        }

        if (character is >= '\x80' and < '\xa0')
        {
            return $"<{(int)character:x2}>";
        }

        throw new ArgumentOutOfRangeException(nameof(character), character, "Not a control character.");
    }

    /**
    * <summary>
    * Whether a character is a control character other than tab: C0, Delete, or C1.
    * </summary>
    * <param name="character">The character.</param>
    * <returns>True for a control character.</returns>
    */
    internal static bool IsControl(char character)
    {
        return (character < ' ' && character != '\t') || character is >= '\x7f' and < '\xa0';
    }
}

/**
* <summary>
* Lists the grapheme clusters of a line with their cells, without allocating (see
* <see cref="TextCells.Enumerate"/>).
* </summary>
*/
public ref struct CellClusterEnumerator
{
    /** <summary>The line.</summary> */
    private readonly ReadOnlySpan<char> _line;

    /** <summary>The cells between tab stops.</summary> */
    private readonly int _tabSize;

    /** <summary>Where the next cluster starts.</summary> */
    private int _column;

    /** <summary>The cell the next cluster starts at.</summary> */
    private int _cell;

    /**
    * <summary>
    * Creates the enumerator.
    * </summary>
    * <param name="line">The line.</param>
    * <param name="tabSize">The cells between tab stops, at least one.</param>
    */
    internal CellClusterEnumerator(ReadOnlySpan<char> line, int tabSize)
    {
        _line = line;
        _tabSize = tabSize;
    }

    /** <summary>The current cluster.</summary> */
    public CellCluster Current { get; private set; }

    /**
    * <summary>
    * Lets the enumerator be used in a foreach statement.
    * </summary>
    * <returns>The enumerator.</returns>
    */
    public readonly CellClusterEnumerator GetEnumerator()
    {
        return this;
    }

    /**
    * <summary>
    * Moves to the next cluster.
    * </summary>
    * <returns>False at the end of the line.</returns>
    */
    public bool MoveNext()
    {
        if (_column >= _line.Length)
        {
            return false;
        }

        ReadOnlySpan<char> rest = _line[_column..];
        char first = rest[0];

        // An ASCII character followed by another (or by nothing) is a cluster of its own
        int length = first < '\x80' && (rest.Length == 1 || rest[1] < '\x80') ? 1 : StringInfo.GetNextTextElementLength(rest);
        (int width, CellClusterKind kind) = first switch
        {
            '\t' => (_tabSize - (_cell % _tabSize), CellClusterKind.Tab),
            _ when length == 1 && TextCells.IsControl(first) => (TextCells.GetControlNotation(first).Length, CellClusterKind.Control),
            _ => (TextCells.MeasureCluster(rest[..length]), CellClusterKind.Text),
        };

        Current = new CellCluster(_column, length, _cell, width, kind);
        _column += length;
        _cell += width;
        return true;
    }
}

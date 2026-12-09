/**
* TextCellsTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for mapping columns to terminal cells: plain text, tabs, wide characters,
* combining marks, joined emoji, zero-width characters, control characters, and columns or
* cells inside a cluster.
*/

using Termde.Core.Text;

namespace Termde.Core.Tests.Text;

/**
* <summary>
* Tests for <see cref="TextCells"/>.
* </summary>
*/
public sealed class TextCellsTests
{
    /**
    * <summary>
    * Each kind of cluster takes its width: one per ASCII character, two per wide character
    * and emoji, none for joiners alone, the rest of the tab stop for a tab, and the length
    * of its notation for a control character.
    * </summary>
    * <param name="line">The line.</param>
    * <param name="expected">The clusters as "text:cell+width", joined by spaces.</param>
    */
    [Theory]
    [InlineData("ab", "a:0+1 b:1+1")]
    [InlineData("a\tb", "a:0+1 \t:1+3 b:4+1")]
    [InlineData("abcd\tx", "a:0+1 b:1+1 c:2+1 d:3+1 \t:4+4 x:8+1")]
    [InlineData("日本", "日:0+2 本:2+2")]
    [InlineData("éx", "é:0+1 x:1+1")]
    [InlineData("👨‍👩‍👧!", "👨‍👩‍👧:0+2 !:2+1")]
    [InlineData("❤️", "❤️:0+2")]
    [InlineData("a​b", "a:0+1 ​:1+0 b:1+1")]
    [InlineData("\u0001\u007f\u0085", "\u0001:0+2 \u007f:2+2 \u0085:4+4")]
    [InlineData("Ａ한", "Ａ:0+2 한:2+2")]
    public void ClustersTakeTheirWidths(string line, string expected)
    {
        List<string> clusters = [];
        foreach (CellCluster cluster in TextCells.Enumerate(line, 4))
        {
            clusters.Add($"{line.Substring(cluster.Column, cluster.Length)}:{cluster.Cell}+{cluster.Width}");
        }

        Assert.Equal(expected, string.Join(' ', clusters));
    }

    /**
    * <summary>
    * Tabs reach the next stop for each tab size.
    * </summary>
    * <param name="tabSize">The tab size.</param>
    * <param name="expected">The cell of "x" after "ab" and a tab.</param>
    */
    [Theory]
    [InlineData(1, 3)]
    [InlineData(2, 4)]
    [InlineData(4, 4)]
    [InlineData(8, 8)]
    public void TabsReachTheNextStop(int tabSize, int expected)
    {
        Assert.Equal(expected, TextCells.GetCell("ab\tx", 3, tabSize));
    }

    /**
    * <summary>
    * Columns map to cells, a column inside a cluster to the cluster's cell, and the end of
    * the line to its width.
    * </summary>
    */
    [Fact]
    public void ColumnsMapToCells()
    {
        const string line = "a日é\tz";

        Assert.Equal([0, 1, 3, 3, 4, 8, 9], Enumerable.Range(0, line.Length + 1).Select(column => TextCells.GetCell(line, column, 4)));
        Assert.Equal(9, TextCells.GetLineWidth(line, 4));
        Assert.Equal(0, TextCells.GetLineWidth("", 4));
    }

    /**
    * <summary>
    * Cells map to columns, a cell inside a wide character or tab to its column, and a cell
    * past the end to the line's length.
    * </summary>
    */
    [Fact]
    public void CellsMapToColumns()
    {
        const string line = "a日é\tz";

        Assert.Equal([0, 1, 1, 2, 4, 4, 4, 4, 5, 6, 6], Enumerable.Range(0, 11).Select(cell => TextCells.GetColumn(line, cell, 4)));
    }

    /**
    * <summary>
    * Control characters are shown in caret or hexadecimal notation; other characters have none.
    * </summary>
    */
    [Fact]
    public void ControlCharactersHaveANotation()
    {
        Assert.Equal("^@", TextCells.GetControlNotation('\0'));
        Assert.Equal("^[", TextCells.GetControlNotation('\e'));
        Assert.Equal("^?", TextCells.GetControlNotation('\x7f'));
        Assert.Equal("<9b>", TextCells.GetControlNotation('\x9b'));
        Assert.Throws<ArgumentOutOfRangeException>(() => TextCells.GetControlNotation('a'));
    }

    /**
    * <summary>
    * Columns outside the line, negative cells, and tab sizes below one are refused.
    * </summary>
    */
    [Fact]
    public void ArgumentsOutsideTheLineAreRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => TextCells.GetCell("ab", 3, 4));
        Assert.Throws<ArgumentOutOfRangeException>(() => TextCells.GetCell("ab", -1, 4));
        Assert.Throws<ArgumentOutOfRangeException>(() => TextCells.GetColumn("ab", -1, 4));
        Assert.Throws<ArgumentOutOfRangeException>(() => TextCells.GetCell("ab", 0, 0));
    }
}

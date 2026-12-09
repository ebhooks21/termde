/**
* SelectionSpansTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the text selections cover: character selections exclusive and
* inclusive, whole lines, and blocks over tabs, wide characters, short lines, and to each
* line's end.
*/

using Termde.Core.Text;
using Termde.Sdk.Text;

namespace Termde.Core.Tests.Text;

/**
* <summary>
* Tests for <see cref="SelectionSpans"/>.
* </summary>
*/
public sealed class SelectionSpansTests
{
    /** <summary>Three lines for character and line selections.</summary> */
    private static readonly TextSnapshot Words = TextBuffer.FromText("one\ntwo\nthree").Current;

    /**
    * <summary>
    * Four lines for blocks, with a tab size of four: plain text, a short line, a tab (cells
    * 1 to 3), and wide characters (two cells each).
    * </summary>
    */
    private static readonly TextSnapshot Block = TextBuffer.FromText("abcdefgh\nab\na\tbcdef\n日本語xyz").Current;

    /**
    * <summary>
    * A character selection covers the text between its ends; inclusive, the character after
    * its last end too, which is the line break at a line's end and nothing at the text's end.
    * </summary>
    * <param name="anchor">The selection's anchor.</param>
    * <param name="active">Its cursor.</param>
    * <param name="inclusive">Whether it is inclusive.</param>
    * <param name="start">Where the span starts.</param>
    * <param name="end">Where it ends.</param>
    */
    [Theory]
    [InlineData(1, 6, false, 1, 6)]
    [InlineData(6, 1, false, 1, 6)]
    [InlineData(5, 5, false, 5, 5)]
    [InlineData(1, 6, true, 1, 7)]
    [InlineData(6, 1, true, 1, 7)]
    [InlineData(5, 5, true, 5, 6)]
    [InlineData(1, 3, true, 1, 4)]
    [InlineData(10, 13, true, 10, 13)]
    public void CharacterSelectionsCoverTheTextBetweenTheirEnds(int anchor, int active, bool inclusive, int start, int end)
    {
        Assert.Equal(TextSpan.FromBounds(start, end), SelectionSpans.GetSpan(Words, new Selection(anchor, active), inclusive));
    }

    /**
    * <summary>
    * An inclusive selection covers the whole cluster under the cursor.
    * </summary>
    */
    [Fact]
    public void InclusiveSelectionsCoverWholeClusters()
    {
        TextSnapshot snapshot = TextBuffer.FromText("a\U0001F44D\U0001F3FDb").Current;

        Assert.Equal(new TextSpan(0, 5), SelectionSpans.GetSpan(snapshot, new Selection(0, 1), inclusive: true));
    }

    /**
    * <summary>
    * A line selection covers its lines whole, with their line breaks.
    * </summary>
    * <param name="anchor">The selection's anchor.</param>
    * <param name="active">Its cursor.</param>
    * <param name="start">Where the span starts.</param>
    * <param name="end">Where it ends.</param>
    */
    [Theory]
    [InlineData(5, 5, 4, 8)]
    [InlineData(1, 5, 0, 8)]
    [InlineData(10, 5, 4, 13)]
    [InlineData(1, 9, 0, 13)]
    [InlineData(3, 3, 0, 4)]
    public void LineSelectionsCoverWholeLines(int anchor, int active, int start, int end)
    {
        Selection selection = new(anchor, active, SelectionKind.Line);

        Assert.Equal(TextSpan.FromBounds(start, end), SelectionSpans.GetSpan(Words, selection, inclusive: false));
        Assert.Equal(TextSpan.FromBounds(start, end), SelectionSpans.GetSpan(Words, selection, inclusive: true));
    }

    /**
    * <summary>
    * A block covers the cells between its ends on each line, and the tabs and wide
    * characters its edges cut through whole; a line too short for it has an empty span at its
    * end.
    * </summary>
    */
    [Fact]
    public void BlocksCoverCellsOnEachLine()
    {
        Selection selection = new(2, 23, SelectionKind.Block);

        Assert.Equal(new BlockRange(0, 3, 2, 6), SelectionSpans.GetBlock(Block, selection, inclusive: false, 4));
        Assert.Equal(Spans((2, 6), (11, 11), (13, 16), (21, 23)), SelectionSpans.GetSpans(Block, selection, inclusive: false, 4));
        Assert.Equal(new BlockRange(0, 3, 2, 7), SelectionSpans.GetBlock(Block, selection, inclusive: true, 4));
        Assert.Equal(Spans((2, 7), (11, 11), (13, 17), (21, 24)), SelectionSpans.GetSpans(Block, selection, inclusive: true, 4));
    }

    /**
    * <summary>
    * A block's corners may face any way: the cursor above and left of the anchor covers the
    * same text.
    * </summary>
    */
    [Fact]
    public void BlocksCoverTheSameTextFacingAnyWay()
    {
        Assert.Equal(
            SelectionSpans.GetSpans(Block, new Selection(2, 23, SelectionKind.Block), inclusive: true, 4),
            SelectionSpans.GetSpans(Block, new Selection(23, 2, SelectionKind.Block), inclusive: true, 4));
    }

    /**
    * <summary>
    * A block whose edge cuts through a wide character covers it whole.
    * </summary>
    */
    [Fact]
    public void BlocksCoverWideCharactersTheyCut()
    {
        Selection selection = new(3, 23, SelectionKind.Block);

        Assert.Equal(new BlockRange(0, 3, 3, 6), SelectionSpans.GetBlock(Block, selection, inclusive: false, 4));
        Assert.Equal(Spans((3, 6), (11, 11), (13, 16), (21, 23)), SelectionSpans.GetSpans(Block, selection, inclusive: false, 4));
    }

    /**
    * <summary>
    * A block whose cursor aims at each line's end covers every line to its end.
    * </summary>
    */
    [Fact]
    public void BlocksReachLineEnds()
    {
        Selection selection = new(2, 26, SelectionKind.Block, Selection.EndOfLine);

        BlockRange block = SelectionSpans.GetBlock(Block, selection, inclusive: true, 4);

        Assert.True(block.ToLineEnds);
        Assert.Equal(Spans((2, 8), (11, 11), (13, 19), (21, 26)), SelectionSpans.GetSpans(Block, selection, inclusive: true, 4));
    }

    /**
    * <summary>
    * An exclusive block with both ends at the same cell covers nothing, at that cell on each line.
    * </summary>
    */
    [Fact]
    public void EmptyBlocksSitAtTheirCell()
    {
        Assert.Equal(Spans((2, 2), (11, 11)), SelectionSpans.GetSpans(Block, new Selection(2, 11, SelectionKind.Block), inclusive: false, 4));
    }

    /**
    * <summary>
    * Character and line selections cover one span.
    * </summary>
    */
    [Fact]
    public void OtherSelectionsCoverOneSpan()
    {
        Assert.Equal(Spans((1, 6)), SelectionSpans.GetSpans(Words, new Selection(1, 6), inclusive: false, 4));
        Assert.Equal(Spans((4, 8)), SelectionSpans.GetSpans(Words, new Selection(5, 5, SelectionKind.Line), inclusive: false, 4));
    }

    /**
    * <summary>
    * Spans are only found for selections in the text and lines in the block, and a block
    * selection has no single span.
    * </summary>
    */
    [Fact]
    public void SpansCheckTheirArguments()
    {
        Assert.Throws<ArgumentException>(() => SelectionSpans.GetSpan(Words, new Selection(1, 6, SelectionKind.Block), inclusive: false));
        Assert.Throws<ArgumentOutOfRangeException>(() => SelectionSpans.GetSpan(Words, new Selection(1, 60), inclusive: false));
        Assert.Throws<ArgumentOutOfRangeException>(() => SelectionSpans.GetSpans(Words, new Selection(-1, 6, SelectionKind.Block), inclusive: false, 4));
        Assert.Throws<ArgumentOutOfRangeException>(() => SelectionSpans.GetBlock(Words, new Selection(1, 6), inclusive: false, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => SelectionSpans.GetBlockSpan(Block, new BlockRange(1, 2, 0, 4), 0, 4));
        Assert.Throws<ArgumentOutOfRangeException>(() => SelectionSpans.GetBlockSpan(Block, new BlockRange(1, 2, 0, 4), 3, 4));
    }

    /**
    * <summary>
    * Makes spans from their bounds.
    * </summary>
    * <param name="bounds">Each span's start and end.</param>
    * <returns>The spans.</returns>
    */
    private static TextSpan[] Spans(params (int Start, int End)[] bounds)
    {
        return [.. bounds.Select(span => TextSpan.FromBounds(span.Start, span.End))];
    }
}

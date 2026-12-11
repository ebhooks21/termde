/**
* WordMotionsTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for standard editing's words: where moving back and on by a word stops (runs
* of word characters and of symbols, spaces passed over, line breaks, letters of any script,
* combining marks, underscores and digits, emoji), and the word a double click selects.
*/

using Termde.Core.Text;

namespace Termde.Core.Tests.Text;

/**
* <summary>
* Tests for <see cref="WordMotions"/>.
* </summary>
*/
public sealed class WordMotionsTests
{
    /** <summary>A thumbs up with a skin tone: one cluster of four code units.</summary> */
    private const string ThumbsUp = "\U0001F44D\U0001F3FD";

    /**
    * <summary>
    * Texts, where moving on by a word stops from the start, and where moving back stops
    * from the end.
    * </summary>
    */
    public static TheoryData<string, int[], int[]> Stops => new()
    {
        { "foo bar", [3, 7], [4, 0] },
        { "a->b c", [1, 3, 4, 6], [5, 3, 1, 0] },
        { "  foo\n  bar  \n\nbaz", [5, 6, 11, 13, 14, 15, 18], [15, 14, 13, 8, 6, 5, 2, 0] },
        { "日本語 café x_1", [3, 9, 13], [10, 4, 0] },
        { "a " + ThumbsUp + ThumbsUp + " b", [1, 10, 12], [11, 2, 0] },
        { "   ", [3], [0] },
        { string.Empty, [], [] },
    };

    /**
    * <summary>
    * Moving on by a word passes over spaces, then stops at the end of the word after them;
    * a line break is a stop of its own.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="right">Where moving on stops, from the start.</param>
    * <param name="left">Where moving back stops, from the end (not used here).</param>
    */
    [Theory]
    [MemberData(nameof(Stops))]
    public void MovingOnStopsAtWordEnds(string text, int[] right, int[] left)
    {
        Assert.NotNull(left);
        TextSnapshot snapshot = TextBuffer.FromText(text).Current;
        List<int> stops = [];
        for (int offset = 0; offset < snapshot.Length;)
        {
            offset = WordMotions.NextWordEnd(snapshot, offset);
            stops.Add(offset);
        }

        Assert.Equal(right, stops);
        Assert.Equal(snapshot.Length, WordMotions.NextWordEnd(snapshot, snapshot.Length));
    }

    /**
    * <summary>
    * Moving back by a word passes over spaces, then stops at the start of the word before
    * them; a line's start is a stop of its own.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="right">Where moving on stops, from the start (not used here).</param>
    * <param name="left">Where moving back stops, from the end.</param>
    */
    [Theory]
    [MemberData(nameof(Stops))]
    public void MovingBackStopsAtWordStarts(string text, int[] right, int[] left)
    {
        Assert.NotNull(right);
        TextSnapshot snapshot = TextBuffer.FromText(text).Current;
        List<int> stops = [];
        for (int offset = snapshot.Length; offset > 0;)
        {
            offset = WordMotions.PreviousWordStart(snapshot, offset);
            stops.Add(offset);
        }

        Assert.Equal(left, stops);
        Assert.Equal(0, WordMotions.PreviousWordStart(snapshot, 0));
    }

    /**
    * <summary>
    * The word at an offset is the run of its class there: word characters, symbols, or
    * spaces; at a line's end, the run before it; on an empty line, nothing.
    * </summary>
    * <param name="offset">The offset.</param>
    * <param name="start">The word's start.</param>
    * <param name="end">The word's end.</param>
    */
    [Theory]
    [InlineData(0, 0, 3)]
    [InlineData(1, 0, 3)]
    [InlineData(3, 3, 5)]
    [InlineData(5, 5, 8)]
    [InlineData(8, 8, 9)]
    [InlineData(12, 9, 12)]
    [InlineData(13, 13, 13)]
    [InlineData(14, 14, 15)]
    [InlineData(15, 14, 15)]
    public void TheWordAtAnOffsetIsItsRun(int offset, int start, int end)
    {
        TextSnapshot snapshot = TextBuffer.FromText("foo  bar.baz\n\nx").Current;

        Assert.Equal((start, end), WordMotions.WordAt(snapshot, offset));
    }

    /**
    * <summary>
    * The word at an offset in an empty text is nothing, and offsets outside the text are
    * refused.
    * </summary>
    */
    [Fact]
    public void OffsetsAreChecked()
    {
        TextSnapshot empty = TextBuffer.FromText(string.Empty).Current;
        TextSnapshot text = TextBuffer.FromText("ab").Current;

        Assert.Equal((0, 0), WordMotions.WordAt(empty, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => WordMotions.PreviousWordStart(text, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => WordMotions.NextWordEnd(text, 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => WordMotions.WordAt(text, 3));
    }
}

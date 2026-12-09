/**
* TextMotionsTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for cursor moves: one grapheme cluster at a time in both directions (with
* combining marks, emoji sequences, flags, and clusters longer than the first window read),
* line starts, ends, and first non-blank characters, and moves up and down toward a cell.
*/

using Termde.Core.Text;
using Termde.Sdk.Text;

namespace Termde.Core.Tests.Text;

/**
* <summary>
* Tests for <see cref="TextMotions"/>.
* </summary>
*/
public sealed class TextMotionsTests
{
    /** <summary>A French flag: two regional indicator symbols, four code units.</summary> */
    private const string Flag = "\U0001F1EB\U0001F1F7";

    /** <summary>The text for line and vertical moves, with a tab size of four.</summary> */
    private static readonly TextSnapshot Lines = TextBuffer.FromText("abcdefgh\nab\nabcdefgh\n日本語x\n\tx").Current;

    /**
    * <summary>
    * Texts and the cluster boundaries in them, after the start.
    * </summary>
    */
    public static TheoryData<string, int[]> Clusters => new()
    {
        { "ab\ncd", [1, 2, 3, 4, 5] },
        { "éx", [2, 3] },
        { "a\U0001F44D\U0001F3FDb", [1, 5, 6] },
        { "\U0001F468‍\U0001F469‍\U0001F467", [8] },
        { Flag + Flag, [4, 8] },
        { "日本語", [1, 2, 3] },
        { "é\né", [1, 2, 3] },
        { "xe" + new string('́', 100) + "y", [1, 102, 103] },
        { "x" + string.Concat(Enumerable.Repeat(Flag, 40)), [1, .. Enumerable.Range(1, 40).Select(flag => 1 + (4 * flag))] },
        { "ab" + string.Concat(Enumerable.Repeat(Flag, 40)) + "cd", [1, 2, .. Enumerable.Range(1, 40).Select(flag => 2 + (4 * flag)), 163, 164] },
    };

    /**
    * <summary>
    * Moving right one character at a time stops at every cluster boundary.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="boundaries">Its boundaries after the start.</param>
    */
    [Theory]
    [MemberData(nameof(Clusters))]
    public void MovingRightStopsAtEveryCluster(string text, int[] boundaries)
    {
        TextSnapshot snapshot = TextBuffer.FromText(text).Current;
        List<int> stops = [];
        for (int offset = 0; offset < snapshot.Length;)
        {
            offset = TextMotions.NextClusterBoundary(snapshot, offset);
            stops.Add(offset);
        }

        Assert.Equal(boundaries, stops);
        Assert.Equal(snapshot.Length, TextMotions.NextClusterBoundary(snapshot, snapshot.Length));
    }

    /**
    * <summary>
    * Moving left one character at a time stops at the same boundaries.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="boundaries">Its boundaries after the start.</param>
    */
    [Theory]
    [MemberData(nameof(Clusters))]
    public void MovingLeftStopsAtEveryCluster(string text, int[] boundaries)
    {
        TextSnapshot snapshot = TextBuffer.FromText(text).Current;
        List<int> stops = [];
        for (int offset = snapshot.Length; offset > 0;)
        {
            offset = TextMotions.PreviousClusterBoundary(snapshot, offset);
            stops.Add(offset);
        }

        Assert.Equal([.. boundaries.Reverse().Skip(1), 0], stops);
        Assert.Equal(0, TextMotions.PreviousClusterBoundary(snapshot, 0));
    }

    /**
    * <summary>
    * A move from inside a cluster goes to that cluster's edge.
    * </summary>
    */
    [Fact]
    public void MovesFromInsideAClusterGoToItsEdge()
    {
        TextSnapshot snapshot = TextBuffer.FromText("xé́y").Current;

        Assert.Equal(4, TextMotions.NextClusterBoundary(snapshot, 2));
        Assert.Equal(1, TextMotions.PreviousClusterBoundary(snapshot, 3));
    }

    /**
    * <summary>
    * Line moves find a line's start, its end before the line break, and its first non-blank
    * character, or its end when it has none.
    * </summary>
    */
    [Fact]
    public void LineMovesFindTheLinesEdges()
    {
        TextSnapshot snapshot = TextBuffer.FromText("  \tfoo\n    \nbar").Current;

        Assert.Equal(0, TextMotions.LineStart(snapshot, 4));
        Assert.Equal(6, TextMotions.LineEnd(snapshot, 4));
        Assert.Equal(6, TextMotions.LineEnd(snapshot, 6));
        Assert.Equal(7, TextMotions.LineStart(snapshot, 7));
        Assert.Equal(15, TextMotions.LineEnd(snapshot, 13));
        Assert.Equal(3, TextMotions.FirstNonBlank(snapshot, 0));
        Assert.Equal(11, TextMotions.FirstNonBlank(snapshot, 9));
        Assert.Equal(12, TextMotions.FirstNonBlank(snapshot, 14));
    }

    /**
    * <summary>
    * An offset's cell counts tabs to their stop and wide characters as two.
    * </summary>
    */
    [Fact]
    public void CellsCountTabsAndWideCharacters()
    {
        TextSnapshot snapshot = TextBuffer.FromText("a\tb\n日x").Current;

        Assert.Equal(1, TextMotions.GetCell(snapshot, 1, 4));
        Assert.Equal(4, TextMotions.GetCell(snapshot, 2, 4));
        Assert.Equal(8, TextMotions.GetCell(snapshot, 2, 8));
        Assert.Equal(2, TextMotions.GetCell(snapshot, 5, 4));
    }

    /**
    * <summary>
    * Moving down through a short line returns to the cell the move started from.
    * </summary>
    */
    [Fact]
    public void VerticalMovesReturnToTheirCell()
    {
        VerticalMove first = TextMotions.MoveVertically(Lines, 6, 1, null, 4);
        VerticalMove second = TextMotions.MoveVertically(Lines, first.Offset, 1, first.DesiredCell, 4);
        VerticalMove third = TextMotions.MoveVertically(Lines, second.Offset, 1, second.DesiredCell, 4);

        Assert.Equal(new VerticalMove(11, 6), first);
        Assert.Equal(new VerticalMove(18, 6), second);
        Assert.Equal(new VerticalMove(24, 6), third);
    }

    /**
    * <summary>
    * A cell inside a wide character or a tab moves to the start of that character.
    * </summary>
    * <param name="desiredCell">The cell aimed for.</param>
    * <param name="expected">The offset reached on the line below.</param>
    */
    [Theory]
    [InlineData(3, 22)]
    [InlineData(4, 23)]
    [InlineData(5, 23)]
    public void VerticalMovesLandOnWideCharacters(int desiredCell, int expected)
    {
        Assert.Equal(expected, TextMotions.MoveVertically(Lines, 18, 1, desiredCell, 4).Offset);
    }

    /**
    * <summary>
    * A cell inside a tab moves to the tab; one past the line's end moves to the end.
    * </summary>
    * <param name="desiredCell">The cell aimed for.</param>
    * <param name="expected">The offset reached on the last line.</param>
    */
    [Theory]
    [InlineData(0, 26)]
    [InlineData(2, 26)]
    [InlineData(4, 27)]
    [InlineData(5, 28)]
    public void VerticalMovesLandOnTabs(int desiredCell, int expected)
    {
        Assert.Equal(expected, TextMotions.MoveVertically(Lines, 22, 1, desiredCell, 4).Offset);
    }

    /**
    * <summary>
    * Moves past the first or last line stop there, and the end of line cell reaches each
    * line's end.
    * </summary>
    */
    [Fact]
    public void VerticalMovesStopAtTheEdges()
    {
        Assert.Equal(new VerticalMove(6, 6), TextMotions.MoveVertically(Lines, 18, -5, null, 4));
        Assert.Equal(new VerticalMove(26, 0), TextMotions.MoveVertically(Lines, 0, 100, null, 4));
        Assert.Equal(new VerticalMove(26, 0), TextMotions.MoveVertically(Lines, 0, int.MaxValue, null, 4));
        Assert.Equal(new VerticalMove(0, 0), TextMotions.MoveVertically(Lines, 26, int.MinValue, null, 4));
        Assert.Equal(new VerticalMove(11, Selection.EndOfLine), TextMotions.MoveVertically(Lines, 0, 1, Selection.EndOfLine, 4));
        Assert.Equal(new VerticalMove(20, Selection.EndOfLine), TextMotions.MoveVertically(Lines, 11, 1, Selection.EndOfLine, 4));
    }

    /**
    * <summary>
    * Moves check their arguments.
    * </summary>
    */
    [Fact]
    public void MovesCheckTheirArguments()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => TextMotions.NextClusterBoundary(Lines, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => TextMotions.PreviousClusterBoundary(Lines, Lines.Length + 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => TextMotions.LineEnd(Lines, Lines.Length + 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => TextMotions.MoveVertically(Lines, 0, 1, -1, 4));
        Assert.Throws<ArgumentOutOfRangeException>(() => TextMotions.MoveVertically(Lines, 0, 1, null, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => TextMotions.GetCell(Lines, 0, 0));
        Assert.Throws<ArgumentNullException>(() => TextMotions.FirstNonBlank(null!, 0));
    }
}

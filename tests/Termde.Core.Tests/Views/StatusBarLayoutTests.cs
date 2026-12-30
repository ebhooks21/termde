/**
* StatusBarLayoutTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for laying out the status bar: segments by end and order with separators
* between neighbors, shortening from the start or the end, leaving out the least important
* segments when the bar is too narrow, wide characters, and control characters.
*/

using Termde.Core.Views;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.Views;

/**
* <summary>
* Tests for <see cref="StatusBarLayout"/>.
* </summary>
*/
public sealed class StatusBarLayoutTests
{
    /**
    * <summary>
    * Segments sit at their end by order, the same order keeping the order they were set in,
    * each with a space on either side and a separator between neighbors; the right end's
    * last segment ends at the bar's right edge.
    * </summary>
    */
    [Fact]
    public void SegmentsSitByEndAndOrderWithSeparators()
    {
        StatusBarView bar = StatusBarLayout.LayOut(
        [
            Segment("a", StatusAlignment.Left),
            Segment("c", StatusAlignment.Right),
            Segment("b", StatusAlignment.Left) with { Order = -1 },
            Segment("d", StatusAlignment.Right),
            Segment("e", StatusAlignment.Left),
        ],
            2,
            40,
            "|",
            "…");

        Assert.Equal(
        [
            new StatusItemView("b", "b", StyleTokens.StatusBar, 2, 3),
            new StatusItemView("a", "a", StyleTokens.StatusBar, 6, 3),
            new StatusItemView("e", "e", StyleTokens.StatusBar, 10, 3),
            new StatusItemView("c", "c", StyleTokens.StatusBar, 35, 3),
            new StatusItemView("d", "d", StyleTokens.StatusBar, 39, 3),
        ],
            bar.Items);
        Assert.Equal([5, 9, 38], bar.SeparatorColumns);
        Assert.Equal("|", bar.Separator);
    }

    /**
    * <summary>
    * When the segments do not fit, one that may be shortened from its start is cut to a few
    * cells, segments are left out lowest priority first until the rest fit, and the cells
    * left over go back to the shortened one.
    * </summary>
    */
    [Fact]
    public void TooNarrowShortensThenLeavesOut()
    {
        StatusSegment[] segments =
        [
            Segment("src/Termde.Core/Views/Workbench.cs", StatusAlignment.Left) with { Priority = 100, Truncation = StatusTruncation.Start },
            Segment("12:5", StatusAlignment.Right) with { Priority = 200 },
            Segment("UTF-8 LF", StatusAlignment.Right) with { Priority = 25 },
        ];

        Assert.Equal(["src/Termde.Core/Views/Workbench.cs", "12:5", "UTF-8 LF"], Texts(StatusBarLayout.LayOut(segments, 0, 80, "|", "…")));

        // At its shortest the path needs 12 cells, the others 17 with their separator; 1 is left over
        StatusBarView bar = StatusBarLayout.LayOut(segments, 0, 30, "|", "…");
        Assert.Equal(["…rkbench.cs", "12:5", "UTF-8 LF"], Texts(bar));
        Assert.Equal([0, 13, 20], bar.Items.Select(item => item.Column));

        // Narrower, the encoding goes, and the path gets its cells
        Assert.Equal(["…ews/Workbench.cs", "12:5"], Texts(StatusBarLayout.LayOut(segments, 0, 25, "|", "…")));
        Assert.Equal(["12:5"], Texts(StatusBarLayout.LayOut(segments, 0, 11, "|", "…")));
        Assert.Empty(StatusBarLayout.LayOut(segments, 0, 5, "|", "…").Items);
        Assert.Empty(StatusBarLayout.LayOut(segments, 0, 0, "|", "…").Items);
    }

    /**
    * <summary>
    * A segment that may be shortened from its end keeps its start; of segments with the
    * same priority, the one further right is left out first.
    * </summary>
    */
    [Fact]
    public void EndsAreCutAndTiesLeaveOutTheOneFurtherRight()
    {
        StatusBarView bar = StatusBarLayout.LayOut(
        [
            Segment("ctrl+k x is not bound to a command", StatusAlignment.Left) with { Priority = 300, Truncation = StatusTruncation.End },
            Segment("one", StatusAlignment.Right),
            Segment("two", StatusAlignment.Right),
        ],
            0,
            20,
            "|",
            "...");

        Assert.Equal(["ctrl+k x i...", "one"], Texts(bar));
        Assert.Empty(bar.SeparatorColumns);
    }

    /**
    * <summary>
    * A segment to be kept whole leaves less important segments out before it is shortened,
    * while the file's path, not kept whole, is shortened first; once nothing less important
    * is left, it is shortened too.
    * </summary>
    */
    [Fact]
    public void ASegmentKeptWholeLeavesTheLessImportantOutFirst()
    {
        StatusSegment[] segments =
        [
            Segment("Trusted Shop: its settings apply", StatusAlignment.Left) with { Priority = 300, Truncation = StatusTruncation.End, KeepWhole = true },
            Segment("src/notes/a.txt", StatusAlignment.Left) with { Priority = 100, Truncation = StatusTruncation.Start },
            Segment("1:1", StatusAlignment.Right) with { Priority = 200 },
            Segment("Plain Text", StatusAlignment.Right) with { Priority = 40 },
            Segment("UTF-8 LF", StatusAlignment.Right) with { Priority = 25 },
        ];

        Assert.Equal(["Trusted Shop: its settings apply", "src/notes/a.txt", "1:1", "Plain Text", "UTF-8 LF"], Texts(StatusBarLayout.LayOut(segments, 0, 90, "|", "…")));

        // The encoding and the file type go, and the path is shortened, then left out, before the message is shortened
        Assert.Equal(["Trusted Shop: its settings apply", "…notes/a.txt", "1:1"], Texts(StatusBarLayout.LayOut(segments, 0, 54, "|", "…")));
        Assert.Equal(["Trusted Shop: its settings apply", "1:1"], Texts(StatusBarLayout.LayOut(segments, 0, 45, "|", "…")));
        Assert.Equal(["Trusted Shop: its settings apply"], Texts(StatusBarLayout.LayOut(segments, 0, 34, "|", "…")));
        Assert.Equal(["Trusted Shop: i…"], Texts(StatusBarLayout.LayOut(segments, 0, 18, "|", "…")));
    }

    /**
    * <summary>
    * Shortening keeps whole wide characters, so a cut never splits one, and control
    * characters are written as ^X.
    * </summary>
    */
    [Fact]
    public void WideAndControlCharactersAreKeptWhole()
    {
        StatusSegment path = Segment("日本語/ファイル名.txt", StatusAlignment.Left) with { Truncation = StatusTruncation.Start };
        StatusBarView bar = StatusBarLayout.LayOut([path], 0, 14, "|", "…");
        Assert.Equal(new StatusItemView("日本語/ファイル名.txt", "…イル名.txt", StyleTokens.StatusBar, 0, 13), Assert.Single(bar.Items));

        StatusSegment text = Segment("日本語テキスト", StatusAlignment.Left) with { Truncation = StatusTruncation.End };
        Assert.Equal(["日本語テ…"], Texts(StatusBarLayout.LayOut([text], 0, 12, "|", "…")));

        Assert.Equal(["a^Ib"], Texts(StatusBarLayout.LayOut([Segment("a\tb", StatusAlignment.Left)], 0, 20, "|", "…")));
    }

    /**
    * <summary>
    * Makes a segment whose id is its text, in the status bar's style.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="alignment">Which end it sits at.</param>
    * <returns>The segment.</returns>
    */
    private static StatusSegment Segment(string text, StatusAlignment alignment)
    {
        return new StatusSegment(text, text, StyleTokens.StatusBar, alignment);
    }

    /**
    * <summary>
    * The texts a status bar shows, left to right.
    * </summary>
    * <param name="bar">The status bar.</param>
    * <returns>The texts.</returns>
    */
    private static string[] Texts(StatusBarView bar)
    {
        return [.. bar.Items.Select(item => item.Text)];
    }
}

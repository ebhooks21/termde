/**
* FileDiffTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the rows that show how two versions of a file differ.
*/

using Termde.Core.VersionControl;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.VersionControl;

/**
* <summary>
* Tests for <see cref="FileDiff"/>.
* </summary>
*/
public sealed class FileDiffTests
{
    /** <summary>Ten lines, 1 to 10.</summary> */
    private static readonly string[] Ten = [.. Enumerable.Range(1, 10).Select(number => $"line {number}")];

    /** <summary>In one column, old lines are above new ones, with three lines around them, and the numbers of both.</summary> */
    [Fact]
    public void OneColumnHasOldAboveNew()
    {
        string[] now = [.. Ten];
        now[4] = "line five";
        FileDiff diff = new(Ten, now);
        DiffRows rows = diff.Lay(sideBySide: false, 40, 4);
        Assert.Equal((1, 1, 1), (diff.Count, diff.Added, diff.Deleted));
        Assert.Equal(
            [
                "@@ -2,7 +2,7 @@",
                "  2   2   line 2",
                "  3   3   line 3",
                "  4   4   line 4",
                "  5     - line 5",
                "      5 + line five",
                "  6   6   line 6",
                "  7   7   line 7",
                "  8   8   line 8",
            ],
            Texts(rows));
        Assert.Equal([4], rows.Changes);
        Assert.Equal([1, 1, 2, 3, 4, 4, 5, 6, 7], rows.Lines);

        // The part that differs is marked in both
        Assert.Equal(("5", VersionControlThemeTokens.DiffDeletedTextToken), Last(rows.Rows[4]));
        Assert.Equal(("five", VersionControlThemeTokens.DiffAddedTextToken), Last(rows.Rows[5]));
    }

    /** <summary>In two columns, versions are beside each other, with room left where one has no line.</summary> */
    [Fact]
    public void TwoColumnsHaveOldBesideNew()
    {
        DiffRows rows = new FileDiff(["a", "b", "c"], ["a", "x", "y", "c"]).Lay(sideBySide: true, 31, 4);
        Assert.Equal(
            [
                "@@ -1,3 +1,4 @@",
                "  1   a        │  1   a",
                "  2 - b        │  2 + x",
                "               │  3 + y",
                "  3   c        │  4   c",
            ],
            Texts(rows));
        Assert.Equal([2], rows.Changes);
        Assert.Equal([0, 0, 1, 2, 3], rows.Lines);
    }

    /** <summary>Changes near each other are shown together, and others apart; a new file is all new, and one that is gone all gone.</summary> */
    [Fact]
    public void ChangesFarApartAreApart()
    {
        string[] old = [.. Enumerable.Range(1, 30).Select(number => $"{number}")];
        string[] now = [.. old];
        now[1] = "x";
        now[8] = "y";
        now[20] = "z";
        DiffRows rows = new FileDiff(old, now).Lay(sideBySide: false, 40, 4);
        Assert.Equal(["@@ -1,12 +1,12 @@", "@@ -18,7 +18,7 @@"], Texts(rows).Where(row => row.StartsWith('@')));
        Assert.Equal(3, rows.Changes.Count);
        Assert.Single(Texts(rows), string.Empty);

        Assert.Equal(["@@ -0,0 +1,2 @@", "      1 + a", "      2 + b"], Texts(new FileDiff([], ["a", "b"]).Lay(sideBySide: false, 40, 4)));
        Assert.Equal(["@@ -1,1 +0,0 @@", "  1     - a"], Texts(new FileDiff(["a"], []).Lay(sideBySide: false, 40, 4)));
        Assert.Empty(new FileDiff(Ten, Ten).Lay(sideBySide: false, 40, 4).Rows);
    }

    /** <summary>Long lines go on in the next row, tabs reach their stops, and control characters can be seen.</summary> */
    [Fact]
    public void LongLinesAreWrapped()
    {
        Assert.Equal(
            ["@@ -0,0 +1,1 @@", "      1 + abcdefghij", "          klm"],
            Texts(new FileDiff([], ["abcdefghijklm"]).Lay(sideBySide: false, 20, 4)));
        Assert.Equal("      1 + a   b^A", Texts(new FileDiff([], ["a\tb\u0001"]).Lay(sideBySide: false, 40, 4))[1]);

        // However narrow
        Assert.Equal(3, new FileDiff([], ["abcdefghijklm"]).Lay(sideBySide: true, 1, 4).Rows.Count);
    }

    /** <summary>Lines with little in common are not marked within, and no character is cut in half.</summary> */
    [Fact]
    public void OnlyWhatDiffersIsMarked()
    {
        DiffRows rows = new FileDiff(["nothing alike"], ["something else"]).Lay(sideBySide: false, 60, 4);
        Assert.All(rows.Rows.Skip(1), row => Assert.Equal(3, row.Spans.Count));

        rows = new FileDiff(["abc \U0001F600 def"], ["abc \U0001F601 def"]).Lay(sideBySide: false, 60, 4);
        Assert.Equal("\U0001F600", rows.Rows[1].Spans[3].Text);
        Assert.Equal("\U0001F601", rows.Rows[2].Spans[3].Text);
    }

    /**
    * <summary>Gives what rows say, without the spaces at their ends.</summary>
    * <param name="rows">The rows.</param>
    * <returns>The texts.</returns>
    */
    private static string[] Texts(DiffRows rows)
    {
        return [.. rows.Rows.Select(row => row.Text.TrimEnd())];
    }

    /**
    * <summary>Gives the last part of a row, and its token.</summary>
    * <param name="row">The row.</param>
    * <returns>Them.</returns>
    */
    private static (string Text, string Token) Last(StyledLine row)
    {
        return (row.Spans[^1].Text, row.Spans[^1].Style);
    }
}

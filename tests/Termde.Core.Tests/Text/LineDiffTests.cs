/**
* LineDiffTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests comparing texts by lines.
*/

using Termde.Core.Text;

namespace Termde.Core.Tests.Text;

/**
* <summary>
* Tests for <see cref="LineDiff"/>.
* </summary>
*/
public sealed class LineDiffTests
{
    /**
    * <summary>
    * Each kind of difference is found where it is; lines added among lines like them are the lowest that do.
    * </summary>
    * <param name="before">The earlier lines, each a letter.</param>
    * <param name="after">The later lines.</param>
    * <param name="expected">The differences: the earlier start and count, and the later ones.</param>
    */
    [Theory]
    [InlineData("abc", "abc", "")]
    [InlineData("abc", "abxc", "2,0>2,1")]
    [InlineData("abc", "ac", "1,1>1,0")]
    [InlineData("abc", "axc", "1,1>1,1")]
    [InlineData("abc", "", "0,3>0,0")]
    [InlineData("", "abc", "0,0>0,3")]
    [InlineData("abcdef", "xbcdyf", "0,1>0,1 4,1>4,1")]
    [InlineData("abcdef", "bcdefg", "0,1>0,0 6,0>5,1")]
    [InlineData("m{}", "m{}n{}", "3,0>3,3")]
    [InlineData("m{}z", "m{}n{}z", "3,0>3,3")]
    [InlineData("aab", "aaab", "2,0>2,1")]
    [InlineData("aaab", "aab", "2,1>2,0")]
    public void DifferencesAreFound(string before, string after, string expected)
    {
        Assert.Equal(expected, string.Join(' ', LineDiff.Compare(Lines(before), Lines(after)).Select(hunk => $"{hunk.OldStart},{hunk.OldCount}>{hunk.NewStart},{hunk.NewCount}")));
    }

    /** <summary>For many texts of few different lines, the differences turn the one into the other, do not touch, and are as few as can be.</summary> */
    [Fact]
    public void DifferencesTurnOneTextIntoTheOther()
    {
        Random random = new(7);
        for (int round = 0; round < 3000; round++)
        {
            string[] before = Lines(Word());
            string[] after = Lines(Word());
            IReadOnlyList<LineHunk> hunks = LineDiff.Compare(before, after);

            List<string> made = [];
            int at = 0;
            foreach (LineHunk hunk in hunks)
            {
                Assert.True(made.Count == 0 && at == 0 || hunk.OldStart > at, "two touch");
                made.AddRange(before[at..hunk.OldStart]);
                Assert.Equal(hunk.NewStart, made.Count);
                made.AddRange(after[hunk.NewStart..(hunk.NewStart + hunk.NewCount)]);
                at = hunk.OldStart + hunk.OldCount;
            }

            made.AddRange(before[at..]);
            Assert.Equal(after, made);
            Assert.Equal(before.Length + after.Length - (2 * Common(before, after)), hunks.Sum(hunk => hunk.OldCount + hunk.NewCount));

            string Word()
            {
                return string.Concat(Enumerable.Range(0, random.Next(14)).Select(_ => (char)('a' + random.Next(4))));
            }
        }
    }

    /** <summary>Texts with little in common are one difference, found at once.</summary> */
    [Fact]
    public void TextsTooDifferentAreOneDifference()
    {
        string[] before = [.. Enumerable.Range(0, 20000).Select(line => $"a{line}")];
        string[] after = ["same", .. Enumerable.Range(0, 20000).Select(line => $"b{line}"), "same"];
        Assert.Equal([new LineHunk(1, 20000, 1, 20000)], LineDiff.Compare(["same", .. before, "same"], after));
    }

    /**
    * <summary>
    * Makes a text with a line for each letter.
    * </summary>
    * <param name="letters">The letters.</param>
    * <returns>The lines.</returns>
    */
    private static string[] Lines(string letters)
    {
        return [.. letters.Select(letter => letter.ToString())];
    }

    /**
    * <summary>
    * Counts the lines two texts have in common, the slow and plain way.
    * </summary>
    * <param name="before">One text.</param>
    * <param name="after">The other.</param>
    * <returns>How many, in the same order.</returns>
    */
    private static int Common(string[] before, string[] after)
    {
        int[,] most = new int[before.Length + 1, after.Length + 1];
        for (int old = 1; old <= before.Length; old++)
        {
            for (int now = 1; now <= after.Length; now++)
            {
                most[old, now] = before[old - 1] == after[now - 1] ? most[old - 1, now - 1] + 1 : Math.Max(most[old - 1, now], most[old, now - 1]);
            }
        }

        return most[before.Length, after.Length];
    }
}

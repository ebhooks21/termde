/**
* FuzzyMatcherTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for fuzzy matching: characters in order but not together, case, the best of
* the ways to match (word starts, capitals, and runs), several words in any order, and how a
* list is filtered and sorted.
*/

using Termde.Core.Text;

namespace Termde.Core.Tests.Text;

/**
* <summary>
* Tests for <see cref="FuzzyMatcher"/>.
* </summary>
*/
public sealed class FuzzyMatcherTests
{
    /**
    * <summary>
    * A word matches when its characters are in the text in order, ignoring case, and the
    * match says which characters it took; an empty query matches everything.
    * </summary>
    */
    [Fact]
    public void CharactersMatchInOrderIgnoringCase()
    {
        Assert.Equal([0, 2, 4], FuzzyMatcher.Match("abc", "a_b_c")?.Positions);
        Assert.Equal([0, 2, 4], FuzzyMatcher.Match("ABC", "a_b_c")?.Positions);
        Assert.Null(FuzzyMatcher.Match("cba", "a_b_c"));
        Assert.Null(FuzzyMatcher.Match("abcd", "a_b_c"));

        FuzzyMatch? empty = FuzzyMatcher.Match("  ", "anything");
        Assert.NotNull(empty);
        Assert.Equal(0, empty.Score);
        Assert.Empty(empty.Positions);
    }

    /**
    * <summary>
    * Of the ways to match, the one at the starts of words, at capitals, and in runs wins.
    * </summary>
    * <param name="query">The query.</param>
    * <param name="text">The text.</param>
    * <param name="positions">The characters it should take, joined by commas.</param>
    */
    [Theory]
    [InlineData("fb", "foo_bar", "0,4")]
    [InlineData("bar", "foobar_bar", "7,8,9")]
    [InlineData("gfn", "getFileName", "0,3,7")]
    [InlineData("wb", "src/Workbench.cs", "4,8")]
    [InlineData("ab", "xaxxxab", "5,6")]
    public void TheBestWayToMatchWins(string query, string text, string positions)
    {
        Assert.Equal(positions, string.Join(',', FuzzyMatcher.Match(query, text)?.Positions ?? []));
    }

    /**
    * <summary>
    * Every word of a query must match, in any order, and their characters are all marked.
    * </summary>
    */
    [Fact]
    public void EveryWordMustMatch()
    {
        Assert.Equal([0, 1, 2, 4, 5, 6], FuzzyMatcher.Match("bar foo", "foo/bar.cs")?.Positions);
        Assert.Null(FuzzyMatcher.Match("foo baz", "foo/bar.cs"));
        Assert.True(FuzzyMatcher.Match("foo bar", "foo/bar.cs")!.Score > FuzzyMatcher.Match("foo", "foo/bar.cs")!.Score);
    }

    /**
    * <summary>
    * A list is filtered to the texts that match, the best first: a word start in the case
    * typed beats one in another case, which beats a match inside a word; equal scores put
    * the shorter text first, then keep the order given. An empty query keeps every text, in
    * order.
    * </summary>
    */
    [Fact]
    public void ListsAreFilteredBestFirst()
    {
        string[] files = ["thread.md", "README.md", "docs/readme.txt", "notes.txt"];
        Assert.Equal([2, 1, 0], FuzzyMatcher.Filter("read", files).Select(match => match.Index));
        Assert.Equal([2, 0, 1], FuzzyMatcher.Filter("a", ["ba", "ca", "a"]).Select(match => match.Index));
        Assert.Equal([0, 1, 2, 3], FuzzyMatcher.Filter(string.Empty, files).Select(match => match.Index));
        Assert.Empty(FuzzyMatcher.Filter("zzz", files));
    }

    /**
    * <summary>
    * Filtering works out only the scores, without the characters matched, and gives the
    * same score as <see cref="FuzzyMatcher.Match"/> for every text, long ones included.
    * </summary>
    */
    [Fact]
    public void FilteringScoresAsMatchingDoes()
    {
        string[] texts =
        [
            "foo_bar", "foobar_bar", "getFileName", "src/Workbench.cs", "xaxxxab", "foo/bar.cs", "README.md",
            "src/Termde.Core/Views/Workbench.Dialogs.cs", string.Concat(Enumerable.Repeat("ab_", 200)) + "Workbench",
        ];
        foreach (string query in new[] { "fb", "bar", "gfn", "wb", "ab", "foo bar", "read", "wbd", "core view", "a" })
        {
            Dictionary<int, int> scores = FuzzyMatcher.Filter(query, texts).ToDictionary(match => match.Index, match => match.Score);
            for (int index = 0; index < texts.Length; index++)
            {
                int? expected = FuzzyMatcher.Match(query, texts[index])?.Score;
                Assert.Equal(expected, scores.TryGetValue(index, out int score) ? score : null);
            }
        }
    }
}

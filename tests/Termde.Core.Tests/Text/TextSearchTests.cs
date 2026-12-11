/**
* TextSearchTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for finding text: plain text with and without case, whole words, regular
* expressions (lines, line breaks, empty matches, groups in replacements, patterns that are not
* valid or take too long), finding forward and back from an offset, and the limit on finding
* every match.
*/

using Termde.Core.Text;
using Termde.Sdk.Text;

namespace Termde.Core.Tests.Text;

/**
* <summary>
* Tests for <see cref="TextSearch"/>.
* </summary>
*/
public sealed class TextSearchTests
{
    /**
    * <summary>
    * Queries, texts, and the matches found in them, as offset and length pairs.
    * </summary>
    */
    public static TheoryData<SearchQuery, string, int[]> Found => new()
    {
        // Plain text, any case unless asked; a regular expression's characters are themselves
        { new SearchQuery("foo"), "Foo foo FOO", [0, 3, 4, 3, 8, 3] },
        { new SearchQuery("foo", MatchCase: true), "Foo foo FOO", [4, 3] },
        { new SearchQuery("a.b"), "a.b axb", [0, 3] },
        { new SearchQuery("x"), "abc", [] },
        { new SearchQuery(string.Empty), "abc", [] },

        // Whole words: no word character on either side, unless the match starts or ends with a symbol
        { new SearchQuery("foo", WholeWord: true), "foo food _foo foo_ (foo) föoo foo", [0, 3, 20, 3, 30, 3] },
        { new SearchQuery("->", WholeWord: true), "a->b", [1, 2] },
        { new SearchQuery("日本", WholeWord: true), "日本 日本語", [0, 2] },

        // Regular expressions: lines, line breaks, groups, and case
        { new SearchQuery("^b", IsRegex: true), "ab\nbc\nb", [3, 1, 6, 1] },
        { new SearchQuery("b$", IsRegex: true), "ab\nbc\nb", [1, 1, 6, 1] },
        { new SearchQuery("a.c", IsRegex: true), "a\nc abc", [4, 3] },
        { new SearchQuery("b\\nc", IsRegex: true), "ab\ncd", [1, 3] },
        { new SearchQuery("[A-Z]+", IsRegex: true, MatchCase: true), "abc DEF", [4, 3] },
        { new SearchQuery("\\bin\\w*", IsRegex: true), "in inside pin", [0, 2, 3, 6] },

        // Empty matches are found once at each place
        { new SearchQuery("^", IsRegex: true), "a\n\nb", [0, 0, 2, 0, 3, 0] },
        { new SearchQuery("x*", IsRegex: true), "ab", [0, 0, 1, 0, 2, 0] },
    };

    /**
    * <summary>
    * Every match is found, in order, and a query without text or with a pattern that is not
    * valid finds nothing.
    * </summary>
    * <param name="query">The query.</param>
    * <param name="text">The text.</param>
    * <param name="expected">The matches, as offset and length pairs.</param>
    */
    [Theory]
    [MemberData(nameof(Found))]
    public void FindsEveryMatch(SearchQuery query, string text, int[] expected)
    {
        TextSearch search = TextSearch.Create(query);
        (List<TextSpan> matches, bool more) = search.FindAll(text);

        Assert.Equal(Spans(expected), matches);
        Assert.False(more);
        Assert.Null(search.Error);
        Assert.Equal(query.Text.Length > 0, search.CanMatch);
    }

    /**
    * <summary>
    * Finding forward starts at the offset, and finding back takes the last match before it.
    * </summary>
    */
    [Fact]
    public void FindsForwardAndBackFromAnOffset()
    {
        TextSearch search = TextSearch.Create(new SearchQuery("ab"));
        const string Text = "ab ab ab";

        Assert.Equal(new TextSpan(0, 2), search.FindNext(Text, 0));
        Assert.Equal(new TextSpan(3, 2), search.FindNext(Text, 1));
        Assert.Equal(new TextSpan(6, 2), search.FindNext(Text, 6));
        Assert.Null(search.FindNext(Text, 7));
        Assert.Null(search.FindNext(Text, Text.Length));

        Assert.Equal(new TextSpan(6, 2), search.FindPrevious(Text, Text.Length));
        Assert.Equal(new TextSpan(3, 2), search.FindPrevious(Text, 6));
        Assert.Equal(new TextSpan(0, 2), search.FindPrevious(Text, 3));
        Assert.Null(search.FindPrevious(Text, 0));
    }

    /**
    * <summary>
    * Finding forward passes over what is not a whole word, and a regular expression looks
    * behind the offset it starts at.
    * </summary>
    */
    [Fact]
    public void FindingForwardChecksWhatComesBefore()
    {
        Assert.Equal(new TextSpan(8, 3), TextSearch.Create(new SearchQuery("foo", WholeWord: true)).FindNext("foofoo  foo", 0));
        Assert.Equal(new TextSpan(7, 1), TextSearch.Create(new SearchQuery("(?<=c)d", IsRegex: true)).FindNext("ad bd cd", 7));
        Assert.Null(TextSearch.Create(new SearchQuery("^b", IsRegex: true)).FindNext("ab", 1));
    }

    /**
    * <summary>
    * Finding every match stops at the limit and says there are more.
    * </summary>
    */
    [Fact]
    public void FindingEveryMatchStopsAtTheLimit()
    {
        TextSearch search = TextSearch.Create(new SearchQuery("a"));

        (List<TextSpan> matches, bool more) = search.FindAll("aaaa", limit: 3);
        Assert.Equal(3, matches.Count);
        Assert.True(more);

        (matches, more) = search.FindAll("aaa", limit: 3);
        Assert.Equal(3, matches.Count);
        Assert.False(more);
    }

    /**
    * <summary>
    * A pattern that is not valid finds nothing, and says where it goes wrong.
    * </summary>
    */
    [Fact]
    public void APatternThatIsNotValidSaysWhy()
    {
        TextSearch search = TextSearch.Create(new SearchQuery("a[b", IsRegex: true));

        Assert.False(search.CanMatch);
        Assert.Contains("Unterminated [] set", search.Error, StringComparison.Ordinal);
        Assert.Empty(search.FindAll("a[b").Matches);
        Assert.Null(search.FindNext("a[b", 0));

        // As plain text it is only characters
        Assert.Equal([new TextSpan(0, 3)], TextSearch.Create(new SearchQuery("a[b")).FindAll("a[b").Matches);
    }

    /**
    * <summary>
    * A pattern that backtracks without end stops at the timeout, and says so from then on.
    * </summary>
    */
    [Fact]
    public void APatternThatTakesTooLongStops()
    {
        TextSearch search = TextSearch.Create(new SearchQuery("(a+)+$", IsRegex: true));
        string text = new string('a', 40) + "!";

        Assert.Empty(search.FindAll(text).Matches);
        Assert.False(search.CanMatch);
        Assert.Contains("took too long", search.Error, StringComparison.Ordinal);
        Assert.Null(search.FindNext("aaa", 0));
    }

    /**
    * <summary>
    * Replacements: plain text as it is; with a regular expression, groups, the match, a
    * dollar sign, and escaped line breaks, tabs, and backslashes.
    * </summary>
    * <param name="query">The query.</param>
    * <param name="isRegex">Whether the query is a regular expression.</param>
    * <param name="replacement">The replacement.</param>
    * <param name="expected">What replaces the first match in "key = value".</param>
    */
    [Theory]
    [InlineData("key", false, "$1\\n", "$1\\n")]
    [InlineData("(\\w+) = (\\w+)", true, "$2 = $1", "value = key")]
    [InlineData("(?<name>\\w+) =", true, "${name}:", "key:")]
    [InlineData("key", true, "[$&] $$", "[key] $")]
    [InlineData("key", true, "a\\nb\\tc\\\\d\\e", "a\nb\tc\\d\\e")]
    public void ReplacementsPutInWhatTheyAskFor(string query, bool isRegex, string replacement, string expected)
    {
        TextSearch search = TextSearch.Create(new SearchQuery(query, IsRegex: isRegex));
        const string Text = "key = value";
        TextSpan match = search.FindNext(Text, 0) ?? throw new InvalidOperationException("No match.");

        Assert.Equal(expected, search.Expand(Text, match, replacement));
    }

    /**
    * <summary>
    * Makes spans from offset and length pairs.
    * </summary>
    * <param name="pairs">The pairs.</param>
    * <returns>The spans.</returns>
    */
    private static List<TextSpan> Spans(int[] pairs)
    {
        return [.. Enumerable.Range(0, pairs.Length / 2).Select(index => new TextSpan(pairs[2 * index], pairs[(2 * index) + 1]))];
    }
}

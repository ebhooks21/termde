/**
* TextSearch.cs
* Author: Eric Hooks, 2026
* Purpose: Finding text, as an editor's find and replace does: a query of plain text or a
* regular expression, matching case or not and whole words or not, found in a text forward
* or back from an offset, or all at once up to a limit; and the text that replaces a match,
* with a regular expression's groups put in.
*/

using System.Text;
using System.Text.RegularExpressions;
using Termde.Sdk.Text;

namespace Termde.Core.Text;

/**
* <summary>
* What to find.
* </summary>
* <param name="Text">The text to find, or with <paramref name="IsRegex"/> the regular expression.</param>
* <param name="MatchCase">True to find only text in the same case.</param>
* <param name="WholeWord">True to find only matches with no word character right before or after them (unless they start or end with a character that is not a word's).</param>
* <param name="IsRegex">True when <paramref name="Text"/> is a .NET regular expression.</param>
*/
public sealed record SearchQuery(string Text, bool MatchCase = false, bool WholeWord = false, bool IsRegex = false);

/**
* <summary>
* A query made ready to find. As in VS Code, a regular expression's <c>^</c> and <c>$</c>
* match at every line's start and end, and <c>.</c> matches any character but a line break;
* <c>\n</c> finds line breaks. A search that takes longer than <see cref="Timeout"/> stops and
* says so in <see cref="Error"/> from then on. Not thread-safe.
* </summary>
*/
public sealed class TextSearch
{
    /** <summary>The longest a regular expression may look for one match, so a pattern that backtracks without end cannot hang the editor.</summary> */
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);

    /** <summary>The regular expression; null when there is nothing to find or the pattern is not valid.</summary> */
    private Regex? _regex;

    /**
    * <summary>
    * Creates a search.
    * </summary>
    * <param name="query">The query.</param>
    * <param name="regex">The regular expression made from it, or null.</param>
    * <param name="error">What is wrong with it, or null.</param>
    */
    private TextSearch(SearchQuery query, Regex? regex, string? error)
    {
        Query = query;
        _regex = regex;
        Error = error;
    }

    /** <summary>The query.</summary> */
    public SearchQuery Query { get; }

    /** <summary>Why the search finds nothing even where the text holds a match: the regular expression is not valid, or took too long; null otherwise.</summary> */
    public string? Error { get; private set; }

    /** <summary>Whether the search can find anything: its query has text, and no error.</summary> */
    public bool CanMatch => _regex is not null;

    /**
    * <summary>
    * Makes a query ready to find. A query without text finds nothing; a regular expression
    * that is not valid finds nothing and says why in <see cref="Error"/>.
    * </summary>
    * <param name="query">The query.</param>
    * <returns>The search.</returns>
    */
    public static TextSearch Create(SearchQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.Text.Length == 0)
        {
            return new TextSearch(query, null, null);
        }

        string pattern = query.IsRegex ? query.Text : Regex.Escape(query.Text);
        RegexOptions options = RegexOptions.Multiline | RegexOptions.CultureInvariant | (query.MatchCase ? RegexOptions.None : RegexOptions.IgnoreCase);
        try
        {
            return new TextSearch(query, new Regex(pattern, options, Timeout), null);
        }
        catch (ArgumentException exception)
        {
            // RegexParseException is an ArgumentException, and says where the pattern goes wrong
            return new TextSearch(query, null, exception.Message);
        }
    }

    /**
    * <summary>
    * Finds the first match that starts at an offset or after it.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="from">Where to start, from 0 to the text's length.</param>
    * <returns>The match, or null when there is none after the offset.</returns>
    * <exception cref="ArgumentOutOfRangeException">The offset is outside the text.</exception>
    */
    public TextSpan? FindNext(string text, int from)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfNegative(from);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(from, text.Length);
        return Guard<TextSpan?>(() =>
        {
            for (int start = from; start <= text.Length && _regex is not null;)
            {
                Match match = _regex.Match(text, start);
                if (!match.Success)
                {
                    return null;
                }

                if (IsWhole(text, match.Index, match.Length))
                {
                    return new TextSpan(match.Index, match.Length);
                }

                start = Past(text, match.Index);
            }

            return null;
        }, null);
    }

    /**
    * <summary>
    * Finds the last match that starts before an offset, of those found going forward from
    * the text's start.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="before">The offset the match must start before, from 0 to the text's length.</param>
    * <returns>The match, or null when there is none before the offset.</returns>
    * <exception cref="ArgumentOutOfRangeException">The offset is outside the text.</exception>
    */
    public TextSpan? FindPrevious(string text, int before)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfNegative(before);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(before, text.Length);
        return Guard<TextSpan?>(() =>
        {
            TextSpan? last = null;
            foreach (TextSpan match in Matches(text))
            {
                if (match.Offset >= before)
                {
                    break;
                }

                last = match;
            }

            return last;
        }, null);
    }

    /**
    * <summary>
    * Finds the matches in a text, from its start, up to a limit.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="limit">The most matches to find.</param>
    * <returns>The matches, in order, and whether the text holds more than the limit.</returns>
    */
    public (List<TextSpan> Matches, bool More) FindAll(string text, int limit = int.MaxValue)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        List<TextSpan> found = [];
        bool more = Guard(() =>
        {
            foreach (TextSpan match in Matches(text))
            {
                if (found.Count == limit)
                {
                    return true;
                }

                found.Add(match);
            }

            return false;
        }, false);
        return (found, more);
    }

    /**
    * <summary>
    * The text that replaces a match. Plain text replaces it as it is; with a regular
    * expression, <c>$1</c>, <c>${name}</c>, and <c>$&amp;</c> put in what the match's groups
    * and the match itself hold, <c>$$</c> is a dollar sign, and <c>\n</c>, <c>\t</c>, and
    * <c>\\</c> are a line break, a tab, and a backslash.
    * </summary>
    * <param name="text">The text the match is in.</param>
    * <param name="match">The match, as this search found it.</param>
    * <param name="replacement">What to replace it with.</param>
    * <returns>The text to put in its place.</returns>
    */
    public string Expand(string text, TextSpan match, string replacement)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(replacement);
        if (!Query.IsRegex || _regex is null)
        {
            return replacement;
        }

        string unescaped = Unescape(replacement);
        return Guard(() =>
        {
            Match found = _regex.Match(text, match.Offset);
            return found.Success && found.Index == match.Offset && found.Length == match.Length ? found.Result(unescaped) : unescaped;
        }, unescaped);
    }

    /**
    * <summary>
    * The matches in a text from its start, each after the one before, none overlapping;
    * an empty match is followed by the next match a character on.
    * </summary>
    * <param name="text">The text.</param>
    * <returns>The matches.</returns>
    */
    private IEnumerable<TextSpan> Matches(string text)
    {
        if (_regex is null)
        {
            yield break;
        }

        for (Match match = _regex.Match(text); match.Success; match = match.NextMatch())
        {
            if (IsWhole(text, match.Index, match.Length))
            {
                yield return new TextSpan(match.Index, match.Length);
            }
        }
    }

    /**
    * <summary>
    * Runs a search, and when the regular expression takes too long, stops it, gives the
    * answer for nothing found, and says so from then on.
    * </summary>
    * <typeparam name="T">The type of the answer.</typeparam>
    * <param name="search">The search.</param>
    * <param name="none">The answer for nothing found.</param>
    * <returns>The answer.</returns>
    */
    private T Guard<T>(Func<T> search, T none)
    {
        try
        {
            return search();
        }
        catch (RegexMatchTimeoutException)
        {
            _regex = null;
            Error = "The regular expression took too long to search the text.";
            return none;
        }
    }

    /**
    * <summary>
    * Whether a match stands as a whole word, when the query asks for one: as in VS Code, its
    * start is the text's start, or comes after a character that is not a word's, or is such a
    * character; and the same for its end.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="start">Where the match starts.</param>
    * <param name="length">How long it is.</param>
    * <returns>True when it may be found.</returns>
    */
    private bool IsWhole(string text, int start, int length)
    {
        if (!Query.WholeWord)
        {
            return true;
        }

        int end = start + length;
        bool left = start == 0 || !IsWordBefore(text, start) || (length > 0 && !IsWordAt(text, start));
        bool right = end == text.Length || !IsWordAt(text, end) || (length > 0 && !IsWordBefore(text, end));
        return left && right;
    }

    /**
    * <summary>
    * Whether the character that starts at an offset is a word's.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="offset">The offset, before the text's end.</param>
    * <returns>True for a word's character.</returns>
    */
    private static bool IsWordAt(string text, int offset)
    {
        return Rune.TryGetRuneAt(text, offset, out Rune rune) && WordMotions.IsWordCharacter(rune);
    }

    /**
    * <summary>
    * Whether the character that ends at an offset is a word's.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="offset">The offset, after the text's start.</param>
    * <returns>True for a word's character.</returns>
    */
    private static bool IsWordBefore(string text, int offset)
    {
        int start = offset >= 2 && char.IsLowSurrogate(text[offset - 1]) && char.IsHighSurrogate(text[offset - 2]) ? offset - 2 : offset - 1;
        return IsWordAt(text, start);
    }

    /**
    * <summary>
    * Where to look again after a match that is not a whole word: the next character, past
    * both halves of a surrogate pair.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="offset">Where the match started.</param>
    * <returns>The offset.</returns>
    */
    private static int Past(string text, int offset)
    {
        return offset + 1 < text.Length && char.IsHighSurrogate(text[offset]) && char.IsLowSurrogate(text[offset + 1]) ? offset + 2 : offset + 1;
    }

    /**
    * <summary>
    * Turns a replacement's <c>\n</c>, <c>\t</c>, and <c>\\</c> into a line break, a tab, and
    * a backslash; any other backslash stays.
    * </summary>
    * <param name="replacement">The replacement.</param>
    * <returns>The text.</returns>
    */
    private static string Unescape(string replacement)
    {
        if (!replacement.Contains('\\', StringComparison.Ordinal))
        {
            return replacement;
        }

        StringBuilder text = new(replacement.Length);
        for (int index = 0; index < replacement.Length; index++)
        {
            char next = index + 1 < replacement.Length ? replacement[index + 1] : '\0';
            string? escaped = replacement[index] != '\\' ? null : next switch
            {
                'n' => "\n",
                't' => "\t",
                '\\' => "\\",
                _ => null,
            };
            if (escaped is null)
            {
                text.Append(replacement[index]);
                continue;
            }

            text.Append(escaped);
            index++;
        }

        return text.ToString();
    }
}

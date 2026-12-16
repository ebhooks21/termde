/**
* FuzzyMatcher.cs
* Author: Eric Hooks, 2026
* Purpose: Fuzzy matching for pick lists: whether every word of what the user typed appears
* in a text with its characters in order (not necessarily together), how well, and which
* characters matched, so the best matches can come first and show what matched. Filtering a
* list works out only the scores, quickly enough for a workspace's hundred thousand files.
*/

namespace Termde.Core.Text;

/**
* <summary>
* How a query matched a text.
* </summary>
* <param name="Score">How well: higher is better. Matches at the start of words and runs of matched characters score highest.</param>
* <param name="Positions">The indexes in the text of the characters matched, in order, without repeats.</param>
*/
public sealed record FuzzyMatch(int Score, IReadOnlyList<int> Positions);

/**
* <summary>
* Matches queries against texts. A query is words separated by spaces, and a text matches
* when every word does, in any order; a word matches when its characters appear in the text
* in order, ignoring case. Of the ways a word can match, the one with the highest score
* counts, as fzf and VS Code choose them: each character matched scores, more at the start
* of the text, after a separator such as '/', '_', or a space, or at a capital letter after a
* small one, more again when it follows the character matched before it, and less for each
* character skipped between them; matching the case typed scores a little more.
* </summary>
*/
public static class FuzzyMatcher
{
    /** <summary>What each character matched scores.</summary> */
    public const int MatchScore = 16;

    /** <summary>What a character at the start of the text adds.</summary> */
    public const int StartBonus = 10;

    /** <summary>What a character after a separator adds.</summary> */
    public const int WordStartBonus = 9;

    /** <summary>What a capital letter after a small letter or a digit adds.</summary> */
    public const int CamelCaseBonus = 8;

    /** <summary>What a character matched right after the one before it adds.</summary> */
    public const int ConsecutiveBonus = 8;

    /** <summary>What a character matched in the case typed adds.</summary> */
    public const int CaseBonus = 1;

    /** <summary>What a gap between two characters matched costs, before its length.</summary> */
    public const int GapPenalty = 2;

    /** <summary>The characters after which a word starts.</summary> */
    private const string Separators = " _-./\\:,;()[]{}<>'\"`|@#";

    /** <summary>Stands for no way to match.</summary> */
    private const int None = int.MinValue / 2;

    /**
    * <summary>
    * Matches a query against a text.
    * </summary>
    * <param name="query">What the user typed: words separated by spaces. Empty matches everything.</param>
    * <param name="text">The text, such as an item's title.</param>
    * <returns>How it matched; null when some word does not.</returns>
    */
    public static FuzzyMatch? Match(string query, string text)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(text);
        int score = 0;
        SortedSet<int> positions = [];
        foreach (string word in query.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (MatchWord(word, text) is not { } match)
            {
                return null;
            }

            score += match.Score;
            positions.UnionWith(match.Positions);
        }

        return new FuzzyMatch(score, [.. positions]);
    }

    /**
    * <summary>
    * Filters texts by a query and sorts those that match: the highest scores first, then the
    * shortest texts, then in the order given. With an empty query every text matches, in
    * the order given. Only the scores are worked out, which is quick enough for a hundred
    * thousand texts; <see cref="Match"/> gives the characters matched of those shown.
    * </summary>
    * <param name="query">What the user typed.</param>
    * <param name="texts">The texts.</param>
    * <returns>The indexes of the texts that match, best first, with their scores.</returns>
    */
    public static IReadOnlyList<(int Index, int Score)> Filter(string query, IReadOnlyList<string> texts)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(texts);
        string[] words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return [.. Enumerable.Range(0, texts.Count).Select(index => (index, 0))];
        }

        List<(int Index, int Score)> matches = [];
        int[] rows = [];
        for (int index = 0; index < texts.Count; index++)
        {
            string text = texts[index];
            if (rows.Length < 2 * text.Length)
            {
                rows = new int[Math.Max(2 * text.Length, 256)];
            }

            int score = 0;
            foreach (string word in words)
            {
                if (ScoreWord(word, text, rows) is not { } wordScore)
                {
                    score = None;
                    break;
                }

                score += wordScore;
            }

            if (score != None)
            {
                matches.Add((index, score));
            }
        }

        // Sorted in place, with the order given breaking ties, rather than by a slower stable sort
        (int Index, int Score)[] sorted = [.. matches];
        Array.Sort(sorted, (first, second) =>
        {
            int byScore = second.Score.CompareTo(first.Score);
            if (byScore != 0)
            {
                return byScore;
            }

            int byLength = texts[first.Index].Length.CompareTo(texts[second.Index].Length);
            return byLength != 0 ? byLength : first.Index.CompareTo(second.Index);
        });
        return sorted;
    }

    /**
    * <summary>
    * Works out the best score of one word in a text, as <see cref="MatchWord"/> does, without
    * where its characters matched: two rows of scores, reused, rather than a table.
    * </summary>
    * <param name="word">The word, without spaces.</param>
    * <param name="text">The text.</param>
    * <param name="rows">Room for two rows as long as the text.</param>
    * <returns>The score; null when the word's characters are not all in the text, in order.</returns>
    */
    private static int? ScoreWord(string word, string text, int[] rows)
    {
        if (!IsSubsequence(word, text))
        {
            return null;
        }

        int width = text.Length;
        Span<int> above = rows.AsSpan(0, width);
        Span<int> current = rows.AsSpan(width, width);
        for (int at = 0; at < width; at++)
        {
            above[at] = Same(word[0], text[at]) ? CharacterScore(word[0], text, at) : None;
        }

        for (int index = 1; index < word.Length; index++)
        {
            int best = None;
            for (int at = 0; at < width; at++)
            {
                if (at >= 2)
                {
                    best = best == None ? None : best - 1;
                    int gapped = above[at - 2];
                    if (gapped != None && gapped - GapPenalty - 1 > best)
                    {
                        best = gapped - GapPenalty - 1;
                    }
                }

                current[at] = None;
                if (!Same(word[index], text[at]))
                {
                    continue;
                }

                int adjacent = at >= 1 && above[at - 1] != None ? above[at - 1] + ConsecutiveBonus : None;
                int before = Math.Max(adjacent, best);
                if (before != None)
                {
                    current[at] = before + CharacterScore(word[index], text, at);
                }
            }

            Span<int> swap = above;
            above = current;
            current = swap;
        }

        int score = None;
        foreach (int last in above)
        {
            score = Math.Max(score, last);
        }

        return score == None ? null : score;
    }

    /**
    * <summary>
    * Finds the best way to match one word: for each character of the word and each place in
    * the text it can match, the best score of matching the word up to it there, and where
    * the character before it matched, so the best match can be traced back.
    * </summary>
    * <param name="word">The word, without spaces.</param>
    * <param name="text">The text.</param>
    * <returns>The best match; null when the word's characters are not all in the text, in order.</returns>
    */
    private static FuzzyMatch? MatchWord(string word, string text)
    {
        int length = word.Length;
        int width = text.Length;
        if (!IsSubsequence(word, text))
        {
            return null;
        }

        int[] scores = new int[length * width];
        int[] previous = new int[length * width];
        for (int at = 0; at < width; at++)
        {
            scores[at] = Same(word[0], text[at]) ? CharacterScore(word[0], text, at) : None;
            previous[at] = -1;
        }

        for (int index = 1; index < length; index++)
        {
            int row = index * width;
            int above = row - width;

            // The best earlier place with a gap of at least one character, the gap paid for
            int best = None;
            int bestAt = -1;
            for (int at = 0; at < width; at++)
            {
                // Each step lengthens every gap by one; the place two back starts a gap of one
                if (at >= 2)
                {
                    best = best == None ? None : best - 1;
                    int gapped = scores[above + at - 2];
                    if (gapped != None && gapped - GapPenalty - 1 > best)
                    {
                        best = gapped - GapPenalty - 1;
                        bestAt = at - 2;
                    }
                }

                scores[row + at] = None;
                previous[row + at] = -1;
                if (!Same(word[index], text[at]))
                {
                    continue;
                }

                int adjacent = at >= 1 && scores[above + at - 1] != None ? scores[above + at - 1] + ConsecutiveBonus : None;
                int before = Math.Max(adjacent, best);
                if (before == None)
                {
                    continue;
                }

                scores[row + at] = before + CharacterScore(word[index], text, at);
                previous[row + at] = adjacent >= best ? at - 1 : bestAt;
            }
        }

        // The best place for the last character, traced back to the first
        int last = (length - 1) * width;
        int end = -1;
        for (int at = 0; at < width; at++)
        {
            if (scores[last + at] != None && (end < 0 || scores[last + at] > scores[last + end]))
            {
                end = at;
            }
        }

        if (end < 0)
        {
            return null;
        }

        int[] positions = new int[length];
        for (int index = length - 1, at = end; index >= 0; index--)
        {
            positions[index] = at;
            at = previous[(index * width) + at];
        }

        return new FuzzyMatch(scores[last + end], positions);
    }

    /**
    * <summary>
    * Whether the word's characters are all in the text, in order: a quick check before the
    * scores are worked out.
    * </summary>
    * <param name="word">The word.</param>
    * <param name="text">The text.</param>
    * <returns>True when they are.</returns>
    */
    private static bool IsSubsequence(string word, string text)
    {
        int index = 0;
        for (int at = 0; at < text.Length && index < word.Length; at++)
        {
            if (Same(word[index], text[at]))
            {
                index++;
            }
        }

        return index == word.Length;
    }

    /**
    * <summary>
    * What a character matched at a place in the text scores, before any run it continues.
    * </summary>
    * <param name="typed">The character typed.</param>
    * <param name="text">The text.</param>
    * <param name="at">Where it matched.</param>
    * <returns>The score.</returns>
    */
    private static int CharacterScore(char typed, string text, int at)
    {
        int score = MatchScore + (typed == text[at] ? CaseBonus : 0);
        if (at == 0)
        {
            return score + StartBonus;
        }

        char before = text[at - 1];
        if (Separators.Contains(before, StringComparison.Ordinal))
        {
            return score + WordStartBonus;
        }

        return char.IsUpper(text[at]) && (char.IsLower(before) || char.IsDigit(before)) ? score + CamelCaseBonus : score;
    }

    /**
    * <summary>
    * Whether a character typed matches one of the text, ignoring case.
    * </summary>
    * <param name="typed">The character typed.</param>
    * <param name="other">The text's character.</param>
    * <returns>True when they match.</returns>
    */
    private static bool Same(char typed, char other)
    {
        return typed == other || char.ToLowerInvariant(typed) == char.ToLowerInvariant(other);
    }
}

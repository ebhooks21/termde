/**
* CompletionFilter.cs
* Author: Eric Hooks, 2026
* Purpose: Chooses the completions that what is typed matches, the best first.
*/

using Termde.Core.Text;

namespace Termde.Core.Completion;

/**
* <summary>
* Filters completions. Matching is <see cref="FuzzyMatcher"/>'s, but the first character typed
* must be at the start of a word of the name: "sb" finds StringBuilder and "bu" too, but "tr"
* does not, or every name with a t and an r would be there.
* </summary>
*/
public static class CompletionFilter
{
    /**
    * <summary>
    * Finds the texts a query matches.
    * </summary>
    * <param name="query">What is typed; empty matches all.</param>
    * <param name="texts">What it is matched against.</param>
    * <returns>The indexes of those that match, with their scores, in no order.</returns>
    */
    public static IEnumerable<(int Index, int Score)> Match(string query, IReadOnlyList<string> texts)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(texts);
        query = query.Trim();
        return query.Length == 0
            ? Enumerable.Range(0, texts.Count).Select(index => (index, 0))
            : FuzzyMatcher.Filter(query, texts).Where(match => HasWordStart(texts[match.Index], query[0]));
    }

    /**
    * <summary>
    * Whether a word of a text starts with a character, ignoring case.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="first">The character.</param>
    * <returns>True when one does.</returns>
    */
    private static bool HasWordStart(string text, char first)
    {
        for (int index = 0; index < text.Length; index++)
        {
            if (char.ToLowerInvariant(text[index]) == char.ToLowerInvariant(first)
                && (index == 0 || !char.IsLetterOrDigit(text[index - 1]) || !char.IsLetterOrDigit(first) || (char.IsUpper(text[index]) && !char.IsUpper(text[index - 1]))))
            {
                return true;
            }
        }

        return false;
    }
}

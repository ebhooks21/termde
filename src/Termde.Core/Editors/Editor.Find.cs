/**
* Editor.Find.cs
* Author: Eric Hooks, 2026
* Purpose: Finding and replacing in an editor: the matches of a search in its text, found once
* for each version of the text and up to a limit; selecting the nearest, next, or previous
* match, going around at the text's ends, and bringing it into view; replacing the selected
* match and going on to the next; and replacing every match as one undo step.
*/

using Termde.Core.Text;
using Termde.Sdk.Text;

namespace Termde.Core.Editors;

/**
* <summary>
* The matches of a search in an editor's text, as far as the editor counts them.
* </summary>
* <param name="Spans">The matches, in order, at most <see cref="Editor.MatchLimit"/>.</param>
* <param name="More">Whether the text holds more matches than the limit let it count.</param>
*/
public sealed record FindMatches(IReadOnlyList<TextSpan> Spans, bool More)
{
    /** <summary>No matches.</summary> */
    public static FindMatches None { get; } = new([], false);

    /**
    * <summary>
    * Finds a match among the spans.
    * </summary>
    * <param name="match">The match.</param>
    * <returns>Its index, or null when it is not one of them.</returns>
    */
    public int? IndexOf(TextSpan match)
    {
        int low = 0;
        int high = Spans.Count - 1;
        while (low <= high)
        {
            int middle = low + ((high - low) / 2);
            int order = Spans[middle].Offset.CompareTo(match.Offset);
            if (order == 0)
            {
                return Spans[middle] == match ? middle : null;
            }

            if (order < 0)
            {
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return null;
    }
}

/**
* <summary>
* The find part of the <see cref="Editor"/>. A search acts on the primary selection, and
* selecting a match leaves it the only selection, as in VS Code.
* </summary>
*/
public sealed partial class Editor
{
    /** <summary>The most matches an editor counts and highlights, as VS Code stops near 20,000.</summary> */
    public const int MatchLimit = 20_000;

    /** <summary>The text as one string while finding, with the version it was read at; null when not finding.</summary> */
    private (long Version, string Text)? _searchText;

    /** <summary>The matches last found: the search, the text's version, and the matches; null when not finding.</summary> */
    private (TextSearch Search, long Version, FindMatches Matches)? _found;

    /**
    * <summary>
    * Finds a search's matches in the text, up to <see cref="MatchLimit"/>; found again only
    * when the search or the text changes.
    * </summary>
    * <param name="search">The search.</param>
    * <returns>The matches.</returns>
    */
    public FindMatches FindAll(TextSearch search)
    {
        ArgumentNullException.ThrowIfNull(search);
        ThrowIfDisposed();
        if (!search.CanMatch)
        {
            return FindMatches.None;
        }

        long version = Text.Version;
        if (_found is { } found && found.Search == search && found.Version == version)
        {
            return found.Matches;
        }

        (List<TextSpan> spans, bool more) = search.FindAll(SearchText(), MatchLimit);
        FindMatches matches = new(spans, more);
        _found = (search, version, matches);
        return matches;
    }

    /**
    * <summary>
    * Which match the primary selection is.
    * </summary>
    * <param name="search">The search.</param>
    * <returns>Its index among <see cref="FindAll"/>'s matches; null when the selection is not one of them.</returns>
    */
    public int? CurrentMatch(TextSearch search)
    {
        Selection primary = Selections.Primary;
        return FindAll(search).IndexOf(TextSpan.FromBounds(primary.Start, primary.End));
    }

    /**
    * <summary>
    * Selects the first match that starts where the primary selection starts or after it, or
    * else the first in the text, as finding does while the query is typed: a match already
    * selected stays selected while it still matches.
    * </summary>
    * <param name="search">The search.</param>
    * <returns>True when a match was selected; false leaves the selections as they were.</returns>
    */
    public bool FindNearest(TextSearch search)
    {
        ArgumentNullException.ThrowIfNull(search);
        ThrowIfDisposed();
        string text = SearchText();
        return Select(search.FindNext(text, Selections.Primary.Start) ?? search.FindNext(text, 0));
    }

    /**
    * <summary>
    * Selects the next match after the primary selection, going around to the text's start.
    * </summary>
    * <param name="search">The search.</param>
    * <returns>True when a match was selected; false leaves the selections as they were.</returns>
    */
    public bool FindNext(TextSearch search)
    {
        ArgumentNullException.ThrowIfNull(search);
        ThrowIfDisposed();
        return Select(NextMatch(search, SearchText(), Selections.Primary));
    }

    /**
    * <summary>
    * Selects the match before the primary selection, going around to the text's end.
    * </summary>
    * <param name="search">The search.</param>
    * <returns>True when a match was selected; false leaves the selections as they were.</returns>
    */
    public bool FindPrevious(TextSearch search)
    {
        ArgumentNullException.ThrowIfNull(search);
        ThrowIfDisposed();
        string text = SearchText();
        return Select(search.FindPrevious(text, Selections.Primary.Start) ?? search.FindPrevious(text, text.Length));
    }

    /**
    * <summary>
    * Replaces the match the primary selection is, then selects the next match after the
    * replacement, as VS Code's Replace does; when the selection is not a match, only selects
    * the next one.
    * </summary>
    * <param name="search">The search.</param>
    * <param name="replacement">What replaces the match; with a regular expression, groups and escapes are put in (<see cref="TextSearch.Expand"/>).</param>
    * <returns>True when a match was replaced.</returns>
    */
    public bool Replace(TextSearch search, string replacement)
    {
        ArgumentNullException.ThrowIfNull(search);
        ArgumentNullException.ThrowIfNull(replacement);
        ThrowIfDisposed();
        string text = SearchText();
        Selection primary = Selections.Primary;
        TextSpan selected = TextSpan.FromBounds(primary.Start, primary.End);
        if (search.FindNext(text, selected.Offset) != selected)
        {
            FindNext(search);
            return false;
        }

        string with = search.Expand(text, selected, replacement);
        Update(() =>
        {
            int end = selected.Offset + with.Length;
            Land([new TextEdit(selected.Offset, selected.Length, with)], [.. Selections.Selections.Select((_, index) => index == Selections.PrimaryIndex ? CaretAt(selected.End) : null)], mergeKey: null);

            // Going on after the replacement, so a match inside it is not found again
            string after = SearchText();
            if ((search.FindNext(after, end) ?? search.FindNext(after, 0)) is { } next)
            {
                Select(next);
            }
            else
            {
                MoveTo(SelectionSet.Caret(end));
            }
        });
        return true;
    }

    /**
    * <summary>
    * Replaces every match in the text, as one undo step; the selections follow the edits.
    * A regular expression that takes too long partway through replaces nothing, rather than
    * the matches found before it stopped.
    * </summary>
    * <param name="search">The search.</param>
    * <param name="replacement">What replaces each match; with a regular expression, groups and escapes are put in (<see cref="TextSearch.Expand"/>).</param>
    * <returns>How many matches were replaced.</returns>
    */
    public int ReplaceAll(TextSearch search, string replacement)
    {
        ArgumentNullException.ThrowIfNull(search);
        ArgumentNullException.ThrowIfNull(replacement);
        ThrowIfDisposed();
        string text = SearchText();
        List<TextSpan> matches = search.FindAll(text).Matches;
        if (matches.Count == 0 || search.Error is not null)
        {
            return 0;
        }

        List<TextEdit> edits = [.. matches.Select(match => new TextEdit(match.Offset, match.Length, search.Expand(text, match, replacement)))];
        Land(edits, [.. Selections.Selections.Select(_ => (Func<TextChangeSet, Selection>?)null)], mergeKey: null);
        return matches.Count;
    }

    /**
    * <summary>
    * Lets go of what finding keeps: the text as one string and the matches, which a large
    * file makes large. Finding again reads them again.
    * </summary>
    */
    public void EndFind()
    {
        _searchText = null;
        _found = null;
    }

    /**
    * <summary>
    * The next match after a selection: the first that starts at its end or after, other
    * than an empty match at an empty selection, which is passed; going around to the
    * text's start.
    * </summary>
    * <param name="search">The search.</param>
    * <param name="text">The text.</param>
    * <param name="selection">The selection.</param>
    * <returns>The match, or null when the text holds none.</returns>
    */
    private static TextSpan? NextMatch(TextSearch search, string text, Selection selection)
    {
        TextSpan current = TextSpan.FromBounds(selection.Start, selection.End);
        TextSpan? next = search.FindNext(text, current.End);
        if (next == current && current.IsEmpty)
        {
            next = current.End < text.Length ? search.FindNext(text, current.End + 1) : null;
        }

        return next ?? search.FindNext(text, 0);
    }

    /**
    * <summary>
    * Selects a match, from its start to its end, as the only selection, and brings it into
    * view: to the middle of the editor when it was out of view.
    * </summary>
    * <param name="match">The match; null selects nothing.</param>
    * <returns>True when there was a match.</returns>
    */
    private bool Select(TextSpan? match)
    {
        if (match is not { } found)
        {
            return false;
        }

        EditorOptions options = Options;
        Update(() =>
        {
            MoveTo(SelectionSet.Of(new Selection(found.Offset, found.End)));
            Center(options);
            Reveal(options.ScrollOff, options);
        });
        return true;
    }

    /**
    * <summary>
    * The text as one string, read once for each version while finding.
    * </summary>
    * <returns>The text.</returns>
    */
    private string SearchText()
    {
        ITextSnapshot text = Text;
        if (_searchText is not { } kept || kept.Version != text.Version)
        {
            kept = (text.Version, text.GetText());
            _searchText = kept;
        }

        return kept.Text;
    }

    /**
    * <summary>
    * The matches the rows between two offsets show, for drawing them: none without a search.
    * </summary>
    * <param name="search">The search, or null.</param>
    * <param name="from">The first offset of interest.</param>
    * <param name="to">The offset after the last of interest.</param>
    * <returns>The matches, sorted, none of them empty.</returns>
    */
    private List<TextSpan> MatchedSpans(TextSearch? search, int from, int to)
    {
        if (search is null)
        {
            return [];
        }

        // Matches do not overlap, so their ends are in order too: the first that ends after the start is found by halves
        IReadOnlyList<TextSpan> spans = FindAll(search).Spans;
        int low = 0;
        int high = spans.Count;
        while (low < high)
        {
            int middle = low + ((high - low) / 2);
            if (spans[middle].End > from)
            {
                high = middle;
            }
            else
            {
                low = middle + 1;
            }
        }

        List<TextSpan> shown = [];
        for (int index = low; index < spans.Count && spans[index].Offset < to; index++)
        {
            if (!spans[index].IsEmpty)
            {
                shown.Add(spans[index]);
            }
        }

        return shown;
    }
}

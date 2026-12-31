/**
* CompletionSession.cs
* Author: Eric Hooks, 2026
* Purpose: The completing of one word: what was asked and answered for it, moved with what is
* typed meanwhile, and what of it matches.
*/

using Termde.Core.Editors;
using Termde.Sdk.Completion;
using Termde.Sdk.Text;

namespace Termde.Core.Completion;

/**
* <summary>
* The edits made since a text was looked at, which move places in it to the text of now.
* </summary>
*/
internal sealed class EditsSince
{
    /** <summary>The edits, in order.</summary> */
    private readonly List<TextChangeSet> _edits = [];

    /**
    * <summary>
    * Adds an edit.
    * </summary>
    * <param name="edit">The edit.</param>
    */
    public void Add(TextChangeSet edit)
    {
        _edits.Add(edit);
    }

    /**
    * <summary>
    * Moves a place.
    * </summary>
    * <param name="offset">The place, in the text looked at.</param>
    * <param name="bias">On which side of text put right there it stays.</param>
    * <returns>The place now.</returns>
    */
    public int Map(int offset, OffsetBias bias)
    {
        foreach (TextChangeSet edit in _edits)
        {
            offset = edit.MapOffset(offset, bias);
        }

        return offset;
    }

    /**
    * <summary>
    * Moves an edit.
    * </summary>
    * <param name="edit">The edit, in the text looked at.</param>
    * <returns>The edit in the text now.</returns>
    */
    public TextEdit Map(TextEdit edit)
    {
        if (edit.Length == 0)
        {
            return edit with { Offset = Map(edit.Offset, OffsetBias.Before) };
        }

        int start = Map(edit.Offset, OffsetBias.After);
        return new TextEdit(start, Math.Max(0, Map(edit.End, OffsetBias.Before) - start), edit.Text);
    }
}

/**
* <summary>
* An answer, and the edits made since it was asked for.
* </summary>
* <param name="Answer">The answer.</param>
* <param name="Edits">The edits.</param>
*/
internal sealed record AnswerSince(CompletionAnswer Answer, EditsSince Edits);

/**
* <summary>
* A completion that matches what is typed.
* </summary>
* <param name="Item">The completion, as answered.</param>
* <param name="Query">What of it is typed.</param>
* <param name="Score">How well it matches.</param>
* <param name="IsWhole">Whether what is typed is all of it.</param>
*/
internal sealed record CompletionMatch(CompletionItem Item, string Query, int Score, bool IsWhole);

/**
* <summary>
* The completing of one word, from its first letter, a character such as a . or the user's
* asking, until the cursor leaves the word.
* </summary>
* <param name="editor">The editor.</param>
* <param name="provider">What knows the completions.</param>
* <param name="path">The file.</param>
* <param name="start">Where the word starts.</param>
* <param name="isAsked">Whether the user asked for it, so nothing found is said.</param>
*/
internal sealed class CompletionSession(Editor editor, ICompletionProvider provider, string path, int start, bool isAsked) : IDisposable
{
    /** <summary>What was found out about completions, by the ones answered.</summary> */
    private readonly Dictionary<CompletionItem, CompletionItem> _resolved = new(ReferenceEqualityComparer.Instance);

    /** <summary>Cancels what is asked for.</summary> */
    private readonly CancellationTokenSource _ending = new();

    /** <summary>The editor.</summary> */
    public Editor Editor { get; } = editor;

    /** <summary>What knows the completions.</summary> */
    public ICompletionProvider Provider { get; } = provider;

    /** <summary>The file.</summary> */
    public string Path { get; } = path;

    /** <summary>Where the word starts, in the text now.</summary> */
    public int Start { get; private set; } = start;

    /** <summary>Whether the user asked for it.</summary> */
    public bool IsAsked { get; set; } = isAsked;

    /** <summary>Whether it stays while nothing of the word is left: it did not start with the word's first letter.</summary> */
    public bool MayBeEmpty { get; init; }

    /** <summary>Whether what is right before the word was deleted, such as the . that asked for its members.</summary> */
    public bool IsCut { get; private set; }

    /** <summary>Whether the user closed the list, so it stays closed for this word.</summary> */
    public bool IsDismissed { get; set; }

    /** <summary>The edits since what is being asked for was; null when nothing is.</summary> */
    public EditsSince? Asking { get; set; }

    /** <summary>Whether more was typed while an answer was waited for.</summary> */
    public bool AsksAgain { get; set; }

    /** <summary>The last answer; null for none yet.</summary> */
    public AnswerSince? Answer { get; set; }

    /** <summary>The completions that match, the best first.</summary> */
    public IReadOnlyList<CompletionMatch> Matches { get; private set; } = [];

    /** <summary>Which of them is selected.</summary> */
    public int Selected { get; set; }

    /** <summary>Whether the user chose which.</summary> */
    public bool IsChosen { get; set; }

    /** <summary>The one selected, with all known about it; null when none matches.</summary> */
    public CompletionItem? SelectedItem => Selected < Matches.Count ? Known(Matches[Selected].Item) : null;

    /** <summary>Canceled when the session ends.</summary> */
    public CancellationToken Ended => _ending.Token;

    /**
    * <summary>
    * Follows an edit.
    * </summary>
    * <param name="edit">The edit.</param>
    */
    public void Follow(TextChangeSet edit)
    {
        IsCut |= edit.Changes.Any(change => change.Offset < Start && change.Offset + change.RemovedText.Length >= Start);
        Start = edit.MapOffset(Start, OffsetBias.Before);
        Asking?.Add(edit);
        Answer?.Edits.Add(edit);
    }

    /**
    * <summary>
    * Gives a completion with all that was found out about it.
    * </summary>
    * <param name="item">The completion, as answered.</param>
    * <returns>The completion.</returns>
    */
    public CompletionItem Known(CompletionItem item)
    {
        return _resolved.GetValueOrDefault(item, item);
    }

    /**
    * <summary>
    * Keeps what was found out about a completion.
    * </summary>
    * <param name="item">The completion, as answered.</param>
    * <param name="resolved">The completion with the rest.</param>
    */
    public void Learn(CompletionItem item, CompletionItem resolved)
    {
        _resolved[item] = resolved;
    }

    /**
    * <summary>
    * Finds what a completion takes the place of now.
    * </summary>
    * <param name="item">The completion.</param>
    * <param name="cursor">Where the cursor is.</param>
    * <returns>The place, up to the cursor at least.</returns>
    */
    public TextSpan ReplacedBy(CompletionItem item, int cursor)
    {
        return item.Replaced is { } replaced && Answer is { } answer
            ? TextSpan.FromBounds(Math.Min(answer.Edits.Map(replaced.Offset, OffsetBias.Before), cursor), Math.Max(answer.Edits.Map(replaced.End, OffsetBias.After), cursor))
            : TextSpan.FromBounds(Math.Min(Start, cursor), cursor);
    }

    /**
    * <summary>
    * Finds the completions that match what is typed now, and selects the best, or the
    * likeliest among those as good.
    * </summary>
    */
    public void Filter()
    {
        Selected = 0;
        IsChosen = false;
        if (Answer is not { } answer)
        {
            Matches = [];
            return;
        }

        ITextSnapshot text = Editor.Text;
        int cursor = Editor.Selections.Primary.Active;
        List<CompletionMatch> matches = [];

        // They nearly all replace the same, so there are few groups
        foreach (IGrouping<int, CompletionItem> group in answer.Answer.Items.GroupBy(item => ReplacedBy(item, cursor).Offset))
        {
            string query = text.GetText(group.Key, cursor - group.Key);
            CompletionItem[] items = [.. group];
            string[] texts = [.. items.Select(item => item.FilterText ?? item.Label)];
            matches.AddRange(CompletionFilter.Match(query, texts).Select(match =>
                new CompletionMatch(items[match.Index], query, match.Score, texts[match.Index].Equals(query, StringComparison.OrdinalIgnoreCase))));
        }

        matches.Sort(Compare);
        Matches = matches;
        if (matches.Count > 0)
        {
            Selected = Math.Max(0, matches.FindIndex(match => match.Item.IsLikeliest && match.Score == matches[0].Score && match.IsWhole == matches[0].IsWhole));
        }
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _ending.Cancel();
        _ending.Dispose();
    }

    /**
    * <summary>
    * Orders two completions.
    * </summary>
    * <param name="first">The one.</param>
    * <param name="second">The other.</param>
    * <returns>Negative when the one comes first, positive when the other does.</returns>
    */
    private static int Compare(CompletionMatch first, CompletionMatch second)
    {
        int order = second.IsWhole.CompareTo(first.IsWhole);
        order = order != 0 ? order : second.Score.CompareTo(first.Score);
        order = order != 0 ? order : string.CompareOrdinal(first.Item.SortText ?? first.Item.Label, second.Item.SortText ?? second.Item.Label);
        order = order != 0 ? order : string.CompareOrdinal(first.Item.Label, second.Item.Label);
        return order != 0 ? order : string.CompareOrdinal(first.Item.Description, second.Item.Description);
    }
}

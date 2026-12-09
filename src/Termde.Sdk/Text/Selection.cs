/**
* Selection.cs
* Author: Eric Hooks, 2026
* Purpose: Cursors and selections as data: one selection (where it was started, where its
* cursor is, what kind it is, and the screen column vertical moves aim for), and the set of
* selections of an editor, one of them the primary, so several cursors need no other model;
* and what one change of them did.
*/

namespace Termde.Sdk.Text;

/**
* <summary>
* What a selection covers between its two ends.
* </summary>
*/
public enum SelectionKind
{
    /** <summary>The text between the two ends: a caret when they are the same.</summary> */
    Character,

    /** <summary>Every line from the one with one end to the one with the other, whole (Vim's linewise Visual mode).</summary> */
    Line,

    /** <summary>A rectangle of screen cells between the two ends, on each line between them (Vim's blockwise Visual mode).</summary> */
    Block,
}

/**
* <summary>
* A cursor and the selection it makes: <paramref name="Anchor"/> is where the selection was
* started and stays, <paramref name="Active"/> is the cursor, which moves. Both are offsets
* between grapheme clusters. In standard editing a selection covers the text between its
* ends and a caret (both ends the same) covers nothing; Vim's Visual mode also covers the
* character the cursor is on. <paramref name="DesiredCell"/> is the screen cell moves up and
* down aim for, so the cursor returns to its column after a shorter line.
* </summary>
* <param name="Anchor">Where the selection was started.</param>
* <param name="Active">The cursor.</param>
* <param name="Kind">What the selection covers.</param>
* <param name="DesiredCell">The cell vertical moves aim for, counted from zero in the line; null for the cursor's own cell, <see cref="EndOfLine"/> for the end of every line (Vim's <c>$</c>).</param>
*/
public readonly record struct Selection(int Anchor, int Active, SelectionKind Kind = SelectionKind.Character, int? DesiredCell = null)
{
    /** <summary>The desired cell that keeps the cursor at the end of each line it moves to.</summary> */
    public const int EndOfLine = int.MaxValue;

    /** <summary>The end that comes first.</summary> */
    public int Start => Math.Min(Anchor, Active);

    /** <summary>The end that comes last.</summary> */
    public int End => Math.Max(Anchor, Active);

    /** <summary>Whether the selection is only a cursor: a character selection whose ends are the same.</summary> */
    public bool IsCaret => Kind == SelectionKind.Character && Anchor == Active;

    /** <summary>Whether the cursor comes before the anchor, as after selecting backwards.</summary> */
    public bool IsReversed => Active < Anchor;

    /**
    * <summary>
    * Creates a caret.
    * </summary>
    * <param name="offset">Where it is.</param>
    * <param name="desiredCell">The cell vertical moves aim for, or null for its own.</param>
    * <returns>The caret.</returns>
    */
    public static Selection Caret(int offset, int? desiredCell = null)
    {
        return new Selection(offset, offset, SelectionKind.Character, desiredCell);
    }

    /**
    * <summary>
    * Moves the cursor and keeps the anchor, as selecting with Shift and an arrow does.
    * </summary>
    * <param name="active">Where the cursor goes.</param>
    * <param name="desiredCell">The cell vertical moves aim for from there, or null for its own.</param>
    * <returns>The selection.</returns>
    */
    public Selection ExtendTo(int active, int? desiredCell = null)
    {
        return this with { Active = active, DesiredCell = desiredCell };
    }

    /**
    * <summary>
    * Finds the selection after a buffer's edit. A caret moves after text inserted where it
    * is, as when typing; a selection grows to include text inserted at either edge; ends
    * inside removed text go to the edge of what replaced it. The desired cell is kept when
    * the cursor did not move, and always when it is <see cref="EndOfLine"/>.
    * </summary>
    * <param name="changes">The edit's changes.</param>
    * <returns>The selection in the text after the edit.</returns>
    */
    public Selection Map(TextChangeSet changes)
    {
        ArgumentNullException.ThrowIfNull(changes);
        if (changes.Changes.Count == 0)
        {
            return this;
        }

        int anchor;
        int active;
        if (Anchor == Active)
        {
            anchor = active = changes.MapOffset(Active, OffsetBias.After);
        }
        else
        {
            // The first end keeps text inserted at it, the last end takes it in: the selection grows
            anchor = changes.MapOffset(Anchor, Anchor < Active ? OffsetBias.Before : OffsetBias.After);
            active = changes.MapOffset(Active, Active < Anchor ? OffsetBias.Before : OffsetBias.After);
        }

        int? desiredCell = DesiredCell == EndOfLine || active == Active ? DesiredCell : null;
        return new Selection(anchor, active, Kind, desiredCell);
    }

    /**
    * <summary>
    * The selection as "anchor-active", with its kind unless it is a character selection,
    * for logs and test messages.
    * </summary>
    * <returns>The text.</returns>
    */
    public override string ToString()
    {
        string kind = Kind == SelectionKind.Character ? string.Empty : $" {Kind}";
        return $"{Anchor}-{Active}{kind}";
    }
}

/**
* <summary>
* The selections of an editor: at least one, sorted by where they start, none overlapping,
* one of them the primary (the one the view follows and single-cursor commands use). Each
* change makes a new set; sets never change. Overlapping selections are merged when a set
* is made: two carets in the same place, a caret at or inside a selection, and selections
* that share text. Selections that only touch stay apart.
* </summary>
*/
public sealed class SelectionSet : IEquatable<SelectionSet>
{
    /** <summary>The selections, sorted and merged.</summary> */
    private readonly Selection[] _selections;

    /**
    * <summary>
    * Creates a set, sorting and merging the selections.
    * </summary>
    * <param name="selections">The selections, at least one, in any order.</param>
    * <param name="primary">The index, in <paramref name="selections"/>, of the primary selection.</param>
    * <exception cref="ArgumentException">There are no selections.</exception>
    * <exception cref="ArgumentOutOfRangeException">The primary index is outside the list.</exception>
    */
    public SelectionSet(IReadOnlyList<Selection> selections, int primary = 0)
    {
        ArgumentNullException.ThrowIfNull(selections);
        if (selections.Count == 0)
        {
            throw new ArgumentException("A selection set needs at least one selection.", nameof(selections));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(primary);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(primary, selections.Count);
        (_selections, PrimaryIndex) = Normalize(selections, primary);
    }

    /** <summary>The selections, sorted by where they start.</summary> */
    public IReadOnlyList<Selection> Selections => _selections;

    /** <summary>How many selections there are.</summary> */
    public int Count => _selections.Length;

    /** <summary>The index of the primary selection in <see cref="Selections"/>.</summary> */
    public int PrimaryIndex { get; }

    /** <summary>The primary selection.</summary> */
    public Selection Primary => _selections[PrimaryIndex];

    /**
    * <summary>
    * Creates a set of one selection.
    * </summary>
    * <param name="selection">The selection.</param>
    * <returns>The set.</returns>
    */
    public static SelectionSet Of(Selection selection)
    {
        return new SelectionSet([selection]);
    }

    /**
    * <summary>
    * Creates a set of one caret.
    * </summary>
    * <param name="offset">Where it is.</param>
    * <returns>The set.</returns>
    */
    public static SelectionSet Caret(int offset)
    {
        return Of(Selection.Caret(offset));
    }

    /**
    * <summary>
    * Adds a selection, merging it with any it overlaps.
    * </summary>
    * <param name="selection">The selection.</param>
    * <param name="makePrimary">Whether it becomes the primary, as a newly added cursor does.</param>
    * <returns>The new set.</returns>
    */
    public SelectionSet Add(Selection selection, bool makePrimary = true)
    {
        return new SelectionSet([.. _selections, selection], makePrimary ? _selections.Length : PrimaryIndex);
    }

    /**
    * <summary>
    * Changes every selection the same way, as a command run at every cursor does, and merges
    * those that now overlap.
    * </summary>
    * <param name="change">The change for one selection.</param>
    * <returns>The new set.</returns>
    */
    public SelectionSet Transform(Func<Selection, Selection> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        return new SelectionSet([.. _selections.Select(change)], PrimaryIndex);
    }

    /**
    * <summary>
    * Keeps only the primary selection, as Escape does with several cursors.
    * </summary>
    * <returns>The new set.</returns>
    */
    public SelectionSet KeepPrimary()
    {
        return Of(Primary);
    }

    /**
    * <summary>
    * Finds the selections after a buffer's edit (see <see cref="Selection.Map"/>), merging
    * those the edit made overlap.
    * </summary>
    * <param name="changes">The edit's changes.</param>
    * <returns>The new set, or this one when the edit changed nothing.</returns>
    */
    public SelectionSet Map(TextChangeSet changes)
    {
        ArgumentNullException.ThrowIfNull(changes);
        return changes.Changes.Count == 0 ? this : Transform(selection => selection.Map(changes));
    }

    /** <inheritdoc/> */
    public bool Equals(SelectionSet? other)
    {
        return other is not null && PrimaryIndex == other.PrimaryIndex && _selections.AsSpan().SequenceEqual(other._selections);
    }

    /** <inheritdoc/> */
    public override bool Equals(object? obj)
    {
        return Equals(obj as SelectionSet);
    }

    /** <inheritdoc/> */
    public override int GetHashCode()
    {
        HashCode hash = new();
        hash.Add(PrimaryIndex);
        foreach (Selection selection in _selections)
        {
            hash.Add(selection);
        }

        return hash.ToHashCode();
    }

    /**
    * <summary>
    * The selections, the primary marked with an asterisk, for logs and test messages.
    * </summary>
    * <returns>The text.</returns>
    */
    public override string ToString()
    {
        return string.Join(", ", _selections.Select((selection, index) => index == PrimaryIndex ? $"*{selection}" : selection.ToString()));
    }

    /**
    * <summary>
    * Sorts selections and merges those that overlap.
    * </summary>
    * <param name="selections">The selections.</param>
    * <param name="primary">The index of the primary one.</param>
    * <returns>The sorted, merged selections and the index of the primary among them.</returns>
    */
    private static (Selection[] Selections, int Primary) Normalize(IReadOnlyList<Selection> selections, int primary)
    {
        (Selection Selection, bool IsPrimary)[] sorted = [.. selections.Select((selection, index) => (selection, index == primary)).OrderBy(entry => entry.selection.Start).ThenBy(entry => entry.selection.End)];
        List<Selection> merged = [];
        int mergedPrimary = 0;
        (Selection current, bool currentIsPrimary) = sorted[0];
        foreach ((Selection next, bool nextIsPrimary) in sorted.Skip(1))
        {
            if (Overlap(current, next))
            {
                // The union, facing the way of the primary if either is, otherwise of the first
                Selection model = nextIsPrimary ? next : current;
                int start = current.Start;
                int end = Math.Max(current.End, next.End);
                current = model.IsReversed ? model with { Anchor = end, Active = start } : model with { Anchor = start, Active = end };

                currentIsPrimary |= nextIsPrimary;
                continue;
            }

            if (currentIsPrimary)
            {
                mergedPrimary = merged.Count;
            }

            merged.Add(current);
            (current, currentIsPrimary) = (next, nextIsPrimary);
        }

        if (currentIsPrimary)
        {
            mergedPrimary = merged.Count;
        }

        merged.Add(current);
        return ([.. merged], mergedPrimary);
    }

    /**
    * <summary>
    * Whether two selections, the first starting no later, must be merged.
    * </summary>
    * <param name="first">The selection that starts first.</param>
    * <param name="second">The other.</param>
    * <returns>True when they share text, or when one is empty and at or inside the other.</returns>
    */
    private static bool Overlap(Selection first, Selection second)
    {
        if (first.Start == first.End || second.Start == second.End)
        {
            return second.Start <= first.End;
        }

        return second.Start < first.End;
    }
}

/**
* <summary>
* Why an editor's selections changed.
* </summary>
*/
public enum SelectionChangeReason
{
    /** <summary>A command, the mouse, or an extension set them.</summary> */
    Set,

    /** <summary>They followed an edit of the text.</summary> */
    Edit,
}

/**
* <summary>
* What one change of an editor's selections did, for the view, undo, and extensions.
* </summary>
* <param name="Before">The selections before.</param>
* <param name="After">The selections after.</param>
* <param name="Reason">Why they changed.</param>
*/
public sealed record SelectionChange(SelectionSet Before, SelectionSet After, SelectionChangeReason Reason);

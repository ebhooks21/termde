/**
* LineChanges.cs
* Author: Eric Hooks, 2026
* Purpose: Which lines of a text differ from the ones version control has, moved with the edits
* until the texts are compared again.
*/

using Termde.Core.Text;
using Termde.Sdk.Text;

namespace Termde.Core.VersionControl;

/** <summary>How a line differs from what version control has.</summary> */
[Flags]
public enum LineChange
{
    /** <summary>It does not.</summary> */
    None = 0,

    /** <summary>It is new.</summary> */
    Added = 1,

    /** <summary>It was another line.</summary> */
    Modified = 2,

    /** <summary>Lines before it are gone: only on the first line, as else the line above says so.</summary> */
    DeletedBefore = 4,

    /** <summary>Lines after it are gone.</summary> */
    DeletedAfter = 8,
}

/**
* <summary>
* The changed lines of a text. It belongs to the editor loop.
* </summary>
*/
public sealed class LineChanges
{
    /** <summary>Each line's change.</summary> */
    private readonly List<LineChange> _lines;

    /**
    * <summary>
    * Creates the changes of a text.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="hunks">Where it differs.</param>
    */
    public LineChanges(ITextSnapshot text, IReadOnlyList<LineHunk> hunks)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(hunks);
        Text = text;
        _lines = [.. Enumerable.Repeat(LineChange.None, text.LineCount)];
        foreach (LineHunk hunk in hunks)
        {
            if (hunk.NewCount == 0)
            {
                _lines[Math.Max(0, hunk.NewStart - 1)] |= hunk.NewStart == 0 ? LineChange.DeletedBefore : LineChange.DeletedAfter;
                continue;
            }

            for (int line = hunk.NewStart; line < hunk.NewStart + hunk.NewCount; line++)
            {
                _lines[line] |= hunk.OldCount == 0 ? LineChange.Added : LineChange.Modified;
            }
        }
    }

    /** <summary>The text the lines are of: the one after the last edit applied.</summary> */
    public ITextSnapshot Text { get; private set; }

    /**
    * <summary>
    * Gives a line's change.
    * </summary>
    * <param name="line">The line, from zero.</param>
    * <returns>How it differs.</returns>
    */
    public LineChange Get(int line)
    {
        return _lines[line];
    }

    /**
    * <summary>
    * Moves the changes with an edit: the lines edited count as modified, or added when there
    * are more of them than before.
    * </summary>
    * <param name="changes">The edit.</param>
    */
    public void Apply(TextChangeSet changes)
    {
        ArgumentNullException.ThrowIfNull(changes);

        // From the end of the text to its start, so each change's lines are still where it says
        foreach (TextChange change in changes.Changes)
        {
            int first = change.Start.Line;
            int removed = change.OldEnd.Line - first;
            int added = change.NewEnd.Line - first;

            // Whole lines taken out leave the one after them as it was
            if (added == 0 && removed > 0 && change.Start.Column == 0 && change.OldEnd.Column == 0)
            {
                _lines.RemoveRange(first, removed);
                continue;
            }

            // A whole line put in above this one leaves this one as it was
            bool isBefore = change.Start.Column == 0 && removed == 0 && added > 0 && change.NewEnd.Column == 0;
            if (!isBefore && (_lines[first] & LineChange.Added) == 0)
            {
                _lines[first] |= LineChange.Modified;
            }

            if (removed > added)
            {
                _lines.RemoveRange(first + 1 + added, removed - added);
            }
            else
            {
                _lines.InsertRange(isBefore ? first : first + removed + 1, Enumerable.Repeat(LineChange.Added, added - removed));
            }
        }

        Text = changes.After;
    }
}

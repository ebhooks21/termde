/**
* VimLineFollower.cs
* Author: Eric Hooks, 2026
* Purpose: Follows the lines :g goes through in Vim mode while its command changes the text,
* fast also when there are very many.
*/
using Termde.Sdk.Text;

namespace Termde.Core.Vim;

/**
* <summary>
* Lines that move as the text changes. Most changes are before all the lines still to go to,
* which then move together.
* </summary>
* <param name="lines">The starts of the lines, in order.</param>
*/
internal sealed class VimLineFollower(List<VimPlace> lines)
{
    /** <summary>How far the lines moved that were not moved one by one.</summary> */
    private int _moved;

    /** <summary>Whether the lines are still in the order of the text, which :m may change.</summary> */
    private bool _isInOrder = true;

    /** <summary>Whether the changes are those of :s, which as in Vim leave the line where the last part of its text is.</summary> */
    public bool IsReplacing { get; set; }

    /** <summary>Which lines are gone.</summary> */
    private readonly HashSet<VimPlace> _gone = [];

    /**
    * <summary>
    * Where a line is now.
    * </summary>
    * <param name="index">Which one.</param>
    * <returns>The line; null when it is gone.</returns>
    */
    public int? Take(int index)
    {
        VimPlace line = lines[index];
        return _gone.Contains(line) ? null : Math.Max(0, line.Line + _moved);
    }

    /**
    * <summary>
    * Follows changes of the text.
    * </summary>
    * <param name="changes">The changes.</param>
    * <param name="next">The first line still to go to.</param>
    */
    public void Follow(TextChangeSet changes, int next)
    {
        if (next >= lines.Count)
        {
            return;
        }

        if (!IsReplacing && changes.After.Length == 0 && changes.Before.Length > 0)
        {
            // The last line there was is deleted without a break, and an empty one is what no text is
            _gone.UnionWith(lines.Skip(next));
            return;
        }

        if (IsReplacing)
        {
            DropJoined(changes, next);
        }

        foreach (TextChange change in changes.Changes)
        {
            // Before all of them, or up to the first one's start: whole lines, such as the one :g was at last
            int first = lines[next].Line + _moved;
            bool isWhole = change is { Start.Column: 0, OldEnd.Column: 0 } && (change.InsertedText.Length == 0 || change.InsertedText.EndsWith('\n'));
            if (_isInOrder && (change.OldEnd.Line < first || (change.OldEnd.Line == first && isWhole)))
            {
                _moved += change.LineDelta;
                continue;
            }

            Settle(next);
            int before = -1;
            for (int index = next; index < lines.Count; index++)
            {
                VimPlace line = lines[index];
                if (_gone.Contains(line))
                {
                    continue;
                }

                if (IsReplacing && line.Line == change.Start.Line)
                {
                    line.Line = change.NewEnd.Line;
                }
                else if (!line.Follow(change, changes.Before))
                {
                    _gone.Add(line);
                    continue;
                }

                line.Column = 0;
                _isInOrder &= line.Line >= before;
                before = line.Line;
            }
        }
    }

    /**
    * <summary>
    * Drops the lines that :s joins to the one before them, which as in Vim are gone.
    * </summary>
    * <param name="changes">The changes, each where it is in the text before all of them.</param>
    * <param name="next">The first line still to go to.</param>
    */
    private void DropJoined(TextChangeSet changes, int next)
    {
        foreach (TextChange change in changes.Changes.Where(change => change.OldEnd.Line > change.Start.Line && change.OldEnd.Line >= lines[next].Line + _moved))
        {
            _gone.UnionWith(lines.Skip(next).Where(line => line.Line + _moved > change.Start.Line && line.Line + _moved <= change.OldEnd.Line));
        }
    }

    /**
    * <summary>
    * Moves each line as far as all have moved together.
    * </summary>
    * <param name="next">The first line still to go to.</param>
    */
    private void Settle(int next)
    {
        if (_moved == 0)
        {
            return;
        }

        for (int index = next; index < lines.Count; index++)
        {
            lines[index].Line += _moved;
        }

        _moved = 0;
    }
}

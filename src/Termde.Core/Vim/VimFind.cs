/**
* VimFind.cs
* Author: Eric Hooks, 2026
* Purpose: Finding a character in the cursor's line: f, F, t, and T, and ; and , that find it
* again.
*/

using Termde.Core.Text;
using Termde.Sdk.Text;

namespace Termde.Core.Vim;

/**
* <summary>
* Which way to look for a character, and where to stop.
* </summary>
* <param name="Backward">True to look to the left (F, T).</param>
* <param name="Till">True to stop next to the character (t, T).</param>
*/
public readonly record struct VimFind(bool Backward, bool Till)
{
    /** <summary>The key that finds this way.</summary> */
    public char Key => (Backward, Till) switch
    {
        (false, false) => 'f',
        (true, false) => 'F',
        (false, true) => 't',
        _ => 'T',
    };

    /**
    * <summary>
    * Makes the motion to a character.
    * </summary>
    * <param name="character">The character, a grapheme cluster.</param>
    * <param name="again">Whether it was found before: next to it already, t and T then go on to the one after.</param>
    * <returns>The motion.</returns>
    */
    internal VimMotion To(string character, bool again)
    {
        VimFind find = this;
        return new VimMotion("vim.find", "Find", Backward ? VimMotionKind.Exclusive : VimMotionKind.Inclusive, [], query => find.Locate(query, character, again));
    }

    /**
    * <summary>
    * Finds the character.
    * </summary>
    * <param name="query">Where from; the count says which one.</param>
    * <param name="character">The character.</param>
    * <param name="again">Whether it was found before.</param>
    * <returns>Where to; null when the line has too few of them.</returns>
    */
    private VimTarget? Locate(VimMotionQuery query, string character, bool again)
    {
        ITextSnapshot text = query.Text;
        int start = TextMotions.LineStart(text, query.Cursor);
        int end = TextMotions.LineEnd(text, query.Cursor);
        int offset = query.Cursor;
        int before = offset;
        bool passesNeighbor = again && Till && query.Times == 1;
        for (int left = query.Times; left > 0;)
        {
            if (Backward ? offset <= start : offset >= end)
            {
                return null;
            }

            before = offset;
            offset = Backward ? TextMotions.PreviousClusterBoundary(text, offset) : TextMotions.NextClusterBoundary(text, offset);
            if (offset < end && !passesNeighbor && IsAt(text, offset, character))
            {
                left--;
            }

            passesNeighbor = false;
        }

        return new VimTarget(Till ? before : offset);
    }

    /**
    * <summary>
    * Whether a character is at an offset.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="offset">The offset, before the line's end.</param>
    * <param name="character">The character.</param>
    * <returns>True when it is.</returns>
    */
    private static bool IsAt(ITextSnapshot text, int offset, string character)
    {
        int length = TextMotions.NextClusterBoundary(text, offset) - offset;
        return length == character.Length && text.GetText(offset, length) == character;
    }
}

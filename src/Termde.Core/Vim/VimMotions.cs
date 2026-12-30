/**
* VimMotions.cs
* Author: Eric Hooks, 2026
* Purpose: Vim's motions as data: what each is called, its keys, whether an operator takes the
* character it ends on or whole lines, and where it goes. The engine moves the cursor,
* extends Visual selections, and gives operators their text by them, so a motion is one entry
* here.
*/

using Termde.Core.Text;
using Termde.Sdk.Text;

namespace Termde.Core.Vim;

/**
* <summary>
* What an operator takes when a motion gives it its text.
* </summary>
*/
public enum VimMotionKind
{
    /** <summary>The text up to where the motion ends, without the character there.</summary> */
    Exclusive,

    /** <summary>The text up to where the motion ends, and the character there.</summary> */
    Inclusive,

    /** <summary>Every line from the cursor's to the one the motion ends on.</summary> */
    Linewise,
}

/**
* <summary>
* What a motion is asked: where it starts, and how.
* </summary>
* <param name="Text">The text.</param>
* <param name="Cursor">Where the cursor is.</param>
* <param name="DesiredCell">The cell moves up and down aim for; null for the cursor's own.</param>
* <param name="Count">The count typed; null for none.</param>
* <param name="TabSize">The cells between tab stops.</param>
* <param name="PastEnd">Whether it may end after a line's last character, as for an operator or in Visual mode; the cursor of Normal mode is always on a character.</param>
*/
public readonly record struct VimMotionQuery(ITextSnapshot Text, int Cursor, int? DesiredCell, int? Count, int TabSize, bool PastEnd)
{
    /** <summary>How often to move: the count, or once.</summary> */
    public int Times => Count ?? 1;
}

/**
* <summary>
* Where a motion goes.
* </summary>
* <param name="Offset">The offset.</param>
* <param name="DesiredCell">The cell moves up and down aim for from there; null for its own.</param>
*/
public readonly record struct VimTarget(int Offset, int? DesiredCell = null);

/**
* <summary>
* A motion.
* </summary>
* <param name="Id">The id of the command that runs it.</param>
* <param name="Title">The command's title.</param>
* <param name="Kind">What an operator takes with it.</param>
* <param name="Keys">Its keys.</param>
* <param name="Find">Finds where it goes; null when it cannot move, which drops the operator waiting for it.</param>
*/
public sealed record VimMotion(string Id, string Title, VimMotionKind Kind, string[] Keys, Func<VimMotionQuery, VimTarget?> Find);

/**
* <summary>
* The motions there are.
* </summary>
*/
public static class VimMotions
{
    /** <summary>To the right in the line: h's opposite, and what x deletes.</summary> */
    public static readonly VimMotion Right = new("vim.right", "Right", VimMotionKind.Exclusive, ["l", "right"], query => InLine(query, MoveRight(query)));

    /** <summary>To the line's first column; its key belongs to a count while one is typed.</summary> */
    public static readonly VimMotion LineStart = new("vim.lineStart", "To Line Start", VimMotionKind.Exclusive, ["0"], query => new VimTarget(TextMotions.LineStart(query.Text, query.Cursor)));

    /** <summary>Every motion.</summary> */
    public static IReadOnlyList<VimMotion> All { get; } =
    [
        new VimMotion("vim.left", "Left", VimMotionKind.Exclusive, ["h", "left"], query => InLine(query, MoveLeft(query))),
        new VimMotion("vim.down", "Down", VimMotionKind.Linewise, ["j", "down"], query => MoveLines(query, query.Times)),
        new VimMotion("vim.up", "Up", VimMotionKind.Linewise, ["k", "up"], query => MoveLines(query, -query.Times)),
        Right,
        LineStart,
        new VimMotion("vim.firstNonBlank", "To First Character of Line", VimMotionKind.Exclusive, ["^"], query => new VimTarget(TextMotions.FirstNonBlank(query.Text, query.Cursor))),
        new VimMotion("vim.lineEnd", "To Line End", VimMotionKind.Inclusive, ["$", "end"], MoveToLineEnd),
        new VimMotion("vim.home", "Home", VimMotionKind.Exclusive, ["home"], query => new VimTarget(TextMotions.LineStart(query.Text, query.Cursor))),
        new VimMotion("vim.nextCharacter", "Next Character", VimMotionKind.Exclusive, ["space"], MoveOn),
        new VimMotion("vim.previousCharacter", "Previous Character", VimMotionKind.Exclusive, ["backspace"], MoveBack),
        new VimMotion("vim.nextLine", "To First Character of Next Line", VimMotionKind.Linewise, ["enter"], MoveToNextLine),
    ];

    /**
    * <summary>
    * Moves by lines toward a cell, as far as there are lines; not at all from the last line
    * down or the first line up.
    * </summary>
    * <param name="query">Where from.</param>
    * <param name="lines">The lines; negative moves up.</param>
    * <returns>Where to; null when there is no line that way.</returns>
    */
    internal static VimTarget? MoveLines(VimMotionQuery query, int lines)
    {
        int line = query.Text.GetPosition(query.Cursor).Line;
        if ((lines > 0 && line == query.Text.LineCount - 1) || (lines < 0 && line == 0))
        {
            return null;
        }

        VerticalMove move = TextMotions.MoveVertically(query.Text, query.Cursor, lines, query.DesiredCell, query.TabSize);
        return new VimTarget(move.Offset, move.DesiredCell);
    }

    /**
    * <summary>
    * The last character of the line an offset is on, where Normal mode's cursor stops.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="offset">The offset.</param>
    * <returns>Where the character starts; the line's start when the line is empty.</returns>
    */
    internal static int LastCharacter(ITextSnapshot text, int offset)
    {
        int end = TextMotions.LineEnd(text, offset);
        return end == TextMotions.LineStart(text, offset) ? end : TextMotions.PreviousClusterBoundary(text, end);
    }

    /**
    * <summary>
    * Where h or l goes: at the line's end already, moves up and down keep to the cell they
    * did before, such as each line's end after $.
    * </summary>
    * <param name="query">Where from.</param>
    * <param name="offset">Where to.</param>
    * <returns>The target.</returns>
    */
    private static VimTarget InLine(VimMotionQuery query, int offset)
    {
        return new VimTarget(offset, offset == query.Cursor ? query.DesiredCell : null);
    }

    /**
    * <summary>
    * Moves left, not past the line's start.
    * </summary>
    * <param name="query">Where from.</param>
    * <returns>Where to.</returns>
    */
    private static int MoveLeft(VimMotionQuery query)
    {
        int start = TextMotions.LineStart(query.Text, query.Cursor);
        int offset = query.Cursor;
        for (int moved = 0; moved < query.Times && offset > start; moved++)
        {
            offset = TextMotions.PreviousClusterBoundary(query.Text, offset);
        }

        return offset;
    }

    /**
    * <summary>
    * Moves right, not past the line's end, or its last character.
    * </summary>
    * <param name="query">Where from.</param>
    * <returns>Where to.</returns>
    */
    private static int MoveRight(VimMotionQuery query)
    {
        int end = query.PastEnd ? TextMotions.LineEnd(query.Text, query.Cursor) : LastCharacter(query.Text, query.Cursor);
        int offset = query.Cursor;
        for (int moved = 0; moved < query.Times && offset < end; moved++)
        {
            offset = TextMotions.NextClusterBoundary(query.Text, offset);
        }

        return offset;
    }

    /**
    * <summary>
    * Moves to the line's end, with a count that many lines down, less one; moves up and down
    * then keep to each line's end.
    * </summary>
    * <param name="query">Where from.</param>
    * <returns>Where to; null when a count asks for lines below the last one.</returns>
    */
    private static VimTarget? MoveToLineEnd(VimMotionQuery query)
    {
        VimMotionQuery fromEnd = query with { DesiredCell = Selection.EndOfLine };
        return query.Times > 1
            ? MoveLines(fromEnd, query.Times - 1)
            : new VimTarget(TextMotions.LineEnd(query.Text, query.Cursor), Selection.EndOfLine);
    }

    /**
    * <summary>
    * Moves on by characters, from a line's last to the next line's first. Where it may end
    * after a line's last character, a line break counts as a character.
    * </summary>
    * <param name="query">Where from.</param>
    * <returns>Where to; null in Normal mode at the text's end.</returns>
    */
    private static VimTarget? MoveOn(VimMotionQuery query)
    {
        ITextSnapshot text = query.Text;
        int offset = query.Cursor;
        for (int moved = 0; moved < query.Times && offset < text.Length; moved++)
        {
            int next = TextMotions.NextClusterBoundary(text, offset);

            // Normal mode's cursor passes over the line break with the character before it
            offset = !query.PastEnd && next < text.Length && text[next] == '\n' && text[offset] != '\n' ? next + 1 : next;
        }

        bool stays = offset == query.Cursor || (offset == text.Length && query.Cursor == LastCharacter(text, query.Cursor));
        return stays && !query.PastEnd ? null : new VimTarget(offset);
    }

    /**
    * <summary>
    * Moves back by characters, from a line's first to the last of the line before. Where it
    * may end after a line's last character, a line break counts as a character.
    * </summary>
    * <param name="query">Where from.</param>
    * <returns>Where to; null in Normal mode at the text's start.</returns>
    */
    private static VimTarget? MoveBack(VimMotionQuery query)
    {
        ITextSnapshot text = query.Text;
        int offset = query.Cursor;
        for (int moved = 0; moved < query.Times && offset > 0; moved++)
        {
            offset = TextMotions.PreviousClusterBoundary(text, offset);
            if (text[offset] == '\n' && !query.PastEnd)
            {
                offset = LastCharacter(text, offset);
            }
        }

        return offset == query.Cursor && !query.PastEnd ? null : new VimTarget(offset);
    }

    /**
    * <summary>
    * Moves down to the first character that is not blank.
    * </summary>
    * <param name="query">Where from.</param>
    * <returns>Where to; null from the last line.</returns>
    */
    private static VimTarget? MoveToNextLine(VimMotionQuery query)
    {
        return MoveLines(query, query.Times) is { } target ? new VimTarget(TextMotions.FirstNonBlank(query.Text, target.Offset)) : null;
    }
}

/**
* VimMotions.cs
* Author: Eric Hooks, 2026
* Purpose: Vim's motions as data: what each is called, its keys, whether an operator takes the
* character it ends on or whole lines, and where it goes. The engine moves the cursor,
* extends Visual selections, and gives operators their text by them, so a motion is one entry
* here.
*/

using Termde.Core.Editors;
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
* <param name="Editor">The editor, for what depends on its view or language.</param>
* <param name="Operator">The operator that waits for the motion; null for a move.</param>
* <param name="Cursor">Where the cursor is.</param>
* <param name="DesiredCell">The cell moves up and down aim for; null for the cursor's own.</param>
* <param name="Count">The count typed; null for none.</param>
* <param name="PastEnd">Whether it may end after a line's last character, as for an operator or in Visual mode; the cursor of Normal mode is always on a character.</param>
*/
public readonly record struct VimMotionQuery(Editor Editor, VimOperator? Operator, int Cursor, int? DesiredCell, int? Count, bool PastEnd)
{
    /** <summary>The text.</summary> */
    public ITextSnapshot Text { get; } = Editor.Text;

    /** <summary>The cells between tab stops.</summary> */
    public int TabSize => Editor.Options.TabSize;

    /** <summary>How often to move: the count, or once.</summary> */
    public int Times => Count ?? 1;
}

/**
* <summary>
* Where a motion goes.
* </summary>
* <param name="Offset">The offset.</param>
* <param name="DesiredCell">The cell moves up and down aim for from there; null for its own.</param>
* <param name="Kind">What an operator takes, when it is not what the motion says: cw takes no blanks after the word.</param>
*/
public readonly record struct VimTarget(int Offset, int? DesiredCell = null, VimMotionKind? Kind = null)
{
    /** <summary>Whether the text ended before the count did: the cursor goes there, and a macro ends.</summary> */
    public bool RunsOut { get; init; }
}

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
public sealed record VimMotion(string Id, string Title, VimMotionKind Kind, string[] Keys, Func<VimMotionQuery, VimTarget?> Find)
{
    /** <summary>Whether an operator takes a line break the motion ends after, as Backspace's does, where other exclusive motions leave it.</summary> */
    public bool TakesLineBreak { get; init; }

    /** <summary>Whether Ctrl-O comes back to where it started.</summary> */
    public bool IsJump { get; init; }

    /** <summary>Whether what an operator deletes with it goes to the numbered registers even within a line.</summary> */
    public bool KeepsNumbered { get; init; }

    /** <summary>Whether it fails when it goes nowhere, which ends a macro.</summary> */
    public bool MustMove { get; init; }
}

/**
* <summary>
* The motions there are.
* </summary>
*/
public static class VimMotions
{
    /** <summary>To the right in the line: h's opposite, and what x deletes.</summary> */
    public static readonly VimMotion Right = new("vim.right", "Right", VimMotionKind.Exclusive, ["l", "right"], query => InLine(query, MoveRight(query))) { MustMove = true };

    /** <summary>To the line's first column; its key belongs to a count while one is typed.</summary> */
    public static readonly VimMotion LineStart = new("vim.lineStart", "To Line Start", VimMotionKind.Exclusive, ["0"], query => new VimTarget(TextMotions.LineStart(query.Text, query.Cursor)));

    /** <summary>To the left (h), which X deletes too.</summary> */
    public static readonly VimMotion Left = new("vim.left", "Left", VimMotionKind.Exclusive, ["h", "left"], query => InLine(query, MoveLeft(query))) { MustMove = true };

    /** <summary>To the line's end ($), which D and C take the text to.</summary> */
    public static readonly VimMotion LineEnd = new("vim.lineEnd", "To Line End", VimMotionKind.Inclusive, ["$", "end"], MoveToLineEnd);

    /** <summary>Every motion.</summary> */
    public static IReadOnlyList<VimMotion> All { get; } =
    [
        Left,
        new VimMotion("vim.down", "Down", VimMotionKind.Linewise, ["j", "down"], query => MoveLines(query, query.Times)),
        new VimMotion("vim.up", "Up", VimMotionKind.Linewise, ["k", "up"], query => MoveLines(query, -query.Times)),
        Right,
        LineStart,
        new VimMotion("vim.firstNonBlank", "To First Character of Line", VimMotionKind.Exclusive, ["^"], query => new VimTarget(FirstNonBlank(query.Text, query.Cursor))),
        LineEnd,
        new VimMotion("vim.home", "Home", VimMotionKind.Exclusive, ["home"], query => new VimTarget(TextMotions.LineStart(query.Text, query.Cursor))),
        new VimMotion("vim.nextCharacter", "Next Character", VimMotionKind.Exclusive, ["space"], MoveOn) { MustMove = true },
        new VimMotion("vim.previousCharacter", "Previous Character", VimMotionKind.Exclusive, ["backspace"], MoveBack) { TakesLineBreak = true, MustMove = true },
        new VimMotion("vim.nextLine", "To First Character of Next Line", VimMotionKind.Linewise, ["enter"], MoveToNextLine),
        new VimMotion("vim.nextWord", "Next Word", VimMotionKind.Exclusive, ["w"], query => ToNextWord(query, isBig: false)) { MustMove = true },
        new VimMotion("vim.nextBigWord", "Next WORD", VimMotionKind.Exclusive, ["W"], query => ToNextWord(query, isBig: true)) { MustMove = true },
        new VimMotion("vim.wordEnd", "End of Word", VimMotionKind.Inclusive, ["e"], query => ToWordEnd(query, isBig: false, staysInWord: false)) { MustMove = true },
        new VimMotion("vim.bigWordEnd", "End of WORD", VimMotionKind.Inclusive, ["E"], query => ToWordEnd(query, isBig: true, staysInWord: false)) { MustMove = true },
        new VimMotion("vim.previousWord", "Previous Word", VimMotionKind.Exclusive, ["b"], query => ToPreviousWord(query, isBig: false)) { MustMove = true },
        new VimMotion("vim.previousBigWord", "Previous WORD", VimMotionKind.Exclusive, ["B"], query => ToPreviousWord(query, isBig: true)) { MustMove = true },
        new VimMotion("vim.previousWordEnd", "End of Previous Word", VimMotionKind.Inclusive, ["g e"], query => ToPreviousWordEnd(query, isBig: false)) { MustMove = true },
        new VimMotion("vim.previousBigWordEnd", "End of Previous WORD", VimMotionKind.Inclusive, ["g E"], query => ToPreviousWordEnd(query, isBig: true)) { MustMove = true },
        new VimMotion("vim.firstLine", "To First Line, or Line of Count", VimMotionKind.Linewise, ["g g"], query => ToLine(query, (query.Count ?? 1) - 1)) { IsJump = true },
        new VimMotion("vim.lastLine", "To Last Line, or Line of Count", VimMotionKind.Linewise, ["G"], query => ToLine(query, (query.Count ?? int.MaxValue) - 1)) { IsJump = true },
        new VimMotion("vim.viewTop", "To Top of View", VimMotionKind.Linewise, ["H"], query => ToViewLine(query, query.Editor.VisibleLines.First + query.Times - 1)) { IsJump = true },
        new VimMotion("vim.viewMiddle", "To Middle of View", VimMotionKind.Linewise, ["M"], query => ToViewLine(query, (query.Editor.VisibleLines.First + query.Editor.VisibleLines.Last) / 2)) { IsJump = true },
        new VimMotion("vim.viewBottom", "To Bottom of View", VimMotionKind.Linewise, ["L"], query => ToViewLine(query, query.Editor.VisibleLines.Last - query.Times + 1)) { IsJump = true },
        new VimMotion("vim.previousParagraph", "Previous Paragraph", VimMotionKind.Exclusive, ["{"], query => ToParagraph(query, -1)) { IsJump = true, KeepsNumbered = true },
        new VimMotion("vim.nextParagraph", "Next Paragraph", VimMotionKind.Exclusive, ["}"], query => ToParagraph(query, 1)) { IsJump = true, KeepsNumbered = true },
        new VimMotion("vim.matchingBracket", "To Matching Bracket", VimMotionKind.Inclusive, ["%"], ToMatchingBracket) { IsJump = true, KeepsNumbered = true },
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
        return MoveLines(query, query.Times) is { } target ? new VimTarget(FirstNonBlank(query.Text, target.Offset)) : null;
    }

    /**
    * <summary>
    * The first character of a line that is not blank; on a line of only blanks, the last one.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="offset">An offset in the line.</param>
    * <returns>Its offset.</returns>
    */
    internal static int FirstNonBlank(ITextSnapshot text, int offset)
    {
        return Math.Min(TextMotions.FirstNonBlank(text, offset), LastCharacter(text, offset));
    }

    /**
    * <summary>
    * Moves to the start of a word further on. cw on a word goes to its end instead, so the
    * blanks after it stay.
    * </summary>
    * <param name="query">Where from.</param>
    * <param name="isBig">True for WORDs.</param>
    * <returns>Where to.</returns>
    */
    private static VimTarget? ToNextWord(VimMotionQuery query, bool isBig)
    {
        if (query.Operator == VimOperators.Change && query.Cursor < TextMotions.LineEnd(query.Text, query.Cursor) && !char.IsWhiteSpace(query.Text[query.Cursor]))
        {
            return ToWordEnd(query, isBig, staysInWord: true) with { Kind = VimMotionKind.Inclusive };
        }

        VimWords words = new(query.Text, query.Cursor, isBig);
        bool found = words.ToNextStart(query.Times, stopsAtLineEnd: query.Operator is not null);
        return new VimTarget(words.Position) { RunsOut = !found };
    }

    /**
    * <summary>
    * Moves to a word's last character.
    * </summary>
    * <param name="query">Where from.</param>
    * <param name="isBig">True for WORDs.</param>
    * <param name="staysInWord">Whether the cursor's word counts from its last character too.</param>
    * <returns>Where to.</returns>
    */
    private static VimTarget ToWordEnd(VimMotionQuery query, bool isBig, bool staysInWord)
    {
        VimWords words = new(query.Text, query.Cursor, isBig);
        bool found = words.ToEnd(query.Times, staysInWord);

        // At the text's end the walk is after the last character
        bool isSelecting = query.PastEnd && query.Operator is null;
        return new VimTarget(isSelecting ? words.Position : Math.Min(words.Position, LastCharacter(query.Text, words.Position))) { RunsOut = !found };
    }

    /**
    * <summary>
    * Moves back to a word's start.
    * </summary>
    * <param name="query">Where from.</param>
    * <param name="isBig">True for WORDs.</param>
    * <returns>Where to; null for an operator when there are not that many.</returns>
    */
    private static VimTarget? ToPreviousWord(VimMotionQuery query, bool isBig)
    {
        VimWords words = new(query.Text, query.Cursor, isBig);
        return words.ToPreviousStart(query.Times) || query.Operator is null ? new VimTarget(words.Position) : null;
    }

    /**
    * <summary>
    * Moves back to a word's last character.
    * </summary>
    * <param name="query">Where from.</param>
    * <param name="isBig">True for WORDs.</param>
    * <returns>Where to; null for an operator when there are not that many.</returns>
    */
    private static VimTarget? ToPreviousWordEnd(VimMotionQuery query, bool isBig)
    {
        VimWords words = new(query.Text, query.Cursor, isBig);
        return words.ToPreviousEnd(query.Times) || query.Operator is null ? new VimTarget(words.Position) : null;
    }

    /**
    * <summary>
    * Moves to a line's first character that is not blank.
    * </summary>
    * <param name="query">Where from.</param>
    * <param name="line">The line, from zero; the nearest there is.</param>
    * <returns>Where to.</returns>
    */
    private static VimTarget ToLine(VimMotionQuery query, int line)
    {
        ITextSnapshot text = query.Text;
        return new VimTarget(FirstNonBlank(text, text.GetLineStart(Math.Clamp(line, 0, text.LineCount - 1))));
    }

    /**
    * <summary>
    * Moves to a line in view, far enough from its edges that it does not scroll; an operator
    * takes the lines up to the edge.
    * </summary>
    * <param name="query">Where from.</param>
    * <param name="line">The line; the nearest in view.</param>
    * <returns>Where to.</returns>
    */
    private static VimTarget ToViewLine(VimMotionQuery query, int line)
    {
        (int first, int last) = query.Editor.VisibleLines;
        int near = Math.Clamp(line, first, last);
        return ToLine(query, query.Operator is null ? query.Editor.KeepInView(near) : near);
    }

    /**
    * <summary>
    * Moves to the empty line before or after a paragraph, or the text's start or end.
    * </summary>
    * <param name="query">Where from.</param>
    * <param name="direction">1 for after, -1 for before.</param>
    * <returns>Where to; null when a count asks for more paragraphs than there are.</returns>
    */
    private static VimTarget? ToParagraph(VimMotionQuery query, int direction)
    {
        ITextSnapshot text = query.Text;
        int line = text.GetPosition(query.Cursor).Line;
        for (int left = query.Times - 1; left >= 0; left--)
        {
            bool isInParagraph = text.GetLineLength(line) > 0;
            while (true)
            {
                int next = line + direction;
                if (next < 0 || next == text.LineCount)
                {
                    if (left > 0)
                    {
                        return null;
                    }

                    break;
                }

                line = next;
                bool isEmpty = text.GetLineLength(line) == 0;
                if (isEmpty && isInParagraph)
                {
                    break;
                }

                isInParagraph |= !isEmpty;
            }
        }

        // The last line has no empty one after it: the paragraph goes up to its last character
        int start = text.GetLineStart(line);
        return direction > 0 && line == text.LineCount - 1 && text.GetLineLength(line) > 0
            ? new VimTarget(LastCharacter(text, start), null, VimMotionKind.Inclusive)
            : new VimTarget(start);
    }

    /**
    * <summary>
    * Moves to the bracket that goes with the next one in the line, or with a count to the
    * line that many percent of the way through the text.
    * </summary>
    * <param name="query">Where from.</param>
    * <returns>Where to; null without a bracket, or past a hundred percent.</returns>
    */
    private static VimTarget? ToMatchingBracket(VimMotionQuery query)
    {
        if (query.Count is not { } percent)
        {
            return query.Editor.FindBracketMatch(query.Cursor) is { } match ? new VimTarget(match) : null;
        }

        long line = (((long)percent * query.Text.LineCount) + 99) / 100;
        return percent > 100 ? null : ToLine(query, (int)line - 1) with { Kind = VimMotionKind.Linewise };
    }
}

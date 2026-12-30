/**
* Editor.Brackets.cs
* Author: Eric Hooks, 2026
* Purpose: Matching brackets: the bracket next to the cursor and the one it goes with, which
* the editor marks and Go to Bracket moves between. The brackets are the language's, and
* those in strings, comments, and regular expressions are left out, as the highlighter tells
* them.
*/

using Termde.Sdk.Syntax;
using Termde.Sdk.Text;

namespace Termde.Core.Editors;

/**
* <summary>
* The matching brackets part of the <see cref="Editor"/>.
* </summary>
*/
public sealed partial class Editor
{
    /** <summary>How many characters are searched for a bracket's match to mark it, so that drawing stays quick.</summary> */
    private const int CharactersSearchedToMark = 200_000;

    /** <summary>The brackets of a language that names none.</summary> */
    private static readonly (char Open, char Close)[] DefaultBrackets = [('(', ')'), ('[', ']'), ('{', '}')];

    /**
    * <summary>
    * Moves each cursor next to a bracket to the bracket it goes with, on the same side of it,
    * so running it again comes back. A cursor inside brackets goes to the one that closes
    * them; one in none stays. Scrolls so the primary cursor shows.
    * </summary>
    */
    public void GoToBracket()
    {
        ThrowIfDisposed();
        ITextSnapshot text = Text;
        SetSelections(Selections.Transform(selection => BracketFrom(text, selection)));
    }

    /**
    * <summary>
    * Finds the bracket that goes with the first one from a place to its line's end, as Vim's
    * % does. A bracket in a string or a comment goes with one in a string or a comment.
    * </summary>
    * <param name="offset">The place.</param>
    * <returns>Where the bracket is; null when the line has none from there, or it has no match.</returns>
    */
    public int? FindBracketMatch(int offset)
    {
        ThrowIfDisposed();
        ITextSnapshot text = Text;
        (char Open, char Close)[] brackets = Brackets();
        for (int at = offset; at < text.Length && text[at] != '\n'; at++)
        {
            char found = text[at];
            foreach ((char open, char close) in brackets)
            {
                if (found == open || found == close)
                {
                    bool isCode = IsCode(text, at);
                    return found == open ? FindClose(text, at + 1, open, close, int.MaxValue, isCode) : FindOpen(text, at, open, close, int.MaxValue, isCode);
                }
            }
        }

        return null;
    }

    /**
    * <summary>
    * Finds the brackets around a place, as Vim's text objects need them: those in code, or,
    * when they are nearer, two in the strings and comments of the place's line.
    * </summary>
    * <param name="offset">The place; a bracket there is not before it.</param>
    * <param name="open">The opening bracket, which need not be one of the language's.</param>
    * <param name="close">The closing one.</param>
    * <returns>Where they are; null when the place is not between two.</returns>
    */
    public (int Open, int Close)? FindEnclosingBrackets(int offset, char open, char close)
    {
        ThrowIfDisposed();
        ITextSnapshot text = Text;

        // Whether the place is in a string has to be known, even just after typing one
        CurrentHighlighter?.GetLine(text.GetPosition(offset).Line);
        (int Open, int Close)? Find(bool isCode, int limit) =>
            FindOpen(text, offset, open, close, limit, isCode) is { } opening && FindClose(text, opening + 1, open, close, limit, isCode) is { } closing && closing >= offset
                ? (opening, closing)
                : null;

        (int Open, int Close)? inCode = Find(isCode: true, int.MaxValue);
        (int Open, int Close)? inLine = Find(isCode: false, limit: 1);
        return inLine is { } near && (inCode is not { } far || near.Open > far.Open) ? near : inCode;
    }

    /**
    * <summary>
    * Finds the next opening bracket in code, unless one that closes comes first, or
    * the place is after one that nothing closes.
    * </summary>
    * <param name="offset">Where to start.</param>
    * <param name="open">The bracket.</param>
    * <param name="close">The one that closes it.</param>
    * <returns>Where it is; null when there is none.</returns>
    */
    public int? FindNextBracket(int offset, char open, char close)
    {
        ThrowIfDisposed();
        ITextSnapshot text = Text;
        if (FindOpen(text, offset, open, close, int.MaxValue) is not null)
        {
            return null;
        }

        TextPosition position = text.GetPosition(offset);
        for (int line = position.Line; line < text.LineCount; line++)
        {
            string content = text.GetLineText(line);
            for (int column = line == position.Line ? position.Column : 0; column < content.Length; column++)
            {
                if ((content[column] == open || content[column] == close) && IsCode(line, column))
                {
                    return content[column] == open ? text.GetLineStart(line) + column : null;
                }
            }
        }

        return null;
    }

    /**
    * <summary>
    * Where Go to Bracket moves a cursor.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="selection">The cursor, or a selection, whose active end counts.</param>
    * <returns>The new cursor; the selection given when it has no bracket to go to.</returns>
    */
    private Selection BracketFrom(ITextSnapshot text, Selection selection)
    {
        int caret = selection.Active;
        if (MatchingBrackets(text, caret, int.MaxValue, IsCursorOnCharacter) is { } pair)
        {
            return Selection.Caret(pair.Match + (caret - pair.At));
        }

        return EnclosingClose(text, caret) is { } close ? Selection.Caret(close) : selection;
    }

    /**
    * <summary>
    * The brackets to mark: the one next to the primary cursor, when it selects nothing, and
    * its match.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="options">The options in effect.</param>
    * <returns>The two brackets, in order; empty when there are none to mark.</returns>
    */
    private List<TextSpan> MarkedBrackets(ITextSnapshot text, EditorOptions options)
    {
        Selection primary = Selections.Primary;
        if (!options.MatchBrackets || !primary.IsCaret || MatchingBrackets(text, primary.Active, CharactersSearchedToMark, IsCursorOnCharacter) is not { } pair)
        {
            return [];
        }

        return [new TextSpan(Math.Min(pair.At, pair.Match), 1), new TextSpan(Math.Max(pair.At, pair.Match), 1)];
    }

    /**
    * <summary>
    * Finds the bracket next to a caret that has a match, the one before it first, and its
    * match.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="caret">The caret.</param>
    * <param name="limit">The characters to search.</param>
    * <param name="onlyAfter">True for only the bracket after the caret, the one under Vim's cursor.</param>
    * <returns>Where the bracket and its match are; null when there is none.</returns>
    */
    private (int At, int Match)? MatchingBrackets(ITextSnapshot text, int caret, int limit, bool onlyAfter)
    {
        (char Open, char Close)[] brackets = Brackets();
        foreach (int at in onlyAfter ? (ReadOnlySpan<int>)[caret] : [caret - 1, caret])
        {
            if (at < 0 || at >= text.Length)
            {
                continue;
            }

            foreach ((char open, char close) in brackets)
            {
                char found = text[at];
                if ((found != open && found != close) || !IsCode(text, at))
                {
                    continue;
                }

                int? match = found == open ? FindClose(text, at + 1, open, close, limit) : FindOpen(text, at, open, close, limit);
                if (match is { } offset)
                {
                    return (at, offset);
                }
            }
        }

        return null;
    }

    /**
    * <summary>
    * Finds the nearest bracket after a caret that closes one before it.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="caret">The caret.</param>
    * <returns>Where it is; null when the caret is in no brackets.</returns>
    */
    private int? EnclosingClose(ITextSnapshot text, int caret)
    {
        int? nearest = null;
        foreach ((char open, char close) in Brackets())
        {
            if (FindOpen(text, caret, open, close, int.MaxValue) is not null
                && FindClose(text, caret, open, close, int.MaxValue) is { } offset
                && (nearest is null || offset < nearest))
            {
                nearest = offset;
            }
        }

        return nearest;
    }

    /**
    * <summary>
    * Finds the bracket that closes the one open at a place, searching forward.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="offset">Where to start, after the opening bracket.</param>
    * <param name="open">The opening bracket.</param>
    * <param name="close">The closing one.</param>
    * <param name="limit">The characters to search.</param>
    * <param name="isCode">True to count brackets in code, false for those in strings and comments.</param>
    * <returns>Where it is; null when it is not found.</returns>
    */
    private int? FindClose(ITextSnapshot text, int offset, char open, char close, int limit, bool isCode = true)
    {
        TextPosition position = text.GetPosition(offset);
        int column = position.Column;
        int depth = 0;
        for (int line = position.Line; line < text.LineCount && limit > 0; line++, column = 0)
        {
            string content = text.GetLineText(line);
            for (int index = column; index < content.Length; index++)
            {
                if ((content[index] == open || content[index] == close) && IsCode(line, index) == isCode)
                {
                    depth += content[index] == open ? 1 : -1;
                    if (depth < 0)
                    {
                        return text.GetLineStart(line) + index;
                    }
                }
            }

            limit -= content.Length + 1;
        }

        return null;
    }

    /**
    * <summary>
    * Finds the bracket open at a place, searching back.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="offset">Where to start; the character before it is the first searched.</param>
    * <param name="open">The opening bracket.</param>
    * <param name="close">The closing one.</param>
    * <param name="limit">The characters to search.</param>
    * <param name="isCode">True to count brackets in code, false for those in strings and comments.</param>
    * <returns>Where it is; null when it is not found.</returns>
    */
    private int? FindOpen(ITextSnapshot text, int offset, char open, char close, int limit, bool isCode = true)
    {
        TextPosition position = text.GetPosition(offset);
        int depth = 0;
        for (int line = position.Line; line >= 0 && limit > 0; line--)
        {
            string content = text.GetLineText(line);
            for (int index = (line == position.Line ? position.Column : content.Length) - 1; index >= 0; index--)
            {
                if ((content[index] == open || content[index] == close) && IsCode(line, index) == isCode)
                {
                    depth += content[index] == close ? 1 : -1;
                    if (depth < 0)
                    {
                        return text.GetLineStart(line) + index;
                    }
                }
            }

            limit -= content.Length + 1;
        }

        return null;
    }

    /**
    * <summary>
    * The language's brackets of one character each, or the usual ones when it names none.
    * </summary>
    * <returns>The brackets.</returns>
    */
    private (char Open, char Close)[] Brackets()
    {
        (char Open, char Close)[] brackets =
        [
            .. (Buffer.Language?.Brackets ?? [])
                .Where(pair => pair is { Open.Length: 1, Close.Length: 1 } && pair.Open != pair.Close)
                .Select(pair => (pair.Open[0], pair.Close[0])),
        ];
        return brackets.Length > 0 ? brackets : DefaultBrackets;
    }

    /**
    * <summary>
    * Whether the character at an offset is code, rather than in a string, a comment, or a
    * regular expression.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="offset">The offset.</param>
    * <returns>True when it is, or nothing tells.</returns>
    */
    private bool IsCode(ITextSnapshot text, int offset)
    {
        TextPosition position = text.GetPosition(offset);
        return IsCode(position.Line, position.Column);
    }

    /**
    * <summary>
    * Whether the character at a place is code. A line not highlighted yet counts as code, so
    * nothing waits for it.
    * </summary>
    * <param name="line">The line.</param>
    * <param name="column">The column, in UTF-16 code units.</param>
    * <returns>True when it is, or nothing tells.</returns>
    */
    private bool IsCode(int line, int column)
    {
        if (CurrentHighlighter?.PeekLine(line) is not { Count: > 0 } spans)
        {
            return true;
        }

        // A long line has many spans, and many brackets asking
        int low = 0;
        int high = spans.Count - 1;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (spans[middle].End <= column)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return spans[low].Kind == SyntaxKind.Other;
    }
}

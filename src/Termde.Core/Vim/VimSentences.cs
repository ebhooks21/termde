/**
* VimSentences.cs
* Author: Eric Hooks, 2026
* Purpose: Vim's sentences, for the text objects is and as: a sentence ends at a period,
* exclamation mark, or question mark, with any closing brackets and quotes after it, that a
* blank or the line's end follows; empty lines end one too, and the blanks between sentences
* are a piece of their own.
*/

using Termde.Sdk.Text;

namespace Termde.Core.Vim;

/**
* <summary>
* Finds sentences, step by step as Vim does, since its special cases come from how it walks.
* </summary>
* <param name="text">The text.</param>
*/
internal sealed class VimSentences(ITextSnapshot text)
{
    /** <summary>What ends a sentence.</summary> */
    private const string Ends = ".!?";

    /** <summary>What may follow its end and still belongs to it.</summary> */
    private const string Closers = ")]\"'";

    /**
    * <summary>
    * Finds the sentences at a cursor.
    * </summary>
    * <param name="query">Where, and what is asked for.</param>
    * <returns>The text.</returns>
    */
    public VimObjectMatch? Find(VimObjectQuery query)
    {
        VimSteps cursor = new(text, query.Cursor);
        int start = query.Cursor;
        ToNext(cursor);
        if (query.IsExtending)
        {
            return Extend(query, cursor, new VimSteps(text, start));
        }

        VimSteps blanks = new(text, start);
        while (blanks.IsOnBlank && blanks.ForwardOverLineEnd())
        {
        }

        bool startsBlank = blanks.Offset == cursor.Offset;
        if (startsBlank)
        {
            start = FirstBlank(start);
        }
        else
        {
            ToPrevious(cursor);
            start = cursor.Offset;
        }

        int count = query.Around ? query.Count * 2 : startsBlank ? query.Count - 1 : query.Count;
        if (count > 0)
        {
            ToEnds(cursor, count, atStart: true);
        }
        else
        {
            cursor.BackOverLineEnd();
        }

        if (query.Around)
        {
            if (startsBlank)
            {
                // The blanks before are taken, so those after are not
                cursor.Offset = FirstBlank(cursor.Offset);
                if (cursor.IsOnBlank)
                {
                    cursor.BackOverLineEnd();
                }
            }
            else if (!cursor.IsOnBlank)
            {
                start = FirstBlank(start);
            }
        }

        if (query.Anchor is not null)
        {
            // A single blank selected already is taken with what comes after it
            return start == cursor.Offset ? Extend(query, cursor, blanks) : new VimObjectMatch(start, cursor.Offset, VimMotionKind.Inclusive);
        }

        bool isAtEnd = !cursor.ForwardOverLineEnd();
        return new VimObjectMatch(start, cursor.Offset, isAtEnd ? VimMotionKind.Inclusive : VimMotionKind.Exclusive);
    }

    /**
    * <summary>
    * Takes more sentences into a Visual selection, on the side its cursor is.
    * </summary>
    * <param name="query">What is asked for, with the selection.</param>
    * <param name="cursor">The cursor, at the next sentence.</param>
    * <param name="place">Where to look for the blanks around it.</param>
    * <returns>The selection.</returns>
    */
    private VimObjectMatch Extend(VimObjectQuery query, VimSteps cursor, VimSteps place)
    {
        int anchor = query.Anchor ?? query.Cursor;
        int start = query.Cursor;
        int count = query.Around ? query.Count * 2 : query.Count;
        bool atStart = true;
        if (start < anchor)
        {
            place.BackOverLineEnd();
            while (place.Offset < start && atStart)
            {
                atStart = place.IsOnBlank;
                if (atStart)
                {
                    place.ForwardOverLineEnd();
                }
            }

            if (!atStart)
            {
                ToPrevious(cursor);
                if (cursor.Offset == start)
                {
                    atStart = true;
                }
                else
                {
                    ToNext(cursor);
                }
            }

            for (; count > 0; count--)
            {
                if (atStart)
                {
                    cursor.Offset = FirstBlank(cursor.Offset);
                }

                if (!atStart || (!query.Around && !cursor.IsOnBlank))
                {
                    ToPrevious(cursor);
                }

                atStart = !atStart;
            }

            return new VimObjectMatch(anchor, cursor.Offset, VimMotionKind.Inclusive, Extends: true);
        }

        place.ForwardOverLineEnd();
        if (place.Offset != cursor.Offset)
        {
            atStart = false;
            while (place.Offset < cursor.Offset && !atStart)
            {
                atStart = !place.IsOnBlank;
                place.ForwardOverLineEnd();
            }

            if (atStart)
            {
                ToPrevious(cursor);
            }
            else
            {
                cursor.Offset = start;
            }
        }

        ToEnds(cursor, count, atStart);
        return new VimObjectMatch(anchor, cursor.Offset, VimMotionKind.Inclusive, Extends: true);
    }

    /**
    * <summary>
    * Goes on over sentences and the blanks between them, each counting as one, to the last
    * character of the last.
    * </summary>
    * <param name="cursor">The cursor, which moves.</param>
    * <param name="count">How many.</param>
    * <param name="atStart">Whether it starts at a sentence rather than at blanks.</param>
    */
    private void ToEnds(VimSteps cursor, int count, bool atStart)
    {
        while (count-- > 0)
        {
            int from = cursor.Offset;
            ToNext(cursor);
            if (atStart)
            {
                cursor.Offset = FirstBlank(cursor.Offset);
            }

            if (count == 0 || atStart)
            {
                cursor.BackOverLineEnd();
            }

            atStart = !atStart;
            if (cursor.Offset == from && from == text.Length)
            {
                return;
            }
        }
    }

    /**
    * <summary>
    * Where the blanks before a place start.
    * </summary>
    * <param name="offset">The place.</param>
    * <returns>The first blank; the place itself without one.</returns>
    */
    private int FirstBlank(int offset)
    {
        VimSteps steps = new(text, offset);
        while (steps.BackOverLineEnd())
        {
            if (!steps.IsOnBlank)
            {
                steps.ForwardOverLineEnd();
                break;
            }
        }

        return steps.Offset;
    }

    /**
    * <summary>
    * Goes to the start of the next sentence, or the text's end.
    * </summary>
    * <param name="cursor">The cursor, which moves.</param>
    */
    private void ToNext(VimSteps cursor)
    {
        if (cursor.Character == VimSteps.LineEnd)
        {
            while (cursor.ForwardOverLineEnd() && cursor.Character == VimSteps.LineEnd)
            {
            }
        }
        else
        {
            BackToEnd(cursor, forward: true);
            if (!ToEndOfSentence(cursor, forward: true))
            {
                return;
            }
        }

        SkipBlanks(cursor);
    }

    /**
    * <summary>
    * Goes back to the start of the sentence, or of the one before when it is there already.
    * </summary>
    * <param name="cursor">The cursor, which moves.</param>
    */
    private void ToPrevious(VimSteps cursor)
    {
        if (cursor.Character == VimSteps.LineEnd)
        {
            while (cursor.BackOverLineEnd() && cursor.Character == VimSteps.LineEnd)
            {
            }
        }
        else
        {
            cursor.BackOverLineEnd();
        }

        BackToEnd(cursor, forward: false);
        if (ToEndOfSentence(cursor, forward: false))
        {
            SkipBlanks(cursor);
        }
    }

    /**
    * <summary>
    * Goes on to the next character that is not blank.
    * </summary>
    * <param name="cursor">The cursor, which moves.</param>
    */
    private static void SkipBlanks(VimSteps cursor)
    {
        while (cursor.IsOnBlank && cursor.ForwardOverLineEnd())
        {
        }
    }

    /**
    * <summary>
    * Goes back over blanks and the marks that end a sentence, so the end before the place is
    * found again.
    * </summary>
    * <param name="cursor">The cursor, which moves.</param>
    * <param name="forward">Whether the next sentence is looked for.</param>
    */
    private void BackToEnd(VimSteps cursor, bool forward)
    {
        bool foundEnd = false;
        while (cursor.IsOnBlank || IsOneOf(cursor.Character, Ends) || IsOneOf(cursor.Character, Closers))
        {
            VimSteps before = new(text, cursor.Offset);
            if (!before.BackOverLineEnd() || (before.IsOnEmptyLine && forward) || foundEnd)
            {
                return;
            }

            foundEnd = IsOneOf(cursor.Character, Ends);
            if (IsOneOf(cursor.Character, Closers) && !IsOneOf(before.Character, Ends) && !IsOneOf(before.Character, Closers))
            {
                return;
            }

            cursor.BackOverLineEnd();
        }
    }

    /**
    * <summary>
    * Goes to where a sentence ends, after its marks, or to an empty line.
    * </summary>
    * <param name="cursor">The cursor, which moves.</param>
    * <param name="forward">Which way to go.</param>
    * <returns>False when the text ended first.</returns>
    */
    private bool ToEndOfSentence(VimSteps cursor, bool forward)
    {
        int first = cursor.Offset;
        while (true)
        {
            if (cursor.Character == VimSteps.LineEnd)
            {
                if (!forward && text.GetPosition(cursor.Offset).Line != text.GetPosition(first).Line)
                {
                    // The sentence starts after the empty line
                    cursor.Forward();
                }

                return true;
            }

            if (IsOneOf(cursor.Character, Ends))
            {
                VimSteps after = new(text, cursor.Offset);
                while (after.Forward() && IsOneOf(after.Character, Closers))
                {
                }

                if (after.IsOnBlank || after.Character == VimSteps.LineEnd)
                {
                    cursor.Offset = after.Offset;
                    if (cursor.Character == VimSteps.LineEnd)
                    {
                        cursor.Forward();
                    }

                    return true;
                }
            }

            if (!(forward ? cursor.ForwardOverLineEnd() : cursor.BackOverLineEnd()))
            {
                return false;
            }
        }
    }

    /**
    * <summary>
    * Whether a character is one of some.
    * </summary>
    * <param name="character">The character.</param>
    * <param name="characters">The others.</param>
    * <returns>True when it is.</returns>
    */
    private static bool IsOneOf(char character, string characters)
    {
        return characters.Contains(character, StringComparison.Ordinal);
    }
}

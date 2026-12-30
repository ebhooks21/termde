/**
* VimWords.cs
* Author: Eric Hooks, 2026
* Purpose: Vim's words: where w, b, e, and ge go, and W, B, E, and gE, whose words end only at
* blanks. A word is a run of letters, digits, and underscores, or a run of other symbols, and
* an empty line is a word too. The text objects iw and aw walk with it too. Standard editing's words are in WordMotions.
*/

using System.Globalization;
using System.Text;
using Termde.Core.Text;
using Termde.Sdk.Text;

namespace Termde.Core.Vim;

/**
* <summary>
* Finds words from a cursor, step by step as Vim does, since its special cases come from how
* it walks: a line's end is a place of its own after the last character, which counts as
* blank.
* </summary>
* <param name="text">The text.</param>
* <param name="cursor">Where to start.</param>
* <param name="isBig">True for WORDs, which only blanks separate.</param>
*/
internal sealed class VimWords(ITextSnapshot text, int cursor, bool isBig)
{
    /** <summary>What a line's end and blanks are.</summary> */
    private const int Blank = 0;

    /** <summary>What a symbol is.</summary> */
    private const int Symbol = 1;

    /** <summary>What a word's character is; scripts written without spaces have numbers of their own above it.</summary> */
    private const int Word = 2;

    /** <summary>Scripts whose words follow others without a space, by their first and last character: each is a kind of its own, as in Vim.</summary> */
    private static readonly (int First, int Last)[] Scripts =
    [
        (0x3040, 0x309f), // Hiragana
        (0x30a0, 0x30ff), // Katakana
        (0x3400, 0x9fff), // Chinese characters
        (0xac00, 0xd7a3), // Hangul
        (0x1f000, 0x1faff), // Emoji
        (0x20000, 0x323af), // More Chinese characters
    ];

    /**
    * <summary>
    * How a step went.
    * </summary>
    */
    private enum Step
    {
        /** <summary>There was nowhere to go.</summary> */
        None,

        /** <summary>To a character of the same line.</summary> */
        Character,

        /** <summary>Onto the line's end, or to another line.</summary> */
        LineEdge,
    }

    /** <summary>Where the walk is.</summary> */
    public int Position { get; private set; } = cursor;

    /** <summary>Whether the walk is on a blank or a line's end.</summary> */
    public bool IsOnBlank => Kind() == Blank;

    /** <summary>Whether the walk is on an empty line.</summary> */
    private bool IsOnEmptyLine => IsAtLineEnd(Position) && IsAtLineStart(Position);

    /**
    * <summary>
    * Goes to the start of the words after the cursor (w).
    * </summary>
    * <param name="count">How many words.</param>
    * <param name="stopsAtLineEnd">Whether the last word ends at its line's end, as for an operator, which takes no line break after it.</param>
    * <returns>False when it started at the text's last character or after it.</returns>
    */
    public bool ToNextStart(int count, bool stopsAtLineEnd)
    {
        while (count-- > 0)
        {
            bool stops = stopsAtLineEnd && count == 0;
            int kind = Kind();
            bool isLastLine = IsOnLastLine();
            Step step = Forward();
            if (step == Step.None || (step == Step.LineEdge && isLastLine))
            {
                return false;
            }

            if (step == Step.LineEdge && stops)
            {
                return true;
            }

            while (kind != Blank && Kind() == kind)
            {
                step = Forward();
                if (step == Step.None || (step == Step.LineEdge && stops))
                {
                    return true;
                }
            }

            while (Kind() == Blank && !IsOnEmptyLine)
            {
                isLastLine = IsOnLastLine();
                step = Forward();
                if (step == Step.None || (step == Step.LineEdge && isLastLine))
                {
                    return true;
                }
            }
        }

        return true;
    }

    /**
    * <summary>
    * Goes to the end of the words after the cursor (e).
    * </summary>
    * <param name="count">How many words.</param>
    * <param name="staysInWord">Whether the word the cursor is on counts even from its last character, as for cw.</param>
    * <param name="stopsOnEmptyLine">Whether an empty line on the way is where it ends.</param>
    * <returns>False when the text ended first.</returns>
    */
    public bool ToEnd(int count, bool staysInWord, bool stopsOnEmptyLine = false)
    {
        for (; count > 0; count--, staysInWord = false)
        {
            int kind = Kind();
            if (Forward() == Step.None)
            {
                return false;
            }

            if (kind != Blank && Kind() == kind)
            {
                if (!Skip(kind, Forward))
                {
                    return false;
                }
            }
            else if (!staysInWord || kind == Blank)
            {
                while (Kind() == Blank && !(stopsOnEmptyLine && IsOnEmptyLine))
                {
                    if (Forward() == Step.None)
                    {
                        return false;
                    }
                }

                if (Kind() == Blank)
                {
                    continue;
                }

                if (!Skip(Kind(), Forward))
                {
                    return false;
                }
            }

            Back();
        }

        return true;
    }

    /**
    * <summary>
    * Goes back to the start of words (b).
    * </summary>
    * <param name="count">How many words.</param>
    * <returns>False when there are not that many; it is then at the text's start.</returns>
    */
    public bool ToPreviousStart(int count)
    {
        for (; count > 0; count--)
        {
            if (Back() == Step.None)
            {
                return false;
            }

            while (Kind() == Blank && !IsOnEmptyLine)
            {
                if (Back() == Step.None)
                {
                    return true;
                }
            }

            if (IsOnEmptyLine)
            {
                continue;
            }

            if (!Skip(Kind(), Back))
            {
                return true;
            }

            Forward();
        }

        return true;
    }

    /**
    * <summary>
    * Goes back to the end of the words before the cursor (ge).
    * </summary>
    * <param name="count">How many words.</param>
    * <returns>False when there are not that many; it is then at the text's start.</returns>
    */
    public bool ToPreviousEnd(int count)
    {
        for (; count > 0; count--)
        {
            int kind = Kind();
            if (Back() == Step.None)
            {
                return false;
            }

            if (kind != Blank && !Skip(kind, Back))
            {
                return true;
            }

            while (Kind() == Blank && !IsOnEmptyLine)
            {
                if (Back() == Step.None)
                {
                    return true;
                }
            }
        }

        return true;
    }

    /**
    * <summary>
    * Goes back to the start of the word or the blanks it is in, within the line.
    * </summary>
    */
    public void ToStartInLine()
    {
        int kind = Kind();
        while (!IsAtLineStart(Position))
        {
            Back();
            if (Kind() != kind)
            {
                Forward();
                return;
            }
        }
    }

    /**
    * <summary>
    * Goes back to the start of the word it is in, or from blanks to that of the word before;
    * at a word's start it stays.
    * </summary>
    * <returns>False at the text's start.</returns>
    */
    public bool ToStart()
    {
        int kind = Kind();
        if (Back() == Step.None)
        {
            return false;
        }

        if (kind == Blank || Kind() == kind)
        {
            while (Kind() == Blank)
            {
                if (IsOnEmptyLine || Back() == Step.None)
                {
                    return true;
                }
            }

            if (!Skip(Kind(), Back))
            {
                return true;
            }
        }

        Forward();
        return true;
    }

    /**
    * <summary>
    * Goes back over the word or the blanks it is in, to where they start in their line.
    * </summary>
    * <returns>False at the text's start.</returns>
    */
    public bool ToEndBefore()
    {
        int kind = Kind();
        Step step = Back();
        if (step == Step.None)
        {
            return false;
        }

        while (step == Step.Character && kind != Blank && Kind() == kind)
        {
            step = Back();
        }

        while (step == Step.Character && Kind() == Blank && !IsOnEmptyLine)
        {
            step = Back();
        }

        if (step != Step.None)
        {
            StepOn();
        }

        return true;
    }

    /**
    * <summary>
    * Steps on to the next character, passing over the end of a line that is not empty.
    * </summary>
    * <returns>False at the text's end.</returns>
    */
    public bool StepOn()
    {
        VimSteps steps = new(text, Position);
        bool stepped = steps.ForwardOverLineEnd();
        Position = steps.Offset;
        return stepped;
    }

    /**
    * <summary>
    * Steps back to the character before, passing over the end of a line that is not empty.
    * </summary>
    * <returns>False at the text's start.</returns>
    */
    public bool StepBack()
    {
        VimSteps steps = new(text, Position);
        bool stepped = steps.BackOverLineEnd();
        Position = steps.Offset;
        return stepped;
    }

    /**
    * <summary>
    * Steps back to the character before in the line.
    * </summary>
    * <returns>False at the line's start.</returns>
    */
    public bool StepBackInLine()
    {
        return !IsAtLineStart(Position) && Back() != Step.None;
    }

    /**
    * <summary>
    * Steps while the character is of a kind.
    * </summary>
    * <param name="kind">The kind.</param>
    * <param name="step">Which way.</param>
    * <returns>False when the text ended first.</returns>
    */
    private bool Skip(int kind, Func<Step> step)
    {
        while (Kind() == kind)
        {
            if (step() == Step.None)
            {
                return false;
            }
        }

        return true;
    }

    /**
    * <summary>
    * Steps on: to the next character, a line's end after its last one, or the next line.
    * </summary>
    * <returns>How it went.</returns>
    */
    private Step Forward()
    {
        if (Position == text.Length)
        {
            return Step.None;
        }

        bool leavesLine = IsAtLineEnd(Position);
        Position = TextMotions.NextClusterBoundary(text, Position);
        return leavesLine || IsAtLineEnd(Position) ? Step.LineEdge : Step.Character;
    }

    /**
    * <summary>
    * Steps back: to the character before, or the end of the line before.
    * </summary>
    * <returns>How it went.</returns>
    */
    private Step Back()
    {
        if (Position == 0)
        {
            return Step.None;
        }

        bool leavesLine = IsAtLineStart(Position);
        Position = TextMotions.PreviousClusterBoundary(text, Position);
        return leavesLine ? Step.LineEdge : Step.Character;
    }

    /**
    * <summary>
    * What the character the walk is on is.
    * </summary>
    * <returns>Its kind.</returns>
    */
    private int Kind()
    {
        if (IsAtLineEnd(Position))
        {
            return Blank;
        }

        char first = text[Position];
        Rune rune = char.IsHighSurrogate(first) && Position + 1 < text.Length && char.IsLowSurrogate(text[Position + 1])
            ? new Rune(first, text[Position + 1])
            : Rune.IsValid(first) ? new Rune(first) : Rune.ReplacementChar;
        return isBig && !Rune.IsWhiteSpace(rune) ? Symbol : KindOf(rune);
    }

    /**
    * <summary>
    * Where the word before a line's end starts, blanks after it passed over, as Ctrl-W deletes it.
    * </summary>
    * <param name="line">The line, up to the cursor.</param>
    * <returns>Where in the line; 0 when it has only blanks.</returns>
    */
    public static int StartOfLast(string line)
    {
        int[] starts = StringInfo.ParseCombiningCharacters(line);
        int index = starts.Length;
        while (index > 0 && KindAt(index - 1) == Blank)
        {
            index--;
        }

        int kind = index > 0 ? KindAt(index - 1) : Blank;
        while (index > 0 && KindAt(index - 1) == kind)
        {
            index--;
        }

        return index < starts.Length ? starts[index] : line.Length;

        int KindAt(int at)
        {
            return KindOf(Rune.TryGetRuneAt(line, starts[at], out Rune rune) ? rune : Rune.ReplacementChar);
        }
    }

    /**
    * <summary>
    * What a character is: a blank, a symbol, or of a word, by its script.
    * </summary>
    * <param name="rune">The character.</param>
    * <returns>A number that is the same for characters of one word.</returns>
    */
    private static int KindOf(Rune rune)
    {
        if (Rune.IsWhiteSpace(rune))
        {
            return Blank;
        }

        int script = Array.FindIndex(Scripts, range => rune.Value >= range.First && rune.Value <= range.Last);
        return script >= 0 ? Word + 1 + script : WordMotions.IsWordCharacter(rune) ? Word : Symbol;
    }

    /**
    * <summary>
    * Whether an offset is after a line's last character.
    * </summary>
    * <param name="offset">The offset.</param>
    * <returns>True when it is.</returns>
    */
    private bool IsAtLineEnd(int offset)
    {
        return offset == text.Length || text[offset] == '\n';
    }

    /**
    * <summary>
    * Whether an offset is at a line's start.
    * </summary>
    * <param name="offset">The offset.</param>
    * <returns>True when it is.</returns>
    */
    private bool IsAtLineStart(int offset)
    {
        return offset == 0 || text[offset - 1] == '\n';
    }

    /**
    * <summary>
    * Whether the walk is on the text's last line.
    * </summary>
    * <returns>True when it is.</returns>
    */
    private bool IsOnLastLine()
    {
        return text.GetPosition(Position).Line == text.LineCount - 1;
    }
}

/**
* VimCompletion.cs
* Author: Eric Hooks, 2026
* Purpose: Finds the words that can complete the one before the cursor, for Ctrl-N and Ctrl-P
* in Insert mode.
*/

using System.Text;
using Termde.Core.Text;
using Termde.Sdk.Text;

namespace Termde.Core.Vim;

/**
* <summary>
* A completion being gone through.
* </summary>
* <param name="Typed">The part of the word that was typed.</param>
* <param name="Words">The words found, in the order they are shown.</param>
* <param name="Backward">Whether they were looked for from the cursor back.</param>
*/
internal sealed record VimCompletion(string Typed, IReadOnlyList<string> Words, bool Backward)
{
    /** <summary>How many characters are looked through at most, so a key press does not take long among very large files.</summary> */
    public const int MostSearched = 5_000_000;

    /** <summary>How many things were typed before it.</summary> */
    public required int Before { get; init; }

    /** <summary>What is in the text now: the part typed, or one of the words.</summary> */
    public required string Shown { get; init; }

    /** <summary>Which word that is, from 1; 0 for the part typed.</summary> */
    public int Index { get; init; }

    /**
    * <summary>
    * The part of a word before a cursor.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="cursor">The cursor.</param>
    * <returns>The part; empty when no word ends there.</returns>
    */
    public static string WordBefore(ITextSnapshot text, int cursor)
    {
        int start = TextMotions.LineStart(text, cursor);
        string line = text.GetText(start, cursor - start);
        int word = line.Length;
        while (word > 0 && Rune.DecodeLastFromUtf16(line.AsSpan(0, word), out Rune rune, out int length) == System.Buffers.OperationStatus.Done && WordMotions.IsWordCharacter(rune))
        {
            word -= length;
        }

        return line[word..];
    }

    /**
    * <summary>
    * Finds the words that start with a part, each once: those from the cursor on to the text's
    * end, or back to its start, then the rest of the text, and then the other texts.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="cursor">The cursor; the word it is in is left out, unless it is typed over.</param>
    * <param name="part">What they start with; when empty, words of one character are left out.</param>
    * <param name="others">The other texts.</param>
    * <param name="ignoresCase">Whether a word may start with the part in another case.</param>
    * <param name="backward">Whether to go back from the cursor.</param>
    * <param name="typesOver">Whether the rest of the word at the cursor is typed over, so the word itself can complete it.</param>
    * <returns>The words, without the part itself.</returns>
    */
    public static IReadOnlyList<string> FindWords(ITextSnapshot text, int cursor, string part, IEnumerable<ITextSnapshot> others, bool ignoresCase, bool backward, bool typesOver)
    {
        List<string> found = [];
        HashSet<string> seen = new(StringComparer.Ordinal) { part };
        int searched = 0;
        int at = text.GetPosition(cursor).Line;
        int column = cursor - text.GetLineStart(at);
        List<(int Start, string Word)> here = WordsOf(text.GetLineText(at));
        IEnumerable<string> before = here.Where(word => word.Start + word.Word.Length < column || (part.Length == 0 && word.Start < column)).Select(word => word.Word);
        IEnumerable<string> after = here.Where(word => part.Length == 0 ? word.Start >= column : word.Start > column || (typesOver && !backward && IsAtCursor(word))).Select(word => word.Word);

        Take(backward ? before.Reverse() : after);
        foreach (int line in backward ? Down(at - 1, 0) : Up(at + 1, text.LineCount - 1))
        {
            TakeLine(text, line);
        }

        foreach (int line in backward ? Down(text.LineCount - 1, at + 1) : Up(0, at - 1))
        {
            TakeLine(text, line);
        }

        Take(backward ? after.Reverse() : before);
        if (typesOver && found.Count == 0)
        {
            Take(here.Where(IsAtCursor).Select(word => word.Word));
        }

        foreach (ITextSnapshot other in others)
        {
            foreach (int line in backward ? Down(other.LineCount - 1, 0) : Up(0, other.LineCount - 1))
            {
                TakeLine(other, line);
            }
        }

        return found;

        bool IsAtCursor((int Start, string Word) word)
        {
            return word.Start <= column && word.Start + word.Word.Length >= column;
        }

        void TakeLine(ITextSnapshot from, int line)
        {
            searched += from.GetLineLength(line) + 1;
            if (searched <= MostSearched)
            {
                IEnumerable<string> words = WordsOf(from.GetLineText(line)).Select(word => word.Word);
                Take(backward ? words.Reverse() : words);
            }
        }

        void Take(IEnumerable<string> words)
        {
            foreach (string word in words)
            {
                if ((part.Length > 0 || word.EnumerateRunes().Skip(1).Any()) && word.StartsWith(part, ignoresCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) && seen.Add(word))
                {
                    found.Add(word);
                }
            }
        }
    }

    /**
    * <summary>
    * The words of a line, and where they start.
    * </summary>
    * <param name="line">The line.</param>
    * <returns>The words, from left to right.</returns>
    */
    private static List<(int Start, string Word)> WordsOf(string line)
    {
        List<(int Start, string Word)> words = [];
        int start = -1;
        int offset = 0;
        foreach (Rune rune in line.EnumerateRunes())
        {
            if (WordMotions.IsWordCharacter(rune))
            {
                start = start < 0 ? offset : start;
            }
            else if (start >= 0)
            {
                words.Add((start, line[start..offset]));
                start = -1;
            }

            offset += rune.Utf16SequenceLength;
        }

        if (start >= 0)
        {
            words.Add((start, line[start..]));
        }

        return words;
    }

    /**
    * <summary>
    * The numbers from one up to another.
    * </summary>
    * <param name="first">The first.</param>
    * <param name="last">The last; none when it is smaller.</param>
    * <returns>The numbers.</returns>
    */
    private static IEnumerable<int> Up(int first, int last)
    {
        for (int number = first; number <= last; number++)
        {
            yield return number;
        }
    }

    /**
    * <summary>
    * The numbers from one down to another.
    * </summary>
    * <param name="first">The first.</param>
    * <param name="last">The last; none when it is greater.</param>
    * <returns>The numbers.</returns>
    */
    private static IEnumerable<int> Down(int first, int last)
    {
        for (int number = first; number >= last; number--)
        {
            yield return number;
        }
    }
}

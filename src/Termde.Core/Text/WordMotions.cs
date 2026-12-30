/**
* WordMotions.cs
* Author: Eric Hooks, 2026
* Purpose: Standard editing's words, as VS Code has them: moving back to a word's start and on
* to a word's end, the word a double click selects, and which characters make words, for
* finding whole words. A word is a run of letters, digits, and underscores, or a run of other
* symbols; spaces are passed over, and a line break is a stop of its own. Vim's words (w, b,
* e, and WORDs) are in VimWords.
*/

using System.Globalization;
using System.Text;
using Termde.Sdk.Text;

namespace Termde.Core.Text;

/**
* <summary>
* Word moves over a snapshot. Offsets are between grapheme clusters, and each cluster belongs
* to the class of its first character.
* </summary>
*/
public static class WordMotions
{
    /**
    * <summary>
    * What a cluster is, for words.
    * </summary>
    */
    private enum CharacterClass
    {
        /** <summary>A letter, digit, combining mark, or underscore: part of a word.</summary> */
        Word,

        /** <summary>A space, tab, or other blank that is not a line break.</summary> */
        Space,

        /** <summary>Any other symbol; a run of them is a word of its own, such as "->".</summary> */
        Symbol,

        /** <summary>A line break.</summary> */
        LineBreak,
    }

    /**
    * <summary>
    * Gets where moving back by a word goes: over the spaces before the cursor, then to the
    * start of the word before them. At a line's start, it goes to the end of the line before;
    * after spaces at a line's start, to the line's start.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="offset">Where the cursor is.</param>
    * <returns>The offset; zero at the text's start.</returns>
    * <exception cref="ArgumentOutOfRangeException">The offset is outside the text.</exception>
    */
    public static int PreviousWordStart(ITextSnapshot text, int offset)
    {
        TextMotions.CheckOffset(text, offset);
        if (offset == 0)
        {
            return 0;
        }

        int before = TextMotions.PreviousClusterBoundary(text, offset);
        if (Classify(text, before) == CharacterClass.LineBreak)
        {
            return before;
        }

        int position = offset;
        while (position > 0 && Classify(text, TextMotions.PreviousClusterBoundary(text, position)) == CharacterClass.Space)
        {
            position = TextMotions.PreviousClusterBoundary(text, position);
        }

        if (position == 0)
        {
            return 0;
        }

        CharacterClass kind = Classify(text, TextMotions.PreviousClusterBoundary(text, position));
        if (kind == CharacterClass.LineBreak)
        {
            return position;
        }

        while (position > 0 && Classify(text, TextMotions.PreviousClusterBoundary(text, position)) == kind)
        {
            position = TextMotions.PreviousClusterBoundary(text, position);
        }

        return position;
    }

    /**
    * <summary>
    * Gets where moving on by a word goes: over the spaces after the cursor, then to the end
    * of the word after them. At a line's end, it goes to the start of the next line; before
    * spaces at a line's end, to the line's end.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="offset">Where the cursor is.</param>
    * <returns>The offset; the text's length at its end.</returns>
    * <exception cref="ArgumentOutOfRangeException">The offset is outside the text.</exception>
    */
    public static int NextWordEnd(ITextSnapshot text, int offset)
    {
        TextMotions.CheckOffset(text, offset);
        if (offset == text.Length)
        {
            return offset;
        }

        if (Classify(text, offset) == CharacterClass.LineBreak)
        {
            return offset + 1;
        }

        int position = offset;
        while (position < text.Length && Classify(text, position) == CharacterClass.Space)
        {
            position = TextMotions.NextClusterBoundary(text, position);
        }

        if (position == text.Length)
        {
            return position;
        }

        CharacterClass kind = Classify(text, position);
        if (kind == CharacterClass.LineBreak)
        {
            return position;
        }

        while (position < text.Length && Classify(text, position) == kind)
        {
            position = TextMotions.NextClusterBoundary(text, position);
        }

        return position;
    }

    /**
    * <summary>
    * Gets the word at an offset, as a double click selects it: the run of clusters of the
    * same class as the one after the offset (the one before it at a line's end), within the
    * line. A run of spaces counts too.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="offset">The offset.</param>
    * <returns>The word's start and end; both the offset itself on an empty line.</returns>
    * <exception cref="ArgumentOutOfRangeException">The offset is outside the text.</exception>
    */
    public static (int Start, int End) WordAt(ITextSnapshot text, int offset)
    {
        TextMotions.CheckOffset(text, offset);
        int start = offset;
        if (offset == text.Length || Classify(text, offset) == CharacterClass.LineBreak)
        {
            if (offset == 0 || Classify(text, TextMotions.PreviousClusterBoundary(text, offset)) == CharacterClass.LineBreak)
            {
                return (offset, offset);
            }

            start = TextMotions.PreviousClusterBoundary(text, offset);
        }

        CharacterClass kind = Classify(text, start);
        while (start > 0 && Classify(text, TextMotions.PreviousClusterBoundary(text, start)) == kind)
        {
            start = TextMotions.PreviousClusterBoundary(text, start);
        }

        int end = start;
        while (end < text.Length && Classify(text, end) == kind)
        {
            end = TextMotions.NextClusterBoundary(text, end);
        }

        return (start, end);
    }

    /**
    * <summary>
    * Classifies the cluster that starts at an offset by its first character.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="offset">The cluster's start, before the text's end.</param>
    * <returns>Its class.</returns>
    */
    private static CharacterClass Classify(ITextSnapshot text, int offset)
    {
        char first = text[offset];
        if (first == '\n')
        {
            return CharacterClass.LineBreak;
        }

        Rune rune = char.IsHighSurrogate(first) && offset + 1 < text.Length && char.IsLowSurrogate(text[offset + 1])
            ? new Rune(first, text[offset + 1])
            : Rune.IsValid(first) ? new Rune(first) : Rune.ReplacementChar;
        if (Rune.IsWhiteSpace(rune))
        {
            return CharacterClass.Space;
        }

        return IsWordCharacter(rune) ? CharacterClass.Word : CharacterClass.Symbol;
    }

    /**
    * <summary>
    * Whether a character is part of a word: a letter, a digit, a combining mark, or a
    * connector such as the underscore.
    * </summary>
    * <param name="rune">The character.</param>
    * <returns>True for a word's character.</returns>
    */
    public static bool IsWordCharacter(Rune rune)
    {
        return Rune.IsLetterOrDigit(rune)
            || Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.ConnectorPunctuation;
    }
}

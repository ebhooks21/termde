/**
* VimEngine.Characters.cs
* Author: Eric Hooks, 2026
* Purpose: Vim's changes that are not operators: p and P, which put the text kept, r, ~, J, and
* gJ.
*/

using System.Text;
using Termde.Core.Editors;
using Termde.Core.Text;
using Termde.Sdk.Text;

namespace Termde.Core.Vim;

/**
* <summary>
* The part of the <see cref="VimEngine"/> that puts text, replaces characters, and joins lines.
* </summary>
*/
public sealed partial class VimEngine
{
    /**
    * <summary>
    * Puts a register's text beside the cursor, as often as the count, or in place of the Visual
    * selection.
    * </summary>
    * <param name="after">True to put it after the cursor (p). In place of a selection, that keeps the text selected in its stead.</param>
    */
    public void Put(bool after)
    {
        WithRegister(_input.Register, () => Command((editor, count) =>
        {
            VimText? text = ReadRegister(_register);
            Put(editor, count, after);
            if (_returnsTo is not null && text is { Kind: SelectionKind.Character, Lines: [{ Length: > 0 }] })
            {
                // Typing goes on after the text
                editor.SetSelections(SelectionSet.Caret(TextMotions.NextClusterBoundary(editor.Text, editor.Selections.Primary.Active)));
            }
        }));
    }

    /**
    * <summary>
    * Puts a register's text, which is there to be read.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="count">How often; null for once.</param>
    * <param name="after">Whether after the cursor.</param>
    */
    private void Put(Editor editor, int? count, bool after)
    {
        if (_input.Operator is not null || ReadRegister(_register) is null)
        {
            if (_register != VimRegisters.BlackHole)
            {
                Fail();
            }

            return;
        }

        if (!editor.IsVisual)
        {
            Make(
                editor,
                new VimChange((at, times) =>
                {
                    ReadRegister(_register)?.Put(at, after, Math.Min(times ?? 1, MostRepetitions));
                    return true;
                }),
                count);
            return;
        }

        Make(
            editor,
            OnSelection(editor, (at, range, times) =>
            {
                VimText replaced = VimText.Of(at.Text, range);
                ReadRegister(_register)?.PutOver(at, range, Math.Min(times ?? 1, MostRepetitions));
                if (after)
                {
                    _registers.Delete(null, replaced, numbered: false);
                }
            }),
            count);
    }

    /**
    * <summary>
    * Waits for a character, and puts it in place of the one at the cursor, as many as the
    * count, or of each one selected. Enter breaks the line there.
    * </summary>
    */
    public void ReplaceCharacter()
    {
        Await("r", character => Command((editor, count) =>
        {
            if (editor.IsVisual)
            {
                Make(editor, OnSelection(editor, (at, range, _) => ReplaceEach(at, range, character)), null);
            }
            else if (_input.Operator is null)
            {
                Make(editor, new VimChange((at, times) => ReplaceNext(at, times ?? 1, character)), count);
            }
        }));
    }

    /**
    * <summary>
    * Swaps the case of the characters from the cursor on, as many as the count, and goes on
    * after them.
    * </summary>
    */
    public void SwapCase()
    {
        Command((editor, count) =>
        {
            if (_input.Operator is null && !editor.IsVisual)
            {
                Make(
                    editor,
                    new VimChange((at, times) =>
                    {
                        ITextSnapshot text = at.Text;
                        int start = at.Selections.Primary.Active;
                        int end = After(text, start, times ?? 1, out _);
                        string swapped = VimCases.Convert(text.GetText(start, end - start), VimCase.Swapped);
                        at.Edit(end > start ? [new TextEdit(start, end - start, swapped)] : [], _ => SelectionSet.Caret(start + swapped.Length));
                        return end > start;
                    }),
                    count);
            }
        });
    }

    /**
    * <summary>
    * Joins the cursor's line and those below it, as many as the count and at least two, or
    * the lines of the Visual selection.
    * </summary>
    * <param name="spaces">Whether the indentation of the lines joined becomes one space (J); otherwise nothing else changes (gJ).</param>
    */
    public void JoinLines(bool spaces)
    {
        Command((editor, count) =>
        {
            if (editor.IsVisual)
            {
                Make(editor, OnSelection(editor, (at, range, _) => Join(at, range.FirstLine, Math.Max(range.LastLine, range.FirstLine + 1), spaces)), null);
            }
            else if (_input.Operator is null)
            {
                Make(
                    editor,
                    new VimChange((at, times) =>
                    {
                        int line = at.Text.GetPosition(at.Selections.Primary.Active).Line;
                        return Join(at, line, (int)Math.Min(int.MaxValue, line + (long)Math.Max(times ?? 1, 2) - 1), spaces);
                    }),
                    count);
            }
        });
    }

    /**
    * <summary>
    * Joins lines, as far as there are any, with the cursor where the last one was joined.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="first">The first line.</param>
    * <param name="last">The last line.</param>
    * <param name="spaces">Whether their indentation becomes one space. There is none before a closing parenthesis, after a blank, and beside an empty line.</param>
    * <returns>False when there is nothing below the first line.</returns>
    */
    private static bool Join(Editor editor, int first, int last, bool spaces)
    {
        ITextSnapshot text = editor.Text;
        last = Math.Min(last, text.LineCount - 1);
        if (last <= first)
        {
            editor.SetSelections(SelectionSet.Caret(editor.Selections.Primary.Active));
            return false;
        }

        List<TextEdit> edits = [];
        int joined = text.GetLineLength(first);
        int cursor = text.GetLineStart(first) + joined;
        char ending = joined > 0 ? text[cursor - 1] : ' ';
        for (int line = first + 1; line <= last; line++)
        {
            int start = text.GetLineStart(line);
            int end = start + text.GetLineLength(line);
            int written = spaces ? TextMotions.FirstNonBlank(text, start) : start;
            bool isApart = spaces && written < end && text[written] != ')' && ending is not (' ' or '\t');
            edits.Add(new TextEdit(start - 1, written - start + 1, isApart ? " " : string.Empty));
            cursor = text.GetLineStart(first) + joined;
            joined += end - written + (isApart ? 1 : 0);
            ending = end > written ? text[end - 1] : ending;
        }

        editor.Edit(edits, _ => SelectionSet.Caret(cursor));
        return true;
    }

    /**
    * <summary>
    * Replaces the characters from the cursor on by another, or by one line break.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="count">How many.</param>
    * <param name="character">The character.</param>
    * <returns>False when the line has not that many.</returns>
    */
    private static bool ReplaceNext(Editor editor, int count, string character)
    {
        int start = editor.Selections.Primary.Active;
        int end = After(editor.Text, start, count, out int found);
        if (found < count)
        {
            return false;
        }

        if (character == "\n")
        {
            editor.SetSelections(SelectionSet.Of(new Selection(start, end)));
            editor.NewLine();
            StepBack(editor);
            return true;
        }

        int last = start + (character.Length * (count - 1));
        editor.Edit([new TextEdit(start, end - start, string.Concat(Enumerable.Repeat(character, count)))], _ => SelectionSet.Caret(last));
        return true;
    }

    /**
    * <summary>
    * Replaces each character of a Visual selection by another; line breaks stay.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="range">What the selection covers.</param>
    * <param name="character">The character.</param>
    */
    private static void ReplaceEach(Editor editor, VimRange range, string character)
    {
        ITextSnapshot text = editor.Text;
        List<TextEdit> edits = [];
        foreach (TextSpan span in range.Spans)
        {
            StringBuilder replaced = new();
            for (int offset = span.Offset; offset < span.End; offset = TextMotions.NextClusterBoundary(text, offset))
            {
                replaced.Append(text[offset] == '\n' ? "\n" : character);
            }

            if (!span.IsEmpty)
            {
                edits.Add(new TextEdit(span.Offset, span.Length, replaced.ToString()));
            }
        }

        int start = range.Spans[0].Offset;
        editor.Edit(edits, _ => SelectionSet.Caret(start));
    }

    /**
    * <summary>
    * The place some characters further on in the line.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="offset">Where from.</param>
    * <param name="count">How many characters.</param>
    * <param name="found">How many there were.</param>
    * <returns>The place; the line's end when there are fewer.</returns>
    */
    private static int After(ITextSnapshot text, int offset, int count, out int found)
    {
        int end = TextMotions.LineEnd(text, offset);
        for (found = 0; found < count && offset < end; found++)
        {
            offset = TextMotions.NextClusterBoundary(text, offset);
        }

        return offset;
    }
}

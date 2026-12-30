/**
* VimEngine.Completion.cs
* Author: Eric Hooks, 2026
* Purpose: Ctrl-N and Ctrl-P of Insert and Replace mode, which complete the word before the
* cursor from the words of the open files.
*/

using System.Globalization;
using Termde.Core.Editors;
using Termde.Sdk.Text;
using Termde.Sdk.Views;

namespace Termde.Core.Vim;

/**
* <summary>
* The part of the <see cref="VimEngine"/> that completes words.
* </summary>
*/
public sealed partial class VimEngine
{
    /** <summary>The completion being gone through; null when the last key was another.</summary> */
    private VimCompletion? _completion;

    /**
    * <summary>
    * Completes the word before the cursor, or goes on to the next one; after the last comes
    * what was typed.
    * </summary>
    * <param name="backward">Whether to take words before the cursor first, or go back in those found.</param>
    */
    public void Complete(bool backward)
    {
        Act(editor =>
        {
            if (_typing is not { } typing)
            {
                return;
            }

            _completion ??= Find(editor, typing, backward);
            VimCompletion completion = _completion;
            if (completion.Words.Count == 0)
            {
                // It is still one, so Ctrl-E and Ctrl-Y end it, and copy nothing
                Say(completion.Typed.Length > 0 ? $"No word starts with {completion.Typed}" : "No words found", StyleTokens.Error);
                return;
            }

            int choices = completion.Words.Count + 1;
            Show(editor, typing, completion, (completion.Index + (backward == completion.Backward ? 1 : choices - 1)) % choices);
        });
    }

    /**
    * <summary>
    * Finds the words that start as the one before the cursor, in this file and then the others
    * open.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="typing">What was typed.</param>
    * <param name="backward">Whether from the cursor back.</param>
    * <returns>The completion, with nothing put in yet.</returns>
    */
    private VimCompletion Find(Editor editor, VimTyping typing, bool backward)
    {
        ITextSnapshot text = editor.Text;
        int cursor = editor.Selections.Primary.Active;
        string typed = VimCompletion.WordBefore(text, cursor);
        IEnumerable<ITextSnapshot> others = _workbench.Editors.Select(other => other.Buffer).Distinct().Where(buffer => buffer != editor.Buffer).Select(buffer => buffer.Text.Current);
        IReadOnlyList<string> words = VimCompletion.FindWords(text, cursor, typed, others, _settings.GetValue(VimSettings.IgnoreCase), backward, typesOver: _mode == VimMode.Replace);
        return new VimCompletion(typed, words, backward) { Before = typing.Typed.Count, Shown = typed };
    }

    /**
    * <summary>
    * Puts one of the words found in place of the one shown, and says which it is.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="typing">What was typed.</param>
    * <param name="completion">The completion.</param>
    * <param name="index">Which word, from 1; 0 for what was typed.</param>
    */
    private void Show(Editor editor, VimTyping typing, VimCompletion completion, int index)
    {
        string word = index == 0 ? completion.Typed : completion.Words[index - 1];
        if (_mode == VimMode.Replace)
        {
            for (int back = new StringInfo(completion.Shown[completion.Typed.Length..]).LengthInTextElements; back > 0; back--)
            {
                BackOver(editor, typing);
            }

            TypeText(editor, typing, word[completion.Typed.Length..]);
        }
        else
        {
            // Without vim.ignore-case, or on the lines of a block, what was typed stays, and the rest is added
            int kept = completion.Typed.Length;
            if (editor.Selections.Count == 1 && !(word.StartsWith(completion.Typed, StringComparison.Ordinal) && completion.Shown.StartsWith(completion.Typed, StringComparison.Ordinal)))
            {
                kept = 0;
            }

            int removed = completion.Shown.Length - kept;
            SelectionSet cursors = editor.Selections;
            editor.Edit(
                [.. cursors.Selections.Select(selection => new TextEdit(selection.Active - removed, removed, word[kept..]))],
                changes => new SelectionSet([.. cursors.Selections.Select(selection => Selection.Caret(changes.MapOffset(selection.Active, OffsetBias.After)))]));

            // For . to do again: only the last word shown counts
            typing.Typed.RemoveRange(completion.Before, typing.Typed.Count - completion.Before);
            if (!word.StartsWith(completion.Typed, StringComparison.Ordinal))
            {
                typing.Typed.AddRange(Enumerable.Repeat(new EditorAction(EditorActionKind.DeleteLeft), new StringInfo(completion.Typed).LengthInTextElements));
                typing.Typed.Add(new EditorAction(EditorActionKind.InsertText, word));
            }
            else if (word.Length > completion.Typed.Length)
            {
                typing.Typed.Add(new EditorAction(EditorActionKind.InsertText, word[completion.Typed.Length..]));
            }
        }

        _completion = completion with { Index = index, Shown = word };
        Say(index == 0 ? "Back at what was typed" : $"Word {index} of {completion.Words.Count}", StyleTokens.Default);
    }

    /**
    * <summary>
    * Ends a completion, whose word stays.
    * </summary>
    */
    private void EndCompletion()
    {
        if (_mode is VimMode.Insert or VimMode.Replace)
        {
            _completion = null;
            _message = null;
        }
    }
}

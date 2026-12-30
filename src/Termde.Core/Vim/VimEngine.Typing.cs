/**
* VimEngine.Typing.cs
* Author: Eric Hooks, 2026
* Purpose: Vim's keys of Insert and Replace mode: Ctrl-W and Ctrl-U, which delete back, Ctrl-R,
* which inserts a register, Ctrl-E and Ctrl-Y, which copy from the lines around, and Ctrl-O,
* which runs one command of Normal mode.
*/

using System.Globalization;
using Termde.Core.Editors;
using Termde.Core.Text;
using Termde.Sdk.Keys;
using Termde.Sdk.Text;

namespace Termde.Core.Vim;

/**
* <summary>
* The part of the <see cref="VimEngine"/> that has the keys of Insert and Replace mode.
* </summary>
*/
public sealed partial class VimEngine
{
    /** <summary>What the status bar shows while a register's name is waited for: Ctrl-R.</summary> */
    private const string InsertRegisterKey = "\x12";

    /** <summary>What it adds for Ctrl-O after that.</summary> */
    private const string AsItIsKey = "\x0f";

    /** <summary>The mode to go back to after one command, and the line in which the cursor was after the last character; null when none is run so.</summary> */
    private (VimMode Mode, int? AtEndOf)? _returnsTo;

    /**
    * <summary>
    * Deletes back from the cursor, stopping once where typing started; at a line's start it
    * joins the line to the one above. In Replace mode it puts back what was there.
    * </summary>
    * <param name="toLineStart">True for the whole line up to the cursor, but its indentation first stays; false for a word.</param>
    */
    public void EraseBack(bool toLineStart)
    {
        TypeWith((editor, typing) =>
        {
            if (_mode != VimMode.Replace)
            {
                Do(editor, typing, new EditorAction(toLineStart ? EditorActionKind.DeleteToLineStart : EditorActionKind.DeleteWordLeft));
                return;
            }

            int start = EraseStart(editor.Text, editor.Selections.Primary.Active, toLineStart, typing.From);
            while (editor.Selections.Primary.Active > start)
            {
                BackOver(editor, typing);
            }
        });
    }

    /**
    * <summary>
    * Waits for a register's name, and types what it holds. Ctrl-O before the name inserts it as
    * it is, without indenting its lines.
    * </summary>
    */
    public void InsertRegister()
    {
        TypeWith((_, _) => _input.Await(new VimAwaited(InsertRegisterKey, name => InsertRegister(name, asItIs: false))));
    }

    /**
    * <summary>
    * Copies the character above or below the cursor, or ends a completion: Ctrl-Y keeps it, and
    * Ctrl-E puts back what was typed.
    * </summary>
    * <param name="above">Whether from the line above.</param>
    */
    public void InsertFromLine(bool above)
    {
        if (_completion is not null)
        {
            Act(editor =>
            {
                if (!above && _typing is { } typing && _completion is { } completion)
                {
                    Show(editor, typing, completion, index: 0);
                }

                EndCompletion();
            });
            return;
        }

        TypeWith((editor, typing) =>
        {
            ITextSnapshot text = editor.Text;
            int cursor = editor.Selections.Primary.Active;
            int line = text.GetPosition(cursor).Line + (above ? -1 : 1);
            if (line < 0 || line >= text.LineCount)
            {
                return;
            }

            int tabSize = editor.Options.TabSize;
            int from = TextMotions.MoveVertically(text, cursor, above ? -1 : 1, TextMotions.GetCell(text, cursor, tabSize), tabSize).Offset;
            if (from < TextMotions.LineEnd(text, from))
            {
                TypeText(editor, typing, text.GetText(from, TextMotions.NextClusterBoundary(text, from) - from));
            }
        });
    }

    /**
    * <summary>
    * Runs the next command as in Normal mode, and then goes on typing.
    * </summary>
    */
    public void RunOneCommand()
    {
        TypeWith((editor, _) =>
        {
            ITextSnapshot text = editor.Text;
            int cursor = editor.Selections.Primary.Active;
            bool isAtEnd = cursor == TextMotions.LineEnd(text, cursor);
            int cell = TextMotions.GetCell(text, cursor, editor.Options.TabSize);
            _returnsTo = (_mode, isAtEnd ? text.GetPosition(cursor).Line : null);
            EndTyping(editor, goesOn: true);
            if (isAtEnd)
            {
                // On the last character, j and k still keep to where typing was
                editor.SetSelections(SelectionSet.Of(Selection.Caret(editor.Selections.Primary.Active, cell)));
            }

            _mode = VimMode.Normal;
        });
    }

    /**
    * <summary>
    * Where deleting back from a cursor ends.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="cursor">The cursor.</param>
    * <param name="toLineStart">Whether to the line's start; otherwise to a word's.</param>
    * <param name="from">Where typing started, which is not passed when the cursor is after it.</param>
    * <returns>The place.</returns>
    */
    private static int EraseStart(ITextSnapshot text, int cursor, bool toLineStart, int from)
    {
        int line = TextMotions.LineStart(text, cursor);
        if (cursor == line)
        {
            return Math.Max(0, cursor - 1);
        }

        int start = line;
        if (!toLineStart)
        {
            start += VimWords.StartOfLast(text.GetText(line, cursor - line));
        }
        else if (TextMotions.FirstNonBlank(text, cursor) is int indented && indented < cursor)
        {
            start = indented;
        }

        return from < cursor ? Math.Max(start, from) : start;
    }

    /**
    * <summary>
    * Does something that was typed, as <see cref="Editor.Perform"/> does, and what only Vim
    * mode knows.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="action">What to do.</param>
    * <param name="from">Where typing started.</param>
    */
    private static void Perform(Editor editor, EditorAction action, int from)
    {
        if (action.Kind == EditorActionKind.PutLines)
        {
            int line = TextMotions.LineStart(editor.Text, editor.Selections.Primary.Active);
            editor.Edit([new TextEdit(line, 0, action.Text)], _ => SelectionSet.Caret(line + action.Text.Length));
            return;
        }

        if (action.Kind is not (EditorActionKind.DeleteWordLeft or EditorActionKind.DeleteToLineStart))
        {
            editor.Perform(action);
            return;
        }

        // On the lines of a block, typing started as far before each cursor
        ITextSnapshot text = editor.Text;
        int typed = editor.Selections.Primary.Active - from;
        List<TextEdit> edits = [];
        int last = 0;
        foreach (int cursor in editor.Selections.Selections.Select(selection => selection.Active))
        {
            int start = Math.Max(last, EraseStart(text, cursor, action.Kind == EditorActionKind.DeleteToLineStart, cursor - typed));
            if (start < cursor)
            {
                edits.Add(TextEdit.Delete(start, cursor - start));
                last = cursor;
            }
        }

        SelectionSet cursors = editor.Selections;
        editor.Edit(edits, changes => new SelectionSet([.. cursors.Selections.Select(selection => Selection.Caret(changes.MapOffset(selection.Active, OffsetBias.After)))]));
    }

    /**
    * <summary>
    * Does something while text is being typed, which ends a completion.
    * </summary>
    * <param name="action">What to do.</param>
    */
    private void TypeWith(Action<Editor, VimTyping> action)
    {
        Act(editor =>
        {
            if (_typing is { } typing)
            {
                EndCompletion();
                action(editor, typing);
            }
        });
    }

    /**
    * <summary>
    * Does something as if it was typed, for . to do again.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="typing">What was typed.</param>
    * <param name="action">What to do.</param>
    */
    private static void Do(Editor editor, VimTyping typing, EditorAction action)
    {
        typing.Note(action, editor.Text, editor.Selections.Primary.Active);
        Perform(editor, action, typing.From);
    }

    /**
    * <summary>
    * Types text of one line as it is: over what is there in Replace mode, and without closing
    * brackets.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="typing">What was typed.</param>
    * <param name="text">The text.</param>
    */
    private void TypeText(Editor editor, VimTyping typing, string text)
    {
        if (_mode != VimMode.Replace)
        {
            if (text.Length > 0)
            {
                Do(editor, typing, new EditorAction(EditorActionKind.InsertText, text));
            }

            return;
        }

        TextElementEnumerator characters = StringInfo.GetTextElementEnumerator(text);
        while (characters.MoveNext())
        {
            string character = characters.GetTextElement();
            typing.Note(new EditorAction(EditorActionKind.Overtype, character), editor.Text, editor.Selections.Primary.Active);
            Overtype(editor, character);
        }
    }

    /**
    * <summary>
    * Takes a key while a register's name is waited for: the name, Ctrl-O or Ctrl-R before it,
    * or another, which drops the command.
    * </summary>
    * <param name="chord">The key.</param>
    */
    private void TakeRegister(KeyChord chord)
    {
        if (chord.Text is { } name)
        {
            TakeCharacter(name);
        }
        else if (chord == new KeyChord("o", KeyModifiers.Ctrl))
        {
            Act(_ => _input.Await(new VimAwaited(AsItIsKey, name => InsertRegister(name, asItIs: true))));
        }
        else if (chord != new KeyChord("r", KeyModifiers.Ctrl))
        {
            CancelCharacter();
        }
    }

    /**
    * <summary>
    * Types what a register holds. Its lines are indented as typed ones are.
    * </summary>
    * <param name="named">What was typed for its name.</param>
    * <param name="asItIs">Whether its lines are not indented, and a register of whole lines goes above the cursor's line.</param>
    */
    private void InsertRegister(string named, bool asItIs)
    {
        if (named is not [char name] || !VimRegisters.IsName(name))
        {
            CancelCharacter();
            return;
        }

        WithRegister(name, () => Act(editor =>
        {
            _input.Clear();
            if (_typing is not { } typing || ReadRegister(name) is not { } text)
            {
                return;
            }

            if (asItIs)
            {
                string joined = string.Join('\n', text.Lines);
                Do(editor, typing, text.Kind == SelectionKind.Line ? new EditorAction(EditorActionKind.PutLines, joined + "\n") : new EditorAction(EditorActionKind.InsertText, joined));
                return;
            }

            for (int line = 0; line < text.Lines.Count; line++)
            {
                TypeText(editor, typing, text.Lines[line]);
                if (line < text.Lines.Count - 1 || text.Kind == SelectionKind.Line)
                {
                    Do(editor, typing, new EditorAction(EditorActionKind.NewLine));
                }
            }
        }));
    }

    /**
    * <summary>
    * Goes on typing after one command, once that is complete and selects nothing; one that
    * types itself, such as o or cw, takes the place of the typing.
    * </summary>
    * <param name="editor">The editor.</param>
    */
    private void TypeOn(Editor editor)
    {
        if (_returnsTo is not { } returns || _line is not null || !_input.IsEmpty || editor.HasSelection)
        {
            return;
        }

        _returnsTo = null;
        if (_typing is not null)
        {
            return;
        }

        // After the line's last character again, if the cursor was there, or a motion went to the end, as $ does
        ITextSnapshot text = editor.Text;
        Selection primary = editor.Selections.Primary;
        int cursor = primary.Active;
        int end = TextMotions.LineEnd(text, cursor);
        bool goesToEnd = returns.AtEndOf == text.GetPosition(cursor).Line || primary.DesiredCell > TextMotions.GetCell(text, cursor, editor.Options.TabSize);
        if (goesToEnd && cursor < end && TextMotions.NextClusterBoundary(text, cursor) == end)
        {
            cursor = end;
        }

        BeginStep(editor);
        editor.SetSelections(SelectionSet.Caret(cursor));
        _typing = new VimTyping(TypeAtCursor with { Types = returns.Mode, IsAfterCommand = true }, cursor, moved: true);
        _mode = returns.Mode;
    }
}

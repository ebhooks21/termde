/**
* VimEngine.Changes.cs
* Author: Eric Hooks, 2026
* Purpose: What changes the text in Vim mode: operators, the commands that start Insert and
* Replace mode, typing over text, x, undo and redo, and . to make the last change again. Each
* change is one undo step, with everything typed until Escape.
*/

using System.Text;
using Termde.Core.Editors;
using Termde.Core.Text;
using Termde.Sdk.Text;

namespace Termde.Core.Vim;

/**
* <summary>
* Where Insert mode starts.
* </summary>
*/
public enum VimInsertPlace
{
    /** <summary>Before the cursor's character (i).</summary> */
    Before,

    /** <summary>After it (a).</summary> */
    After,

    /** <summary>Before the line's first character that is not blank (I).</summary> */
    LineStart,

    /** <summary>At the line's end (A).</summary> */
    LineEnd,

    /** <summary>On a new line below (o).</summary> */
    LineBelow,

    /** <summary>On a new line above (O).</summary> */
    LineAbove,
}

/**
* <summary>
* The changing part of the <see cref="VimEngine"/>.
* </summary>
*/
public sealed partial class VimEngine
{
    /** <summary>The most times a count types text again, so a mistyped one cannot fill the memory.</summary> */
    public const int MostRepetitions = 10_000;

    /** <summary>What typing after the cursor moved in Insert mode counts as: typing at the cursor.</summary> */
    private static readonly VimChange TypeAtCursor = new((_, _) => true) { Types = VimMode.Insert, CountsText = true };

    /** <summary>The stay in Insert or Replace mode; null outside them.</summary> */
    private VimTyping? _typing;

    /** <summary>Where the block the last I or A was for starts, in the text before the block's own changes, which come after it.</summary> */
    private int _block;

    /** <summary>Whether the change being started left a line with only its indentation.</summary> */
    private bool _leftIndentation;

    /** <summary>The last change, for . to make again; null before the first.</summary> */
    private VimChange? _last;

    /**
    * <summary>
    * Runs an operator: on the Visual selection, on the cursor's line and those below it when
    * the operator itself already waits, and otherwise on what the next motion gives it.
    * </summary>
    * <param name="chosen">The operator.</param>
    */
    public void Operate(VimOperator chosen)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        Act(editor =>
        {
            if (VimModes.IsTyping(_mode))
            {
                return;
            }

            if (_input.Operator is null && !editor.IsVisual)
            {
                _input.Begin(chosen);
                _mode = VimMode.OperatorPending;
                return;
            }

            VimOperator? waiting = _input.Operator;
            int? count = _input.Count;
            _input.Clear();
            _mode = VimMode.Normal;
            if (waiting is null)
            {
                OperateOnSelection(editor, chosen, count);
            }
            else if (waiting == chosen)
            {
                Operate(editor, chosen, (at, times) => Lines(at, times, chosen), count);
            }
            else
            {
                Fail();
            }
        });
    }

    /**
    * <summary>
    * Runs an operator that waits on the cursor's lines, as its last key again does: guu.
    * </summary>
    * <param name="chosen">The operator the key belongs to; when another waits, that is dropped.</param>
    */
    public void OperateOnLines(VimOperator chosen)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        if (_input.Operator == chosen)
        {
            Operate(chosen);
            return;
        }

        Command((_, _) => Fail());
    }

    /**
    * <summary>
    * Runs an operator with a motion of its own, as D does, or on lines without one, as Y
    * does.
    * </summary>
    * <param name="chosen">The operator.</param>
    * <param name="motion">The motion; null for lines.</param>
    */
    public void Operate(VimOperator chosen, VimMotion? motion)
    {
        Command((editor, count) =>
        {
            if (_input.Operator is not null || editor.IsVisual)
            {
                Fail();
            }
            else
            {
                Operate(editor, chosen, (at, times) => motion is null ? Lines(at, times, chosen) : Between(at, motion, times, chosen) is { } range && (chosen != VimOperators.Delete || !range.Spans[0].IsEmpty) ? range : null, count, mayBeEmpty: chosen == VimOperators.Delete);
            }
        });
    }

    /**
    * <summary>
    * Runs an operator on the lines of the Visual selection, or on a block.
    * </summary>
    * <param name="chosen">The operator.</param>
    * <param name="takesBlock">Whether a block stays one; otherwise its lines are taken too.</param>
    * <param name="toLineEnd">Whether a block is taken up to each line's end.</param>
    */
    public void OperateOnSelectedLines(VimOperator chosen, bool takesBlock, bool toLineEnd)
    {
        Command((editor, count) =>
        {
            if (editor.IsVisual)
            {
                Selection selection = editor.Selections.Primary;
                editor.SelectVisually(takesBlock && selection.Kind == SelectionKind.Block
                    ? selection with { DesiredCell = toLineEnd ? Selection.EndOfLine : selection.DesiredCell }
                    : selection with { Kind = SelectionKind.Line });
                OperateOnSelection(editor, chosen, count);
            }
        });
    }

    /**
    * <summary>
    * Deletes the characters under and after the cursor, as many as the count, or the Visual
    * selection.
    * </summary>
    */
    public void DeleteCharacters()
    {
        if (_editor is { IsVisual: true })
        {
            Operate(VimOperators.Delete);
            return;
        }

        Operate(VimOperators.Delete, VimMotions.Right);
    }

    /**
    * <summary>
    * Starts Insert mode. With a count, what is typed is typed that many times.
    * </summary>
    * <param name="place">Where.</param>
    */
    public void Insert(VimInsertPlace place)
    {
        bool opens = place is VimInsertPlace.LineBelow or VimInsertPlace.LineAbove;
        Command((editor, count) => Make(
            editor,
            new VimChange((at, _) =>
            {
                Go(at, place);
                return true;
            })
            {
                Types = VimMode.Insert,
                CountsText = true,
                Between = opens ? at => Go(at, VimInsertPlace.LineBelow) : null,
                ReturnsToCursor = opens,
                Indents = opens,
            },
            count));
    }

    /**
    * <summary>
    * Starts Insert mode at the Visual selection's start or after its end; for a block, on each
    * of its lines, where shorter lines are left out at the start, and filled with spaces for
    * the end unless the block reaches each line's end.
    * </summary>
    * <param name="after">True for after the end.</param>
    */
    public void InsertAtSelection(bool after)
    {
        Command((editor, _) =>
        {
            if (editor.IsVisual)
            {
                Make(editor, OnSelection(editor, (at, range, _) => GoToSelection(at, range, after)) with { Types = VimMode.Insert, EndsAtBlock = editor.Selections.Primary.Kind == SelectionKind.Block }, null);
            }
        });
    }

    /**
    * <summary>
    * Starts Replace mode. With a count, what is typed is typed that many times.
    * </summary>
    */
    public void Replace()
    {
        Command((editor, count) => Make(editor, TypeAtCursor with { Types = VimMode.Replace }, count));
    }

    /**
    * <summary>
    * Goes back in Replace mode: puts back the character the last one typed replaced, or moves
    * left where nothing was typed.
    * </summary>
    */
    public void BackInReplace()
    {
        Act(editor =>
        {
            if (_mode != VimMode.Replace || _typing is not { } typing)
            {
                return;
            }

            EndCompletion();
            BackOver(editor, typing);
        });
    }

    /**
    * <summary>
    * Goes back one character in Replace mode.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="typing">What was typed.</param>
    */
    private static void BackOver(Editor editor, VimTyping typing)
    {
        int cursor = editor.Selections.Primary.Active;
        if (typing.TypedOver.TryPop(out (int Length, string Replaced) over))
        {
            int start = cursor - over.Length;
            typing.Typed.RemoveAt(typing.Typed.Count - 1);
            editor.Edit([new TextEdit(start, over.Length, over.Replaced)], _ => SelectionSet.Caret(start));
            return;
        }

        typing.NoteMove();
        editor.SetSelections(SelectionSet.Caret(TextMotions.PreviousClusterBoundary(editor.Text, cursor)));
    }

    /**
    * <summary>
    * Undoes changes, as many as the count, or redoes them. The cursor goes back to where the
    * last of them was made.
    * </summary>
    * <param name="redo">True to redo.</param>
    */
    public void Undo(bool redo)
    {
        Command((editor, count) =>
        {
            // In a macro, what it did so far is a step of its own
            bool isPlayed = _playedIn == editor.Buffer;
            VimFileMarks marks = _marks.Of(editor.Buffer);
            marks.IsRestoring = true;
            if (isPlayed)
            {
                editor.Buffer.History.EndGroup();
            }

            for (int done = 0; done < (count ?? 1); done++)
            {
                if (!(redo ? editor.Redo(result => Changed(result, redo)) : editor.Undo(result => Changed(result, redo))))
                {
                    break;
                }
            }

            marks.IsRestoring = false;
            if (isPlayed)
            {
                editor.Buffer.History.BeginGroup();
            }
        });
    }

    /**
    * <summary>
    * Makes the last change again at the cursor, with everything typed in it. A count takes the
    * place of the change's own, from then on.
    * </summary>
    */
    public void Repeat()
    {
        // Each time, a numbered register's text gives way to the one deleted before it
        char? register = _last?.Register is >= '1' and < '9' and char number ? (char)(number + 1) : _last?.Register;
        WithRegister(register, () => Command((editor, count) =>
        {
            if (_input.Operator is not null || _last is not { } last)
            {
                Fail();
                return;
            }

            _register = register;
            VimChange change = last with { Count = count ?? last.Count, Register = register };
            if (Begin(editor, change))
            {
                if (change.Types is not null)
                {
                    TypeAgain(editor, change, change.Typed, first: 0);
                    AfterTyping(editor, change, change.Typed);
                }

                else
                {
                    _marks.Of(editor.Buffer).EndChange();
                }

                _last = change;
            }
            else if (!change.MayBeEmpty)
            {
                Fail();
            }

            EndStep(editor);
        }));
    }

    /** <inheritdoc/> */
    public bool Paste(Editor? editor, string text)
    {
        if (_line is not null)
        {
            // Without the line break a copied line ends with
            EditLine(field => field.Insert(text.TrimEnd('\r', '\n')));
            return true;
        }

        if (editor is null || VimModes.IsTyping(_mode) || editor.IsVisual)
        {
            return false;
        }

        Command((at, _) =>
        {
            // After the cursor's character, as Vim does, except in a line's first column
            ITextSnapshot snapshot = at.Text;
            int cursor = at.Selections.Primary.Active;
            Go(at, cursor == TextMotions.LineStart(snapshot, cursor) ? VimInsertPlace.Before : VimInsertPlace.After);
            at.InsertText(text);
            if (_returnsTo is null)
            {
                StepBack(at);
            }
        });
        return true;
    }

    /**
    * <summary>
    * Runs an operator on the text found for it.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="chosen">The operator.</param>
    * <param name="find">Finds the text from the cursor, with a count; null when there is none.</param>
    * <param name="count">The count typed.</param>
    * <param name="mayBeEmpty">Whether finding none is no failure.</param>
    */
    private void Operate(Editor editor, VimOperator chosen, Func<Editor, int?, VimRange?> find, int? count, bool mayBeEmpty = false)
    {
        if (chosen.Keeps && !VimRegisters.CanWrite(_register))
        {
            Fail();
            return;
        }

        if (!chosen.Changes)
        {
            if (find(editor, count) is { } copied)
            {
                Run(editor, chosen, copied, 1);
            }
            else
            {
                Fail();
            }

            return;
        }

        Make(
            editor,
            new VimChange((at, times) =>
            {
                if (find(at, times) is not { } range)
                {
                    return false;
                }

                Run(at, chosen, range, 1);
                return true;
            })
            {
                Types = chosen.StartsInsert ? VimMode.Insert : null,
                MayBeEmpty = mayBeEmpty,
            },
            count);
    }

    /**
    * <summary>
    * Runs an operator on the Visual selection.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="chosen">The operator.</param>
    * <param name="count">The count typed, which says how far indenting moves the text.</param>
    */
    private void OperateOnSelection(Editor editor, VimOperator chosen, int? count)
    {
        if (chosen.Keeps && !VimRegisters.CanWrite(_register))
        {
            Fail();
            return;
        }

        if (!chosen.Changes)
        {
            Run(editor, chosen, VimRange.Selected(editor), 1);
            return;
        }

        Make(editor, OnSelection(editor, (at, range, times) => Run(at, chosen, range, times ?? 1)) with { Types = chosen.StartsInsert ? VimMode.Insert : null }, count);
    }

    /**
    * <summary>
    * Runs an operator on text, which is kept for p when the operator does that, with the
    * cursor first where undo returns it to: where the text says, or for lines that are
    * changed the second one, since Vim keeps the first.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="chosen">The operator.</param>
    * <param name="range">The text.</param>
    * <param name="times">How often it does it, when it indents.</param>
    */
    private void Run(Editor editor, VimOperator chosen, VimRange range, int times)
    {
        if (chosen.Keeps && (!chosen.Changes || range.Kind != SelectionKind.Character || !range.Spans[0].IsEmpty))
        {
            Keep(VimText.Of(editor.Text, range), chosen.Changes);
        }

        (VimPlace first, VimPlace last) = EndsOf(editor, range);
        _leftIndentation = chosen.StartsInsert && range.Kind == SelectionKind.Line;
        bool keepsFirst = chosen.StartsInsert && range.Kind == SelectionKind.Line && range.LastLine > range.FirstLine;
        int origin = keepsFirst ? TextMotions.MoveVertically(editor.Text, range.Origin, 1, null, editor.Options.TabSize).Offset : range.Origin;
        editor.SetSelections(SelectionSet.Caret(origin));
        chosen.Run(editor, range, times);
        if (!chosen.Changes || !chosen.Keeps)
        {
            // All the text, not only what differs now
            VimFileMarks marks = _marks.Of(editor.Buffer);
            marks.SetChanged(first, last);
            marks.StartChange();
            if (chosen.Changes)
            {
                marks.Set('.', new VimPlace(editor.Buffer, first.Line, first.Column));
            }
        }
    }

    /**
    * <summary>
    * A change to a Visual selection: made again, it is made to as much text from the cursor.
    * </summary>
    * <param name="editor">The editor, with the selection.</param>
    * <param name="run">Makes the change to the text selected, with a count.</param>
    * <returns>The change.</returns>
    */
    private static VimChange OnSelection(Editor editor, Action<Editor, VimRange, int?> run)
    {
        VimExtent extent = VimExtent.Of(editor);
        return new VimChange((at, times) =>
        {
            if (!at.IsVisual)
            {
                at.SelectVisually(extent.From(at.Text, at.Selections.Primary.Active, at.Options.TabSize));
            }

            run(at, VimRange.Selected(at), times);
            return true;
        });
    }

    /**
    * <summary>
    * What a motion from the cursor gives an operator.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="motion">The motion.</param>
    * <param name="count">The count.</param>
    * <param name="chosen">The operator.</param>
    * <returns>The text; null when the motion cannot move.</returns>
    */
    private static VimRange? Between(Editor editor, VimMotion motion, int? count, VimOperator chosen)
    {
        if (motion.Find(QueryAt(editor, count, pastEnd: true, chosen)) is not { } target)
        {
            return null;
        }

        VimRange range = VimRange.Between(editor.Text, target.Kind ?? motion.Kind, editor.Selections.Primary.Active, target.Offset, motion.TakesLineBreak);
        return chosen == VimOperators.Delete ? range.WidenedToLines(editor.Text) : range;
    }

    /**
    * <summary>
    * What a text object at the cursor gives an operator.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="named">The object.</param>
    * <param name="count">The count.</param>
    * <param name="around">Whether to take what surrounds it too.</param>
    * <param name="chosen">The operator.</param>
    * <returns>The text; null when there is none at the cursor.</returns>
    */
    private static VimRange? ObjectAt(Editor editor, VimObject named, int? count, bool around, VimOperator chosen)
    {
        if (named.Find(new VimObjectQuery(editor, editor.Selections.Primary.Active, null, SelectionKind.Character, count ?? 1, around)) is not { } match)
        {
            return null;
        }

        VimRange range = VimRange.Between(editor.Text, match.Kind, match.Start, match.End, match.TakesLineBreak);
        return chosen == VimOperators.Delete ? range.WidenedToLines(editor.Text) : range;
    }

    /**
    * <summary>
    * The lines an operator typed twice takes: the cursor's, and with a count those below it.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="count">The count.</param>
    * <param name="chosen">The operator.</param>
    * <returns>The lines; null when a count asks for lines below the last one.</returns>
    */
    private static VimRange? Lines(Editor editor, int? count, VimOperator chosen)
    {
        VimMotionQuery query = QueryAt(editor, count, pastEnd: true);
        VimTarget? last = query.Times > 1 ? VimMotions.MoveLines(query, query.Times - 1) : new VimTarget(query.Cursor);
        if (last is not { } target)
        {
            return null;
        }

        // On one line, the operator first goes to its first character that is not blank, as undo then does; y leaves the cursor
        int origin = query.Times > 1 || !chosen.Changes ? query.Cursor : Math.Min(query.Cursor, TextMotions.FirstNonBlank(query.Text, query.Cursor));
        return VimRange.Lines(query.Text, origin, query.Text.GetPosition(target.Offset).Line);
    }

    /**
    * <summary>
    * Where the cursor goes after an undo or a redo: where it was before the change, when that
    * is where the text changed, or else the first character of the first line that changed, as
    * in Vim.
    * </summary>
    * <param name="result">What was undone or redone.</param>
    * <param name="redo">True when it was redone.</param>
    * <returns>The cursor.</returns>
    */
    private static SelectionSet Changed(UndoResult result, bool redo)
    {
        ITextSnapshot text = result.Changes.After;
        int line = result.Changes.Changes.Count > 0 ? text.GetPosition(result.Changes.Changes[^1].Offset).Line : 0;
        if (result.SelectionsBefore is { } before)
        {
            // The text the cursor was in is the one from before the change
            ITextSnapshot from = redo ? result.Changes.Before : text;
            int cursor = before.Primary.Active;
            int cursorLine = from.GetPosition(cursor).Line;
            if (Math.Abs(cursorLine - line) <= 1)
            {
                int start = text.GetLineStart(Math.Min(cursorLine, text.LineCount - 1));
                return SelectionSet.Caret(TextMotions.MoveVertically(text, start, 0, TextMotions.GetCell(from, cursor, 1), 1).Offset);
            }
        }

        return SelectionSet.Caret(TextMotions.FirstNonBlank(text, text.GetLineStart(line)));
    }

    /**
    * <summary>
    * Moves the cursor to where Insert mode starts, making the line it starts on when that is a
    * new one.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="place">Where.</param>
    */
    private static void Go(Editor editor, VimInsertPlace place)
    {
        ITextSnapshot text = editor.Text;
        int cursor = editor.Selections.Primary.Active;
        int end = TextMotions.LineEnd(text, cursor);
        switch (place)
        {
            case VimInsertPlace.After:
                editor.SetSelections(SelectionSet.Caret(Math.Min(end, TextMotions.NextClusterBoundary(text, cursor))));
                break;
            case VimInsertPlace.LineStart:
                editor.SetSelections(SelectionSet.Caret(TextMotions.FirstNonBlank(text, cursor)));
                break;
            case VimInsertPlace.LineEnd:
                editor.SetSelections(SelectionSet.Caret(end));
                break;
            case VimInsertPlace.LineBelow:
                editor.SetSelections(SelectionSet.Caret(end));
                editor.NewLine();
                break;
            case VimInsertPlace.LineAbove:
                // Indented as the line it goes above
                int start = TextMotions.LineStart(text, cursor);
                int indented = editor.Options.AutoIndent == AutoIndent.None ? start : TextMotions.FirstNonBlank(text, cursor);
                string indentation = text.GetText(start, indented - start);
                editor.Edit([TextEdit.Insert(start, indentation + "\n")], _ => SelectionSet.Caret(indented));
                break;
            default:
                break;
        }
    }

    /**
    * <summary>
    * Moves the cursor to a Visual selection's start or end, or puts one on each line of a
    * block, for Insert mode.
    * </summary>
    * <param name="editor">The editor, with the selection.</param>
    * <param name="range">What the selection covers.</param>
    * <param name="after">True for its end.</param>
    */
    private void GoToSelection(Editor editor, VimRange range, bool after)
    {
        ITextSnapshot text = editor.Text;
        Selection selection = editor.Selections.Primary;
        if (range.Kind != SelectionKind.Block)
        {
            // After the cursor's character, wherever in the selection the cursor is, as in Vim
            int end = range.Kind == SelectionKind.Line ? range.Spans[0].End
                : Math.Min(TextMotions.NextClusterBoundary(text, selection.Active), TextMotions.LineEnd(text, selection.Active));
            editor.SetSelections(SelectionSet.Caret(after ? end : range.Spans[0].Offset));
            return;
        }

        int tabSize = editor.Options.TabSize;
        BlockRange block = SelectionSpans.GetBlock(text, selection, inclusive: true, tabSize);
        _block = SelectionSpans.GetBlockSpan(text, block, block.FirstLine, tabSize).Offset;
        if (!after)
        {
            editor.SetSelections(new SelectionSet([.. range.Spans.Select(span => Selection.Caret(span.Offset))]));
            return;
        }

        List<TextEdit> padding = [];
        List<int> ends = [];
        for (int line = block.FirstLine; line <= block.LastLine; line++)
        {
            int end = text.GetLineStart(line) + text.GetLineLength(line);
            int width = TextMotions.GetCell(text, end, tabSize);
            if (!block.ToLineEnds && width < block.EndCell)
            {
                padding.Add(TextEdit.Insert(end, new string(' ', block.EndCell - width)));
            }

            ends.Add(block.ToLineEnds || width < block.EndCell ? end : SelectionSpans.GetBlockSpan(text, block, line, tabSize).End);
        }

        editor.SetSelections(SelectionSet.Caret(_block));
        editor.Edit(padding, changes => new SelectionSet([.. ends.Select(end => Selection.Caret(changes.MapOffset(end, OffsetBias.After)))]));
    }

    /**
    * <summary>
    * Makes a change: starts it, and goes on in the mode it types in, or ends it.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="change">The change.</param>
    * <param name="count">Its count; null for none.</param>
    */
    private void Make(Editor editor, VimChange change, int? count)
    {
        change = change with { Count = count, Register = _register };
        _leftIndentation = false;
        if (!Begin(editor, change))
        {
            EndStep(editor);
            if (!change.MayBeEmpty)
            {
                Fail();
            }

            return;
        }

        change = change with { Indents = change.Indents || _leftIndentation };
        if (change.Types is { } mode)
        {
            _typing = new VimTyping(change, editor.Selections.Primary.Active);
            _mode = mode;
        }
        else
        {
            EndStep(editor);
            _marks.Of(editor.Buffer).EndChange();
            _last = change;
        }
    }

    /**
    * <summary>
    * Starts a change, as the beginning of one undo step.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="change">The change.</param>
    * <returns>False when it does not apply at the cursor.</returns>
    */
    private bool Begin(Editor editor, VimChange change)
    {
        _marks.Of(editor.Buffer).StartChange();
        BeginStep(editor, change.ReturnsToCursor ? editor.Selections : null);
        return change.Start(editor, change.Count);
    }

    /**
    * <summary>
    * Ends Insert or Replace mode: what was typed is typed again as often as the count says,
    * and the change is done.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="goesOn">Whether it goes on after one command (Ctrl-O): the count is dropped then, and the cursor stays, but on a character.</param>
    */
    private void EndTyping(Editor editor, bool goesOn)
    {
        VimTyping typing = _typing!;
        _typing = null;
        if (!typing.Moved && !goesOn)
        {
            TypeAgain(editor, typing.Change, typing.Typed, first: 1);
        }

        _marks.Of(editor.Buffer).Set('^', VimPlace.At(editor.Buffer, editor.Text, editor.Selections.Selections[0].Active));
        AfterTyping(editor, typing.Moved ? TypeAtCursor : typing.Change, typing.Typed, goesOn);
        EndStep(editor);
        Remember(typing);
    }

    /**
    * <summary>
    * Keeps a finished stay in Insert or Replace mode for . to make again: the change that
    * started it, or only what was typed after the cursor moved, which . inserts even when it
    * was typed in Replace mode, as in Vim.
    * </summary>
    * <param name="typing">The stay.</param>
    */
    private void Remember(VimTyping typing)
    {
        if (typing is { Typed.Count: 0, Change.IsAfterCommand: true })
        {
            // The command it went on after is what . does again
            return;
        }

        _last = typing.Moved
            ? TypeAtCursor with { Typed = [.. typing.Typed.Select(action => action.Kind == EditorActionKind.Overtype ? action with { Kind = EditorActionKind.InsertText } : action)] }
            : typing.Change with { Typed = [.. typing.Typed] };
        if (TextOf(typing.Typed) is { Length: > 0 } text)
        {
            _registers.Set('.', new VimText(SelectionKind.Character, text.Split('\n')));
        }
    }

    /**
    * <summary>
    * The text that typing left, for the register that holds it.
    * </summary>
    * <param name="typed">What was typed.</param>
    * <returns>The text.</returns>
    */
    private static string TextOf(IEnumerable<EditorAction> typed)
    {
        StringBuilder text = new();
        foreach (EditorAction action in typed)
        {
            switch (action.Kind)
            {
                case EditorActionKind.NewLine:
                    text.Append('\n');
                    break;
                case EditorActionKind.DeleteLeft:
                    text.Length = Math.Max(0, text.Length - 1);
                    break;
                case EditorActionKind.DeleteWordLeft:
                case EditorActionKind.DeleteToLineStart:
                    string all = text.ToString();
                    int line = all.LastIndexOf('\n') + 1;
                    text.Length = line == all.Length ? Math.Max(0, line - 1)
                        : action.Kind == EditorActionKind.DeleteToLineStart ? line
                        : line + VimWords.StartOfLast(all[line..]);
                    break;
                case EditorActionKind.Indent:
                    text.Append('\t');
                    break;
                default:
                    text.Append(action.Text);
                    break;
            }
        }

        return text.ToString();
    }

    /**
    * <summary>
    * The first and the last character of the text an operator works on.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="range">The text.</param>
    * <returns>Their places.</returns>
    */
    private static (VimPlace First, VimPlace Last) EndsOf(Editor editor, VimRange range)
    {
        ITextSnapshot text = editor.Text;
        TextSpan last = range.Spans[^1];
        return (
            VimPlace.At(editor.Buffer, text, range.Spans[0].Offset),
            range.Kind == SelectionKind.Line
                ? new VimPlace(editor.Buffer, range.LastLine, int.MaxValue)
                : VimPlace.At(editor.Buffer, text, last.IsEmpty ? last.Offset : TextMotions.PreviousClusterBoundary(text, last.End)));
    }

    /**
    * <summary>
    * Types a change's text as often as its count says.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="change">The change.</param>
    * <param name="typed">What was typed.</param>
    * <param name="first">How often it is typed already.</param>
    */
    private static void TypeAgain(Editor editor, VimChange change, IReadOnlyList<EditorAction> typed, int first)
    {
        int times = change.CountsText ? Math.Min(change.Count ?? 1, MostRepetitions) : 1;
        for (int time = first; time < times; time++)
        {
            if (time > 0 && change.Between is { } between)
            {
                TrimIndentation(editor, change, typed);
                between(editor);
            }

            VimTyping again = new(change, editor.Selections.Primary.Active);
            foreach (EditorAction action in typed)
            {
                again.Note(action, editor.Text, editor.Selections.Primary.Active);
                Perform(editor, action, again.From);
            }
        }
    }

    /**
    * <summary>
    * Leaves the cursor as Escape does after typing: on the last character typed, the first
    * line's for a block. Indentation nothing was typed after goes.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="change">The change.</param>
    * <param name="typed">What was typed.</param>
    * <param name="goesOn">Whether typing goes on after one command, so the cursor goes back only from after the line's last character.</param>
    */
    private void AfterTyping(Editor editor, VimChange change, IReadOnlyList<EditorAction> typed, bool goesOn = false)
    {
        if (change.EndsAtBlock)
        {
            editor.SetSelections(SelectionSet.Caret(Math.Min(_block, editor.Text.Length)));
            return;
        }

        TrimIndentation(editor, change, typed);
        int cursor = editor.Selections.Selections[0].Active;
        editor.SetSelections(SelectionSet.Caret(cursor));
        if (!goesOn || cursor == TextMotions.LineEnd(editor.Text, cursor))
        {
            StepBack(editor);
        }
    }

    /**
    * <summary>
    * Takes away the indentation a new line was given, when nothing was typed after it.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="change">The change.</param>
    * <param name="typed">What was typed.</param>
    */
    private static void TrimIndentation(Editor editor, VimChange change, IReadOnlyList<EditorAction> typed)
    {
        ITextSnapshot text = editor.Text;
        int cursor = editor.Selections.Primary.Active;
        int start = TextMotions.LineStart(text, cursor);
        int end = TextMotions.LineEnd(text, cursor);
        bool indented = typed.Count > 0 ? typed[^1].Kind == EditorActionKind.NewLine : change.Indents;
        if (indented && end > start && editor.Selections.Count == 1 && TextMotions.FirstNonBlank(text, cursor) == end)
        {
            editor.Edit([TextEdit.Delete(start, end - start)], _ => SelectionSet.Caret(start));
        }
    }

    /**
    * <summary>
    * Moves the cursor one character left, not past the line's start.
    * </summary>
    * <param name="editor">The editor.</param>
    */
    private static void StepBack(Editor editor)
    {
        int cursor = editor.Selections.Primary.Active;
        if (cursor > TextMotions.LineStart(editor.Text, cursor))
        {
            editor.SetSelections(SelectionSet.Caret(TextMotions.PreviousClusterBoundary(editor.Text, cursor)));
        }
    }

    /**
    * <summary>
    * Types text over the character at the cursor, remembering that one for Backspace.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="text">The text.</param>
    */
    private void TypeOver(Editor editor, string text)
    {
        Settle();
        Overtype(editor, text);
    }

    /**
    * <summary>
    * Does the same, with the mode and the editor in line already.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="text">The text.</param>
    */
    private void Overtype(Editor editor, string text)
    {
        ITextSnapshot before = editor.Text;
        int cursor = editor.Selections.Primary.Active;
        int end = Math.Min(TextMotions.NextClusterBoundary(before, cursor), TextMotions.LineEnd(before, cursor));
        bool replacesSelection = editor.HasSelection;
        editor.Overtype(text);
        if (replacesSelection)
        {
            // Not one character for another, so Backspace does not take it back
            _typing?.TypedOver.Clear();
            return;
        }

        _typing?.TypedOver.Push((text.Length, before.GetText(cursor, end - cursor)));
    }

    /**
    * <summary>
    * Notes what the user does in the editor while typing, for . to do again.
    * </summary>
    * <param name="sender">The editor.</param>
    * <param name="action">What is done.</param>
    */
    private void OnActing(object? sender, EditorAction action)
    {
        if (!_busy && _typing is { } typing && _editor is { } editor)
        {
            typing.Note(action, editor.Text, editor.Selections.Primary.Active);
        }
    }

    /**
    * <summary>
    * Moves where typing started with an edit made elsewhere in the text.
    * </summary>
    * <param name="sender">The editor.</param>
    * <param name="changes">The edit.</param>
    */
    private void OnEditedElsewhere(object? sender, TextChangeSet changes)
    {
        _typing?.Follow(changes);
    }
}

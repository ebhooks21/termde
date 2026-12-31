/**
* Editor.Editing.cs
* Author: Eric Hooks, 2026
* Purpose: Editing in an editor, at every cursor: typing (with bracket and quote pairs and
* indentation, in Editor.Pairs.cs and Editor.AutoIndent.cs), pasting, new lines, deleting,
* indenting and outdenting, undo and redo, selecting all or a word, and going to a line. Each
* edit is one undo step that records the selections before and after it; a run of typing, or
* of deleting, merges into one step, as in VS Code. Edits end selection mode.
*/

using Termde.Core.Text;
using Termde.Sdk.Text;

namespace Termde.Core.Editors;

/**
* <summary>
* The editing part of the <see cref="Editor"/>.
* </summary>
*/
public sealed partial class Editor
{
    /** <summary>The merge key of typing: a run of typed characters is one undo step.</summary> */
    public const string TypeMergeKey = "type";

    /** <summary>The merge key of deleting to the left: a run of Backspace presses is one step.</summary> */
    public const string DeleteLeftMergeKey = "deleteLeft";

    /** <summary>The merge key of deleting to the right: a run of Delete presses is one step.</summary> */
    public const string DeleteRightMergeKey = "deleteRight";

    /**
    * <summary>
    * Types text at every cursor, replacing the selected text. A run of typing is one undo
    * step until the cursor moves; it breaks before a space typed after a word, as VS Code
    * does, so undo takes back a word at a time. A character typed alone may get help: an
    * opening bracket or quote adds its closing one, or goes around the selected text, a
    * closing one the editor added is typed over, and a closing bracket at the start of a line
    * takes the indentation it closes (<see cref="EditorOptions"/> says which apply).
    * </summary>
    * <param name="text">The text, usually one character.</param>
    */
    public void Type(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        ThrowIfDisposed();
        if (text.Length == 0)
        {
            return;
        }

        using ActionChange change = Act(EditorActionKind.Type, text);
        int start = Selections.Primary.Start;
        if (IsBlank(text[0]) && start > 0 && !IsBlank(Text[start - 1]))
        {
            Buffer.History.Break();
        }

        if (text.Length == 1 && TypeWithHelp(text[0], Options))
        {
            return;
        }

        Replace((_, selection) => new TextEdit(selection.Start, selection.End - selection.Start, text), TypeMergeKey);
    }

    /**
    * <summary>
    * Inserts text at every cursor, replacing the selected text, as one undo step: pasted
    * text, exactly as pasted.
    * </summary>
    * <param name="text">The text.</param>
    */
    public void InsertText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        ThrowIfDisposed();
        if (text.Length > 0)
        {
            using ActionChange change = Act(EditorActionKind.InsertText, text);
            Replace((_, selection) => new TextEdit(selection.Start, selection.End - selection.Start, text), mergeKey: null);
        }
    }

    /**
    * <summary>
    * Breaks the line at every cursor, replacing the selected text, and indents the new line
    * as <see cref="EditorOptions.AutoIndent"/> says.
    * </summary>
    */
    public void NewLine()
    {
        ThrowIfDisposed();
        using ActionChange change = Act(EditorActionKind.NewLine);
        EditorOptions options = Options;
        ITextSnapshot text = Text;
        List<TextEdit> edits = [];
        List<Func<TextChangeSet, Selection>?> after = [];
        int previousEnd = 0;
        foreach (Selection selection in Selections.Selections)
        {
            (TextEdit edit, int caret) = LineBreak(text, selection, options);

            // A second cursor in the same line's indentation keeps it, so the edits do not overlap
            if (edit.Offset < previousEnd)
            {
                (edit, caret) = (new TextEdit(selection.Start, selection.End - selection.Start, "\n"), 1);
            }

            int offset = edit.Offset;
            edits.Add(edit);
            after.Add(changes => Selection.Caret(changes.MapOffset(offset, OffsetBias.Before) + caret));
            previousEnd = edit.End;
        }

        Land(edits, after, mergeKey: null);
    }

    /**
    * <summary>
    * Deletes the selected text, or the character before each cursor, as Backspace does;
    * between an empty pair of brackets or quotes the editor added, both; and in indentation
    * that ends in spaces, the spaces back to the tab stop before.
    * </summary>
    */
    public void DeleteLeft()
    {
        ThrowIfDisposed();
        using ActionChange change = Act(EditorActionKind.DeleteLeft);
        EditorOptions options = Options;
        Replace(
            (text, selection) =>
            {
                if (!selection.IsCaret)
                {
                    return new TextEdit(selection.Start, selection.End - selection.Start, string.Empty);
                }

                int caret = selection.Active;
                if (DeletingPair(text, caret) is { } pair)
                {
                    return pair;
                }

                int start = IndentationDeleteStart(text, caret, options) ?? TextMotions.PreviousClusterBoundary(text, caret);
                return start == caret ? null : new TextEdit(start, caret - start, string.Empty);
            },
            DeleteLeftMergeKey);
    }

    /**
    * <summary>
    * Deletes the selected text, or the character after each cursor, as Delete does.
    * </summary>
    */
    public void DeleteRight()
    {
        ThrowIfDisposed();
        using ActionChange change = Act(EditorActionKind.DeleteRight);
        Replace(
            (text, selection) =>
            {
                if (!selection.IsCaret)
                {
                    return new TextEdit(selection.Start, selection.End - selection.Start, string.Empty);
                }

                int end = TextMotions.NextClusterBoundary(text, selection.Active);
                return end == selection.Active ? null : new TextEdit(selection.Active, end - selection.Active, string.Empty);
            },
            DeleteRightMergeKey);
    }

    /**
    * <summary>
    * Indents, as Tab does: a selection over several lines indents each of them by one level
    * (empty lines stay empty, and a last line the selection only reaches the start of is
    * left alone); a cursor, or a selection within a line, is replaced by the indentation up
    * to the next tab stop, in spaces or a tab as the options say.
    * </summary>
    */
    public void Indent()
    {
        ThrowIfDisposed();
        using ActionChange change = Act(EditorActionKind.Indent);
        EditorOptions options = Options;
        ITextSnapshot text = Text;
        string level = options.InsertSpaces ? new string(' ', options.IndentSize) : "\t";
        HashSet<int> lines = [];
        List<TextEdit> edits = [];
        List<int?> ends = [];
        foreach (Selection selection in Selections.Selections)
        {
            if (SpansLines(text, selection))
            {
                foreach (int line in LinesOf(text, selection))
                {
                    if (text.GetLineLength(line) > 0 && lines.Add(line))
                    {
                        edits.Add(new TextEdit(text.GetLineStart(line), 0, level));
                    }
                }

                ends.Add(null);
                continue;
            }

            int cell = TextMotions.GetCell(text, selection.Start, options.TabSize);
            string indent = options.InsertSpaces ? new string(' ', options.IndentSize - (cell % options.IndentSize)) : "\t";
            edits.Add(new TextEdit(selection.Start, selection.End - selection.Start, indent));
            ends.Add(selection.End);
        }

        Apply(edits, ends, mergeKey: null);
    }

    /**
    * <summary>
    * Outdents, as Shift+Tab does: each line of every selection, or each cursor's line, loses
    * one level of indentation: a tab, or the spaces back to the tab stop before.
    * </summary>
    */
    public void Outdent()
    {
        ThrowIfDisposed();
        using ActionChange change = Act(EditorActionKind.Outdent);
        EditorOptions options = Options;
        ITextSnapshot text = Text;
        HashSet<int> lines = [];
        List<TextEdit> edits = [];
        foreach (Selection selection in Selections.Selections)
        {
            foreach (int line in LinesOf(text, selection))
            {
                if (lines.Add(line) && Outdenting(text, line, options.IndentSize) is { } edit)
                {
                    edits.Add(edit);
                }
            }
        }

        Apply(edits, [.. Selections.Selections.Select(_ => (int?)null)], mergeKey: null);
    }

    /**
    * <summary>
    * Undoes the buffer's last step and puts back the selections from before it.
    * </summary>
    * <param name="place">Where the selections go instead, from what the undo did; null to put them back.</param>
    * <returns>True when there was a step to undo.</returns>
    */
    public bool Undo(Func<UndoResult, SelectionSet>? place = null)
    {
        ThrowIfDisposed();
        return Restore(() => Buffer.History.Undo(), place);
    }

    /**
    * <summary>
    * Redoes the last step undone and puts back the selections from after it.
    * </summary>
    * <param name="place">Where the selections go instead, from what the redo did; null to put them back.</param>
    * <returns>True when there was a step to redo.</returns>
    */
    public bool Redo(Func<UndoResult, SelectionSet>? place = null)
    {
        ThrowIfDisposed();
        return Restore(() => Buffer.History.Redo(), place);
    }

    /**
    * <summary>
    * Selects the whole text, the cursor at its end, without scrolling.
    * </summary>
    */
    public void SelectAll()
    {
        ThrowIfDisposed();
        Update(() => MoveTo(SelectionSet.Of(new Selection(0, Text.Length))));
    }

    /**
    * <summary>
    * Selects the word at a cell of the editor, as a double click does
    * (<see cref="WordMotions.WordAt"/>).
    * </summary>
    * <param name="column">The cell's column, from the editor's left edge.</param>
    * <param name="row">The cell's row, from the editor's top.</param>
    */
    public void SelectWordAt(int column, int row)
    {
        ThrowIfDisposed();
        EditorOptions options = Options;
        Update(() =>
        {
            (int start, int end) = WordMotions.WordAt(Text, OffsetAt(column, row, options));
            MoveTo(SelectionSet.Of(new Selection(start, end)));
            Reveal(0, options);
        });
    }

    /**
    * <summary>
    * Puts a single cursor on a line, at a cell or the line's start, and scrolls the line to
    * the middle of the editor when it is out of view, as VS Code's Go to Line does.
    * </summary>
    * <param name="line">The line, from 0; lines past the last go to the last.</param>
    * <param name="cell">The cell in the line, from 0, past the line's end at its end; null for the line's start.</param>
    */
    public void GoTo(int line, int? cell = null)
    {
        ThrowIfDisposed();
        EditorOptions options = Options;
        ITextSnapshot text = Text;
        int start = text.GetLineStart(Math.Clamp(line, 0, text.LineCount - 1));
        MoveInView(cell is int target ? TextMotions.MoveVertically(text, start, 0, Math.Max(0, target), options.TabSize).Offset : start);
    }

    /**
    * <summary>
    * Puts a single cursor at an offset, and scrolls its line to the middle of the editor when
    * it is out of view.
    * </summary>
    * <param name="offset">The offset.</param>
    */
    private void MoveInView(int offset)
    {
        ThrowIfDisposed();
        EditorOptions options = Options;
        Update(() =>
        {
            MoveTo(SelectionSet.Caret(offset));
            Center(options);
            Reveal(options.ScrollOff, options);
        });
    }

    /**
    * <summary>
    * Sets the selections the user moved to, which ends a run of typing or deleting: the
    * next edit is an undo step of its own, even when the cursor came back to where the run
    * ended. Anything but a cursor move also ends selection mode, and Vim's Visual one.
    * </summary>
    * <param name="selections">The selections.</param>
    * <param name="keepSelecting">True for a cursor move, which selection mode extends.</param>
    */
    private void MoveTo(SelectionSet selections, bool keepSelecting = false)
    {
        Acting?.Invoke(this, new EditorAction(EditorActionKind.Move));
        Buffer.History.Break();
        _autoClosed.Clear();
        if (!keepSelecting)
        {
            StopSelecting();
        }

        _tracker.Set(selections);
    }

    /**
    * <summary>
    * Ends selection mode, or Visual selecting, if the editor is in it.
    * </summary>
    */
    private void StopSelecting()
    {
        if (IsSelecting || IsVisual)
        {
            IsSelecting = false;
            IsVisual = false;
            NotifyChanged();
        }
    }

    /**
    * <summary>
    * Whether a character is a space, a tab, or a line break.
    * </summary>
    * <param name="character">The character.</param>
    * <returns>True when it is.</returns>
    */
    private static bool IsBlank(char character)
    {
        return character is ' ' or '\t' or '\n';
    }

    /**
    * <summary>
    * Whether a selection starts and ends on different lines.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="selection">The selection.</param>
    * <returns>True when it does.</returns>
    */
    private static bool SpansLines(ITextSnapshot text, Selection selection)
    {
        return text.GetPosition(selection.Start).Line != text.GetPosition(selection.End).Line;
    }

    /**
    * <summary>
    * The lines a selection covers: from its start's line to its end's, leaving out a last
    * line it only reaches the start of.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="selection">The selection.</param>
    * <returns>The lines, in order.</returns>
    */
    private static IEnumerable<int> LinesOf(ITextSnapshot text, Selection selection)
    {
        TextPosition start = text.GetPosition(selection.Start);
        TextPosition end = text.GetPosition(selection.End);
        int last = end.Line > start.Line && end.Column == 0 ? end.Line - 1 : end.Line;
        return Enumerable.Range(start.Line, last - start.Line + 1);
    }

    /**
    * <summary>
    * The edit that takes one level of indentation off a line: its first tab, or the spaces
    * at its start back to the tab stop before.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="line">The line.</param>
    * <param name="indentSize">The cells of one level.</param>
    * <returns>The edit; null when the line starts with neither.</returns>
    */
    private static TextEdit? Outdenting(ITextSnapshot text, int line, int indentSize)
    {
        int start = text.GetLineStart(line);
        int length = text.GetLineLength(line);
        if (length > 0 && text[start] == '\t')
        {
            return new TextEdit(start, 1, string.Empty);
        }

        int spaces = 0;
        while (spaces < length && text[start + spaces] == ' ')
        {
            spaces++;
        }

        if (spaces == 0)
        {
            return null;
        }

        int remove = spaces - ((spaces - 1) / indentSize * indentSize);
        return new TextEdit(start, remove, string.Empty);
    }

    /**
    * <summary>
    * Makes one edit for every selection, as one undo step, and puts each cursor after its
    * edit.
    * </summary>
    * <param name="edit">The edit for a selection in the text; null to leave it alone.</param>
    * <param name="mergeKey">The undo merge key; null never merges.</param>
    */
    private void Replace(Func<ITextSnapshot, Selection, TextEdit?> edit, string? mergeKey)
    {
        ITextSnapshot text = Text;
        List<TextEdit> edits = [];
        List<int?> ends = [];
        foreach (Selection selection in Selections.Selections)
        {
            TextEdit? made = edit(text, selection);
            if (made is { } each)
            {
                edits.Add(each);
            }

            ends.Add(made?.End);
        }

        Apply(edits, ends, mergeKey);
    }

    /**
    * <summary>
    * Makes edits as one undo step that records the selections before and after them, then
    * scrolls the primary cursor into view.
    * </summary>
    * <param name="edits">The edits, which may touch but not overlap; none changes nothing.</param>
    * <param name="ends">For each selection, in order: where to put a cursor (an offset before the edits, mapped after the inserted text), or null for the selection to follow the edits.</param>
    * <param name="mergeKey">The undo merge key; null never merges.</param>
    */
    private void Apply(List<TextEdit> edits, List<int?> ends, string? mergeKey)
    {
        if (edits.Count > 0)
        {
            Land(edits, [.. ends.Select(end => end is int offset ? CaretAt(offset) : null)], mergeKey);
        }
    }

    /**
    * <summary>
    * Makes edits as one undo step that records the selections before and after them, puts
    * each selection where it lands, and scrolls the primary cursor into view. Without edits,
    * the selections only move, as a closing character typed over moves the cursor.
    * </summary>
    * <param name="edits">The edits, which may touch but not overlap.</param>
    * <param name="after">For each selection, in order: where it lands, from the edits' changes; null to follow the edits.</param>
    * <param name="mergeKey">The undo merge key; null never merges.</param>
    * <returns>The edits' changes; none without edits.</returns>
    */
    private TextChangeSet Land(List<TextEdit> edits, List<Func<TextChangeSet, Selection>?> after, string? mergeKey)
    {
        SelectionSet before = Selections;
        EditorOptions options = Options;
        TextChangeSet changes = new(Text, Text, []);
        Update(() =>
        {
            StopSelecting();
            if (edits.Count == 0)
            {
                // The cursors only move, within the typing, which goes on as the same step
                SelectionSet moved = Landed(before, after, changes);
                Buffer.History.MoveSelectionsAfter(before, moved);
                _tracker.Set(moved);
                Reveal(options.ScrollOff, options);
                return;
            }

            using UndoTransaction transaction = Buffer.History.Begin(before, mergeKey);
            changes = Buffer.Text.Edit(edits);
            SelectionSet landed = Landed(before, after, changes);
            _tracker.Set(landed);
            transaction.Complete(landed);
            Reveal(options.ScrollOff, options);
        });
        return changes;
    }

    /**
    * <summary>
    * Where selections land after an edit.
    * </summary>
    * <param name="before">The selections before it.</param>
    * <param name="after">For each, where it lands; null to follow the edit.</param>
    * <param name="changes">The edit's changes.</param>
    * <returns>The selections after it.</returns>
    */
    private static SelectionSet Landed(SelectionSet before, List<Func<TextChangeSet, Selection>?> after, TextChangeSet changes)
    {
        Selection[] landed = [.. before.Selections.Select((selection, index) => after[index] is { } land ? land(changes) : selection.Map(changes))];
        return new SelectionSet(landed, before.PrimaryIndex);
    }

    /**
    * <summary>
    * Lands a cursor at an offset from before an edit, after any text inserted there.
    * </summary>
    * <param name="offset">The offset before the edit.</param>
    * <returns>Where the cursor lands.</returns>
    */
    private static Func<TextChangeSet, Selection> CaretAt(int offset)
    {
        return changes => Selection.Caret(changes.MapOffset(offset, OffsetBias.After));
    }

    /**
    * <summary>
    * Undoes or redoes a step, sets the selections it recorded, and scrolls the primary
    * cursor into view.
    * </summary>
    * <param name="restore">Undoes or redoes the step.</param>
    * <param name="place">Where the selections go instead of where the step recorded them; null for there.</param>
    * <returns>True when there was a step.</returns>
    */
    private bool Restore(Func<UndoResult?> restore, Func<UndoResult, SelectionSet>? place)
    {
        EditorOptions options = Options;
        bool restored = false;
        Update(() =>
        {
            if (restore() is not { } result)
            {
                return;
            }

            restored = true;
            _autoClosed.Clear();
            StopSelecting();
            if ((place is null ? result.Selections : place(result)) is { } selections)
            {
                _tracker.Set(selections);
            }

            Reveal(options.ScrollOff, options);
        });
        return restored;
    }

    /**
    * <summary>
    * Scrolls the primary cursor's row to the middle of the editor when it is out of view,
    * but not past the last line at the bottom.
    * </summary>
    * <param name="options">The options in effect.</param>
    */
    private void Center(EditorOptions options)
    {
        if (_height == 0)
        {
            return;
        }

        (int line, int row, _, _) = LocateCursor(options);
        int rowsAbove = RowsBetween(Top(options), (line, row), options);
        if (rowsAbove >= 0 && rowsAbove < _height)
        {
            return;
        }

        (int, int) top = Backward((line, row), (_height - 1) / 2, options);
        (int, int) lowest = Backward(LastRow(options), _height - 1, options);
        (_topLine, _topRow) = Compare(top, lowest) > 0 ? lowest : top;
        NotifyChanged();
    }
}

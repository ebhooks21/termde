/**
* Editor.Visual.cs
* Author: Eric Hooks, 2026
* Purpose: What Vim's modes need of an editor: selections that cover the character under the
* cursor too, whole lines, or a block of cells, as in Visual mode, turned into ordinary ones
* before anything else edits; edits placed by the caller; typing over the text; and a report
* of what the user does, so it can be done again.
*/

using Termde.Core.Text;
using Termde.Sdk.Text;

namespace Termde.Core.Editors;

/**
* <summary>
* What an <see cref="EditorAction"/> does.
* </summary>
*/
public enum EditorActionKind
{
    /** <summary>Types text (<see cref="Editor.Type"/>).</summary> */
    Type,

    /** <summary>Types text over the text at the cursor (<see cref="Editor.Overtype"/>).</summary> */
    Overtype,

    /** <summary>Inserts text as it is (<see cref="Editor.InsertText"/>).</summary> */
    InsertText,

    /** <summary>Pastes text (<see cref="Editor.Paste"/>).</summary> */
    Paste,

    /** <summary>Pastes whole lines (<see cref="Editor.Paste"/>).</summary> */
    PasteLines,

    /** <summary>Breaks the line (<see cref="Editor.NewLine"/>).</summary> */
    NewLine,

    /** <summary>Deletes to the left (<see cref="Editor.DeleteLeft"/>).</summary> */
    DeleteLeft,

    /** <summary>Deletes to the right (<see cref="Editor.DeleteRight"/>).</summary> */
    DeleteRight,

    /** <summary>Indents (<see cref="Editor.Indent"/>).</summary> */
    Indent,

    /** <summary>Outdents (<see cref="Editor.Outdent"/>).</summary> */
    Outdent,

    /** <summary>Deletes back to a word's start, as Vim's Ctrl-W does; Vim mode does it, not the editor.</summary> */
    DeleteWordLeft,

    /** <summary>Deletes back to the line's start, as Vim's Ctrl-U does; Vim mode does it, not the editor.</summary> */
    DeleteToLineStart,

    /** <summary>Puts whole lines above the cursor's, as Vim's Ctrl-R Ctrl-O does; Vim mode does it, not the editor.</summary> */
    PutLines,

    /** <summary>Moves the cursors or sets the selections without an edit; not one to do again.</summary> */
    Move,
}

/**
* <summary>
* Something done in an editor, as <see cref="Editor.Acting"/> reports it and
* <see cref="Editor.Perform"/> does it again.
* </summary>
* <param name="Kind">What it does.</param>
* <param name="Text">The text typed or pasted; empty for the others.</param>
*/
public readonly record struct EditorAction(EditorActionKind Kind, string Text = "");

/**
* <summary>
* The part of the <see cref="Editor"/> that Vim's modes use.
* </summary>
*/
public sealed partial class Editor
{
    /** <summary>Raised before something is done in the editor: typing, deleting, or moving the cursor.</summary> */
    public event EventHandler<EditorAction>? Acting;

    /**
    * <summary>
    * Whether the selections are Vim's Visual ones: each covers the character under its cursor
    * too, or whole lines or a block of cells, as its kind says, and every cursor move extends
    * it. Like selection mode, anything but a cursor move ends it; an edit is made on the text
    * covered.
    * </summary>
    */
    public bool IsVisual { get; private set; }

    /** <summary>Whether the cursor is on a character, as Vim's is outside Insert mode, rather than between two: only a bracket under it is marked, not one before it.</summary> */
    public bool IsCursorOnCharacter { get; set; }

    /** <summary>Whether the primary selection covers any text.</summary> */
    public bool HasSelection => IsVisual || !Selections.Primary.IsCaret;

    /**
    * <summary>
    * The selections as standard editing has them, each covering the text between its ends:
    * the editor's own, or what Visual ones cover, a block as a selection on each of its lines
    * that reach it.
    * </summary>
    */
    public SelectionSet CoveredSelections
    {
        get
        {
            if (!IsVisual)
            {
                return Selections;
            }

            ITextSnapshot text = Text;
            int tabSize = Options.TabSize;
            List<Selection> covered = [];
            int primary = 0;
            foreach (Selection selection in Selections.Selections)
            {
                TextSpan[] spans = [.. SelectionSpans.GetSpans(text, selection, inclusive: true, tabSize)];
                TextSpan[] filled = [.. spans.Where(span => !span.IsEmpty)];
                if (selection == Selections.Primary)
                {
                    primary = covered.Count;
                }

                foreach (TextSpan span in filled.Length > 0 ? filled : spans[..1])
                {
                    covered.Add(selection.IsReversed ? new Selection(span.End, span.Offset) : new Selection(span.Offset, span.End));
                }
            }

            return new SelectionSet(covered, primary);
        }
    }

    /** <summary>The text the primary selection covers, the lines of a block joined by line breaks; empty for a caret.</summary> */
    public string SelectedText
    {
        get
        {
            ITextSnapshot text = Text;
            Selection primary = Selections.Primary;
            return HasSelection
                ? string.Join('\n', SelectionSpans.GetSpans(text, primary, IsVisual, Options.TabSize).Select(span => text.GetText(span.Offset, span.Length)))
                : string.Empty;
        }
    }

    /**
    * <summary>
    * Selects as Vim's Visual mode does (<see cref="IsVisual"/>), and scrolls the view so the
    * cursor shows.
    * </summary>
    * <param name="selection">The selection, its kind saying what it covers; a caret covers its character.</param>
    * <exception cref="ArgumentOutOfRangeException">The selection is outside the text.</exception>
    */
    public void SelectVisually(Selection selection)
    {
        ThrowIfDisposed();
        EditorOptions options = Options;
        Update(() =>
        {
            MoveTo(SelectionSet.Of(selection), keepSelecting: true);
            IsSelecting = false;
            IsVisual = true;
            NotifyChanged();
            Reveal(options.ScrollOff, options);
        });
    }

    /**
    * <summary>
    * Turns Visual selections into ordinary ones that cover the same text
    * (<see cref="CoveredSelections"/>), without scrolling; does nothing to others.
    * </summary>
    */
    public void CoverSelections()
    {
        ThrowIfDisposed();
        if (IsVisual)
        {
            SelectionSet covered = CoveredSelections;
            Update(() =>
            {
                StopSelecting();
                _tracker.Set(covered);
            });
        }
    }

    /**
    * <summary>
    * Makes edits as one undo step, puts the selections where the caller says, and scrolls the
    * primary cursor into view. Without edits the selections only move.
    * </summary>
    * <param name="edits">The edits, in the text as it is, which may touch but not overlap.</param>
    * <param name="land">Where the selections go, from the edits' changes, in the text after them.</param>
    */
    public void Edit(IReadOnlyList<TextEdit> edits, Func<TextChangeSet, SelectionSet> land)
    {
        ArgumentNullException.ThrowIfNull(edits);
        ArgumentNullException.ThrowIfNull(land);
        ThrowIfDisposed();
        if (edits.Count == 0)
        {
            SetSelections(land(new TextChangeSet(Text, Text, [])));
            return;
        }

        SelectionSet before = Selections;
        EditorOptions options = Options;
        Update(() =>
        {
            StopSelecting();
            using UndoTransaction transaction = Buffer.History.Begin(before);
            SelectionSet landed = land(Buffer.Text.Edit(edits));
            _tracker.Set(landed);
            transaction.Complete(landed);
            Reveal(options.ScrollOff, options);
        });
    }

    /**
    * <summary>
    * Types text over the character after each cursor, as Vim's Replace mode does: at a line's
    * end, it is added.
    * </summary>
    * <param name="text">The text, usually one character.</param>
    */
    public void Overtype(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        ThrowIfDisposed();
        Act(EditorActionKind.Overtype, text);
        Replace(
            (snapshot, selection) =>
            {
                int end = selection.IsCaret ? Math.Min(TextMotions.NextClusterBoundary(snapshot, selection.Active), TextMotions.LineEnd(snapshot, selection.Active)) : selection.End;
                return new TextEdit(selection.Start, end - selection.Start, text);
            },
            TypeMergeKey);
    }

    /**
    * <summary>
    * Does something again that <see cref="Acting"/> reported, where the cursors are now.
    * </summary>
    * <param name="action">What to do; a move, since where it went is not known, and what only Vim mode does do nothing.</param>
    */
    public void Perform(EditorAction action)
    {
        switch (action.Kind)
        {
            case EditorActionKind.Type:
                Type(action.Text);
                break;
            case EditorActionKind.Overtype:
                Overtype(action.Text);
                break;
            case EditorActionKind.InsertText:
                InsertText(action.Text);
                break;
            case EditorActionKind.Paste:
            case EditorActionKind.PasteLines:
                Paste(action.Text, action.Kind == EditorActionKind.PasteLines);
                break;
            case EditorActionKind.NewLine:
                NewLine();
                break;
            case EditorActionKind.DeleteLeft:
                DeleteLeft();
                break;
            case EditorActionKind.DeleteRight:
                DeleteRight();
                break;
            case EditorActionKind.Indent:
                Indent();
                break;
            case EditorActionKind.Outdent:
                Outdent();
                break;
            default:
                break;
        }
    }

    /**
    * <summary>
    * Starts something the user does: an edit is made on the text Visual selections cover, and
    * is reported. Both are one change with the edit, up to the end of what is returned: who
    * follows the editor, as Vim mode does, must not see the covered text selected before it
    * is edited, and change the selection again.
    * </summary>
    * <param name="kind">What is done.</param>
    * <param name="text">The text typed or pasted.</param>
    * <returns>The change, to dispose of when it is done.</returns>
    */
    private ActionChange Act(EditorActionKind kind, string text = "")
    {
        _updating++;
        CoverSelections();
        Acting?.Invoke(this, new EditorAction(kind, text));
        return new ActionChange(this);
    }

    /**
    * <summary>
    * Something the user does, which is one change until it is disposed of.
    * </summary>
    * <param name="editor">The editor.</param>
    */
    private readonly ref struct ActionChange(Editor editor)
    {
        /** <summary>Ends the change.</summary> */
        public void Dispose()
        {
            editor.EndUpdate();
        }
    }
}

/**
* VimEngine.Marks.cs
* Author: Eric Hooks, 2026
* Purpose: Going to places in Vim mode: marks set with m, by line or character, the jumps
* Ctrl-O and Ctrl-I go through, in other files too, and gv, which selects the last selection
* again.
*/

using Termde.Core.Editors;
using Termde.Core.Text;
using Termde.Sdk.Text;

namespace Termde.Core.Vim;

/**
* <summary>
* The part of the <see cref="VimEngine"/> that remembers places.
* </summary>
*/
public sealed partial class VimEngine
{
    /** <summary>The marks and the jumps.</summary> */
    private readonly VimMarks _marks = new();

    /** <summary>The path of the file shown before this one; null for none.</summary> */
    private string? _pathBefore;

    /** <summary>Whether the engine is going to a place in another file, which it remembers itself.</summary> */
    private bool _isGoingElsewhere;

    /**
    * <summary>
    * Sets the mark the next character names at the cursor (m).
    * </summary>
    */
    public void SetMark()
    {
        Await("m", character => Command((editor, _) =>
        {
            if (character is not [var name] || !_marks.Set(name, PlaceOf(editor)))
            {
                Fail();
            }
        }));
    }

    /**
    * <summary>
    * Goes to the mark the next character names, or gives an operator the text up to it.
    * </summary>
    * <param name="byLine">Whether to go to the first character of its line, and an operator takes whole lines (a quote), rather than to its character (a backtick).</param>
    */
    public void GoToMark(bool byLine)
    {
        Await(byLine ? "'" : "`", character =>
        {
            VimPlace? place = character is [var name] && _editor is { } shown ? _marks.Get(name, shown.Buffer) : null;
            if (place is not null && place.Buffer != _editor?.Buffer)
            {
                GoElsewhere(place, byLine, addsJump: true);
                return;
            }

            Move(new VimMotion("vim.mark", "To Mark", byLine ? VimMotionKind.Linewise : VimMotionKind.Exclusive, [], query =>
                place is null ? null
                : new VimTarget(byLine ? TextMotions.FirstNonBlank(query.Text, place.OffsetIn(query.Text)) : WithinLine(query, place.OffsetIn(query.Text))))
            {
                IsJump = true,
                KeepsNumbered = !byLine,
            });
        });
    }

    /**
    * <summary>
    * Goes back to where the last jumps started, or forward again, as many as the count.
    * </summary>
    * <param name="back">True for back (Ctrl-O).</param>
    */
    public void Jump(bool back)
    {
        VimPlace? elsewhere = null;
        Command((editor, count) =>
        {
            if (_marks.Step(PlaceOf(editor), back ? -(count ?? 1) : count ?? 1) is not { } place)
            {
                Fail();
            }
            else if (place.Buffer == editor.Buffer)
            {
                editor.SetSelections(SelectionSet.Caret(place.OffsetIn(editor.Text)));
            }
            else
            {
                elsewhere = place;
            }
        });
        if (elsewhere is not null)
        {
            GoElsewhere(elsewhere, byLine: false, addsJump: false);
        }
    }

    /**
    * <summary>
    * Selects what was last selected again (gv); while something is selected, the two change
    * places.
    * </summary>
    */
    public void SelectAgain()
    {
        Command((editor, _) =>
        {
            VimFileMarks marks = _marks.Of(editor.Buffer);
            if (marks.Selected is not { } selected)
            {
                Fail();
                return;
            }

            marks.Selected = editor.IsVisual ? marks.Selecting : selected;
            ITextSnapshot text = editor.Text;
            editor.SelectVisually(new Selection(selected.Anchor.OffsetIn(text), selected.Active.OffsetIn(text), selected.Kind, selected.DesiredCell));
        });
    }

    /**
    * <summary>
    * Where an editor's cursor is.
    * </summary>
    * <param name="editor">The editor.</param>
    * <returns>The place.</returns>
    */
    private static VimPlace PlaceOf(Editor editor)
    {
        return VimPlace.At(editor.Buffer, editor.Text, editor.Selections.Primary.Active);
    }

    /**
    * <summary>
    * A place no further than its line's last character, as in Vim, even for an operator,
    * except in Visual mode.
    * </summary>
    * <param name="query">What the motion is asked.</param>
    * <param name="offset">The place.</param>
    * <returns>The offset.</returns>
    */
    private static int WithinLine(VimMotionQuery query, int offset)
    {
        return query.PastEnd && query.Operator is null ? offset : Math.Min(offset, VimMotions.LastCharacter(query.Text, offset));
    }

    /**
    * <summary>
    * Goes to a place in another file, opening it again when it was closed. An operator that
    * waits, or a selection, cannot reach there.
    * </summary>
    * <param name="place">The place.</param>
    * <param name="byLine">Whether to go to the first character of its line.</param>
    * <param name="addsJump">Whether Ctrl-O comes back.</param>
    */
    private void GoElsewhere(VimPlace place, bool byLine, bool addsJump)
    {
        bool goes = false;
        Command((editor, _) =>
        {
            goes = _input.Operator is null && !editor.IsVisual;
            if (!goes)
            {
                Fail();
            }
            else if (addsJump)
            {
                _marks.AddJump(PlaceOf(editor));
            }
        });
        if (!goes)
        {
            return;
        }

        _isGoingElsewhere = true;
        try
        {
            if (!place.Buffer.IsClosed)
            {
                _workbench.ShowBuffer(place.Buffer);
            }
            else if (place.Buffer.Path is not { } path || !_opener.OpenFile(path))
            {
                Fail();
                return;
            }

            Settle();
        }
        finally
        {
            _isGoingElsewhere = false;
        }

        Command((editor, _) =>
        {
            int offset = place.OffsetIn(editor.Text);
            editor.SetSelections(SelectionSet.Caret(byLine ? TextMotions.FirstNonBlank(editor.Text, offset) : offset));
        });
    }

    /**
    * <summary>
    * Remembers where the cursor was when another file is shown: as a jump, and as the mark
    * for the place the file was left at.
    * </summary>
    */
    private void RememberLeaving()
    {
        if (_editor is { } editor && _left is { } left && _workbench.ActiveEditor is not null)
        {
            VimPlace place = VimPlace.At(editor.Buffer, left.Text, left.Selections.Primary.Active);
            _marks.Of(editor.Buffer).Set('"', place);
            _pathBefore = editor.Buffer.Path;
            if (!_isGoingElsewhere)
            {
                _marks.AddJump(place);
            }
        }
    }

    /**
    * <summary>
    * Remembers where the cursor was when something else goes to a place in the file, such as
    * to a definition, so Ctrl-O comes back.
    * </summary>
    * <param name="sender">The editor.</param>
    * <param name="args">Nothing.</param>
    */
    private void OnLeaving(object? sender, EventArgs args)
    {
        if (IsOn && !_busy && _editor is { } editor)
        {
            _marks.AddJump(PlaceOf(editor));
        }
    }

    /**
    * <summary>
    * Remembers what is selected, for when it no longer is.
    * </summary>
    * <param name="editor">The editor.</param>
    */
    private void RememberSelection(Editor editor)
    {
        VimFileMarks marks = _marks.Of(editor.Buffer);
        if (editor.IsVisual)
        {
            Selection selection = editor.Selections.Primary;
            marks.Selecting = new VimSelected(
                VimPlace.At(editor.Buffer, editor.Text, selection.Anchor),
                VimPlace.At(editor.Buffer, editor.Text, selection.Active),
                selection.Kind,
                selection.DesiredCell);
        }
        else if (marks.Selecting is { } ended)
        {
            marks.Selected = ended;
            marks.Selecting = null;
        }
    }
}

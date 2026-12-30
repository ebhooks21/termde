/**
* VimEngine.Scrolling.cs
* Author: Eric Hooks, 2026
* Purpose: What scrolls in Vim mode: Ctrl-D and Ctrl-U by half a page, Ctrl-F and Ctrl-B by a
* page, and zt, zz, and zb, which put the cursor's line at the top, middle, or bottom.
*/

using Termde.Core.Editors;
using Termde.Core.Text;
using Termde.Sdk.Text;

namespace Termde.Core.Vim;

/**
* <summary>
* The scrolling part of the <see cref="VimEngine"/>.
* </summary>
*/
public sealed partial class VimEngine
{
    /** <summary>The rows Ctrl-D and Ctrl-U scroll once a count said so; null for half the height.</summary> */
    private int? _scrollRows;

    /**
    * <summary>
    * Scrolls by half a page with the cursor, or by as many rows as the count says, then and
    * from then on.
    * </summary>
    * <param name="up">True to scroll up.</param>
    */
    public void ScrollHalfPage(bool up)
    {
        Command((editor, count) =>
        {
            if (_input.Operator is null)
            {
                _scrollRows = count ?? _scrollRows;
                int rows = Math.Clamp(_scrollRows ?? (editor.Height / 2), 1, Math.Max(1, editor.Height));
                GoAfterScrolling(editor, editor.ScrollByRows(up ? -rows : rows));
            }
        });
    }

    /**
    * <summary>
    * Scrolls by a page, or as many as the count says.
    * </summary>
    * <param name="up">True to scroll up.</param>
    */
    public void ScrollPage(bool up)
    {
        Command((editor, count) =>
        {
            if (_input.Operator is null)
            {
                GoAfterScrolling(editor, editor.ScrollByPages(up ? -(count ?? 1) : count ?? 1));
            }
        });
    }

    /**
    * <summary>
    * Scrolls so the cursor's line is at a place in the view, first going to the line the
    * count says.
    * </summary>
    * <param name="place">The place.</param>
    */
    public void ScrollCursorTo(ViewPlace place)
    {
        Command((editor, count) =>
        {
            if (_input.Operator is not null)
            {
                return;
            }

            if (count is { } number)
            {
                ITextSnapshot text = editor.Text;
                Selection primary = editor.Selections.Primary;
                int line = Math.Clamp(number - 1, 0, text.LineCount - 1);
                VerticalMove move = TextMotions.MoveVertically(text, primary.Active, line - text.GetPosition(primary.Active).Line, primary.DesiredCell, editor.Options.TabSize);
                Place(editor, new VimTarget(move.Offset, move.DesiredCell));
            }

            editor.ScrollCursorTo(place);
        });
    }

    /**
    * <summary>
    * Puts the cursor on a line's first character that is not blank, with the view staying
    * where it was scrolled to.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="line">The line; null when nothing scrolled.</param>
    */
    private static void GoAfterScrolling(Editor editor, int? line)
    {
        if (line is { } to)
        {
            (int topLine, int topRow) = (editor.TopLine, editor.TopRow);
            Place(editor, new VimTarget(VimMotions.FirstNonBlank(editor.Text, editor.Text.GetLineStart(to))));
            editor.ScrollTo(topLine, topRow, editor.LeftCell);
        }
    }

    /**
    * <summary>
    * Moves the cursor, or extends the Visual selection.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="target">Where to.</param>
    */
    private static void Place(Editor editor, VimTarget target)
    {
        if (editor.IsVisual)
        {
            editor.SelectVisually(editor.Selections.Primary.ExtendTo(target.Offset, target.DesiredCell));
        }
        else
        {
            editor.SetSelections(SelectionSet.Of(Selection.Caret(target.Offset, target.DesiredCell)));
        }
    }
}

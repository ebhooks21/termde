/**
* Editor.Elsewhere.cs
* Author: Eric Hooks, 2026
* Purpose: Changes many places of the text at once for something other than typing, such as
* renaming a name or laying the file out, while the cursors stay in the text they are in.
*/

using Termde.Core.Text;
using Termde.Sdk.Text;

namespace Termde.Core.Editors;

/**
* <summary>
* The part of the <see cref="Editor"/> that changes the whole text.
* </summary>
*/
public sealed partial class Editor
{
    /** <summary>Raised when the cursor is about to go to a place that is no move of its own, such as a definition, and may be wanted back.</summary> */
    public event EventHandler? Leaving;

    /**
    * <summary>
    * Changes the text in one undo step of its own. A cursor in text that is replaced stays as
    * many lines and characters into the new one.
    * </summary>
    * <param name="edits">The edits, in the text as it is; those that overlap one before are left out.</param>
    * <returns>False when they change nothing.</returns>
    */
    public bool EditThroughout(IReadOnlyList<TextEdit> edits)
    {
        ArgumentNullException.ThrowIfNull(edits);
        ThrowIfDisposed();
        ITextSnapshot text = Text;
        List<TextEdit> apart = Apart(edits.Where(edit => edit.Length != edit.Text.Length || text.GetText(edit.Offset, edit.Length) != edit.Text));
        if (apart.Count == 0)
        {
            return false;
        }

        SelectionSet before = Selections;
        EditorOptions options = Options;
        Update(() =>
        {
            Buffer.History.Break();
            using (UndoTransaction transaction = Buffer.History.Begin(before))
            {
                TextChangeSet changes = Buffer.Text.Edit(apart);
                SelectionSet landed = new(
                    [.. before.Selections.Select(selection => selection with { Anchor = Kept(text, apart, selection.Anchor), Active = Kept(text, apart, selection.Active), DesiredCell = null })],
                    before.PrimaryIndex);
                _tracker.Set(landed);
                transaction.Complete(landed);
                Reveal(options.ScrollOff, options);
                EditedElsewhere?.Invoke(this, changes);
            }

            Buffer.History.Break();
        });
        return true;
    }

    /**
    * <summary>
    * Puts edits in order, without those that overlap one before. What is put in at a place
    * goes before what replaces the text there.
    * </summary>
    * <param name="edits">The edits.</param>
    * <returns>Those to make.</returns>
    */
    private static List<TextEdit> Apart(IEnumerable<TextEdit> edits)
    {
        List<TextEdit> apart = [];
        foreach (TextEdit edit in edits.OrderBy(edit => edit.Offset).ThenBy(edit => edit.Length > 0))
        {
            if (apart.Count == 0 || edit.Offset >= apart[^1].End)
            {
                apart.Add(edit);
            }
        }

        return apart;
    }

    /**
    * <summary>
    * Finds where an offset is after edits.
    * </summary>
    * <param name="text">The text before them.</param>
    * <param name="edits">The edits, in order.</param>
    * <param name="offset">The offset.</param>
    * <returns>The offset in the text after them.</returns>
    */
    private static int Kept(ITextSnapshot text, List<TextEdit> edits, int offset)
    {
        int moved = 0;
        foreach (TextEdit edit in edits)
        {
            if (offset < edit.Offset)
            {
                break;
            }

            if (edit.Length > 0 && offset < edit.End)
            {
                // As many lines down in the new text, and as far into the line
                string passed = text.GetText(edit.Offset, offset - edit.Offset);
                int start = 0;
                for (int lines = passed.Count(character => character == '\n'); lines > 0; lines--)
                {
                    int end = edit.Text.IndexOf('\n', start);
                    if (end < 0)
                    {
                        return edit.Offset + moved + edit.Text.Length;
                    }

                    start = end + 1;
                }

                int lineEnd = edit.Text.IndexOf('\n', start);
                int column = passed.Length - 1 - passed.LastIndexOf('\n');
                return edit.Offset + moved + Math.Min(start + column, lineEnd < 0 ? edit.Text.Length : lineEnd);
            }

            moved += edit.Text.Length - edit.Length;
        }

        return offset + moved;
    }
}

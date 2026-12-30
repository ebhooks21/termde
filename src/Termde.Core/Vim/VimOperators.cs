/**
* VimOperators.cs
* Author: Eric Hooks, 2026
* Purpose: Vim's operators as data: what each is called, its keys, and what it does to the text
* a motion or a Visual selection gives it: d deletes, and c deletes and starts Insert mode.
*/

using Termde.Core.Editors;
using Termde.Core.Text;
using Termde.Sdk.Text;

namespace Termde.Core.Vim;

/**
* <summary>
* An operator.
* </summary>
* <param name="Id">The id of the command that runs it.</param>
* <param name="Title">The command's title.</param>
* <param name="Keys">Its keys.</param>
* <param name="StartsInsert">Whether Insert mode starts after it.</param>
* <param name="Run">What it does to the text, in an editor whose cursor is at the range's origin.</param>
*/
public sealed record VimOperator(string Id, string Title, string Keys, bool StartsInsert, Action<Editor, VimRange> Run);

/**
* <summary>
* The operators there are.
* </summary>
*/
public static class VimOperators
{
    /** <summary>Deletes the text.</summary> */
    public static readonly VimOperator Delete = new("vim.delete", "Delete", "d", StartsInsert: false, DeleteText);

    /** <summary>Deletes the text and starts Insert mode there.</summary> */
    public static readonly VimOperator Change = new("vim.change", "Change", "c", StartsInsert: true, ChangeText);

    /** <summary>Every operator.</summary> */
    public static IReadOnlyList<VimOperator> All { get; } = [Delete, Change];

    /**
    * <summary>
    * Deletes text: lines go with a line break, the cursor on the first character of the line
    * that takes their place.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="range">The text.</param>
    */
    private static void DeleteText(Editor editor, VimRange range)
    {
        if (range.Kind != SelectionKind.Line)
        {
            int start = range.Spans[0].Offset;
            editor.Edit(Deleting(range.Spans), _ => SelectionSet.Caret(start));
            return;
        }

        ITextSnapshot text = editor.Text;
        (int from, int to) = (range.Spans[0].Offset, range.Spans[0].End);
        if (range.LastLine < text.LineCount - 1)
        {
            to++;
        }
        else if (range.FirstLine > 0)
        {
            // The last line goes with the break before it, so no empty line is left behind
            from--;
        }

        editor.Edit(
            Deleting([TextSpan.FromBounds(from, to)]),
            changes =>
            {
                int line = Math.Min(range.FirstLine, changes.After.LineCount - 1);
                return SelectionSet.Caret(TextMotions.FirstNonBlank(changes.After, changes.After.GetLineStart(line)));
            });
    }

    /**
    * <summary>
    * Deletes text to type other text there: lines leave one, with the first one's indentation
    * unless new lines are not indented, and a block leaves a cursor on each of its lines.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="range">The text.</param>
    */
    private static void ChangeText(Editor editor, VimRange range)
    {
        IReadOnlyList<TextSpan> spans = range.Spans;
        if (range.Kind == SelectionKind.Line && editor.Options.AutoIndent != AutoIndent.None)
        {
            spans = [TextSpan.FromBounds(TextMotions.FirstNonBlank(editor.Text, spans[0].Offset), spans[0].End)];
        }

        editor.Edit(Deleting(spans), changes => new SelectionSet([.. spans.Select(span => Selection.Caret(changes.MapOffset(span.Offset, OffsetBias.Before)))]));
    }

    /**
    * <summary>
    * The edits that delete spans.
    * </summary>
    * <param name="spans">The spans.</param>
    * <returns>An edit for each that is not empty.</returns>
    */
    private static TextEdit[] Deleting(IReadOnlyList<TextSpan> spans)
    {
        return [.. spans.Where(span => !span.IsEmpty).Select(span => TextEdit.Delete(span.Offset, span.Length))];
    }
}

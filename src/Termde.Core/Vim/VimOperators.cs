/**
* VimOperators.cs
* Author: Eric Hooks, 2026
* Purpose: Vim's operators as data: what each is called, its keys, and what it does to the text
* a motion, a text object, or a Visual selection gives it: d deletes, c deletes and starts Insert
* mode, y copies, the angle brackets indent, = indents as the language does, and gu, gU, and g~ change case.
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
* <param name="Keys">Its keys; the last one again gives it the cursor's line.</param>
* <param name="Run">What it does to the text, in an editor whose cursor is at the range's origin, and how often, for those that a count before the operator repeats in Visual mode.</param>
*/
public sealed record VimOperator(string Id, string Title, string Keys, Action<Editor, VimRange, int> Run)
{
    /** <summary>The keys that also run it in Visual mode.</summary> */
    public string[] VisualKeys { get; init; } = [];

    /** <summary>Whether Insert mode starts after it.</summary> */
    public bool StartsInsert { get; init; }

    /** <summary>Whether it changes the text, so . does it again.</summary> */
    public bool Changes { get; init; } = true;

    /** <summary>Whether the text is kept for p to put.</summary> */
    public bool Keeps { get; init; }

    /** <summary>What the status bar shows of it.</summary> */
    public string Shown => Keys.Replace(" ", string.Empty, StringComparison.Ordinal);

    /** <summary>Its last key.</summary> */
    public string LastKey => Keys[^1..];
}

/**
* <summary>
* The operators there are.
* </summary>
*/
public static class VimOperators
{
    /** <summary>Deletes the text.</summary> */
    public static readonly VimOperator Delete = new("vim.delete", "Delete", "d", (editor, range, _) => DeleteText(editor, range)) { Keeps = true };

    /** <summary>Deletes the text and starts Insert mode there.</summary> */
    public static readonly VimOperator Change = new("vim.change", "Change", "c", (editor, range, _) => ChangeText(editor, range)) { StartsInsert = true, Keeps = true };

    /** <summary>Copies the text.</summary> */
    public static readonly VimOperator Yank = new("vim.yank", "Yank (Copy)", "y", (_, _, _) => { }) { Changes = false, Keeps = true };

    /** <summary>Indents the lines.</summary> */
    public static readonly VimOperator Indent = new("vim.indent", "Indent Lines", ">", (editor, range, times) => Shift(editor, range, times));

    /** <summary>Indents the lines less.</summary> */
    public static readonly VimOperator Outdent = new("vim.outdent", "Outdent Lines", "<", (editor, range, times) => Shift(editor, range, -times));

    /** <summary>Every operator.</summary> */
    public static IReadOnlyList<VimOperator> All { get; } =
    [
        Delete,
        Change,
        Yank,
        Indent,
        Outdent,
        new VimOperator("vim.reindent", "Reindent Lines", "=", (editor, range, _) => EditLines(editor, range, editor.ReindentLines(range.FirstLine, range.LastLine))),
        new VimOperator("vim.lowercase", "Make Lowercase", "g u", (editor, range, _) => Recase(editor, range, VimCase.Lower)) { VisualKeys = ["u"] },
        new VimOperator("vim.uppercase", "Make Uppercase", "g U", (editor, range, _) => Recase(editor, range, VimCase.Upper)) { VisualKeys = ["U"] },
        new VimOperator("vim.swapCase", "Swap Case", "g ~", (editor, range, _) => Recase(editor, range, VimCase.Swapped)) { VisualKeys = ["~"] },
    ];

    /**
    * <summary>
    * Changes the case of text, the cursor at its start.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="range">The text.</param>
    * <param name="to">The case.</param>
    */
    private static void Recase(Editor editor, VimRange range, VimCase to)
    {
        int cursor = editor.Selections.Primary.Active;
        ITextSnapshot text = editor.Text;
        List<TextEdit> edits = [];
        foreach (TextSpan span in range.Spans)
        {
            string before = text.GetText(span.Offset, span.Length);
            string after = VimCases.Convert(before, to);
            if (after != before)
            {
                edits.Add(new TextEdit(span.Offset, span.Length, after));
            }
        }

        // Its text can only get longer or shorter after the start
        editor.Edit(edits, _ => SelectionSet.Caret(cursor));
    }

    /**
    * <summary>
    * Indents lines, or the text from a block's left edge on, more or less.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="range">The text.</param>
    * <param name="levels">The levels; negative for less.</param>
    */
    private static void Shift(Editor editor, VimRange range, int levels)
    {
        if (range.Kind == SelectionKind.Block)
        {
            int start = range.Spans[0].Offset;
            editor.Edit(editor.ShiftBlock(range.Spans, levels), _ => SelectionSet.Caret(start));
            return;
        }

        EditLines(editor, range, editor.ShiftLines(range.FirstLine, range.LastLine, levels));
    }

    /**
    * <summary>
    * Makes edits to lines, the cursor on the first one's first character that is not blank.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="range">The lines.</param>
    * <param name="edits">The edits.</param>
    */
    private static void EditLines(Editor editor, VimRange range, IReadOnlyList<TextEdit> edits)
    {
        editor.Edit(edits, changes => SelectionSet.Caret(TextMotions.FirstNonBlank(changes.After, changes.After.GetLineStart(range.FirstLine))));
    }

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

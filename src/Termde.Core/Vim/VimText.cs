/**
* VimText.cs
* Author: Eric Hooks, 2026
* Purpose: Text that y, d, and c keep, and how p and P put it: characters into a line, whole
* lines between lines, and a block beside a column of the lines from the cursor's on.
*/

using Termde.Core.Editors;
using Termde.Core.Text;
using Termde.Sdk.Text;

namespace Termde.Core.Vim;

/**
* <summary>
* Text kept to be put elsewhere.
* </summary>
* <param name="Kind">Whether it is characters, whole lines, or a block.</param>
* <param name="Lines">Its lines, without line breaks.</param>
*/
public sealed record VimText(SelectionKind Kind, IReadOnlyList<string> Lines)
{
    /**
    * <summary>
    * Copies the text of a range.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="range">The range.</param>
    * <returns>The copy.</returns>
    */
    public static VimText Of(ITextSnapshot text, VimRange range)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(range);
        if (range.Kind == SelectionKind.Block)
        {
            // Lines the block does not reach have no span, but are empty lines of it
            string[] lines = [.. Enumerable.Repeat(string.Empty, range.LastLine - range.FirstLine + 1)];
            foreach (TextSpan span in range.Spans)
            {
                lines[text.GetPosition(span.Offset).Line - range.FirstLine] = text.GetText(span.Offset, span.Length);
            }

            return new VimText(range.Kind, lines);
        }

        TextSpan whole = range.Spans[0];
        return new VimText(range.Kind, text.GetText(whole.Offset, whole.Length).Split('\n'));
    }

    /**
    * <summary>
    * Reads text from the clipboard: whole lines when it ends with a line break, unless it is
    * text that was written there, which stays what it was.
    * </summary>
    * <param name="shared">The clipboard's text.</param>
    * <param name="written">What was last written there; null for nothing.</param>
    * <returns>The text; null when the clipboard is empty.</returns>
    */
    public static VimText? OfShared(string shared, VimText? written)
    {
        ArgumentNullException.ThrowIfNull(shared);
        string text = shared.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        return text.Length == 0 ? null
            : written?.ToShared() == text ? written
            : text.EndsWith('\n') ? new VimText(SelectionKind.Line, text[..^1].Split('\n'))
            : new VimText(SelectionKind.Character, text.Split('\n'));
    }

    /**
    * <summary>
    * The text as the clipboard gets it: whole lines end with a line break.
    * </summary>
    * <returns>The text.</returns>
    */
    public string ToShared()
    {
        return string.Join('\n', Lines) + (Kind == SelectionKind.Line ? "\n" : string.Empty);
    }

    /**
    * <summary>
    * Puts the text beside the cursor: characters and blocks before or after its character,
    * and lines above or below its line.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="after">Whether to put it after.</param>
    * <param name="count">How often.</param>
    */
    public void Put(Editor editor, bool after, int count)
    {
        ArgumentNullException.ThrowIfNull(editor);
        ITextSnapshot text = editor.Text;
        int cursor = editor.Selections.Primary.Active;
        if (Kind == SelectionKind.Line)
        {
            int line = text.GetPosition(cursor).Line;
            PutLines(editor, after ? line + 1 : line, count);
            return;
        }

        if (Lines is [""])
        {
            return;
        }

        PutAt(editor, after ? Math.Min(TextMotions.NextClusterBoundary(text, cursor), TextMotions.LineEnd(text, cursor)) : cursor, count);
    }

    /**
    * <summary>
    * Puts the text in place of a Visual selection. Characters of one line go on each line of
    * a block, and lines put in place of characters break the line.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="range">What the selection covers.</param>
    * <param name="count">How often.</param>
    */
    public void PutOver(Editor editor, VimRange range, int count)
    {
        ArgumentNullException.ThrowIfNull(editor);
        ArgumentNullException.ThrowIfNull(range);
        int start = range.Spans[0].Offset;
        if (range.Kind == SelectionKind.Line)
        {
            // Whatever takes the place of lines is lines
            string lines = Joined(count);
            editor.Edit([new TextEdit(start, range.Spans[0].Length, lines)], changes => AtLine(changes.After, range.FirstLine));
            return;
        }

        if (range.Kind == SelectionKind.Block && Kind == SelectionKind.Character && Lines.Count == 1)
        {
            string repeated = Repeated(Lines[0], count);
            editor.Edit([.. range.Spans.Select(span => new TextEdit(span.Offset, span.Length, repeated))], _ => SelectionSet.Caret(start));
            return;
        }

        editor.Edit([.. range.Spans.Where(span => !span.IsEmpty).Select(span => TextEdit.Delete(span.Offset, span.Length))], _ => SelectionSet.Caret(start));
        if (Kind != SelectionKind.Line)
        {
            PutAt(editor, start, count);
        }
        else if (range.Kind == SelectionKind.Block)
        {
            PutLines(editor, range.LastLine + 1, count);
        }
        else
        {
            editor.Edit([TextEdit.Insert(start, "\n" + Joined(count) + "\n")], changes => AtLine(changes.After, range.FirstLine + 1));
        }
    }

    /**
    * <summary>
    * Puts whole lines before a line, the cursor on the first character of the first that is
    * not blank.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="line">The line; one more than the last to put them after that.</param>
    * <param name="count">How often.</param>
    */
    private void PutLines(Editor editor, int line, int count)
    {
        ITextSnapshot text = editor.Text;
        TextEdit edit = line < text.LineCount ? TextEdit.Insert(text.GetLineStart(line), Joined(count) + "\n") : TextEdit.Insert(text.Length, "\n" + Joined(count));
        editor.Edit([edit], changes => AtLine(changes.After, line));
    }

    /**
    * <summary>
    * Puts characters or a block at a place, the cursor on the last character put, or for
    * several lines on the first.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="offset">The place.</param>
    * <param name="count">How often.</param>
    */
    private void PutAt(Editor editor, int offset, int count)
    {
        if (Kind == SelectionKind.Block)
        {
            PutBlock(editor, offset, count);
            return;
        }

        string repeated = Repeated(string.Join('\n', Lines), count);
        int end = offset + repeated.Length;
        editor.Edit(
            [TextEdit.Insert(offset, repeated)],
            changes => SelectionSet.Caret(Lines.Count > 1 || end == offset ? offset : TextMotions.PreviousClusterBoundary(changes.After, end)));
    }

    /**
    * <summary>
    * Puts a block with its top left at a place. Lines that end before it are filled with
    * spaces, and lines are added when there are too few.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="offset">The place.</param>
    * <param name="count">How often, side by side.</param>
    */
    private void PutBlock(Editor editor, int offset, int count)
    {
        int first = editor.Text.GetPosition(offset).Line;
        int missing = first + Lines.Count - editor.Text.LineCount;
        if (missing > 0)
        {
            editor.Edit([TextEdit.Insert(editor.Text.Length, new string('\n', missing))], _ => SelectionSet.Caret(offset));
        }

        ITextSnapshot text = editor.Text;
        int tabSize = editor.Options.TabSize;
        int cell = TextMotions.GetCell(text, offset, tabSize);
        int width = Lines.Max(line => TextCells.GetLineWidth(line, tabSize));
        List<TextEdit> edits = [];
        for (int index = 0; index < Lines.Count; index++)
        {
            int lineStart = text.GetLineStart(first + index);
            int lineEnd = lineStart + text.GetLineLength(first + index);
            int at = index == 0 ? offset : TextMotions.MoveVertically(text, lineStart, 0, cell, tabSize).Offset;
            string filling = new(' ', Math.Max(0, cell - TextMotions.GetCell(text, at, tabSize)));
            string padded = Lines[index] + new string(' ', width - TextCells.GetLineWidth(Lines[index], tabSize));

            // Nothing is filled after the last text of a line
            string row = at == lineEnd ? Repeated(padded, count - 1) + Lines[index] : Repeated(padded, count);
            edits.Add(TextEdit.Insert(at, filling + row));
        }

        editor.Edit([.. edits.Where(edit => edit.Text.Length > 0)], _ => SelectionSet.Caret(offset));
    }

    /**
    * <summary>
    * The lines, repeated, with line breaks between them.
    * </summary>
    * <param name="count">How often.</param>
    * <returns>The text.</returns>
    */
    private string Joined(int count)
    {
        return string.Join('\n', Enumerable.Repeat(string.Join('\n', Lines), count));
    }

    /**
    * <summary>
    * Text repeated.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="count">How often.</param>
    * <returns>The repeated text.</returns>
    */
    private static string Repeated(string text, int count)
    {
        return string.Concat(Enumerable.Repeat(text, count));
    }

    /**
    * <summary>
    * A cursor on a line's first character that is not blank.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="line">The line.</param>
    * <returns>The cursor.</returns>
    */
    private static SelectionSet AtLine(ITextSnapshot text, int line)
    {
        return SelectionSet.Caret(TextMotions.FirstNonBlank(text, text.GetLineStart(line)));
    }
}

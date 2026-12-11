/**
* Editor.AutoIndent.cs
* Author: Eric Hooks, 2026
* Purpose: Indentation as you type: Enter indents the new line as the line it breaks, one
* level more after an opening bracket (and between a pair of brackets puts the closing one on
* a line of its own); a line of nothing but indentation gives it up to the new line rather
* than keeping trailing blanks; a closing bracket typed at the start of a line goes back to
* the indentation it closes; and Backspace in indentation of spaces deletes back to the tab
* stop before, as VS Code does. Rules of each language come with Phase 6's languages.
*/

using Termde.Core.Text;
using Termde.Sdk.Text;

namespace Termde.Core.Editors;

/**
* <summary>
* The automatic indentation part of the <see cref="Editor"/>.
* </summary>
*/
public sealed partial class Editor
{
    /** <summary>How many lines above a closing bracket are searched for one with text, to find the indentation it goes back to.</summary> */
    private const int LinesSearchedAbove = 1000;

    /**
    * <summary>
    * The edit Enter makes at a selection, and where the cursor goes in the text it inserts.
    * With <see cref="AutoIndent.None"/>, only a line break. Otherwise the new line gets the
    * indentation before the cursor, and the blanks after the cursor go, so the text moved
    * down starts at that indentation; when only blanks are before the cursor, they move down
    * with it, leaving the line empty. With <see cref="AutoIndent.Brackets"/>, after an
    * opening bracket the new line is one level deeper, and when its closing bracket follows,
    * that goes on the line after, at the first line's indentation.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="selection">The selection, which the edit replaces.</param>
    * <param name="options">The options in effect.</param>
    * <returns>The edit, and the cursor's place in its inserted text.</returns>
    */
    private static (TextEdit Edit, int Caret) LineBreak(ITextSnapshot text, Selection selection, EditorOptions options)
    {
        int start = selection.Start;
        int end = selection.End;
        if (options.AutoIndent == AutoIndent.None)
        {
            return (new TextEdit(start, end - start, "\n"), 1);
        }

        int lineStart = LineStartOf(text, start);
        string before = text.GetText(lineStart, start - lineStart);
        string indentation = LeadingBlanks(before);
        if (indentation.Length == before.Length)
        {
            return (new TextEdit(lineStart, end - lineStart, "\n" + indentation), 1 + indentation.Length);
        }

        int lineEnd = LineEndOf(text, end);
        int after = end;
        while (after < lineEnd && text[after] is ' ' or '\t')
        {
            after++;
        }

        string inserted = "\n" + indentation;
        int caret = inserted.Length;
        string written = before.TrimEnd(' ', '\t');
        if (options.AutoIndent == AutoIndent.Brackets && IsOpeningBracket(written[^1]))
        {
            inserted += OneLevel(options);
            caret = inserted.Length;
            if (after < lineEnd && text[after] == ClosingOf(written[^1]))
            {
                inserted += "\n" + indentation;
            }
        }

        return (new TextEdit(start, after - start, inserted), caret);
    }

    /**
    * <summary>
    * The indentation a closing bracket typed at a caret takes, when only blanks are before
    * the caret on its line: that of the nearest line above with text when it ends with an
    * opening bracket, which the bracket typed closes; otherwise one level less than it.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="caret">The caret.</param>
    * <param name="options">The options in effect.</param>
    * <returns>The indentation; null when the line has text before the caret, or would not get less indented.</returns>
    */
    private static string? OutdentedIndentation(ITextSnapshot text, int caret, EditorOptions options)
    {
        int line = text.GetPosition(caret).Line;
        int lineStart = text.GetLineStart(line);
        string before = text.GetText(lineStart, caret - lineStart);
        if (before.Length == 0 || LeadingBlanks(before).Length != before.Length)
        {
            return null;
        }

        for (int above = line - 1; above >= 0 && above >= line - LinesSearchedAbove; above--)
        {
            string content = text.GetLineText(above);
            string blanks = LeadingBlanks(content);
            if (blanks.Length == content.Length)
            {
                continue;
            }

            bool opens = IsOpeningBracket(content.TrimEnd(' ', '\t')[^1]);
            int cells = Math.Max(0, CellsOf(blanks, options.TabSize) - (opens ? 0 : options.IndentSize));
            if (cells >= CellsOf(before, options.TabSize))
            {
                return null;
            }

            return opens ? blanks : Indentation(cells, options);
        }

        return null;
    }

    /**
    * <summary>
    * Where Backspace at a caret starts deleting when the caret is in indentation that ends
    * in spaces: back to the tab stop before, over spaces only, as VS Code does.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="caret">The caret.</param>
    * <param name="options">The options in effect.</param>
    * <returns>The offset to delete from; null when Backspace deletes one character as usual.</returns>
    */
    private static int? IndentationDeleteStart(ITextSnapshot text, int caret, EditorOptions options)
    {
        int lineStart = LineStartOf(text, caret);
        if (caret == lineStart || text[caret - 1] != ' ')
        {
            return null;
        }

        for (int offset = lineStart; offset < caret; offset++)
        {
            if (text[offset] is not (' ' or '\t'))
            {
                return null;
            }
        }

        int cell = TextMotions.GetCell(text, caret, options.TabSize);
        int stop = (cell - 1) / options.IndentSize * options.IndentSize;
        int start = caret;
        while (start > lineStart && text[start - 1] == ' ' && cell > stop)
        {
            start--;
            cell--;
        }

        return start < caret - 1 ? start : null;
    }

    /**
    * <summary>
    * The spaces and tabs a line, or the part of one, starts with.
    * </summary>
    * <param name="line">The line's text.</param>
    * <returns>The blanks.</returns>
    */
    private static string LeadingBlanks(string line)
    {
        int length = 0;
        while (length < line.Length && line[length] is ' ' or '\t')
        {
            length++;
        }

        return line[..length];
    }

    /**
    * <summary>
    * How many cells blanks take from the start of a line: a tab goes to the next tab stop.
    * </summary>
    * <param name="blanks">The spaces and tabs.</param>
    * <param name="tabSize">The cells between tab stops.</param>
    * <returns>The cells.</returns>
    */
    private static int CellsOf(string blanks, int tabSize)
    {
        int cells = 0;
        foreach (char blank in blanks)
        {
            cells = blank == '\t' ? (cells / tabSize + 1) * tabSize : cells + 1;
        }

        return cells;
    }

    /**
    * <summary>
    * Indentation of some cells, as the options indent: spaces, or tabs and then the spaces
    * short of a tab stop.
    * </summary>
    * <param name="cells">The cells.</param>
    * <param name="options">The options in effect.</param>
    * <returns>The indentation.</returns>
    */
    private static string Indentation(int cells, EditorOptions options)
    {
        return options.InsertSpaces
            ? new string(' ', cells)
            : new string('\t', cells / options.TabSize) + new string(' ', cells % options.TabSize);
    }

    /**
    * <summary>
    * One level of indentation, as the options indent: spaces, or a tab.
    * </summary>
    * <param name="options">The options in effect.</param>
    * <returns>The level.</returns>
    */
    private static string OneLevel(EditorOptions options)
    {
        return options.InsertSpaces ? new string(' ', options.IndentSize) : "\t";
    }

    /**
    * <summary>
    * Where the line an offset is in starts.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="offset">The offset.</param>
    * <returns>The line's start.</returns>
    */
    private static int LineStartOf(ITextSnapshot text, int offset)
    {
        return text.GetLineStart(text.GetPosition(offset).Line);
    }

    /**
    * <summary>
    * Where the line an offset is in ends, before its line break.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="offset">The offset.</param>
    * <returns>The line's end.</returns>
    */
    private static int LineEndOf(ITextSnapshot text, int offset)
    {
        int line = text.GetPosition(offset).Line;
        return text.GetLineStart(line) + text.GetLineLength(line);
    }
}

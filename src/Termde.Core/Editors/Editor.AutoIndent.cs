/**
* Editor.AutoIndent.cs
* Author: Eric Hooks, 2026
* Purpose: Indentation as you type: Enter indents the new line as the line it breaks, one
* level more after an opening bracket (and between a pair of brackets puts the closing one on
* a line of its own); a line of nothing but indentation gives it up to the new line rather
* than keeping trailing blanks; a closing bracket typed at the start of a line goes back to
* the indentation it closes; and Backspace in indentation of spaces deletes back to the tab
* stop before, as VS Code does. The language's configuration adds its brackets, its rules for
* Enter (such as Python's level after a colon), and the patterns of lines that indent the next
* one or go back a level (such as CMake's if and endif).
*/

using System.Text.RegularExpressions;
using Termde.Core.Languages;
using Termde.Core.Text;
using Termde.Sdk.Syntax;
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
    * that goes on the line after, at the first line's indentation. With
    * <see cref="AutoIndent.Full"/>, the language's first rule for Enter that applies decides,
    * then the brackets, then its indentation patterns.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="selection">The selection, which the edit replaces.</param>
    * <param name="options">The options in effect.</param>
    * <returns>The edit, and the cursor's place in its inserted text.</returns>
    */
    private (TextEdit Edit, int Caret) LineBreak(ITextSnapshot text, Selection selection, EditorOptions options)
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

        int line = text.GetPosition(start).Line;
        (string next, string? last) = NewLineIndentation(text, line, before, text.GetText(end, lineEnd - end), indentation, options);
        string inserted = "\n" + next;
        int caret = inserted.Length;
        if (last is not null)
        {
            inserted += "\n" + last;
        }

        return (new TextEdit(start, after - start, inserted), caret);
    }

    /**
    * <summary>
    * What the line after a line break starts with, and the line after that when the text
    * after the cursor goes on a line of its own.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="line">The line broken.</param>
    * <param name="before">Its text before the break, which is more than blanks.</param>
    * <param name="after">Its text after the break.</param>
    * <param name="indentation">The blanks it starts with.</param>
    * <param name="options">The options in effect.</param>
    * <returns>What the new line starts with, and what the one after starts with; null for the latter when there is none.</returns>
    */
    private (string Next, string? Last) NewLineIndentation(ITextSnapshot text, int line, string before, string after, string indentation, EditorOptions options)
    {
        if (options.AutoIndent is not (AutoIndent.Brackets or AutoIndent.Full))
        {
            return (indentation, null);
        }

        string above = line > 0 ? text.GetLineText(line - 1) : string.Empty;
        if (options.AutoIndent == AutoIndent.Full && EnterActionFor(before, after, above) is { } action)
        {
            string kept = action.RemoveText > 0 ? indentation[..Math.Max(0, indentation.Length - action.RemoveText)] : indentation;
            return action.Indent switch
            {
                IndentAction.Indent => (kept + OneLevel(options) + action.AppendText, null),

                // As VS Code does, text added takes the level's place, as in "/** | */", whose blank before the end stays
                IndentAction.IndentOutdent when action.AppendText.Length > 0 => (kept + action.AppendText, kept + LeadingBlanks(after)),
                IndentAction.IndentOutdent => (kept + OneLevel(options), kept),
                IndentAction.Outdent => (LessIndented(kept, options) + action.AppendText, null),
                _ => (kept + action.AppendText, null),
            };
        }

        string written = before.TrimEnd(' ', '\t');
        if (ClosingBracketOf(written[^1]) is { } closing && IsWrittenAsCode(line, written.Length - 1))
        {
            return (indentation + OneLevel(options), after.TrimStart(' ', '\t').StartsWith(closing) ? indentation : null);
        }

        return (options.AutoIndent == AutoIndent.Full ? PatternIndentation(before, after, above, indentation, options) : indentation, null);
    }

    /**
    * <summary>
    * What the language's first rule for Enter that applies says to do.
    * </summary>
    * <param name="before">The line's text before the cursor.</param>
    * <param name="after">Its text after the cursor.</param>
    * <param name="above">The line above.</param>
    * <returns>The action; null when no rule applies.</returns>
    */
    private EnterAction? EnterActionFor(string before, string after, string above)
    {
        return Buffer.Language?.OnEnterRules.FirstOrDefault(rule =>
            LanguageConfiguration.Matches(rule.BeforeText, before)
            && (rule.AfterText is null || LanguageConfiguration.Matches(rule.AfterText, after))
            && (rule.PreviousLineText is null || LanguageConfiguration.Matches(rule.PreviousLineText, above)))?.Action;
    }

    /**
    * <summary>
    * The indentation of a new line by the language's patterns: a level more after a line
    * that indents the next, a level less when the text moved down goes back one, and back to
    * the indentation of the line above when that one indented only the line broken.
    * </summary>
    * <param name="before">The line's text before the cursor.</param>
    * <param name="after">Its text after the cursor.</param>
    * <param name="above">The line above.</param>
    * <param name="indentation">The blanks the line starts with.</param>
    * <param name="options">The options in effect.</param>
    * <returns>The indentation.</returns>
    */
    private string PatternIndentation(string before, string after, string above, string indentation, EditorOptions options)
    {
        if (Buffer.Language?.IndentationRules is not { } rules || Matches(rules.UnIndentedLine, before))
        {
            return indentation;
        }

        bool indentsNext = Matches(rules.IndentNextLine, before);
        if (Matches(rules.Increase, before) || indentsNext)
        {
            return Matches(rules.Decrease, after) ? indentation : indentation + OneLevel(options);
        }

        string blanks = LeadingBlanks(above);
        if (Matches(rules.IndentNextLine, above) && CellsOf(blanks, options.TabSize) < CellsOf(indentation, options.TabSize))
        {
            return blanks;
        }

        return Matches(rules.Decrease, after) ? LessIndented(indentation, options) : indentation;
    }

    /**
    * <summary>
    * Whether typing a character can take its line back a level: a closing bracket, or any
    * character in a language that has a pattern of such lines.
    * </summary>
    * <param name="typed">The character.</param>
    * <param name="options">The options in effect.</param>
    * <returns>True when it can.</returns>
    */
    private bool CanOutdent(char typed, EditorOptions options)
    {
        return (options.AutoIndent is AutoIndent.Brackets or AutoIndent.Full && IsClosingBracket(typed))
            || (options.AutoIndent == AutoIndent.Full && Buffer.Language?.IndentationRules?.Decrease is not null);
    }

    /**
    * <summary>
    * A line up to a caret with a character typed there, less indented, when the character
    * makes the line go back a level: a closing bracket after only blanks, or one that makes
    * the line match the language's pattern of such lines, as the last letter of CMake's
    * "endif" does. It goes to the indentation of the nearest line above with text when that
    * one opens a level, which the line closes; otherwise one level less than it.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="caret">The caret.</param>
    * <param name="typed">The character.</param>
    * <param name="options">The options in effect.</param>
    * <returns>The line's start and the character; null when the line stays as it is, or would not get less indented.</returns>
    */
    private string? OutdentedLine(ITextSnapshot text, int caret, char typed, EditorOptions options)
    {
        TextPosition position = text.GetPosition(caret);
        string content = text.GetLineText(position.Line);
        string before = content[..position.Column];
        string blanks = LeadingBlanks(before);
        IndentationRules? rules = options.AutoIndent == AutoIndent.Full ? Buffer.Language?.IndentationRules : null;
        bool goesBack = (IsClosingBracket(typed) && blanks.Length == before.Length)
            || (rules is not null && Matches(rules.Decrease, content.Insert(position.Column, typed.ToString())) && !Matches(rules.Decrease, content));
        if (blanks.Length == 0 || !goesBack || KindAt(text, caret) != SyntaxKind.Other)
        {
            return null;
        }

        for (int line = position.Line - 1; line >= 0 && line >= position.Line - LinesSearchedAbove; line--)
        {
            string above = text.GetLineText(line);
            string written = above.TrimEnd(' ', '\t');
            if (written.Length == 0 || Matches(rules?.UnIndentedLine, above))
            {
                continue;
            }

            string indentation = LeadingBlanks(above);
            if (!(ClosingBracketOf(written[^1]) is not null && IsWrittenAsCode(line, written.Length - 1)) && !Matches(rules?.Increase, above))
            {
                indentation = LessIndented(indentation, options);
            }

            return CellsOf(indentation, options.TabSize) < CellsOf(blanks, options.TabSize) ? indentation + before[blanks.Length..] + typed : null;
        }

        return null;
    }

    /**
    * <summary>
    * Whether the character at a place is code, as <see cref="IsCode(int, int)"/> tells, with
    * the line highlighted first when it is not yet.
    * </summary>
    * <param name="line">The line.</param>
    * <param name="column">The column, in UTF-16 code units.</param>
    * <returns>True when it is, or nothing tells.</returns>
    */
    private bool IsWrittenAsCode(int line, int column)
    {
        CurrentHighlighter?.GetLine(line);
        return IsCode(line, column);
    }

    /**
    * <summary>
    * The bracket that closes an opening one of the language.
    * </summary>
    * <param name="character">The character.</param>
    * <returns>The closing bracket; null when the character does not open one.</returns>
    */
    private char? ClosingBracketOf(char character)
    {
        foreach ((char open, char close) in Brackets())
        {
            if (open == character)
            {
                return close;
            }
        }

        return null;
    }

    /**
    * <summary>
    * Whether a character is a closing bracket of the language.
    * </summary>
    * <param name="character">The character.</param>
    * <returns>True when it is.</returns>
    */
    private bool IsClosingBracket(char character)
    {
        return Brackets().Any(pair => pair.Close == character);
    }

    /**
    * <summary>
    * Whether text matches a pattern of the language's configuration.
    * </summary>
    * <param name="pattern">The pattern; null for none.</param>
    * <param name="text">The text.</param>
    * <returns>True when there is a pattern and it matches.</returns>
    */
    private static bool Matches(Regex? pattern, string text)
    {
        return pattern is not null && LanguageConfiguration.Matches(pattern, text);
    }

    /**
    * <summary>
    * Indentation one level less than some, or none.
    * </summary>
    * <param name="blanks">The spaces and tabs.</param>
    * <param name="options">The options in effect.</param>
    * <returns>The indentation.</returns>
    */
    private static string LessIndented(string blanks, EditorOptions options)
    {
        return Indentation(Math.Max(0, CellsOf(blanks, options.TabSize) - options.IndentSize), options);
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

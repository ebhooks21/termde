/**
* Editor.Indenting.cs
* Author: Eric Hooks, 2026
* Purpose: The edits that change how lines are indented for Vim's operators: by whole levels,
* for Vim's indent and outdent, on a block too, and to where the language has them, for its =.
*/

using System.Text.RegularExpressions;
using Termde.Core.Languages;
using Termde.Core.Text;
using Termde.Sdk.Syntax;
using Termde.Sdk.Text;

namespace Termde.Core.Editors;

/**
* <summary>
* The part of the <see cref="Editor"/> that works out indentation for whole lines.
* </summary>
*/
public sealed partial class Editor
{
    /** <summary>The languages with C's braces whose configurations have no patterns for indentation.</summary> */
    private static readonly HashSet<string> LanguagesLikeC = new(StringComparer.Ordinal)
    {
        "c", "cpp", "cuda-cpp", "csharp", "dart", "groovy", "java", "less", "objective-c", "objective-cpp", "scss", "swift", "typescript", "typescriptreact",
    };

    /** <summary>The languages in which a line that starts with an operator or a period goes on with the statement above it.</summary> */
    private static readonly HashSet<string> LanguagesThatContinue = new(StringComparer.Ordinal)
    {
        "c", "cpp", "cuda-cpp", "csharp", "dart", "go", "groovy", "java", "javascript", "javascriptreact", "objective-c", "objective-cpp", "php", "rust", "swift", "typescript", "typescriptreact",
    };

    /** <summary>Their patterns: labels of a switch indent what follows, a statement without braces its one line, and preprocessor lines stay.</summary> */
    private static readonly IndentationRules LikeC = new(
        Increase: LabelLine(),
        Decrease: LabelLine(),
        IndentNextLine: StatementWithoutBraces(),
        UnIndentedLine: PreprocessorLine());

    /**
    * <summary>
    * The edits that indent lines more or less, as far as to none. Empty lines stay empty.
    * </summary>
    * <param name="firstLine">The first line.</param>
    * <param name="lastLine">The last line.</param>
    * <param name="levels">The levels; negative for less.</param>
    * <returns>The edits.</returns>
    */
    public IReadOnlyList<TextEdit> ShiftLines(int firstLine, int lastLine, int levels)
    {
        ThrowIfDisposed();
        EditorOptions options = Options;
        ITextSnapshot text = Text;
        List<TextEdit> edits = [];
        for (int line = firstLine; line <= lastLine; line++)
        {
            string blanks = LeadingBlanks(text.GetLineText(line));
            string shifted = Indentation(Shifted(CellsOf(blanks, options.TabSize), levels, options), options);
            if (text.GetLineLength(line) > 0 && shifted != blanks)
            {
                edits.Add(new TextEdit(text.GetLineStart(line), blanks.Length, shifted));
            }
        }

        return edits;
    }

    /**
    * <summary>
    * The edits that move the text from a block's left edge on to the right, or to the left
    * over the blanks there.
    * </summary>
    * <param name="spans">The block's text on each line that reaches it.</param>
    * <param name="levels">The levels; negative for the left.</param>
    * <returns>The edits.</returns>
    */
    public IReadOnlyList<TextEdit> ShiftBlock(IReadOnlyList<TextSpan> spans, int levels)
    {
        ArgumentNullException.ThrowIfNull(spans);
        ThrowIfDisposed();
        EditorOptions options = Options;
        ITextSnapshot text = Text;
        List<TextEdit> edits = [];
        foreach (TextSpan span in spans)
        {
            int lineEnd = TextMotions.LineEnd(text, span.Offset);
            int end = span.Offset;
            while (end < lineEnd && text[end] is ' ' or '\t')
            {
                end++;
            }

            int blanks = TextMotions.GetCell(text, end, options.TabSize) - TextMotions.GetCell(text, span.Offset, options.TabSize);
            int shifted = Shifted(blanks, levels, options);
            if (span.Offset < lineEnd && shifted != blanks)
            {
                edits.Add(new TextEdit(span.Offset, end - span.Offset, new string(' ', shifted)));
            }
        }

        return edits;
    }

    /**
    * <summary>
    * The edits that indent lines as the language has them, by the lines above each: a level
    * more after an opening bracket or a line that indents the next, and a closing bracket as
    * the line of its opening one. The inside of a string over several lines stays, and a
    * comment's moves with it, as does a line that goes on with the statement above. There
    * are none in a language whose indentation says what belongs together, such as Python,
    * nor in one that has no rules to go by.
    * </summary>
    * <param name="firstLine">The first line.</param>
    * <param name="lastLine">The last line.</param>
    * <returns>The edits.</returns>
    */
    public IReadOnlyList<TextEdit> ReindentLines(int firstLine, int lastLine)
    {
        ThrowIfDisposed();
        IndentationRules? rules = Buffer.Language?.IndentationRules ?? (LanguagesLikeC.Contains(Buffer.FileType.Id) ? LikeC : null);
        if (rules is null || Buffer.Language is { IndentationMatters: true })
        {
            return [];
        }

        EditorOptions options = Options;
        ITextSnapshot text = Text;
        Dictionary<int, string> indentations = [];
        List<TextEdit> edits = [];
        int commentStart = -1;
        for (int line = firstLine; line <= lastLine; line++)
        {
            string content = text.GetLineText(line);
            string blanks = LeadingBlanks(content);
            string indentation = string.Empty;
            if (blanks.Length < content.Length)
            {
                SyntaxKind inside = KindContinuedAt(text, line);
                commentStart = inside == SyntaxKind.Other ? line : commentStart;
                indentation = inside == SyntaxKind.Other ? IndentationFor(text, line, indentations, rules, options)
                    : inside == SyntaxKind.Comment && commentStart >= 0 ? MovedWith(text, line, commentStart, indentations, options)
                    : blanks;
            }

            indentations[line] = indentation;
            if (indentation != blanks)
            {
                edits.Add(new TextEdit(text.GetLineStart(line), blanks.Length, indentation));
            }
        }

        return edits;
    }

    /**
    * <summary>
    * The indentation of a line moved as far as one above it, so that what was lined up stays
    * so.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="line">The line.</param>
    * <param name="other">The one above.</param>
    * <param name="indentations">The new indentation of lines that have one.</param>
    * <param name="options">The options in effect.</param>
    * <returns>The indentation.</returns>
    */
    private static string MovedWith(ITextSnapshot text, int line, int other, Dictionary<int, string> indentations, EditorOptions options)
    {
        string blanks = LeadingBlanks(text.GetLineText(line));
        string before = LeadingBlanks(text.GetLineText(other));
        int moved = CellsOf(indentations.GetValueOrDefault(other, before), options.TabSize) - CellsOf(before, options.TabSize);
        return moved == 0 ? blanks : Indentation(Math.Max(0, CellsOf(blanks, options.TabSize) + moved), options);
    }

    /**
    * <summary>
    * The indentation of a line by the ones above it.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="line">The line, which has text of its own.</param>
    * <param name="indentations">The new indentation of lines above it that have one.</param>
    * <param name="rules">The language's patterns.</param>
    * <param name="options">The options in effect.</param>
    * <returns>The indentation.</returns>
    */
    private string IndentationFor(ITextSnapshot text, int line, Dictionary<int, string> indentations, IndentationRules rules, EditorOptions options)
    {
        string content = text.GetLineText(line);
        string blanks = LeadingBlanks(content);
        string IndentationOf(int other) => indentations.TryGetValue(other, out string? changed) ? changed : LeadingBlanks(text.GetLineText(other));

        string written = content[blanks.Length..];
        if (Matches(rules.UnIndentedLine, content))
        {
            return blanks;
        }

        foreach ((char open, char close) in Brackets())
        {
            if (written[0] == close && IsWrittenAsCode(line, blanks.Length) && FindOpen(text, text.GetLineStart(line) + blanks.Length, open, close, int.MaxValue) is { } opening)
            {
                return IndentationOf(text.GetPosition(opening).Line);
            }
        }

        int above = LineToIndentBy(text, line, rules);
        if (above < 0)
        {
            return string.Empty;
        }

        if (Opens(text, above))
        {
            return IndentationOf(above) + OneLevel(options);
        }

        // A bracket the line above closes takes it back to the line that opened it
        string nearest = text.GetLineText(above);
        above = LineOfOpening(text, above);
        if (Continues(text, line, above))
        {
            return MovedWith(text, line, above, indentations, options);
        }

        // The statement above starts where its first line does
        while (LineToIndentBy(text, above, rules) is >= 0 and var before && !Opens(text, before) && Continues(text, above, before))
        {
            above = LineOfOpening(text, before);
        }

        string indentation = IndentationOf(above);
        bool indentsNext = Matches(rules.IndentNextLine, nearest);
        if (indentsNext || Matches(rules.Increase, nearest))
        {
            return Matches(rules.Decrease, content) || (indentsNext && written[0] == '{') ? indentation : indentation + OneLevel(options);
        }

        // After the one line an "if" without braces indents, back to where the "if" is
        for (int other = LineToIndentBy(text, above, rules);
            other >= 0 && Matches(rules.IndentNextLine, text.GetLineText(other)) && CellsOf(IndentationOf(other), options.TabSize) < CellsOf(indentation, options.TabSize);
            other = LineToIndentBy(text, other, rules))
        {
            indentation = IndentationOf(other);
        }

        return Matches(rules.Decrease, content) ? LessIndented(indentation, options) : indentation;
    }

    /**
    * <summary>
    * Whether the last code of a line is an opening bracket.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="line">The line.</param>
    * <returns>True when it is.</returns>
    */
    private bool Opens(ITextSnapshot text, int line)
    {
        string content = text.GetLineText(line);
        int last = content.Length - 1;
        while (last > 0 && (content[last] is ' ' or '\t' || !IsWrittenAsCode(line, last)))
        {
            last--;
        }

        return ClosingBracketOf(content[last]) is not null && IsWrittenAsCode(line, last);
    }

    /**
    * <summary>
    * The line that opened the outermost of the brackets a line closes.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="line">The line.</param>
    * <returns>The line; the same one when it closes only its own.</returns>
    */
    private int LineOfOpening(ITextSnapshot text, int line)
    {
        string content = text.GetLineText(line);
        (char Open, char Close)[] brackets = Brackets();
        int depth = 0;
        int found = line;
        for (int column = 0; column < content.Length; column++)
        {
            foreach ((char open, char close) in brackets)
            {
                if ((content[column] != open && content[column] != close) || !IsWrittenAsCode(line, column))
                {
                    continue;
                }

                if (content[column] == open)
                {
                    depth++;
                }
                else if (depth > 0)
                {
                    depth--;
                }
                else if (FindOpen(text, text.GetLineStart(line) + column, open, close, int.MaxValue) is { } opening)
                {
                    found = text.GetPosition(opening).Line;
                }
            }
        }

        return found;
    }

    /**
    * <summary>
    * Whether a line goes on with the statement of the line above.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="line">The line.</param>
    * <param name="above">The line above.</param>
    * <returns>True when it does.</returns>
    */
    private bool Continues(ITextSnapshot text, int line, int above)
    {
        string content = text.GetLineText(line);
        return LanguagesThatContinue.Contains(Buffer.FileType.Id)
            && (ContinuedLine().IsMatch(content) || (UnfinishedLine().IsMatch(text.GetLineText(above)) && !content.TrimStart(' ', '\t').StartsWith('{')));
    }

    /**
    * <summary>
    * The nearest line above another that says where it belongs: one with text of its own,
    * not one that goes on with a string or a comment.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="line">The line.</param>
    * <param name="rules">The language's patterns.</param>
    * <returns>The line; -1 when there is none.</returns>
    */
    private int LineToIndentBy(ITextSnapshot text, int line, IndentationRules rules)
    {
        do
        {
            line--;
        }
        while (line >= 0 && (string.IsNullOrWhiteSpace(text.GetLineText(line)) || Matches(rules.UnIndentedLine, text.GetLineText(line)) || KindContinuedAt(text, line) != SyntaxKind.Other));
        return line;
    }

    /**
    * <summary>
    * What a line starts inside of: a string or a comment that an earlier line started.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="line">The line.</param>
    * <returns>The kind; <see cref="SyntaxKind.Other"/> when it starts with text of its own.</returns>
    */
    private SyntaxKind KindContinuedAt(ITextSnapshot text, int line)
    {
        return line == 0 ? SyntaxKind.Other : KindAt(text, text.GetLineStart(line));
    }

    /**
    * <summary>
    * Cells of indentation, some levels more or less.
    * </summary>
    * <param name="cells">The cells.</param>
    * <param name="levels">The levels; negative for less.</param>
    * <param name="options">The options in effect.</param>
    * <returns>The cells, at least none.</returns>
    */
    private static int Shifted(int cells, int levels, EditorOptions options)
    {
        const int MostCells = 10_000;
        return (int)Math.Clamp(cells + ((long)levels * options.IndentSize), 0, Math.Max(cells, MostCells));
    }

    /**
    * <summary>
    * Matches a line that is a label of a switch.
    * </summary>
    * <returns>The pattern.</returns>
    */
    [GeneratedRegex(@"^\s*(?:case\b.*|default\s*):\s*(?://.*)?$", RegexOptions.CultureInvariant)]
    private static partial Regex LabelLine();

    /**
    * <summary>
    * Matches a line that starts a statement whose body is the next line.
    * </summary>
    * <returns>The pattern.</returns>
    */
    [GeneratedRegex(@"^\s*(?:\}\s*)?(?:else|do|(?:else\s+)?(?:if|for|foreach|while|using|lock|fixed)\s*\(.*\))\s*(?://.*)?$", RegexOptions.CultureInvariant)]
    private static partial Regex StatementWithoutBraces();

    /**
    * <summary>
    * Matches a line that starts with an operator, a period and a name, or C#'s where.
    * </summary>
    * <returns>The pattern.</returns>
    */
    [GeneratedRegex(@"^\s*(?:\?|:|&&|\|\||=(?!=)|\+(?!\+)|\.\w|where\s+\w+\s*:)", RegexOptions.CultureInvariant)]
    private static partial Regex ContinuedLine();

    /**
    * <summary>
    * Matches a line that ends with an operator that needs more after it.
    * </summary>
    * <returns>The pattern.</returns>
    */
    [GeneratedRegex(@"(?:=>|=|&&|\|\||[^+]\+|\?)\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex UnfinishedLine();

    /**
    * <summary>
    * Matches a line for C's or C#'s preprocessor.
    * </summary>
    * <returns>The pattern.</returns>
    */
    [GeneratedRegex(@"^\s*#", RegexOptions.CultureInvariant)]
    private static partial Regex PreprocessorLine();
}

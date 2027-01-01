/**
* Editor.View.cs
* Author: Eric Hooks, 2026
* Purpose: How an editor lays its buffer out in rows: one row a line, or with soft wrap as
* many as a line needs at the editor's width; the gutter of each row (the sign column and
* the line number); the text of each row in cells, with tabs as spaces, control characters
* in their notation, characters cut by the edges as spaces, and the selections marked; and
* where the cursor shows; with a search, its matches are marked too, and the rest of the text
* is in the tokens its highlighter and a language server give. Rows count from the top row, (TopLine, TopRow).
*/

using System.Buffers;
using System.Globalization;
using System.Text;
using Termde.Core.Text;
using Termde.Core.VersionControl;
using Termde.Core.Views;
using Termde.Sdk.Syntax;
using Termde.Sdk.Text;
using Termde.Sdk.Views;

namespace Termde.Core.Editors;

/**
* <summary>
* The layout part of the <see cref="Editor"/>.
* </summary>
*/
public sealed partial class Editor
{
    /** <summary>The cells of the gutter's sign column, left of the line numbers: one icon slot (findings/0012).</summary> */
    public const int SignColumnWidth = 2;

    /** <summary>The fewest digits the line numbers take, so the gutter keeps its width in short files.</summary> */
    public const int MinNumberDigits = 3;

    /** <summary>An empty sign column.</summary> */
    private static readonly StyledSpan EmptySigns = new(new string(' ', SignColumnWidth));

    /** <summary>Marks a line that is new.</summary> */
    private static readonly Icon AddedMark = new("▎", "▎", "+");

    /** <summary>Marks a line that was another.</summary> */
    private static readonly Icon ModifiedMark = new("▎", "▎", "~");

    /** <summary>Marks a line after which lines are gone: a line at its foot.</summary> */
    private static readonly Icon DeletedAfterMark = new("▁", "▁", "_");

    /** <summary>Marks the first line when lines before it are gone: a line at its top.</summary> */
    private static readonly Icon DeletedBeforeMark = new("▔", "▔", "^");

    /** <summary>The space between the line numbers and the text.</summary> */
    private static readonly StyledSpan NumberSeparator = new(" ");

    /** <summary>The buffer's highlighter; null without one, and while it has not followed the last edit yet, when it would describe the wrong text.</summary> */
    private ISyntaxHighlighter? CurrentHighlighter => Buffer.Highlighter is { } highlighter && ReferenceEquals(highlighter.Text, Text) ? highlighter : null;

    /**
    * <summary>
    * Builds the snapshot of the editor at its size: the rows from the top row that the
    * buffer fills.
    * </summary>
    * <param name="search">A search whose matches to mark, as while the find bar is open; null for none.</param>
    * <param name="highlight">What to mark instead of a search's matches, such as those of a Vim search; null for nothing.</param>
    * <returns>The snapshot.</returns>
    */
    public EditorView Build(TextSearch? search = null, IEditorHighlight? highlight = null)
    {
        EditorOptions options = Options;
        ITextSnapshot text = Text;
        int gutter = GutterWidth(options);
        int textWidth = Math.Max(0, _width - gutter);
        int digits = NumberDigits();
        TextPosition cursor = text.GetPosition(Selections.Primary.Active);
        (int line, int row) = Top(options);
        int left = Left(options);
        int lastLine = (int)Math.Min(text.LineCount - 1L, (long)line + _height);
        int shownEnd = text.GetLineStart(lastLine) + text.GetLineLength(lastLine) + 1;
        List<TextSpan> selected = SelectedSpans(text, text.GetLineStart(line), shownEnd, options.TabSize);
        List<TextSpan> matched = highlight is null ? MatchedSpans(search, text.GetLineStart(line), shownEnd) : [.. highlight.Find(text, text.GetLineStart(line), shownEnd)];
        if (highlight?.Current is { } current)
        {
            // The match found is drawn as the find bar's is, which selects it
            selected.Add(current);
            selected.Sort((left, right) => left.Offset.CompareTo(right.Offset));
        }

        ISyntaxHighlighter? highlighter = CurrentHighlighter;
        LineChanges? changes = Buffer.Changes is { } known && ReferenceEquals(known.Text, text) ? known : null;
        IconStyle icons = Buffer.Diagnostics.Count == 0 && changes is null ? default : WorkbenchSettings.ParseIconStyle(_settings.GetValue(WorkbenchSettings.IconStyleSetting));
        List<EditorRow> rows = [];
        List<TextSpan>? brackets = null;
        for (; rows.Count < _height && line < text.LineCount; line++, row = 0)
        {
            int start = text.GetLineStart(line);
            int length = text.GetLineLength(line);
            char[] buffer = TextMotions.Read(text, start, length);
            try
            {
                ReadOnlySpan<char> span = buffer.AsSpan(0, length);
                List<RowStart> starts = RowStarts(span, options, textWidth);
                IReadOnlyList<SyntaxSpan> syntax = highlighter?.GetLine(line) ?? [];
                if (Buffer is { Semantics: { } semantics, SemanticStyles: { } styles } && ReferenceEquals(semantics.Text, text))
                {
                    syntax = semantics.Overlay(line, length, syntax, styles);
                }


                // After the first line in view is highlighted, so the kinds of text there are known
                brackets ??= MarkedBrackets(text, options);
                List<DiagnosticMark> problems = DiagnosticMarks(start, length);
                bool lineBreakSelected = line < text.LineCount - 1 && IsSelected(selected, start + length);
                for (; row < starts.Count && rows.Count < _height; row++)
                {
                    int first = options.SoftWrap ? starts[row].Cell : left;
                    int limit = row + 1 < starts.Count ? starts[row + 1].Cell : int.MaxValue;
                    bool lastRow = row == starts.Count - 1;
                    rows.Add(new EditorRow(
                        Gutter(line, row == 0, cursor.Line, options, digits, row == 0 ? Sign(line, start, length, icons) : EmptySigns, ChangeMark(changes?.Get(line) ?? LineChange.None, row == 0, row == starts.Count - 1, icons)),
                        RowText(span, start, first, first + textWidth, limit, new RowMarks(selected, matched, brackets, syntax, problems, lastRow && lineBreakSelected), options.TabSize),
                        line == cursor.Line ? StyleTokens.EditorCurrentLine : StyleTokens.Default));
                }
            }
            finally
            {
                ArrayPool<char>.Shared.Return(buffer);
            }
        }

        return new EditorView(Id, Buffer.Name, text.LineCount, Top(options).Line, gutter, rows, cursor, LocateCursor(options).Cell);
    }

    /**
    * <summary>
    * Where the primary cursor shows: its cell, from the editor's top left, when it is in
    * view. With soft wrap, a cursor after a row's last cell shows on that cell.
    * </summary>
    * <returns>The cell, or null when the cursor is scrolled out of view.</returns>
    */
    public (int Column, int Row)? GetCursorCell()
    {
        EditorOptions options = Options;
        int gutter = GutterWidth(options);
        int textWidth = _width - gutter;
        if (textWidth <= 0 || _height == 0)
        {
            return null;
        }

        (int line, int row, int cell, int rowCell) = LocateCursor(options);
        int rowsFromTop = RowsBetween(Top(options), (line, row), options);
        if (rowsFromTop < 0 || rowsFromTop >= _height)
        {
            return null;
        }

        int x = cell - (options.SoftWrap ? rowCell : _leftCell);
        if (options.SoftWrap)
        {
            x = Math.Min(x, textWidth - 1);
        }
        else if (x < 0 || x >= textWidth)
        {
            return null;
        }

        return (gutter + x, rowsFromTop);
    }

    /**
    * <summary>
    * The gutter's width: the sign column, and the line numbers with a space after them.
    * </summary>
    * <param name="options">The options in effect.</param>
    * <returns>The cells.</returns>
    */
    private int GutterWidth(EditorOptions options)
    {
        return SignColumnWidth + (options.LineNumbers == LineNumbers.Off ? 0 : NumberDigits() + 1);
    }

    /**
    * <summary>
    * The digits the line numbers take: the last line's, and at least
    * <see cref="MinNumberDigits"/>.
    * </summary>
    * <returns>The digits.</returns>
    */
    private int NumberDigits()
    {
        return Math.Max(MinNumberDigits, Text.LineCount.ToString(CultureInfo.InvariantCulture).Length);
    }

    /**
    * <summary>
    * The cells left of the gutter that the text takes.
    * </summary>
    * <param name="options">The options in effect.</param>
    * <returns>The cells; zero when the gutter fills the editor.</returns>
    */
    private int TextWidth(EditorOptions options)
    {
        return Math.Max(0, _width - GutterWidth(options));
    }

    /**
    * <summary>
    * The top row, kept in the text and in its line's rows for the options in effect, which
    * may have changed since it was set.
    * </summary>
    * <param name="options">The options in effect.</param>
    * <returns>The top line and its row.</returns>
    */
    private (int Line, int Row) Top(EditorOptions options)
    {
        int line = Math.Clamp(_topLine, 0, Text.LineCount - 1);
        return (line, Math.Clamp(_topRow, 0, RowCount(line, options) - 1));
    }

    /**
    * <summary>
    * The first cell of each line that is shown: none is scrolled past with soft wrap.
    * </summary>
    * <param name="options">The options in effect.</param>
    * <returns>The cell.</returns>
    */
    private int Left(EditorOptions options)
    {
        return options.SoftWrap ? 0 : _leftCell;
    }

    /**
    * <summary>
    * The gutter of a row: the sign column, then the line's number on its first row, in
    * the current line's token on the cursor's line.
    * </summary>
    * <param name="line">The row's line.</param>
    * <param name="firstRow">Whether it is the line's first row.</param>
    * <param name="cursorLine">The cursor's line.</param>
    * <param name="options">The options in effect.</param>
    * <param name="digits">The digits the numbers take.</param>
    * <param name="signs">The sign column.</param>
    * <param name="change">The mark of a changed line, or the space there is otherwise.</param>
    * <returns>The gutter's cells.</returns>
    */
    private static StyledLine Gutter(int line, bool firstRow, int cursorLine, EditorOptions options, int digits, StyledSpan signs, StyledSpan change)
    {
        if (options.LineNumbers == LineNumbers.Off)
        {
            // Without a column of their own, changes show where there is no problem
            return new StyledLine([ReferenceEquals(signs, EmptySigns) && !ReferenceEquals(change, NumberSeparator) ? change with { Text = change.Text.PadRight(SignColumnWidth) } : signs]);
        }

        int number = options.LineNumbers == LineNumbers.Relative && line != cursorLine ? Math.Abs(line - cursorLine) : line + 1;
        string text = firstRow ? number.ToString(CultureInfo.InvariantCulture) : string.Empty;
        string token = line == cursorLine ? StyleTokens.EditorLineNumberCurrent : StyleTokens.EditorLineNumber;
        return new StyledLine([signs, new StyledSpan(text.PadLeft(digits), token), change]);
    }

    /**
    * <summary>
    * Makes the mark of a changed line, which stands between its number and its text.
    * </summary>
    * <param name="change">How the line changed.</param>
    * <param name="firstRow">Whether the mark is for the line's first row.</param>
    * <param name="lastRow">Whether it is for its last.</param>
    * <param name="icons">The icon style.</param>
    * <returns>The mark; the space there is otherwise for a line that did not change.</returns>
    */
    private static StyledSpan ChangeMark(LineChange change, bool firstRow, bool lastRow, IconStyle icons)
    {
        return (change & LineChange.Modified) != 0 ? new StyledSpan(ModifiedMark.Get(icons), VersionControlThemeTokens.LineModifiedToken)
            : (change & LineChange.Added) != 0 ? new StyledSpan(AddedMark.Get(icons), VersionControlThemeTokens.LineAddedToken)
            : lastRow && (change & LineChange.DeletedAfter) != 0 ? new StyledSpan(DeletedAfterMark.Get(icons), VersionControlThemeTokens.LineDeletedToken)
            : firstRow && (change & LineChange.DeletedBefore) != 0 ? new StyledSpan(DeletedBeforeMark.Get(icons), VersionControlThemeTokens.LineDeletedToken)
            : NumberSeparator;
    }

    /**
    * <summary>
    * The text of a row: the clusters with cells from one cell to before another, stopping at
    * the next row's first cell, each in its token, and after the line's last cell a selected
    * space when its line break is selected.
    * </summary>
    * <param name="line">The line's text.</param>
    * <param name="lineStart">The offset the line starts at.</param>
    * <param name="first">The row's first cell.</param>
    * <param name="end">The cell after the row's last.</param>
    * <param name="limit">The next row's first cell; clusters from it on belong to that row.</param>
    * <param name="marks">The selected text, the matches, the matching brackets, the line's highlighting, the problems in it, and whether the line break is selected and this is the line's last row.</param>
    * <param name="tabSize">The cells between tab stops.</param>
    * <returns>The row's text.</returns>
    */
    private static StyledLine RowText(ReadOnlySpan<char> line, int lineStart, int first, int end, int limit, RowMarks marks, int tabSize)
    {
        List<StyledSpan> spans = [];
        StringBuilder text = new();
        (string Style, string Mark) token = (StyleTokens.Default, StyleTokens.Default);
        int lineWidth = 0;
        int syntax = 0;
        foreach (CellCluster cluster in TextCells.Enumerate(line, tabSize))
        {
            lineWidth = cluster.Cell + cluster.Width;
            if (cluster.Cell >= limit || cluster.Cell >= end)
            {
                lineWidth = int.MaxValue;
                break;
            }

            int from = Math.Max(cluster.Cell, first);
            int to = Math.Min(cluster.Cell + cluster.Width, end);
            if (to <= from)
            {
                continue;
            }

            while (syntax < marks.Syntax.Count && marks.Syntax[syntax].End <= cluster.Column)
            {
                syntax++;
            }

            string clusterToken = IsSelected(marks.Selected, lineStart + cluster.Column) ? StyleTokens.EditorSelection
                : IsSelected(marks.Matched, lineStart + cluster.Column) ? StyleTokens.EditorFindMatch
                : cluster.Kind == CellClusterKind.Control ? StyleTokens.EditorControlCharacter
                : IsSelected(marks.Brackets, lineStart + cluster.Column) ? StyleTokens.EditorBracketMatch
                : syntax < marks.Syntax.Count ? marks.Syntax[syntax].Style
                : StyleTokens.Default;
            Append(spans, text, ref token, (clusterToken, MarkAt(marks.Problems, lineStart + cluster.Column, cluster.Length)));
            bool whole = from == cluster.Cell && to == cluster.Cell + cluster.Width;
            switch (cluster.Kind)
            {
                case CellClusterKind.Control:
                    text.Append(TextCells.GetControlNotation(line[cluster.Column]).AsSpan(from - cluster.Cell, to - from));
                    break;
                case CellClusterKind.Text when whole:
                    text.Append(line.Slice(cluster.Column, cluster.Length));
                    break;
                default:
                    // Tabs, and wide characters an edge cuts, are spaces
                    text.Append(' ', to - from);
                    break;
            }
        }

        if (marks.LineBreakSelected && lineWidth >= first && lineWidth < end)
        {
            Append(spans, text, ref token, (StyleTokens.EditorSelection, StyleTokens.Default));
            text.Append(' ');
        }

        Append(spans, text, ref token, null);
        return new StyledLine(spans);
    }

    /**
    * <summary>
    * Continues a row's text in a token: the text gathered so far becomes a span when the
    * token changes.
    * </summary>
    * <param name="spans">The spans so far.</param>
    * <param name="text">The text gathered in the current token.</param>
    * <param name="token">The current token, and that of the mark over it.</param>
    * <param name="next">The tokens of what comes next; null to end the row.</param>
    */
    private static void Append(List<StyledSpan> spans, StringBuilder text, ref (string Style, string Mark) token, (string Style, string Mark)? next)
    {
        if (next == token)
        {
            return;
        }

        if (text.Length > 0)
        {
            spans.Add(new StyledSpan(text.ToString(), token.Style) { Mark = token.Mark });
            text.Clear();
        }

        token = next ?? (StyleTokens.Default, StyleTokens.Default);
    }

    /**
    * <summary>
    * The text the selections cover between two offsets, sorted by where it starts. Carets
    * cover nothing.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="from">The first offset of interest.</param>
    * <param name="to">The offset after the last of interest.</param>
    * <param name="tabSize">The cells between tab stops, for block selections.</param>
    * <returns>The spans.</returns>
    */
    private List<TextSpan> SelectedSpans(ITextSnapshot text, int from, int to, int tabSize)
    {
        List<TextSpan> spans = [];
        foreach (Selection selection in Selections.Selections)
        {
            if (selection.IsCaret && !IsVisual)
            {
                continue;
            }

            foreach (TextSpan span in SelectionSpans.GetSpans(text, selection, IsVisual, tabSize))
            {
                if (span.End > from && span.Offset < to)
                {
                    spans.Add(span);
                }
            }
        }

        spans.Sort((left, right) => left.Offset.CompareTo(right.Offset));
        return spans;
    }

    /**
    * <summary>
    * Whether a span covers the character at an offset: it is selected, or matched.
    * </summary>
    * <param name="selected">The selected text, or the matches, sorted.</param>
    * <param name="offset">The offset.</param>
    * <returns>True when a span covers it.</returns>
    */
    private static bool IsSelected(List<TextSpan> selected, int offset)
    {
        foreach (TextSpan span in selected)
        {
            if (offset >= span.Offset && offset < span.End)
            {
                return true;
            }

            if (span.Offset > offset)
            {
                break;
            }
        }

        return false;
    }

    /**
    * <summary>
    * Where each row of a line starts: one row without soft wrap; with it, a new row at each
    * cluster that would end past the text's width, unless the row is still empty.
    * </summary>
    * <param name="line">The line's text.</param>
    * <param name="options">The options in effect.</param>
    * <param name="textWidth">The text's width.</param>
    * <returns>The rows' starts, the first at the line's start.</returns>
    */
    private static List<RowStart> RowStarts(ReadOnlySpan<char> line, EditorOptions options, int textWidth)
    {
        List<RowStart> starts = [new RowStart(0, 0)];
        if (!options.SoftWrap || textWidth <= 0)
        {
            return starts;
        }

        int rowCell = 0;
        foreach (CellCluster cluster in TextCells.Enumerate(line, options.TabSize))
        {
            if (cluster.Width > 0 && cluster.Cell > rowCell && cluster.Cell + cluster.Width - rowCell > textWidth)
            {
                rowCell = cluster.Cell;
                starts.Add(new RowStart(cluster.Column, cluster.Cell));
            }
        }

        return starts;
    }

    /**
    * <summary>
    * How many rows a line takes.
    * </summary>
    * <param name="line">The line.</param>
    * <param name="options">The options in effect.</param>
    * <returns>The rows: one without soft wrap.</returns>
    */
    private int RowCount(int line, EditorOptions options)
    {
        int textWidth = TextWidth(options);
        if (!options.SoftWrap || textWidth <= 0)
        {
            return 1;
        }

        ITextSnapshot text = Text;
        int length = text.GetLineLength(line);
        char[] buffer = TextMotions.Read(text, text.GetLineStart(line), length);
        try
        {
            return RowStarts(buffer.AsSpan(0, length), options, textWidth).Count;
        }
        finally
        {
            ArrayPool<char>.Shared.Return(buffer);
        }
    }

    /**
    * <summary>
    * Where the primary cursor is in the layout.
    * </summary>
    * <param name="options">The options in effect.</param>
    * <returns>Its line, its row in the line, its cell in the line, and the first cell of its row.</returns>
    */
    private (int Line, int Row, int Cell, int RowCell) LocateCursor(EditorOptions options)
    {
        ITextSnapshot text = Text;
        TextPosition position = text.GetPosition(Selections.Primary.Active);
        int length = text.GetLineLength(position.Line);
        char[] buffer = TextMotions.Read(text, text.GetLineStart(position.Line), length);
        try
        {
            ReadOnlySpan<char> line = buffer.AsSpan(0, length);
            int cell = TextCells.GetLineWidth(line[..position.Column], options.TabSize);
            List<RowStart> starts = RowStarts(line, options, TextWidth(options));
            int row = starts.FindLastIndex(start => start.Column <= position.Column);
            return (position.Line, row, cell, starts[row].Cell);
        }
        finally
        {
            ArrayPool<char>.Shared.Return(buffer);
        }
    }

    /**
    * <summary>
    * The offset at a cell of the editor: the cluster drawn over it, the line's end right of
    * the line, the next row's start right of a wrapped row, and the text's end below the
    * last line. A cell in the gutter counts as the row's first.
    * </summary>
    * <param name="column">The cell's column, from the editor's left edge.</param>
    * <param name="row">The cell's row, from the top row.</param>
    * <param name="options">The options in effect.</param>
    * <returns>The offset.</returns>
    */
    private int OffsetAt(int column, int row, EditorOptions options)
    {
        ITextSnapshot text = Text;
        (int line, int lineRow) = Forward(Top(options), Math.Max(0, row), options, out bool reached);
        if (!reached)
        {
            return text.Length;
        }

        int start = text.GetLineStart(line);
        int length = text.GetLineLength(line);
        char[] buffer = TextMotions.Read(text, start, length);
        try
        {
            ReadOnlySpan<char> span = buffer.AsSpan(0, length);
            List<RowStart> starts = RowStarts(span, options, TextWidth(options));
            int first = options.SoftWrap ? starts[lineRow].Cell : _leftCell;
            int found = TextCells.GetColumn(span, first + Math.Max(0, column - GutterWidth(options)), options.TabSize);
            if (lineRow + 1 < starts.Count)
            {
                found = Math.Min(found, starts[lineRow + 1].Column);
            }

            return start + found;
        }
        finally
        {
            ArrayPool<char>.Shared.Return(buffer);
        }
    }

    /**
    * <summary>
    * The last row of the text: the last line's last row.
    * </summary>
    * <param name="options">The options in effect.</param>
    * <returns>The row.</returns>
    */
    private (int Line, int Row) LastRow(EditorOptions options)
    {
        int line = Text.LineCount - 1;
        return (line, RowCount(line, options) - 1);
    }

    /**
    * <summary>
    * The row some rows below another, stopping at the text's last row.
    * </summary>
    * <param name="from">The row to count from.</param>
    * <param name="count">How many rows down.</param>
    * <param name="options">The options in effect.</param>
    * <returns>The row.</returns>
    */
    private (int Line, int Row) Forward((int Line, int Row) from, int count, EditorOptions options)
    {
        return Forward(from, count, options, out _);
    }

    /**
    * <summary>
    * The row some rows below another, stopping at the text's last row.
    * </summary>
    * <param name="from">The row to count from.</param>
    * <param name="count">How many rows down.</param>
    * <param name="options">The options in effect.</param>
    * <param name="reached">False when the text ended first.</param>
    * <returns>The row.</returns>
    */
    private (int Line, int Row) Forward((int Line, int Row) from, int count, EditorOptions options, out bool reached)
    {
        (int line, int row) = from;
        int last = Text.LineCount - 1;
        reached = true;
        while (count > 0)
        {
            int rows = RowCount(line, options);
            int below = rows - 1 - row;
            if (count <= below)
            {
                row += count;
                break;
            }

            if (line == last)
            {
                row = rows - 1;
                reached = false;
                break;
            }

            count -= below + 1;
            line++;
            row = 0;
        }

        return (line, row);
    }

    /**
    * <summary>
    * The row some rows above another, stopping at the first.
    * </summary>
    * <param name="from">The row to count from.</param>
    * <param name="count">How many rows up.</param>
    * <param name="options">The options in effect.</param>
    * <returns>The row.</returns>
    */
    private (int Line, int Row) Backward((int Line, int Row) from, int count, EditorOptions options)
    {
        (int line, int row) = from;
        while (count > 0)
        {
            if (count <= row)
            {
                row -= count;
                break;
            }

            if (line == 0)
            {
                row = 0;
                break;
            }

            count -= row + 1;
            line--;
            row = RowCount(line, options) - 1;
        }

        return (line, row);
    }

    /**
    * <summary>
    * How many rows one row is below another, counting no further than the editor's height.
    * </summary>
    * <param name="from">The upper row.</param>
    * <param name="to">The lower row.</param>
    * <param name="options">The options in effect.</param>
    * <returns>The rows; -1 when it is above, and <see cref="int.MaxValue"/> when it is below the editor's height.</returns>
    */
    private int RowsBetween((int Line, int Row) from, (int Line, int Row) to, EditorOptions options)
    {
        if (Compare(to, from) < 0)
        {
            return -1;
        }

        (int line, int row) = from;
        int count = 0;
        while (line < to.Line)
        {
            count += RowCount(line, options) - row;
            line++;
            row = 0;
            if (count > _height)
            {
                return int.MaxValue;
            }
        }

        return count + to.Row - row;
    }

    /**
    * <summary>
    * Orders two rows from the top of the text.
    * </summary>
    * <param name="left">One row.</param>
    * <param name="right">The other.</param>
    * <returns>Negative when the first is above, zero when they are the same, positive when it is below.</returns>
    */
    private static int Compare((int Line, int Row) left, (int Line, int Row) right)
    {
        return left.Line != right.Line ? left.Line.CompareTo(right.Line) : left.Row.CompareTo(right.Row);
    }

    /**
    * <summary>
    * Where a row of a line starts.
    * </summary>
    * <param name="Column">Its first column in the line.</param>
    * <param name="Cell">Its first cell in the line.</param>
    */
    private readonly record struct RowStart(int Column, int Cell);

    /**
    * <summary>
    * What a row's text marks.
    * </summary>
    * <param name="Selected">The selected text, sorted.</param>
    * <param name="Matched">A search's matches, sorted, drawn under the selections.</param>
    * <param name="Brackets">The matching brackets to mark, in order.</param>
    * <param name="Syntax">The line's highlighting; empty for none.</param>
    * <param name="Problems">The marks of the problems in the line, the worst first, drawn over everything.</param>
    * <param name="LineBreakSelected">Whether the line break is selected and the row is its line's last.</param>
    */
    private readonly record struct RowMarks(List<TextSpan> Selected, List<TextSpan> Matched, List<TextSpan> Brackets, IReadOnlyList<SyntaxSpan> Syntax, List<DiagnosticMark> Problems, bool LineBreakSelected);
}

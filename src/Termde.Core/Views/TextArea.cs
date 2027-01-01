/**
* TextArea.cs
* Author: Eric Hooks, 2026
* Purpose: Text of several lines being typed in a dialog, such as a commit's message: its
* cursor, the keys that edit it, and its rows, wrapped at words to the width there is.
*/

using System.Text;
using Termde.Core.Text;

namespace Termde.Core.Views;

/**
* <summary>
* Text that a dialog's keys edit: a <see cref="TextField"/>, or a <see cref="TextArea"/>.
* </summary>
*/
internal interface IDialogInput
{
    /** <summary>The text.</summary> */
    string Text { get; }

    /**
    * <summary>Puts text in at the cursor.</summary>
    * <param name="text">The text.</param>
    * <returns>Whether anything was put in.</returns>
    */
    bool Insert(string text);

    /**
    * <summary>Moves the cursor by a character.</summary>
    * <param name="right">True to the right, false to the left.</param>
    * <returns>Whether it moved.</returns>
    */
    bool Move(bool right);

    /**
    * <summary>Moves the cursor to the start or the end of its line.</summary>
    * <param name="end">True to the end.</param>
    * <returns>Whether it moved.</returns>
    */
    bool MoveToEdge(bool end);

    /**
    * <summary>Deletes a character beside the cursor.</summary>
    * <param name="after">True for the one after it, false for the one before.</param>
    * <returns>Whether there was one.</returns>
    */
    bool Delete(bool after);
}

/**
* <summary>
* Text of several lines with a cursor. It belongs to the editor loop.
* </summary>
*/
internal sealed class TextArea : IDialogInput
{
    /** <summary>What a tab becomes: the terminal has no cells for one.</summary> */
    private const string TabText = "    ";

    /** <summary>The width of the rows last shown, which Up, Down, Home, and End go by.</summary> */
    private int _width = int.MaxValue;

    /** <summary>The cell Up and Down keep to, across shorter rows; null until one of them moves.</summary> */
    private int? _goal;

    /** <summary>The row shown at the top.</summary> */
    private int _top;

    /**
    * <summary>Creates it, with the cursor at the start: what it opens with is read before it is changed.</summary>
    * <param name="text">The text it opens with.</param>
    */
    public TextArea(string text = "")
    {
        Text = Clean(text);
    }

    /** <inheritdoc/> */
    public string Text { get; private set; }

    /** <summary>Where the cursor is, in UTF-16 code units: at a cluster's start, or the end.</summary> */
    public int Cursor { get; private set; }

    /** <inheritdoc/> */
    public bool Insert(string text)
    {
        string clean = Clean(text);
        if (clean.Length == 0)
        {
            return false;
        }

        _goal = null;
        Text = Text.Insert(Cursor, clean);
        Cursor += clean.Length;

        // A combining mark joins the cluster before it, so the cursor goes to the end of the cluster it is in
        int line = LineStart(Cursor);
        foreach (CellCluster cluster in TextCells.Enumerate(Text.AsSpan(line, LineEnd(Cursor) - line), 1))
        {
            if (line + cluster.Column + cluster.Length >= Cursor)
            {
                Cursor = line + cluster.Column >= Cursor ? Cursor : line + cluster.Column + cluster.Length;
                break;
            }
        }

        return true;
    }

    /** <inheritdoc/> */
    public bool Move(bool right)
    {
        int next = right ? Next(Cursor) : Previous(Cursor);
        return MoveTo(next);
    }

    /** <inheritdoc/> */
    public bool MoveToEdge(bool end)
    {
        List<(int Start, int End)> rows = Rows(_width);
        int row = RowOf(rows, Cursor);

        // A wrapped row ends before its last character: after it is the next row's start
        bool wraps = row + 1 < rows.Count && rows[row + 1].Start == rows[row].End;
        return MoveTo(!end ? rows[row].Start : wraps ? Previous(rows[row].End) : rows[row].End);
    }

    /**
    * <summary>Moves the cursor up or down by rows, as near to the cell it came from as a row has.</summary>
    * <param name="delta">The rows: down when positive.</param>
    * <returns>False when there is no row there.</returns>
    */
    public bool MoveRows(int delta)
    {
        List<(int Start, int End)> rows = Rows(_width);
        int row = RowOf(rows, Cursor);
        if (row + delta < 0 || row + delta >= rows.Count)
        {
            return false;
        }

        int goal = _goal ?? Measure(rows[row].Start, Cursor);
        Cursor = At(rows, row + delta, goal);
        _goal = goal;
        return true;
    }

    /**
    * <summary>Moves the cursor to a cell shown.</summary>
    * <param name="row">The row, from the top one shown.</param>
    * <param name="cell">The cell in it.</param>
    * <returns>Whether it moved.</returns>
    */
    public bool MoveToCell(int row, int cell)
    {
        List<(int Start, int End)> rows = Rows(_width);
        return MoveTo(At(rows, Math.Clamp(_top + row, 0, rows.Count - 1), cell));
    }

    /** <inheritdoc/> */
    public bool Delete(bool after)
    {
        int start = after ? Cursor : Previous(Cursor);
        int end = after ? Next(Cursor) : Cursor;
        _goal = null;
        if (start == end)
        {
            return false;
        }

        Text = Text.Remove(start, end - start);
        Cursor = start;
        return true;
    }

    /**
    * <summary>
    * Gives the rows that are shown, with the cursor's among them.
    * </summary>
    * <param name="width">The cells each row has.</param>
    * <param name="count">The rows there is room for.</param>
    * <returns>The rows' text, and where the cursor is among them.</returns>
    */
    public (IReadOnlyList<string> Rows, int CursorRow, int CursorCell) Show(int width, int count)
    {
        _width = Math.Max(2, width);
        List<(int Start, int End)> rows = Rows(_width);
        int row = RowOf(rows, Cursor);
        count = Math.Max(1, count);
        _top = Math.Clamp(Math.Clamp(_top, row - count + 1, row), 0, Math.Max(0, rows.Count - count));
        string[] shown = [.. rows.Skip(_top).Take(count).Select(part => Text[part.Start..part.End])];
        return (shown, row - _top, Math.Min(Measure(rows[row].Start, Cursor), _width - 1));
    }

    /**
    * <summary>
    * Wraps the text: each line in rows of no more than a width, less one cell for the cursor
    * after the last character, broken after a space where one is.
    * </summary>
    * <param name="width">The width.</param>
    * <returns>Where each row starts and ends, without the line feed; at least one.</returns>
    */
    private List<(int Start, int End)> Rows(int width)
    {
        List<(int Start, int End)> rows = [];
        int start = 0;
        while (true)
        {
            int end = LineEnd(start);
            int row = start;
            int cell = 0;
            int space = -1;
            int at = start;
            while (at < end)
            {
                CellCluster cluster = ClusterAt(at, end);
                if (cell + cluster.Width > width - 1 && at > row)
                {
                    int next = space > row ? space : at;
                    rows.Add((row, next));
                    row = next;
                    cell = Measure(row, at);
                    space = -1;
                }

                cell += cluster.Width;
                at += cluster.Length;
                if (Text[at - 1] == ' ')
                {
                    space = at;
                }
            }

            rows.Add((row, end));
            if (end == Text.Length)
            {
                return rows;
            }

            start = end + 1;
        }
    }

    /**
    * <summary>Finds the row the cursor is in.</summary>
    * <param name="rows">The rows.</param>
    * <param name="offset">The cursor.</param>
    * <returns>The last row that starts at or before it.</returns>
    */
    private static int RowOf(List<(int Start, int End)> rows, int offset)
    {
        return rows.FindLastIndex(row => row.Start <= offset);
    }

    /**
    * <summary>Finds the character at a cell of a row.</summary>
    * <param name="rows">The rows.</param>
    * <param name="row">The row.</param>
    * <param name="cell">The cell.</param>
    * <returns>The offset: the row's end when it is shorter, or before its last character when the next row goes on from it.</returns>
    */
    private int At(List<(int Start, int End)> rows, int row, int cell)
    {
        (int start, int end) = rows[row];
        foreach (CellCluster cluster in TextCells.Enumerate(Text.AsSpan(start, end - start), 1))
        {
            if (cluster.Cell + cluster.Width > cell)
            {
                return start + cluster.Column;
            }
        }

        return row + 1 < rows.Count && rows[row + 1].Start == end ? Previous(end) : end;
    }

    /**
    * <summary>Moves the cursor.</summary>
    * <param name="offset">Where to.</param>
    * <returns>Whether it was elsewhere.</returns>
    */
    private bool MoveTo(int offset)
    {
        _goal = null;
        if (offset == Cursor)
        {
            return false;
        }

        Cursor = offset;
        return true;
    }

    /**
    * <summary>Finds the start of a line.</summary>
    * <param name="offset">An offset in it.</param>
    * <returns>Its start.</returns>
    */
    private int LineStart(int offset)
    {
        return offset == 0 ? 0 : Text.LastIndexOf('\n', offset - 1) + 1;
    }

    /**
    * <summary>Finds the end of a line, before its line feed.</summary>
    * <param name="offset">An offset in it.</param>
    * <returns>Its end.</returns>
    */
    private int LineEnd(int offset)
    {
        int end = Text.IndexOf('\n', offset);
        return end < 0 ? Text.Length : end;
    }

    /**
    * <summary>Finds the offset after the character at another; a line feed is one.</summary>
    * <param name="offset">The offset.</param>
    * <returns>The next; the same at the end.</returns>
    */
    private int Next(int offset)
    {
        return offset == Text.Length ? offset : Text[offset] == '\n' ? offset + 1 : offset + ClusterAt(offset, LineEnd(offset)).Length;
    }

    /**
    * <summary>Finds the offset before the character that ends at another.</summary>
    * <param name="offset">The offset.</param>
    * <returns>The previous; the same at the start.</returns>
    */
    private int Previous(int offset)
    {
        int line = LineStart(offset);
        if (offset == line)
        {
            return Math.Max(0, offset - 1);
        }

        int previous = line;
        foreach (CellCluster cluster in TextCells.Enumerate(Text.AsSpan(line, offset - line), 1))
        {
            previous = line + cluster.Column;
        }

        return previous;
    }

    /**
    * <summary>Gives the character at an offset, as it is drawn.</summary>
    * <param name="offset">The offset, before the line's end.</param>
    * <param name="end">The line's end.</param>
    * <returns>The cluster.</returns>
    */
    private CellCluster ClusterAt(int offset, int end)
    {
        foreach (CellCluster cluster in TextCells.Enumerate(Text.AsSpan(offset, end - offset), 1))
        {
            return cluster;
        }

        return default;
    }

    /**
    * <summary>Measures a part of a line.</summary>
    * <param name="start">Its start.</param>
    * <param name="end">Its end.</param>
    * <returns>Its cells.</returns>
    */
    private int Measure(int start, int end)
    {
        return TextCells.GetLineWidth(Text.AsSpan(start, end - start), 1);
    }

    /**
    * <summary>Makes text fit to be typed in: lines end with a line feed, tabs are spaces, and other control characters are left out.</summary>
    * <param name="text">The text.</param>
    * <returns>It.</returns>
    */
    private static string Clean(string? text)
    {
        if (string.IsNullOrEmpty(text) || !text.Any(character => char.IsControl(character) && character != '\n'))
        {
            return text ?? string.Empty;
        }

        StringBuilder clean = new(text.Length);
        foreach (char character in text.ReplaceLineEndings("\n"))
        {
            if (character == '\t')
            {
                clean.Append(TabText);
            }
            else if (character == '\n' || !char.IsControl(character))
            {
                clean.Append(character);
            }
        }

        return clean.ToString();
    }
}

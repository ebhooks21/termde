/**
* TextField.cs
* Author: Eric Hooks, 2026
* Purpose: A one-line text field, as in a dialog: its text and cursor, editing by grapheme
* cluster (what the user sees as one character), and the part of the text a field of a
* given width shows, scrolled so the cursor stays in it.
*/

using System.Text;
using Termde.Core.Text;

namespace Termde.Core.Views;

/**
* <summary>
* A one-line text field. The cursor is always between two grapheme clusters, and the text
* never holds control characters: text put in has its line breaks and tabs made spaces and
* other control characters left out. Not thread-safe.
* </summary>
*/
public sealed class TextField
{
    /** <summary>The text.</summary> */
    private string _text = string.Empty;

    /** <summary>Where the part shown starts, in UTF-16 code units: a cluster's start.</summary> */
    private int _scroll;

    /**
    * <summary>
    * Creates a field holding text, with the cursor at its end.
    * </summary>
    * <param name="text">The text; cleaned of control characters.</param>
    */
    public TextField(string text = "")
    {
        _text = Clean(text);
        Cursor = _text.Length;
    }

    /** <summary>The text.</summary> */
    public string Text => _text;

    /** <summary>Where the cursor is, in UTF-16 code units: at a cluster's start, or the end.</summary> */
    public int Cursor { get; private set; }

    /**
    * <summary>
    * Puts text in at the cursor, which moves past it.
    * </summary>
    * <param name="text">The text; line breaks and tabs become spaces, and other control characters are left out.</param>
    * <returns>True when the text changed.</returns>
    */
    public bool Insert(string text)
    {
        string clean = Clean(text);
        if (clean.Length == 0)
        {
            return false;
        }

        _text = _text.Insert(Cursor, clean);

        // A combining mark joins the cluster before it, so the cursor goes to the end of the cluster it is in
        Cursor = ClusterEnd(Cursor + clean.Length);
        return true;
    }

    /**
    * <summary>
    * Moves the cursor one cluster left or right.
    * </summary>
    * <param name="right">True to move right.</param>
    * <returns>True when it moved.</returns>
    */
    public bool Move(bool right)
    {
        int next = right ? NextBoundary(Cursor) : PreviousBoundary(Cursor);
        if (next == Cursor)
        {
            return false;
        }

        Cursor = next;
        return true;
    }

    /**
    * <summary>
    * Moves the cursor to the start or the end of the text.
    * </summary>
    * <param name="end">True for the end.</param>
    * <returns>True when it moved.</returns>
    */
    public bool MoveToEdge(bool end)
    {
        int next = end ? _text.Length : 0;
        if (next == Cursor)
        {
            return false;
        }

        Cursor = next;
        return true;
    }

    /**
    * <summary>
    * Deletes the cluster before or after the cursor.
    * </summary>
    * <param name="after">True for the one after it (Delete), false for the one before it (Backspace).</param>
    * <returns>True when the text changed.</returns>
    */
    public bool Delete(bool after)
    {
        int start = after ? Cursor : PreviousBoundary(Cursor);
        int end = after ? NextBoundary(Cursor) : Cursor;
        if (start == end)
        {
            return false;
        }

        _text = _text.Remove(start, end - start);
        Cursor = start;
        return true;
    }

    /**
    * <summary>
    * Replaces the text, with the cursor at its end.
    * </summary>
    * <param name="text">The text; cleaned of control characters.</param>
    */
    public void SetText(string text)
    {
        _text = Clean(text);
        Cursor = _text.Length;
        _scroll = 0;
    }

    /**
    * <summary>
    * The part of the text a field of a width shows: from where it last started, moved as
    * little as it must be for the cursor, and a cell after it, to fit, and back as far as
    * the rest of the text then fits.
    * </summary>
    * <param name="width">The field's width in cells.</param>
    * <returns>The text shown, and the cell of the cursor counted from the field's first.</returns>
    */
    public (string Text, int CursorCell) Show(int width)
    {
        if (width <= 0)
        {
            return (string.Empty, 0);
        }

        _scroll = Math.Clamp(_scroll, 0, Cursor);
        while (Measure(_scroll, Cursor) > width - 1)
        {
            _scroll = NextBoundary(_scroll);
        }

        // Text deleted at the end lets the text before the part shown back in
        while (_scroll > 0 && Measure(PreviousBoundary(_scroll), _text.Length) <= width - 1)
        {
            _scroll = PreviousBoundary(_scroll);
        }

        // The clusters from the start shown that fit
        int end = _scroll;
        foreach (CellCluster cluster in TextCells.Enumerate(_text.AsSpan(_scroll), 1))
        {
            if (cluster.Cell + cluster.Width > width)
            {
                break;
            }

            end = _scroll + cluster.Column + cluster.Length;
        }

        return (_text[_scroll..end], Measure(_scroll, Cursor));
    }

    /**
    * <summary>
    * Puts the cursor at a cell of the part shown, as for a click: before the cluster in that
    * cell, or at the end of the text past it.
    * </summary>
    * <param name="cell">The cell, counted from the field's first.</param>
    * <returns>True when the cursor moved.</returns>
    */
    public bool MoveToCell(int cell)
    {
        int next = _text.Length;
        foreach (CellCluster cluster in TextCells.Enumerate(_text.AsSpan(_scroll), 1))
        {
            if (cluster.Cell + cluster.Width > cell)
            {
                next = _scroll + cluster.Column;
                break;
            }
        }

        if (next == Cursor)
        {
            return false;
        }

        Cursor = next;
        return true;
    }

    /**
    * <summary>
    * Makes text fit for one line: line breaks (a CR LF pair counts as one) and tabs become
    * spaces, and other control characters are left out.
    * </summary>
    * <param name="text">The text.</param>
    * <returns>The text, cleaned.</returns>
    */
    public static string Clean(string? text)
    {
        if (string.IsNullOrEmpty(text) || !text.Any(char.IsControl))
        {
            return text ?? string.Empty;
        }

        StringBuilder clean = new(text.Length);
        for (int index = 0; index < text.Length; index++)
        {
            char character = text[index];
            if (character == '\r' && index + 1 < text.Length && text[index + 1] == '\n')
            {
                continue;
            }

            if (character is '\r' or '\n' or '\t')
            {
                clean.Append(' ');
            }
            else if (!char.IsControl(character))
            {
                clean.Append(character);
            }
        }

        return clean.ToString();
    }

    /**
    * <summary>
    * The cells of part of the text.
    * </summary>
    * <param name="start">Where the part starts.</param>
    * <param name="end">Where it ends.</param>
    * <returns>The cells.</returns>
    */
    private int Measure(int start, int end)
    {
        return TextCells.GetLineWidth(_text.AsSpan(start, end - start), 1);
    }

    /**
    * <summary>
    * The start of the cluster after the one at a boundary.
    * </summary>
    * <param name="at">A cluster's start, or the end.</param>
    * <returns>The next cluster's start, or the end; the end itself at the end.</returns>
    */
    private int NextBoundary(int at)
    {
        foreach (CellCluster cluster in TextCells.Enumerate(_text.AsSpan(at), 1))
        {
            return at + cluster.Length;
        }

        return at;
    }

    /**
    * <summary>
    * The start of the cluster before a boundary.
    * </summary>
    * <param name="at">A cluster's start, or the end.</param>
    * <returns>The cluster's start; 0 at the start.</returns>
    */
    private int PreviousBoundary(int at)
    {
        int previous = 0;
        foreach (CellCluster cluster in TextCells.Enumerate(_text.AsSpan(0, at), 1))
        {
            previous = cluster.Column;
        }

        return previous;
    }

    /**
    * <summary>
    * The end of the cluster a position is in: the position itself when a cluster starts
    * there.
    * </summary>
    * <param name="at">The position.</param>
    * <returns>The boundary.</returns>
    */
    private int ClusterEnd(int at)
    {
        foreach (CellCluster cluster in TextCells.Enumerate(_text, 1))
        {
            if (cluster.Column >= at)
            {
                return cluster.Column;
            }

            if (cluster.Column + cluster.Length >= at)
            {
                return cluster.Column + cluster.Length;
            }
        }

        return _text.Length;
    }
}

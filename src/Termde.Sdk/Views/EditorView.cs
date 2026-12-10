/**
* EditorView.cs
* Author: Eric Hooks, 2026
* Purpose: An editor as the frontend sees it: the rows of a buffer that fit in the editor
* area, each with its gutter (the sign column and the line number) and its text laid out in
* cells, with the selections and the current line marked by theme tokens; and the text
* cursor, which the frontend shows where the snapshot puts it.
*/

using Termde.Sdk.Text;

namespace Termde.Sdk.Views;

/**
* <summary>
* An editor: a buffer shown in the editor area, laid out by the core so a frontend only
* draws it. Each row is ready to draw: tabs are spaces, control characters are in their
* notation, and characters cut by the edges are spaces.
* </summary>
* <param name="Id">Identifies the editor, such as "editor.3" for buffer 3.</param>
* <param name="Title">The buffer's name.</param>
* <param name="LineCount">The number of lines in the buffer.</param>
* <param name="TopLine">The zero-based line of the first row.</param>
* <param name="GutterWidth">The cells left of the text that the gutter takes, on every row.</param>
* <param name="Rows">The rows that show text, from the top; fewer than the area's rows when the buffer ends above its bottom.</param>
* <param name="Cursor">Where the primary cursor is in the buffer, zero-based.</param>
* <param name="CursorCell">The cell of its line the primary cursor is at, zero-based: its column as the screen shows it, with tabs expanded and wide characters two cells, as editors' "Col" counts.</param>
*/
public sealed record EditorView(
    string Id,
    string Title,
    int LineCount,
    int TopLine,
    int GutterWidth,
    IReadOnlyList<EditorRow> Rows,
    TextPosition Cursor,
    int CursorCell)
    : ContentView(Id, Title, LineCount, TopLine);

/**
* <summary>
* One row of an editor: a whole line, or with soft wrap a part of one.
* </summary>
* <param name="Gutter">The gutter's cells, <see cref="EditorView.GutterWidth"/> wide, drawn over <see cref="StyleTokens.EditorGutter"/>.</param>
* <param name="Text">The text's cells from the left edge of the text, no wider than the text area, drawn over <paramref name="Highlight"/> and the editor.</param>
* <param name="Highlight">The token laid under the whole row, across the text area, such as <see cref="StyleTokens.EditorCurrentLine"/>; empty for none.</param>
*/
public sealed record EditorRow(StyledLine Gutter, StyledLine Text, string Highlight);

/**
* <summary>
* The text cursor's shape.
* </summary>
*/
public enum CursorShape
{
    /** <summary>A thin vertical bar before the cell, as in most editors for typing.</summary> */
    Bar,

    /** <summary>A block over the cell, as in Vim's Normal mode.</summary> */
    Block,

    /** <summary>A line under the cell, as in Vim's Replace mode.</summary> */
    Underline,
}

/**
* <summary>
* Where the frontend shows its text cursor, in cells of the window, and how.
* </summary>
* <param name="Column">The cell's column.</param>
* <param name="Row">The cell's row.</param>
* <param name="Shape">The cursor's shape.</param>
* <param name="Blinking">Whether it blinks.</param>
*/
public sealed record CursorView(int Column, int Row, CursorShape Shape, bool Blinking);

/**
* TextAreaTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for text of several lines typed in a dialog: wrapping, moving by rows and
* characters, editing, and which rows are shown.
*/

using Termde.Core.Views;

namespace Termde.Core.Tests.Views;

/**
* <summary>
* Tests for <see cref="TextArea"/>.
* </summary>
*/
public sealed class TextAreaTests
{
    /** <summary>Lines are broken after a space, a word too long for a row within it, and a cell is left for the cursor.</summary> */
    [Fact]
    public void LinesAreWrappedAtWords()
    {
        TextArea area = new("one two three\n\nabcdefghijkl");
        Assert.Equal(["one two ", "three", "", "abcdefgh", "ijkl"], area.Show(9, 10).Rows);
        Assert.Equal(["一二", "三"], new TextArea("一二三").Show(5, 10).Rows);
        Assert.Equal([""], new TextArea().Show(9, 10).Rows);
    }

    /** <summary>Up and Down go by the rows shown, keep to the column across shorter rows, and say when there is no row.</summary> */
    [Fact]
    public void TheCursorMovesByRows()
    {
        TextArea area = new("one two three\n\nabcdef");
        area.Show(9, 10);
        Assert.False(area.MoveRows(-1));
        Assert.True(area.MoveToCell(0, 6));
        Assert.True(area.MoveRows(1));
        Assert.Equal(13, area.Cursor);
        Assert.True(area.MoveRows(1));
        Assert.Equal(14, area.Cursor);
        Assert.True(area.MoveRows(1));
        Assert.Equal(21, area.Cursor);
        Assert.False(area.MoveRows(1));
        Assert.True(area.MoveRows(-3));
        Assert.Equal(6, area.Cursor);

        // The end of a wrapped row is before its last character, as the next row goes on from there
        area.MoveToEdge(end: true);
        Assert.Equal(7, area.Cursor);
        area.MoveToEdge(end: false);
        Assert.Equal(0, area.Cursor);
    }

    /** <summary>Text is put in and taken out by whole characters, across lines too, and what cannot be shown is left out.</summary> */
    [Fact]
    public void TextIsEdited()
    {
        TextArea area = new();
        Assert.True(area.Insert("a\r\nb\tc\u0007"));
        Assert.Equal("a\nb    c", area.Text);
        Assert.False(area.Insert("\u0007"));
        Assert.True(area.Insert("e"));
        Assert.True(area.Insert("\u0301"));
        Assert.True(area.Delete(after: false));
        Assert.Equal("a\nb    c", area.Text);
        Assert.False(area.Delete(after: true));
        area.MoveToEdge(end: false);
        Assert.True(area.Delete(after: false));
        Assert.Equal("ab    c", area.Text);
        Assert.True(area.Move(right: false));
        Assert.False(area.Move(right: false));
        Assert.True(area.Insert("\n"));
        Assert.Equal("\nab    c", area.Text);
    }

    /** <summary>The rows shown follow the cursor, which is among them.</summary> */
    [Fact]
    public void TheRowsShownFollowTheCursor()
    {
        TextArea area = new("1\n2\n3\n4");
        Assert.Equal(["1", "2"], area.Show(9, 2).Rows);
        area.MoveRows(2);
        (IReadOnlyList<string> rows, int row, int cell) = area.Show(9, 2);
        Assert.Equal(["2", "3"], rows);
        Assert.Equal((1, 0), (row, cell));
        area.MoveToEdge(end: true);
        Assert.Equal(1, area.Show(9, 2).CursorCell);
        Assert.True(area.MoveToCell(0, 5));
        Assert.Equal(3, area.Cursor);
    }
}

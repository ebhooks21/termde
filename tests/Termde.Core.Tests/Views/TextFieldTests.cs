/**
* TextFieldTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the one-line text field: typing, moving, and deleting by grapheme
* cluster, cleaning control characters out of text put in, the part of the text a narrow
* field shows around the cursor, and the whole text selected so the next edit replaces it.
*/

using Termde.Core.Views;

namespace Termde.Core.Tests.Views;

/**
* <summary>
* Tests for <see cref="TextField"/>.
* </summary>
*/
public sealed class TextFieldTests
{
    /**
    * <summary>
    * Text goes in at the cursor, which moves left, right, and to either end, and Backspace
    * and Delete remove the character before and after it; each says whether it did anything.
    * </summary>
    */
    [Fact]
    public void TextIsTypedMovedThroughAndDeleted()
    {
        TextField field = new("ab");
        Assert.Equal(2, field.Cursor);
        Assert.True(field.Move(right: false));
        Assert.True(field.Insert("X"));
        Assert.Equal(("aXb", 2), (field.Text, field.Cursor));
        Assert.True(field.Delete(after: false));
        Assert.Equal(("ab", 1), (field.Text, field.Cursor));
        Assert.True(field.Delete(after: true));
        Assert.Equal(("a", 1), (field.Text, field.Cursor));
        Assert.False(field.Delete(after: true));
        Assert.False(field.Move(right: true));
        Assert.True(field.MoveToEdge(end: false));
        Assert.False(field.MoveToEdge(end: false));
        Assert.False(field.Delete(after: false));
        Assert.False(field.Insert(string.Empty));

        field.SetText("new");
        Assert.Equal(("new", 3), (field.Text, field.Cursor));
    }

    /**
    * <summary>
    * The cursor moves over, and the keys delete, a whole cluster: an emoji family is one
    * character, and a combining mark typed after a letter joins it.
    * </summary>
    */
    [Fact]
    public void EditsTakeWholeClusters()
    {
        const string Family = "👨‍👩‍👧";
        TextField field = new($"a{Family}b");
        Assert.True(field.Move(right: false));
        Assert.True(field.Move(right: false));
        Assert.Equal(1, field.Cursor);
        Assert.True(field.Move(right: true));
        Assert.Equal(1 + Family.Length, field.Cursor);
        Assert.True(field.Delete(after: false));
        Assert.Equal(("ab", 1), (field.Text, field.Cursor));

        field.Insert("e");
        field.Insert("́");
        Assert.Equal(("aéb", 3), (field.Text, field.Cursor));
        field.Move(right: false);
        Assert.Equal(1, field.Cursor);
    }

    /**
    * <summary>
    * Text put in stays on one line: line breaks (CR LF as one) and tabs become spaces, and
    * other control characters are left out.
    * </summary>
    */
    [Fact]
    public void ControlCharactersAreCleanedOut()
    {
        Assert.Equal("a b c d e", TextField.Clean("a\r\nb\tc\u0007 d\ne"));
        TextField field = new("x\ny");
        Assert.Equal("x y", field.Text);
        Assert.False(field.Insert("\u0007"));
    }

    /**
    * <summary>
    * A narrow field shows the text around the cursor, with a cell after it: it scrolls as
    * little as it must, wide characters take two cells, and deleting at the end brings the
    * text before back in.
    * </summary>
    */
    [Fact]
    public void ANarrowFieldShowsTheTextAroundTheCursor()
    {
        TextField field = new("abcdefghij");
        Assert.Equal(("ghij", 4), field.Show(5));
        field.MoveToEdge(end: false);
        Assert.Equal(("abcde", 0), field.Show(5));
        field.Move(right: true);
        Assert.Equal(("abcde", 1), field.Show(5));
        field.MoveToEdge(end: true);
        Assert.Equal(("ghij", 4), field.Show(5));
        field.Delete(after: false);
        field.Delete(after: false);
        field.Delete(after: false);
        Assert.Equal(("defg", 4), field.Show(5));
        Assert.Equal((string.Empty, 0), field.Show(0));

        TextField wide = new("日本語");
        Assert.Equal(("語", 2), wide.Show(4));
        Assert.Equal(("日本語", 6), wide.Show(7));
    }

    /**
    * <summary>
    * A click puts the cursor before the character in its cell, or at the end past the text.
    * </summary>
    */
    [Fact]
    public void ACellPutsTheCursorBeforeItsCharacter()
    {
        TextField field = new("ab日c");
        field.Show(10);
        Assert.True(field.MoveToCell(0));
        Assert.Equal(0, field.Cursor);
        Assert.True(field.MoveToCell(3));
        Assert.Equal(2, field.Cursor);
        Assert.True(field.MoveToCell(99));
        Assert.Equal(4, field.Cursor);
        Assert.False(field.MoveToCell(50));
    }

    /**
    * <summary>
    * With the whole text selected, text put in replaces it, a deletion deletes it, and a
    * move ends the selection at the side it goes to; an empty text is never selected.
    * </summary>
    */
    [Fact]
    public void TheWholeTextSelectedIsReplaced()
    {
        TextField field = new("abc");
        field.SelectAll();
        Assert.True(field.IsAllSelected);
        Assert.True(field.Insert("x"));
        Assert.Equal(("x", 1, false), (field.Text, field.Cursor, field.IsAllSelected));
        Assert.True(field.Insert("y"));
        Assert.Equal("xy", field.Text);

        field.SelectAll();
        Assert.True(field.Delete(after: true));
        Assert.Equal((string.Empty, 0, false), (field.Text, field.Cursor, field.IsAllSelected));
        field.SelectAll();
        Assert.False(field.IsAllSelected);

        foreach ((Func<TextField, bool> move, int cursor) in new (Func<TextField, bool>, int)[]
        {
            (moved => moved.Move(right: false), 0),
            (moved => moved.Move(right: true), 3),
            (moved => moved.MoveToEdge(end: true), 3),
            (moved => moved.MoveToCell(1), 1),
        })
        {
            field.SetText("abc");
            field.SelectAll();
            Assert.True(move(field));
            Assert.Equal((cursor, false, "abc"), (field.Cursor, field.IsAllSelected, field.Text));
        }

        field.SelectAll();
        field.SetText("new");
        Assert.False(field.IsAllSelected);
    }

    /**
    * <summary>
    * The word before the cursor is deleted with the blanks after it, and so is a run of other
    * characters.
    * </summary>
    * <param name="text">The text, a bar before the cursor.</param>
    * <param name="expected">What is left.</param>
    */
    [Theory]
    [InlineData("one two|", "one ")]
    [InlineData("one two  |x", "one x")]
    [InlineData("one.two|", "one.")]
    [InlineData("one..|two", "onetwo")]
    [InlineData("  |", "")]
    [InlineData("|one", "one")]
    public void TheWordBeforeTheCursorIsDeleted(string text, string expected)
    {
        TextField field = new(text.Replace("|", string.Empty, StringComparison.Ordinal));
        while (field.Cursor > text.IndexOf('|', StringComparison.Ordinal))
        {
            field.Move(right: false);
        }

        Assert.Equal(text[0] != '|', field.DeleteWordBefore());

        Assert.Equal(expected, field.Text);
    }

    /** <summary>Everything before the cursor is deleted, or the whole text when it is selected.</summary> */
    [Fact]
    public void TheTextBeforeTheCursorIsDeleted()
    {
        TextField field = new("one");
        field.Move(right: false);

        Assert.True(field.DeleteToStart());
        Assert.Equal(("e", 0), (field.Text, field.Cursor));
        Assert.False(field.DeleteToStart());
        field.SelectAll();
        Assert.True(field.DeleteToStart());
        Assert.Equal(string.Empty, field.Text);
    }

    /** <summary>Text before the cursor is replaced from a place on, and the text after the cursor stays.</summary> */
    [Theory]
    [InlineData(0, "xyz", "xyzcd", 3)]
    [InlineData(1, "long\tone", "along onecd", 9)]
    [InlineData(2, "x", "abxcd", 3)]
    public void TextBeforeTheCursorIsReplaced(int start, string text, string expected, int cursor)
    {
        TextField field = new("abcd");
        field.Move(right: false);
        field.Move(right: false);

        field.ReplaceBeforeCursor(start, text);

        Assert.Equal(expected, field.Text);
        Assert.Equal(cursor, field.Cursor);
        Assert.Throws<ArgumentOutOfRangeException>(() => field.ReplaceBeforeCursor(cursor + 1, text));
    }
}

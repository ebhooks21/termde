/**
* VimScrollingTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for Vim's scrolling commands and its motions to lines in view, in an editor of
* 10 rows: the top line and the cursor after them, as Vim leaves them in a window that high.
*/

using Termde.Core.Editors;
using Termde.Sdk.Text;

namespace Termde.Core.Tests.Vim;

/**
* <summary>
* Tests for the scrolling part of <see cref="Termde.Core.Vim.VimEngine"/>.
* </summary>
*/
public sealed class VimScrollingTests : IDisposable
{
    /** <summary>The workbench, with Vim mode on.</summary> */
    private readonly VimTestKit _kit = new();

    /** <inheritdoc/> */
    public void Dispose()
    {
        _kit.Dispose();
    }

    /**
    * <summary>
    * The commands scroll and move the cursor as Vim does. The expected places are Vim's own.
    * How far a jump out of view such as 20G scrolls is the editor's own, and not among them.
    * </summary>
    * <param name="lines">How many lines the text has.</param>
    * <param name="top">The top line, from 1.</param>
    * <param name="line">The cursor's line, from 1.</param>
    * <param name="scrollOff">The rows kept around the cursor.</param>
    * <param name="keys">The keys, as Vim writes them.</param>
    * <param name="newTop">The top line after.</param>
    * <param name="newLine">The cursor's line after.</param>
    */
    [Theory]
    [InlineData(50, 20, 25, 0, "H", 20, 20)]
    [InlineData(50, 1, 5, 0, "H", 1, 1)]
    [InlineData(50, 41, 45, 0, "H", 41, 41)]
    [InlineData(50, 20, 25, 0, "M", 20, 24)]
    [InlineData(50, 1, 5, 0, "M", 1, 5)]
    [InlineData(50, 41, 45, 0, "M", 41, 45)]
    [InlineData(5, 1, 3, 0, "M", 1, 3)]
    [InlineData(50, 20, 25, 0, "L", 20, 29)]
    [InlineData(50, 1, 5, 0, "L", 1, 10)]
    [InlineData(50, 41, 45, 0, "L", 41, 50)]
    [InlineData(5, 1, 3, 0, "L", 1, 5)]
    [InlineData(50, 20, 25, 0, "3H", 20, 22)]
    [InlineData(50, 1, 5, 0, "3H", 1, 3)]
    [InlineData(50, 41, 45, 0, "3H", 41, 43)]
    [InlineData(50, 20, 25, 0, "3L", 20, 27)]
    [InlineData(50, 1, 5, 0, "3L", 1, 8)]
    [InlineData(50, 41, 45, 0, "3L", 41, 48)]
    [InlineData(50, 20, 25, 0, "99H", 20, 29)]
    [InlineData(50, 1, 5, 0, "99H", 1, 10)]
    [InlineData(50, 41, 45, 0, "99H", 41, 50)]
    [InlineData(50, 20, 25, 0, "99L", 20, 20)]
    [InlineData(50, 1, 5, 0, "99L", 1, 1)]
    [InlineData(50, 41, 45, 0, "99L", 41, 41)]
    [InlineData(50, 20, 25, 0, "<C-d>", 25, 30)]
    [InlineData(50, 1, 1, 0, "<C-d>", 6, 6)]
    [InlineData(50, 41, 45, 0, "<C-d>", 41, 50)]
    [InlineData(5, 1, 3, 0, "<C-d>", 1, 5)]
    [InlineData(50, 20, 25, 0, "<C-u>", 15, 20)]
    [InlineData(50, 1, 1, 0, "<C-u>", 1, 1)]
    [InlineData(50, 41, 45, 0, "<C-u>", 36, 40)]
    [InlineData(50, 20, 25, 0, "<C-f>", 28, 28)]
    [InlineData(50, 1, 1, 0, "<C-f>", 9, 9)]
    [InlineData(50, 41, 45, 0, "<C-f>", 50, 50)]
    [InlineData(5, 1, 3, 0, "<C-f>", 5, 5)]
    [InlineData(50, 20, 25, 0, "<C-b>", 12, 21)]
    [InlineData(50, 1, 1, 0, "<C-b>", 1, 1)]
    [InlineData(50, 41, 45, 0, "<C-b>", 33, 42)]
    [InlineData(50, 20, 25, 0, "3<C-d>", 23, 28)]
    [InlineData(50, 1, 1, 0, "3<C-d>", 4, 4)]
    [InlineData(50, 41, 45, 0, "3<C-d>", 41, 48)]
    [InlineData(50, 20, 25, 0, "3<C-d><C-d>", 26, 31)]
    [InlineData(50, 1, 1, 0, "3<C-d><C-d>", 7, 7)]
    [InlineData(50, 41, 45, 0, "3<C-d><C-d>", 41, 50)]
    [InlineData(50, 20, 25, 0, "3<C-u>", 17, 22)]
    [InlineData(50, 1, 1, 0, "3<C-u>", 1, 1)]
    [InlineData(50, 41, 45, 0, "3<C-u>", 38, 42)]
    [InlineData(50, 20, 25, 0, "2<C-f>", 36, 36)]
    [InlineData(50, 1, 1, 0, "2<C-f>", 17, 17)]
    [InlineData(50, 41, 45, 0, "2<C-f>", 50, 50)]
    [InlineData(50, 20, 25, 0, "2<C-b>", 4, 13)]
    [InlineData(50, 1, 1, 0, "2<C-b>", 1, 1)]
    [InlineData(50, 41, 45, 0, "2<C-b>", 25, 34)]
    [InlineData(50, 20, 25, 0, "zt", 25, 25)]
    [InlineData(50, 1, 1, 0, "zt", 1, 1)]
    [InlineData(50, 41, 45, 0, "zt", 45, 45)]
    [InlineData(50, 20, 25, 0, "zz", 21, 25)]
    [InlineData(50, 1, 1, 0, "zz", 1, 1)]
    [InlineData(50, 41, 45, 0, "zz", 41, 45)]
    [InlineData(50, 20, 25, 0, "zb", 16, 25)]
    [InlineData(50, 1, 1, 0, "zb", 1, 1)]
    [InlineData(50, 41, 45, 0, "zb", 36, 45)]
    [InlineData(50, 20, 25, 0, "30zt", 30, 30)]
    [InlineData(50, 1, 1, 0, "30zt", 30, 30)]
    [InlineData(50, 41, 45, 0, "30zt", 30, 30)]
    [InlineData(50, 20, 25, 0, "30zz", 26, 30)]
    [InlineData(50, 1, 1, 0, "30zz", 26, 30)]
    [InlineData(50, 41, 45, 0, "30zz", 26, 30)]
    [InlineData(50, 20, 25, 0, "30zb", 21, 30)]
    [InlineData(50, 1, 1, 0, "30zb", 21, 30)]
    [InlineData(50, 41, 45, 0, "30zb", 21, 30)]
    [InlineData(50, 20, 25, 0, "1zz", 1, 1)]
    [InlineData(50, 1, 1, 0, "1zz", 1, 1)]
    [InlineData(50, 41, 45, 0, "1zz", 1, 1)]
    [InlineData(50, 20, 25, 0, "50zt", 50, 50)]
    [InlineData(50, 1, 1, 0, "50zt", 50, 50)]
    [InlineData(50, 41, 45, 0, "50zt", 50, 50)]
    [InlineData(50, 20, 25, 0, "G", 41, 50)]
    [InlineData(50, 1, 1, 0, "G", 41, 50)]
    [InlineData(50, 41, 45, 0, "G", 41, 50)]
    [InlineData(50, 20, 25, 0, "gg", 1, 1)]
    [InlineData(50, 1, 1, 0, "gg", 1, 1)]
    [InlineData(50, 41, 45, 0, "gg", 1, 1)]
    [InlineData(50, 20, 25, 2, "H", 20, 22)]
    [InlineData(50, 1, 5, 2, "H", 1, 1)]
    [InlineData(50, 41, 45, 2, "H", 41, 43)]
    [InlineData(50, 20, 25, 2, "L", 20, 27)]
    [InlineData(50, 1, 5, 2, "L", 1, 8)]
    [InlineData(50, 41, 45, 2, "L", 41, 50)]
    [InlineData(5, 1, 3, 2, "L", 1, 5)]
    [InlineData(50, 20, 25, 2, "<C-d>", 25, 30)]
    [InlineData(50, 1, 1, 2, "<C-d>", 6, 8)]
    [InlineData(50, 41, 45, 2, "<C-d>", 41, 50)]
    [InlineData(5, 1, 3, 2, "<C-d>", 1, 5)]
    [InlineData(50, 20, 25, 2, "<C-f>", 28, 30)]
    [InlineData(50, 1, 1, 2, "<C-f>", 9, 11)]
    [InlineData(50, 41, 45, 2, "<C-f>", 50, 50)]
    [InlineData(5, 1, 3, 2, "<C-f>", 5, 5)]
    [InlineData(50, 20, 25, 2, "<C-b>", 12, 19)]
    [InlineData(50, 1, 1, 2, "<C-b>", 1, 1)]
    [InlineData(50, 41, 45, 2, "<C-b>", 33, 40)]
    [InlineData(50, 20, 25, 2, "zt", 23, 25)]
    [InlineData(50, 1, 1, 2, "zt", 1, 1)]
    [InlineData(50, 41, 45, 2, "zt", 43, 45)]
    [InlineData(50, 20, 25, 2, "zb", 18, 25)]
    [InlineData(50, 1, 1, 2, "zb", 1, 1)]
    [InlineData(50, 41, 45, 2, "zb", 38, 45)]
    public void ScrollsAsVimDoes(int lines, int top, int line, int scrollOff, string keys, int newTop, int newLine)
    {
        Editor editor = Open(lines, top, line, scrollOff);

        _kit.Press(keys);

        Assert.Equal((newTop, newLine), (editor.TopLine + 1, editor.Text.GetPosition(editor.Selections.Primary.Active).Line + 1));
    }

    /**
    * <summary>
    * Ctrl-D and the others put the cursor on the line's first character that is not blank,
    * and zz leaves it in its column.
    * </summary>
    * <param name="keys">The keys, as Vim writes them.</param>
    * <param name="column">The cursor's column after, from 0.</param>
    */
    [Theory]
    [InlineData("<C-d>", 2)]
    [InlineData("<C-b>", 2)]
    [InlineData("H", 2)]
    [InlineData("zz", 6)]
    [InlineData("30zt", 6)]
    public void TheCursorsColumnIsVims(string keys, int column)
    {
        Editor editor = Open(50, 20, 25, 0);

        _kit.Press(keys);

        Assert.Equal(column, editor.Text.GetPosition(editor.Selections.Primary.Active).Column);
    }

    /**
    * <summary>
    * Scrolling in Visual mode extends the selection.
    * </summary>
    */
    [Fact]
    public void ScrollingExtendsAVisualSelection()
    {
        Editor editor = Open(50, 20, 25, 0);

        _kit.Press("V<C-d>d");

        Assert.Equal(44, editor.Text.LineCount);
    }

    /**
    * <summary>
    * An operator followed by a scrolling command is dropped, with nothing changed.
    * </summary>
    * <param name="keys">The keys, as Vim writes them.</param>
    */
    [Theory]
    [InlineData("d<C-d>")]
    [InlineData("d<C-f>")]
    [InlineData("dzz")]
    public void AnOperatorDoesNotTakeScrolling(string keys)
    {
        Editor editor = Open(50, 20, 25, 0);

        _kit.Press(keys);

        Assert.Equal((50, 19, "", "NORMAL"), (editor.Text.LineCount, editor.TopLine, _kit.Pending, _kit.ShownMode));
    }

    /**
    * <summary>
    * An operator takes the lines up to the view's edge, whatever scroll-off keeps the cursor
    * from. These are here and not in the compatibility suite because Vim without a screen,
    * as that is compared with, has no view to go by.
    * </summary>
    * <param name="keys">The keys, as Vim writes them.</param>
    * <param name="lines">How many lines are left.</param>
    */
    [Theory]
    [InlineData("dH", 44)]
    [InlineData("dL", 45)]
    public void AnOperatorTakesLinesUpToTheViewsEdge(string keys, int lines)
    {
        Editor editor = Open(50, 20, 25, 2);

        _kit.Press(keys);

        Assert.Equal(lines, editor.Text.LineCount);
    }

    /**
    * <summary>
    * With soft wrap, half a page is counted in rows, so a line of many does not jump by.
    * </summary>
    */
    [Fact]
    public void WrappedLinesScrollByRows()
    {
        _kit.Set(EditorSettings.SoftWrap, true);
        Editor editor = _kit.Open(string.Join('\n', Enumerable.Repeat(new string('x', 100), 20)));
        _kit.Loop.Run(() => editor.SetSize(60, 10));

        _kit.Press("<C-d>");

        Assert.Equal((2, 1), (editor.TopLine, editor.TopRow));
    }

    /**
    * <summary>
    * Opens an editor of 10 rows, scrolled.
    * </summary>
    * <param name="lines">How many lines it has, each indented by two blanks.</param>
    * <param name="top">The top line, from 1.</param>
    * <param name="line">The cursor's line, from 1.</param>
    * <param name="scrollOff">The rows kept around the cursor.</param>
    * <returns>The editor.</returns>
    */
    private Editor Open(int lines, int top, int line, int scrollOff)
    {
        _kit.Set(EditorSettings.ScrollOff, (long)scrollOff);
        Editor editor = _kit.Open(string.Join('\n', Enumerable.Range(1, lines).Select(number => $"  line {number}")));
        _kit.Loop.Run(() =>
        {
            editor.SetSize(60, 10);
            editor.SetSelections(SelectionSet.Caret(editor.Text.GetLineStart(line - 1) + 6));
            editor.ScrollTo(top - 1, 0, 0);
        });
        return editor;
    }
}

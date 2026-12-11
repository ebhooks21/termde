/**
* DetectedIndentationTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for finding how a file is indented: tabs or spaces by the lines that use
* each, the size of a level of spaces by the steps between lines, 2 preferred over 4 when
* steps of 2 are common, single spaces and blank lines ignored, and nothing for a text
* without indented lines.
*/

using Termde.Core.Files;
using Termde.Core.Text;

namespace Termde.Core.Tests.Files;

/**
* <summary>
* Tests for <see cref="DetectedIndentation"/>.
* </summary>
*/
public sealed class DetectedIndentationTests
{
    /**
    * <summary>
    * Each text's indentation is found as expected.
    * </summary>
    * <param name="text">The text, with "|" for line breaks to keep the cases short.</param>
    * <param name="style">The style expected: "tab", "space", or "" for none.</param>
    * <param name="size">The level size expected; 0 for none.</param>
    */
    [Theory]
    [InlineData("a {|\tb|\t{|\t\tc|\t}|}", "tab", 0)]
    [InlineData("a {|    b|    {|        c|    }|}", "space", 4)]
    [InlineData("a {|  b|  {|    c|  }|}", "space", 2)]
    [InlineData("a:|   b|   c:|      d", "space", 3)]
    [InlineData("a|        b|c|        d", "space", 8)]
    [InlineData("a|    b|c|    d|      e|    f", "space", 2)]
    [InlineData("/**| * a| * b| */|x {|\ty|}", "tab", 0)]
    [InlineData("a {|\tb|    c|}", "", 4)]
    public void FindsTheIndentation(string text, string style, int size)
    {
        DetectedIndentation? detected = DetectedIndentation.Detect(TextBuffer.FromText(text.Replace('|', '\n')).Current);

        Assert.NotNull(detected);
        IndentStyle? expectedStyle = style switch
        {
            "tab" => IndentStyle.Tab,
            "space" => IndentStyle.Space,
            _ => null,
        };
        Assert.Equal(expectedStyle, detected.Style);
        Assert.Equal(size == 0 ? null : size, detected.Size);
    }

    /**
    * <summary>
    * A text without indented lines, or with only single spaces and blank lines, tells
    * nothing.
    * </summary>
    * <param name="text">The text, with "|" for line breaks.</param>
    */
    [Theory]
    [InlineData("")]
    [InlineData("a|b|c")]
    [InlineData("/**| * a| */|x")]
    [InlineData("a|    |\t|b")]
    public void UnindentedTextTellsNothing(string text)
    {
        Assert.Null(DetectedIndentation.Detect(TextBuffer.FromText(text.Replace('|', '\n')).Current));
    }

    /**
    * <summary>
    * Only the first lines are read, so a large file is read quickly.
    * </summary>
    */
    [Fact]
    public void OnlyTheFirstLinesAreRead()
    {
        string text = string.Concat(Enumerable.Repeat("a\n", DetectedIndentation.LinesRead)) + "\tb\n";

        Assert.Null(DetectedIndentation.Detect(TextBuffer.FromText(text).Current));
    }
}

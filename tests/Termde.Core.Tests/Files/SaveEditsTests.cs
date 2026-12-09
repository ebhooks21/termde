/**
* SaveEditsTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the edits a save makes: trailing spaces and tabs removed, a final line
* break added, both together, and nothing when there is nothing to do.
*/

using Termde.Core.Files;
using Termde.Core.Text;

namespace Termde.Core.Tests.Files;

/**
* <summary>
* Tests for <see cref="SaveEdits"/>.
* </summary>
*/
public sealed class SaveEditsTests
{
    /**
    * <summary>
    * Each edit gives the text expected.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="trim">Whether to trim trailing whitespace.</param>
    * <param name="finalNewline">Whether to add a final line break.</param>
    * <param name="expected">The text after the edits.</param>
    */
    [Theory]
    [InlineData("a  \nb\t\n \t\nc ", true, false, "a\nb\n\nc")]
    [InlineData(" a b", true, false, " a b")]
    [InlineData("abc", false, true, "abc\n")]
    [InlineData("abc\n", false, true, "abc\n")]
    [InlineData("", true, true, "")]
    [InlineData("abc  ", true, true, "abc\n")]
    [InlineData("a \n", true, true, "a\n")]
    public void SavesCleanUpText(string text, bool trim, bool finalNewline, string expected)
    {
        TextBuffer buffer = TextBuffer.FromText(text);

        buffer.Edit(SaveEdits.Get(buffer.Current, trim, finalNewline));

        Assert.Equal(expected, buffer.Current.GetText());
    }

    /**
    * <summary>
    * Clean text needs no edits, so saving it changes nothing.
    * </summary>
    */
    [Fact]
    public void CleanTextNeedsNoEdits()
    {
        Assert.Empty(SaveEdits.Get(TextBuffer.FromText("a\nb\n").Current, trimTrailingWhitespace: true, insertFinalNewline: true));
    }
}

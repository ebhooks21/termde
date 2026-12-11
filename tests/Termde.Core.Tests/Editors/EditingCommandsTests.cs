/**
* EditingCommandsTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for how Go to Line reads its answer: a line, a line and a column after a
* colon or a comma, spaces around them, an empty answer, and what is wrong with the others.
*/

using Termde.Core.Editors;

namespace Termde.Core.Tests.Editors;

/**
* <summary>
* Tests for <see cref="EditingCommands"/>.
* </summary>
*/
public sealed class EditingCommandsTests
{
    /** <summary>What a wrong line says.</summary> */
    private const string NotALine = "Type a line number, such as 42, or a line and column, such as 42:8.";

    /** <summary>What a wrong column says.</summary> */
    private const string NotAColumn = "Type a column number after the colon, such as 42:8.";

    /**
    * <summary>
    * Answers in a text of 30 lines read as a place, nothing, or a problem.
    * </summary>
    * <param name="text">The answer.</param>
    * <param name="line">The line read, if any.</param>
    * <param name="column">The column read, if any.</param>
    * <param name="problem">What is wrong, if anything.</param>
    */
    [Theory]
    [InlineData("", null, null, null)]
    [InlineData("  ", null, null, null)]
    [InlineData("12", 12, null, null)]
    [InlineData(" 12 : 5 ", 12, 5, null)]
    [InlineData("12,5", 12, 5, null)]
    [InlineData("30", 30, null, null)]
    [InlineData("31", null, null, "There are only 30 lines.")]
    [InlineData("0", null, null, NotALine)]
    [InlineData("-3", null, null, NotALine)]
    [InlineData("abc", null, null, NotALine)]
    [InlineData(":5", null, null, NotALine)]
    [InlineData("3:", null, null, NotAColumn)]
    [InlineData("3:0", null, null, NotAColumn)]
    [InlineData("3:x", null, null, NotAColumn)]
    [InlineData("99999999999", null, null, NotALine)]
    public void AnswersAreRead(string text, int? line, int? column, string? problem)
    {
        Assert.Equal(problem, EditingCommands.ParseLocation(text, 30, out int? readLine, out int? readColumn));
        Assert.Equal((line, column), (readLine, readColumn));
    }

    /**
    * <summary>
    * A one-line text says so in the singular.
    * </summary>
    */
    [Fact]
    public void OneLineIsSingular()
    {
        Assert.Equal("There is only 1 line.", EditingCommands.ParseLocation("2", 1, out _, out _));
    }
}

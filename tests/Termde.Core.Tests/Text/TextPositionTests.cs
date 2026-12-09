/**
* TextPositionTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the SDK's text values: how positions compare, and the text and names
* of line endings.
*/

using Termde.Sdk.Text;

namespace Termde.Core.Tests.Text;

/**
* <summary>
* Tests for <see cref="TextPosition"/>, <see cref="TextRange"/>, and <see cref="LineEndingExtensions"/>.
* </summary>
*/
public sealed class TextPositionTests
{
    /**
    * <summary>
    * Positions compare by line, then by column.
    * </summary>
    */
    [Fact]
    public void PositionsCompareByLineThenColumn()
    {
        TextPosition[] positions = [new(2, 0), new(0, 5), new(1, 9), new(0, 0), new(1, 2)];

        Assert.Equal([new(0, 0), new(0, 5), new(1, 2), new(1, 9), new(2, 0)], positions.Order());
        Assert.True(new TextPosition(0, 9) < new TextPosition(1, 0));
        Assert.True(new TextPosition(1, 1) >= new TextPosition(1, 1));
        Assert.True(new TextPosition(1, 2) > new TextPosition(1, 1));
        Assert.True(new TextPosition(1, 1) <= new TextPosition(1, 2));
        Assert.Equal("3:4", new TextPosition(3, 4).ToString());
    }

    /**
    * <summary>
    * A range is empty when it starts where it ends.
    * </summary>
    */
    [Fact]
    public void ARangeIsEmptyWhenItStartsWhereItEnds()
    {
        Assert.True(new TextRange(new(1, 2), new(1, 2)).IsEmpty);
        Assert.False(new TextRange(new(1, 2), new(1, 3)).IsEmpty);
        Assert.Equal("1:2-1:3", new TextRange(new(1, 2), new(1, 3)).ToString());
    }

    /**
    * <summary>
    * Line endings have their characters and the names the status bar shows.
    * </summary>
    * <param name="lineEnding">The line ending.</param>
    * <param name="text">Its characters.</param>
    * <param name="name">Its name.</param>
    */
    [Theory]
    [InlineData(LineEnding.Lf, "\n", "LF")]
    [InlineData(LineEnding.CrLf, "\r\n", "CRLF")]
    [InlineData(LineEnding.Cr, "\r", "CR")]
    public void LineEndingsHaveTextAndNames(LineEnding lineEnding, string text, string name)
    {
        Assert.Equal(text, lineEnding.ToText());
        Assert.Equal(name, lineEnding.ToDisplayName());
    }
}

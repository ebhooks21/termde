/**
* PlaceholderScreenTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for PlaceholderScreen: the centered text shown until the real layout exists.
*/

using Termde.Tui.Terminal;

namespace Termde.Tui.Tests;

/**
* <summary>
* Tests for <see cref="PlaceholderScreen"/>.
* </summary>
*/
public sealed class PlaceholderScreenTests
{
    /**
    * <summary>
    * The screen is cleared and every line is centered horizontally and vertically.
    * </summary>
    */
    [Fact]
    public void LinesAreCentered()
    {
        string screen = PlaceholderScreen.Render(new TerminalSize(80, 24));

        Assert.StartsWith(TerminalSequences.ClearScreen, screen, StringComparison.Ordinal);
        int top = (24 - PlaceholderScreen.Lines.Count) / 2;
        for (int index = 0; index < PlaceholderScreen.Lines.Count; index++)
        {
            string line = PlaceholderScreen.Lines[index];
            string expected = TerminalSequences.MoveTo(top + index, (80 - line.Length) / 2) + line;
            Assert.Contains(expected, screen, StringComparison.Ordinal);
        }
    }

    /**
    * <summary>
    * In a narrow terminal, lines are cut at the right edge instead of wrapping.
    * </summary>
    */
    [Fact]
    public void LongLinesAreCutToTheWidth()
    {
        string screen = PlaceholderScreen.Render(new TerminalSize(10, 24));

        string cut = PlaceholderScreen.Lines[1][..10];
        Assert.Contains(TerminalSequences.MoveTo((24 - PlaceholderScreen.Lines.Count) / 2 + 1, 0) + cut + "\e", screen, StringComparison.Ordinal);
        Assert.DoesNotContain(PlaceholderScreen.Lines[1], screen, StringComparison.Ordinal);
    }

    /**
    * <summary>
    * In a short terminal, only the lines that fit are drawn, starting at the top.
    * </summary>
    */
    [Fact]
    public void OnlyTheLinesThatFitAreDrawn()
    {
        string screen = PlaceholderScreen.Render(new TerminalSize(80, 1));

        Assert.Contains(PlaceholderScreen.Lines[0], screen, StringComparison.Ordinal);
        Assert.DoesNotContain(PlaceholderScreen.Lines[1], screen, StringComparison.Ordinal);
    }

    /**
    * <summary>
    * A terminal without cells (reported while a window is being created) gets only a clear.
    * </summary>
    */
    [Fact]
    public void EmptyTerminalIsOnlyCleared()
    {
        Assert.Equal(TerminalSequences.ClearScreen, PlaceholderScreen.Render(new TerminalSize(0, 0)));
    }
}

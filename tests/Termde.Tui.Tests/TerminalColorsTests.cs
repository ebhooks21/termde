/**
* TerminalColorsTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests which colors a terminal is taken to have, from what Spectre.Console finds and
* the terminal's name.
*/

using Spectre.Console;
using Termde.Tui.Rendering;

namespace Termde.Tui.Tests;

/**
* <summary>
* Tests for <see cref="TerminalColors"/>.
* </summary>
*/
public sealed class TerminalColorsTests
{
    /**
    * <summary>
    * The terminal's name corrects Spectre.Console's guess of 256 colors; exact colors, which
    * the terminal says it has, and none, which the user asks for, stay (finding 0051).
    * </summary>
    * <param name="detected">What Spectre.Console found.</param>
    * <param name="term">The terminal's name.</param>
    * <param name="expected">The colors it is taken to have.</param>
    */
    [Theory]
    [InlineData(ColorSystem.EightBit, "xterm-256color", ColorSystem.EightBit)]
    [InlineData(ColorSystem.EightBit, "xterm", ColorSystem.EightBit)]
    [InlineData(ColorSystem.EightBit, null, ColorSystem.EightBit)]
    [InlineData(ColorSystem.EightBit, "linux", ColorSystem.Standard)]
    [InlineData(ColorSystem.EightBit, "xterm-16color", ColorSystem.Standard)]
    [InlineData(ColorSystem.EightBit, "vt100", ColorSystem.Standard)]
    [InlineData(ColorSystem.EightBit, "xterm-direct", ColorSystem.TrueColor)]
    [InlineData(ColorSystem.EightBit, "alacritty", ColorSystem.TrueColor)]
    [InlineData(ColorSystem.TrueColor, "linux", ColorSystem.TrueColor)]
    [InlineData(ColorSystem.TrueColor, "dumb", ColorSystem.NoColors)]
    [InlineData(ColorSystem.EightBit, "xterm-mono", ColorSystem.NoColors)]
    [InlineData(ColorSystem.NoColors, "alacritty", ColorSystem.NoColors)]
    public void TheTerminalsNameCorrectsTheGuess(ColorSystem detected, string? term, ColorSystem expected)
    {
        ColorSystem colors = TerminalColors.Choose(detected, term);

        Assert.Equal(expected, colors);
        Assert.Equal(expected != ColorSystem.NoColors, new TerminalColors(colors).ShowsColors);
    }
}

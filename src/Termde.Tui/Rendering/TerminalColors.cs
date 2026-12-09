/**
* TerminalColors.cs
* Author: Eric Hooks, 2026
* Purpose: The colors the terminal supports (none, 16, 256, or truecolor), detected once at
* startup from the environment, so frames use the best colors the terminal can show.
*/

using Spectre.Console;

namespace Termde.Tui.Rendering;

/**
* <summary>
* The terminal's color support.
* </summary>
* <param name="System">The colors it can show; Spectre.Tui turns richer colors into the nearest of these.</param>
*/
public sealed record TerminalColors(ColorSystem System)
{
    /**
    * <summary>
    * Detects the color support the way Spectre.Console does: from <c>COLORTERM</c>,
    * <c>TERM</c>, <c>NO_COLOR</c>, and the platform. It only reads the environment; nothing
    * is written to the terminal.
    * </summary>
    * <returns>The color support.</returns>
    */
    public static TerminalColors Detect()
    {
        return new TerminalColors(AnsiCapabilities.Create(Console.Out).ColorSystem);
    }
}

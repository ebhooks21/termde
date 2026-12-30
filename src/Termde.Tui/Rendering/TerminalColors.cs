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
    /** <summary>Whether it shows colors at all: false when <c>NO_COLOR</c> is set, or for a terminal that has none.</summary> */
    public bool ShowsColors => System != ColorSystem.NoColors;

    /** <summary>The terminals with 16 colors, by <c>TERM</c>: the Linux and BSD consoles, and those of old.</summary> */
    private static readonly string[] SixteenColorTerminals = ["linux", "cons25", "ansi", "xterm-color", "rxvt", "Eterm", "cygwin", "vt52", "vt100", "vt102", "vt220", "vt320", "vt420"];

    /** <summary>The terminals with exact colors whose <c>TERM</c> says who they are, for a remote shell, which <c>COLORTERM</c> seldom reaches.</summary> */
    private static readonly string[] ExactColorTerminals = ["xterm-kitty", "xterm-ghostty", "alacritty", "foot", "wezterm"];

    /**
    * <summary>
    * Detects the color support from <c>COLORTERM</c>, <c>NO_COLOR</c>, and the platform, as
    * Spectre.Console does, and from <c>TERM</c>, which it leaves out: it takes every terminal
    * for one with at least 256 colors. It only reads the environment; nothing is written to
    * the terminal.
    * </summary>
    * <returns>The color support.</returns>
    */
    public static TerminalColors Detect()
    {
        return new TerminalColors(Choose(AnsiCapabilities.Create(Console.Out).ColorSystem, Environment.GetEnvironmentVariable("TERM")));
    }

    /**
    * <summary>
    * What <c>TERM</c> says of the colors Spectre.Console found, where that is its guess of
    * 256: 16 or exact colors for the terminals known to have them, and the guess for others.
    * </summary>
    * <param name="detected">What Spectre.Console found.</param>
    * <param name="term">The value of <c>TERM</c>; null when it is not set.</param>
    * <returns>The colors.</returns>
    */
    internal static ColorSystem Choose(ColorSystem detected, string? term)
    {
        if (term is "dumb" || (term?.EndsWith("-mono", StringComparison.Ordinal) ?? false))
        {
            return ColorSystem.NoColors;
        }

        if (detected != ColorSystem.EightBit || term is null)
        {
            return detected;
        }

        return term.EndsWith("-direct", StringComparison.Ordinal) || ExactColorTerminals.Contains(term, StringComparer.Ordinal) ? ColorSystem.TrueColor
            : term.EndsWith("-16color", StringComparison.Ordinal) || SixteenColorTerminals.Contains(term, StringComparer.Ordinal) ? ColorSystem.Standard
            : detected;
    }
}

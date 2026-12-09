/**
* TerminalSequences.cs
* Author: Eric Hooks, 2026
* Purpose: The escape sequences termde writes to switch the terminal into its full-screen
* state and back, and to clear and position the screen.
*/

using System.Globalization;

namespace Termde.Tui.Terminal;

/**
* <summary>
* Escape sequences understood by xterm-compatible terminals (every terminal termde supports,
* including Windows Terminal).
* </summary>
*/
public static class TerminalSequences
{
    /** <summary>Switches to the alternate screen, saving the shell's screen and cursor.</summary> */
    public const string EnterAlternateScreen = "\e[?1049h";

    /** <summary>Returns to the shell's screen and cursor position.</summary> */
    public const string LeaveAlternateScreen = "\e[?1049l";

    /** <summary>Hides the cursor.</summary> */
    public const string HideCursor = "\e[?25l";

    /** <summary>Shows the cursor.</summary> */
    public const string ShowCursor = "\e[?25h";

    /** <summary>Resets colors and text attributes to the terminal's defaults.</summary> */
    public const string ResetAttributes = "\e[0m";

    /** <summary>Clears the whole screen and moves the cursor to the top left.</summary> */
    public const string ClearScreen = "\e[2J\e[H";

    /**
    * <summary>
    * Written when termde takes over the terminal: the alternate screen, so the shell's
    * screen comes back unchanged on exit, and a hidden cursor while frames are drawn.
    * </summary>
    */
    public const string Enter = EnterAlternateScreen + HideCursor;

    /**
    * <summary>
    * Written when termde gives the terminal back: default attributes (in case a frame was
    * cut off mid-color), the cursor shown, and the shell's screen restored.
    * </summary>
    */
    public const string Leave = ResetAttributes + ShowCursor + LeaveAlternateScreen;

    /**
    * <summary>
    * Moves the cursor to a cell.
    * </summary>
    * <param name="row">Zero-based row.</param>
    * <param name="column">Zero-based column.</param>
    * <returns>The escape sequence (the terminal counts from 1).</returns>
    */
    public static string MoveTo(int row, int column)
    {
        return string.Create(CultureInfo.InvariantCulture, $"\e[{row + 1};{column + 1}H");
    }
}

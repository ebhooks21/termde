/**
* TerminalSequences.cs
* Author: Eric Hooks, 2026
* Purpose: The escape sequences termde writes to switch the terminal into its full-screen
* state and back, to turn the input reports on and off, to query and use the kitty keyboard
* protocol, to clear and position the screen, and to put text on the terminal's clipboard.
*/

using System.Globalization;
using System.Text;
using Termde.Sdk.Themes;
using Termde.Sdk.Views;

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

    /** <summary>Gives the cursor the shape and blinking the terminal's settings give it (DECSCUSR 0).</summary> */
    public const string ResetCursorStyle = "\e[0 q";

    /** <summary>Resets colors and text attributes to the terminal's defaults.</summary> */
    public const string ResetAttributes = "\e[0m";

    /** <summary>Clears the whole screen and moves the cursor to the top left.</summary> */
    public const string ClearScreen = "\e[2J\e[H";

    /** <summary>Turns on bracketed paste (pasted text arrives between markers) and focus reports.</summary> */
    public const string EnableInputReports = "\e[?2004h\e[?1004h";

    /** <summary>Turns off focus reports and bracketed paste.</summary> */
    public const string DisableInputReports = "\e[?1004l\e[?2004l";

    /** <summary>Turns on mouse reports: presses and releases, drags with a button held, in the SGR encoding.</summary> */
    public const string EnableMouse = "\e[?1000h\e[?1002h\e[?1006h";

    /** <summary>Turns off mouse reports.</summary> */
    public const string DisableMouse = "\e[?1006l\e[?1002l\e[?1000l";

    /**
    * <summary>
    * Asks for the kitty keyboard protocol flags, then for the primary device attributes.
    * Every terminal answers the second; a terminal that supports the protocol answers the
    * first before it.
    * </summary>
    */
    public const string QueryKeyboardProtocol = "\e[?u\e[c";

    /**
    * <summary>
    * Pushes the kitty keyboard protocol's "disambiguate escape codes" flag on the
    * terminal's stack for this screen: Escape, Alt chords, and chords the legacy encoding
    * merges (ctrl+i and tab, ctrl+shift+s and ctrl+s) arrive as distinct CSI u sequences.
    * </summary>
    */
    public const string PushKeyboardProtocol = "\e[>1u";

    /** <summary>Sets the flags of the protocol entry pushed before, after a resume, without pushing another.</summary> */
    public const string SetKeyboardProtocol = "\e[=1;1u";

    /** <summary>Pops the entry pushed by <see cref="PushKeyboardProtocol"/>, returning to the terminal's previous keyboard mode.</summary> */
    public const string PopKeyboardProtocol = "\e[<u";

    /**
    * <summary>
    * Written when termde takes over the terminal: the alternate screen, so the shell's
    * screen comes back unchanged on exit, a hidden cursor while frames are drawn, and the
    * bracketed paste and focus reports.
    * </summary>
    */
    public const string Enter = EnterAlternateScreen + HideCursor + EnableInputReports;

    /**
    * <summary>
    * Written when termde gives the terminal back: mouse and input reports off (mouse off
    * even if it was never on, so a restore after a crash cannot miss it), default
    * attributes (in case a frame was cut off mid-color), the cursor shown in the terminal's
    * own shape, and the shell's screen restored.
    * </summary>
    */
    public const string Leave = DisableMouse + DisableInputReports + ResetAttributes + ResetCursorStyle + ShowCursor + LeaveAlternateScreen;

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

    /**
    * <summary>
    * Gives the cursor a shape (DECSCUSR): 1 and 2 a blinking and a steady block, 3 and 4 an
    * underline, 5 and 6 a bar, which xterm, WezTerm, kitty, and most terminals since support.
    * </summary>
    * <param name="shape">The shape.</param>
    * <param name="blinking">Whether it blinks.</param>
    * <returns>The sequence.</returns>
    */
    public static string CursorStyle(CursorShape shape, bool blinking)
    {
        int style = shape switch
        {
            CursorShape.Block => 1,
            CursorShape.Underline => 3,
            _ => 5,
        };
        return string.Create(CultureInfo.InvariantCulture, $"\e[{(blinking ? style : style + 1)} q");
    }

    /**
    * <summary>
    * Colors underlines (SGR 58), with the numbers set apart by colons, as the standard writes
    * them: terminals that do not know it leave out the whole of it.
    * </summary>
    * <param name="color">The color.</param>
    * <returns>The sequence; empty for the default color, the text's.</returns>
    */
    public static string UnderlineColor(ThemeColor color)
    {
        return color.Kind switch
        {
            ThemeColorKind.Indexed => string.Create(CultureInfo.InvariantCulture, $"\e[58:5:{color.Value}m"),
            ThemeColorKind.Rgb => string.Create(CultureInfo.InvariantCulture, $"\e[58:2::{color.R}:{color.G}:{color.B}m"),
            _ => string.Empty,
        };
    }

    /**
    * <summary>
    * Puts text on the clipboard of the machine the terminal runs on (OSC 52, for the
    * clipboard "c"), as UTF-8 in base64, ended by ST. Terminals without OSC 52 ignore it, and
    * tmux passes it on with its set-clipboard option on.
    * </summary>
    * <param name="text">The text.</param>
    * <returns>The sequence.</returns>
    */
    public static string SetClipboard(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return $"\e]52;c;{Convert.ToBase64String(Encoding.UTF8.GetBytes(text))}\e\\";
    }
}

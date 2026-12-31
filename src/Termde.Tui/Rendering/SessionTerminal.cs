/**
* SessionTerminal.cs
* Author: Eric Hooks, 2026
* Purpose: The Spectre.Tui terminal termde draws on: Spectre.Tui's ANSI output, written
* through the TerminalSession (so nothing is drawn after the terminal is given back), at the
* terminal device's size, in the colors the terminal supports. It shows the text cursor
* only after moving it, hides it while a frame is drawn, and sets its shape
* (findings/0029). It also writes the colors of underlines, which Spectre.Tui does not know
* (findings/0070).
*/

using System.Collections.Immutable;
using System.Text.RegularExpressions;
using Spectre.Console;
using Spectre.Tui;
using Spectre.Tui.Ansi;
using Termde.Sdk.Themes;
using Termde.Sdk.Views;
using Termde.Tui.Terminal;

namespace Termde.Tui.Rendering;

/**
* <summary>
* A Spectre.Tui <see cref="AnsiTerminal"/> over the session. Entering and leaving the
* full-screen state belong to <see cref="TerminalSession"/>, so its mode writes nothing when
* attached or detached.
* </summary>
*/
internal sealed partial class SessionTerminal : AnsiTerminal
{
    /** <summary>Where the frames go.</summary> */
    private readonly TerminalSession _session;

    /** <summary>Gives the size.</summary> */
    private readonly ITerminalDevice _device;

    /** <summary>Whether the frame being drawn ends with the cursor shown.</summary> */
    private bool _cursorShown;

    /** <summary>Whether the cursor may be on screen: the last frame written showed it.</summary> */
    private bool _cursorVisible;

    /** <summary>The cursor's shape and blinking that frames ask for; null for the terminal's own.</summary> */
    private (CursorShape Shape, bool Blinking)? _cursorStyle;

    /** <summary>The shape and blinking last written to the terminal; null when the terminal has its own.</summary> */
    private (CursorShape Shape, bool Blinking)? _writtenCursorStyle;

    /** <summary>The underline colors by the numbers the frames' attributes stand for.</summary> */
    private ImmutableArray<ThemeColor> _underlineColors = [];

    /**
    * <summary>
    * Creates the terminal.
    * </summary>
    * <param name="session">Where the frames go.</param>
    * <param name="device">Gives the size.</param>
    * <param name="colors">The colors the terminal supports.</param>
    */
    public SessionTerminal(TerminalSession session, ITerminalDevice device, ColorSystem colors)
        : base(new AnsiCapabilities { Ansi = true, ColorSystem = colors, AlternateBuffer = true }, new SessionMode())
    {
        _session = session;
        _device = device;
        ColorSystem = colors;
    }

    /**
    * <summary>
    * Gets the terminal size in cells.
    * </summary>
    * <returns>The size; zero in a dimension the terminal reports as zero.</returns>
    * <exception cref="IOException">The size cannot be read.</exception>
    */
    public override Size GetSize()
    {
        TerminalSize size = _device.Size;
        return new Size(Math.Max(0, size.Width), Math.Max(0, size.Height));
    }

    /**
    * <summary>
    * Sets the shape and blinking the cursor has from the next frame on.
    * </summary>
    * <param name="shape">The shape.</param>
    * <param name="blinking">Whether it blinks.</param>
    */
    public void SetCursorStyle(CursorShape shape, bool blinking)
    {
        _cursorStyle = (shape, blinking);
    }

    /**
    * <summary>
    * Sets the colors that the numbers in the next frames' attributes stand for
    * (<see cref="TuiTheme.UnderlineColors"/>).
    * </summary>
    * <param name="colors">The colors.</param>
    * <returns>True when they changed: what was drawn with the old ones must be drawn again.</returns>
    */
    public bool SetUnderlineColors(ImmutableArray<ThemeColor> colors)
    {
        bool changed = !_underlineColors.AsSpan().SequenceEqual(colors.AsSpan());
        _underlineColors = colors;
        return changed;
    }

    /**
    * <summary>
    * Forgets the cursor shape written, after the terminal was given back and taken again,
    * which resets it, so the next frame writes it again.
    * </summary>
    */
    public void ForgetCursorStyle()
    {
        _writtenCursorStyle = null;
    }

    /**
    * <summary>
    * Shows the cursor at a cell. Spectre.Tui shows it before moving it, so it would flash
    * where the frame's last cell was drawn: this moves it first.
    * </summary>
    * <param name="position">The cell; null to show it where it is.</param>
    */
    public override void ShowCursor(Position? position)
    {
        if (position is { } cell)
        {
            MoveTo(cell.X, cell.Y);
        }

        base.ShowCursor(null);
        _cursorShown = true;
    }

    /**
    * <summary>
    * Hides the cursor.
    * </summary>
    */
    public override void HideCursor()
    {
        base.HideCursor();
        _cursorShown = false;
    }

    /**
    * <summary>
    * Writes a frame's output through the session in one write: first the cursor's shape when
    * it changed, and when the last frame showed the cursor, a sequence that hides it, so it
    * does not jump from cell to cell as the frame is drawn.
    * </summary>
    * <param name="buffer">Text and escape sequences.</param>
    * <exception cref="IOException">The terminal is gone.</exception>
    */
    protected override void Flush(string buffer)
    {
        // The base constructor flushes before this class's fields are set, with nothing to write
        if (buffer.Length == 0)
        {
            return;
        }

        string prefix = _cursorVisible ? TerminalSequences.HideCursor : string.Empty;
        if (_cursorStyle is { } style && style != _writtenCursorStyle)
        {
            prefix += TerminalSequences.CursorStyle(style.Shape, style.Blinking);
            _writtenCursorStyle = style;
        }

        _session.Write(prefix + (_underlineColors.Length > 0 ? Attributes().Replace(buffer, ColorUnderline) : buffer));
        _cursorVisible = _cursorShown;
    }

    /**
    * <summary>
    * Writes the underline's color in place of the attributes that stand for it, which must
    * not reach the terminal: text would blink, or be hidden. Only terminals with exact colors
    * are sent it, since some older ones take its numbers for other attributes; the others
    * draw the underline in the text's color.
    * </summary>
    * <param name="written">A sequence that sets attributes.</param>
    * <returns>What to write.</returns>
    */
    private string ColorUnderline(Match written)
    {
        (string kept, int number) = TuiTheme.SplitUnderlineColor(written.Groups[1].Value);
        if (number == 0)
        {
            return written.Value;
        }

        string color = ColorSystem == ColorSystem.TrueColor && number <= _underlineColors.Length ? TerminalSequences.UnderlineColor(_underlineColors[number - 1]) : string.Empty;
        return $"\e[{kept}m{color}";
    }

    /** <summary>Finds the sequences that set attributes, all of one digit, unlike those that set colors.</summary> */
    [GeneratedRegex(@"\e\[([1-9](?:;[1-9])*)m", RegexOptions.CultureInvariant)]
    private static partial Regex Attributes();

    /**
    * <summary>
    * Full-screen drawing without the full-screen switch: the session has already entered the
    * alternate screen and will leave it.
    * </summary>
    */
    private sealed class SessionMode : ITerminalMode
    {
        /** <inheritdoc/> */
        public Size GetSize(int terminalWidth, int terminalHeight)
        {
            return new Size(terminalWidth, terminalHeight);
        }

        /** <inheritdoc/> */
        public void OnAttach(AnsiWriter writer)
        {
        }

        /** <inheritdoc/> */
        public void OnDetach(AnsiWriter writer)
        {
        }

        /** <inheritdoc/> */
        public void Clear(AnsiWriter writer)
        {
            writer.EraseInDisplay(2);
        }

        /** <inheritdoc/> */
        public void MoveTo(int x, int y, AnsiWriter writer)
        {
            writer.CursorPosition(y + 1, x + 1);
        }
    }
}

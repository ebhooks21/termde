/**
* SessionTerminal.cs
* Author: Eric Hooks, 2026
* Purpose: The Spectre.Tui terminal termde draws on: Spectre.Tui's ANSI output, written
* through the TerminalSession (so nothing is drawn after the terminal is given back), at the
* terminal device's size, in the colors the terminal supports.
*/

using Spectre.Console;
using Spectre.Tui;
using Spectre.Tui.Ansi;
using Termde.Tui.Terminal;

namespace Termde.Tui.Rendering;

/**
* <summary>
* A Spectre.Tui <see cref="AnsiTerminal"/> over the session. Entering and leaving the
* full-screen state belong to <see cref="TerminalSession"/>, so its mode writes nothing when
* attached or detached.
* </summary>
*/
internal sealed class SessionTerminal : AnsiTerminal
{
    /** <summary>Where the frames go.</summary> */
    private readonly TerminalSession _session;

    /** <summary>Gives the size.</summary> */
    private readonly ITerminalDevice _device;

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
    * Writes a frame's output through the session.
    * </summary>
    * <param name="buffer">Text and escape sequences.</param>
    * <exception cref="IOException">The terminal is gone.</exception>
    */
    protected override void Flush(string buffer)
    {
        // The base constructor flushes before this class's fields are set, with nothing to write
        if (buffer.Length > 0)
        {
            _session.Write(buffer);
        }
    }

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

/**
* SpikeTerminal.cs
* Author: Eric Hooks, 2026
* Purpose: Spectre.Tui terminal implementations for the spike: one that writes to standard
* output and counts the bytes written (for the benchmark), and a terminal mode that adds mouse
* reporting, bracketed paste, focus reporting, and optionally the kitty keyboard protocol to
* Spectre.Tui's full-screen mode.
*/

using System.Diagnostics;
using System.Text;
using Spectre.Console;
using Spectre.Tui;
using Spectre.Tui.Ansi;

namespace SpectreTuiSpike.Terminal;

/**
* <summary>
* A Spectre.Tui terminal that writes straight to standard output and counts the bytes it
* sends, so the benchmark can report how much output each frame costs.
* </summary>
*/
internal sealed class SpikeTerminal : AnsiTerminal
{
    /**
    * <summary>
    * Creates the terminal.
    * </summary>
    * <param name="mode">The terminal mode (full screen with input reporting).</param>
    */
    public SpikeTerminal(ITerminalMode mode)
        : base(AnsiCapabilities.Create(Console.Out), mode)
    {
    }

    /**
    * <summary>
    * Total bytes written to the terminal so far.
    * </summary>
    */
    public long BytesWritten { get; private set; }

    /**
    * <summary>
    * Total time spent writing to the terminal so far. This depends on how fast the terminal
    * reads its input, so the benchmark subtracts it to get Spectre.Tui's own rendering time.
    * </summary>
    */
    public TimeSpan WriteTime { get; private set; }

    /**
    * <summary>
    * Gets the terminal size in cells.
    * </summary>
    * <returns>The size.</returns>
    */
    public override Size GetSize()
    {
        return Mode.GetSize(Console.WindowWidth, Console.WindowHeight);
    }

    /**
    * <summary>
    * Writes buffered output to the terminal.
    * </summary>
    * <param name="buffer">The text to write, including escape sequences.</param>
    */
    protected override void Flush(string buffer)
    {
        if (buffer.Length == 0)
        {
            return;
        }

        byte[] bytes = Encoding.UTF8.GetBytes(buffer);
        BytesWritten += bytes.Length;
        long start = Stopwatch.GetTimestamp();

        if (OperatingSystem.IsWindows())
        {
            Console.Out.Write(buffer);
            Console.Out.Flush();
        }
        else
        {
            // Loop because a terminal write may accept only part of the buffer
            int offset = 0;
            while (offset < bytes.Length)
            {
                nint written = UnixNative.Write(UnixNative.StdoutFd, bytes[offset..], (nuint)(bytes.Length - offset));
                if (written <= 0)
                {
                    break;
                }

                offset += (int)written;
            }
        }

        WriteTime += Stopwatch.GetElapsedTime(start);
    }
}

/**
* <summary>
* Spectre.Tui's full-screen mode plus the terminal reporting modes an IDE needs: mouse
* button and drag events in SGR encoding, bracketed paste, focus changes, and (optionally)
* the kitty keyboard protocol. It also asks the terminal to identify itself.
* </summary>
*/
internal sealed class SpikeTerminalMode : ITerminalMode
{
    /**
    * <summary>
    * Turns on: mouse buttons (1000), drag (1002), SGR encoding (1006), focus reports (1004),
    * and bracketed paste (2004). Then asks for the terminal name (XTVERSION) and whether the
    * kitty keyboard protocol is supported.
    * </summary>
    */
    private const string EnableReporting = "\e[?1000h\e[?1002h\e[?1006h\e[?1004h\e[?2004h\e[>0q\e[?u";

    /** <summary>Turns the reporting modes off again.</summary> */
    private const string DisableReporting = "\e[?2004l\e[?1004l\e[?1006l\e[?1002l\e[?1000l";

    /** <summary>Pushes kitty keyboard flag 1 (disambiguate escape codes).</summary> */
    private const string EnableKittyKeyboard = "\e[>1u";

    /** <summary>Pops the kitty keyboard flags pushed at start.</summary> */
    private const string DisableKittyKeyboard = "\e[<u";

    /**
    * <summary>
    * Everything needed to give the terminal back when the normal shutdown path is skipped
    * (for example when the process is terminated): reporting off, cursor shown, alternate
    * screen left. Popping the kitty keyboard flags is added only when they were pushed.
    * </summary>
    */
    private const string EmergencyRestore = DisableReporting + "\e[?25h\e[?1049l";

    /** <summary>Spectre.Tui's full-screen mode, which this mode extends.</summary> */
    private readonly FullscreenMode _fullscreen = new();

    /** <summary>True to request the kitty keyboard protocol.</summary> */
    private readonly bool _kittyKeyboard;

    /**
    * <summary>
    * Creates the mode.
    * </summary>
    * <param name="kittyKeyboard">True to request the kitty keyboard protocol.</param>
    */
    public SpikeTerminalMode(bool kittyKeyboard)
    {
        _kittyKeyboard = kittyKeyboard;
    }

    /**
    * <summary>
    * The sequences that restore the terminal's screen and reporting state, for use when
    * the process is ending without going through <see cref="OnDetach"/>.
    * </summary>
    * <param name="kittyKeyboard">True when the kitty keyboard flags were pushed.</param>
    * <returns>The escape sequences to write.</returns>
    */
    public static string RestoreSequence(bool kittyKeyboard)
    {
        return (kittyKeyboard ? DisableKittyKeyboard : string.Empty) + EmergencyRestore;
    }

    /**
    * <summary>
    * Gets the drawable size, which in full-screen mode is the whole terminal.
    * </summary>
    * <param name="terminalWidth">Terminal width in cells.</param>
    * <param name="terminalHeight">Terminal height in cells.</param>
    * <returns>The size.</returns>
    */
    public Size GetSize(int terminalWidth, int terminalHeight)
    {
        return _fullscreen.GetSize(terminalWidth, terminalHeight);
    }

    /**
    * <summary>
    * Enters the alternate screen and turns on the reporting modes.
    * </summary>
    * <param name="writer">The ANSI writer.</param>
    */
    public void OnAttach(AnsiWriter writer)
    {
        _fullscreen.OnAttach(writer);
        writer.Write(EnableReporting);
        if (_kittyKeyboard)
        {
            writer.Write(EnableKittyKeyboard);
        }
    }

    /**
    * <summary>
    * Turns the reporting modes off and leaves the alternate screen.
    * </summary>
    * <param name="writer">The ANSI writer.</param>
    */
    public void OnDetach(AnsiWriter writer)
    {
        if (_kittyKeyboard)
        {
            writer.Write(DisableKittyKeyboard);
        }

        writer.Write(DisableReporting);
        _fullscreen.OnDetach(writer);
    }

    /**
    * <summary>
    * Clears the screen.
    * </summary>
    * <param name="writer">The ANSI writer.</param>
    */
    public void Clear(AnsiWriter writer)
    {
        _fullscreen.Clear(writer);
    }

    /**
    * <summary>
    * Moves the cursor.
    * </summary>
    * <param name="x">Zero-based column.</param>
    * <param name="y">Zero-based row.</param>
    * <param name="writer">The ANSI writer.</param>
    */
    public void MoveTo(int x, int y, AnsiWriter writer)
    {
        _fullscreen.MoveTo(x, y, writer);
    }
}

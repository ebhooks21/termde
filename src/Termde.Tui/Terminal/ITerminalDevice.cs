/**
* ITerminalDevice.cs
* Author: Eric Hooks, 2026
* Purpose: Declares the operating system side of the terminal: raw mode, writing output,
* reading input, the window size, and the signals that report a resize or a resume after
* suspend. Each platform supplies its own implementation (Linux now, Windows in Phase 15).
*/

namespace Termde.Tui.Terminal;

/**
* <summary>
* The terminal as the operating system presents it. It knows nothing about screens or escape
* sequences; <see cref="TerminalSession"/> builds the full-screen lifecycle on top of it.
* </summary>
*/
public interface ITerminalDevice
{
    /**
    * <summary>
    * The current size of the terminal window.
    * </summary>
    */
    TerminalSize Size { get; }

    /**
    * <summary>
    * Starts reporting input, resizes, and resumes to the listener. Call it before
    * <see cref="EnterRawMode"/>: it registers the signal handlers, and the first registration
    * makes .NET save the terminal settings, which must still be the original ones
    * (findings/0006).
    * </summary>
    * <param name="listener">Receives the events, on background threads.</param>
    * <exception cref="InvalidOperationException">The device was already started.</exception>
    */
    void StartListening(ITerminalDeviceListener listener);

    /**
    * <summary>
    * Stops reporting events. Does nothing when the device was not started.
    * </summary>
    */
    void StopListening();

    /**
    * <summary>
    * Puts the terminal in raw mode: every key, including Ctrl+C, Ctrl+Z, Ctrl+S, and Ctrl+Q,
    * reaches termde as bytes, nothing is echoed, and output is not post-processed. Raw mode
    * is kept across a suspend and resume until <see cref="RestoreMode"/> is called.
    * </summary>
    * <exception cref="InvalidOperationException">Standard input is not a terminal.</exception>
    */
    void EnterRawMode();

    /**
    * <summary>
    * Gives the terminal back the settings it had before <see cref="EnterRawMode"/>. Safe to
    * call from any thread, more than once, and when raw mode was never entered.
    * </summary>
    */
    void RestoreMode();

    /**
    * <summary>
    * Writes bytes to the terminal, all of them, before returning.
    * </summary>
    * <param name="bytes">The bytes to write: text and escape sequences.</param>
    * <exception cref="IOException">The terminal is gone (for example after a hang-up).</exception>
    */
    void Write(ReadOnlySpan<byte> bytes);
}

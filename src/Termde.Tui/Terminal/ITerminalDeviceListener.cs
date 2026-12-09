/**
* ITerminalDeviceListener.cs
* Author: Eric Hooks, 2026
* Purpose: Declares the events a terminal device reports: input bytes, the end of input,
* a window resize, and a resume after the process was suspended.
*/

namespace Termde.Tui.Terminal;

/**
* <summary>
* Receives events from an <see cref="ITerminalDevice"/>. The methods are called on background
* threads (the input thread and the signal handling thread), so an implementation should
* only hand the event over to its own loop and return quickly.
* </summary>
*/
public interface ITerminalDeviceListener
{
    /**
    * <summary>
    * Called with raw input bytes as they arrive: keys, escape sequences, and pasted text.
    * The span is only valid during the call.
    * </summary>
    * <param name="bytes">The bytes read from the terminal.</param>
    */
    void OnInput(ReadOnlySpan<byte> bytes);

    /**
    * <summary>
    * Called once when input ends because the terminal is gone (end of file or a read error).
    * No more input follows.
    * </summary>
    */
    void OnInputClosed();

    /**
    * <summary>
    * Called when the terminal window changed size. <see cref="ITerminalDevice.Size"/>
    * already reports the new size.
    * </summary>
    */
    void OnResized();

    /**
    * <summary>
    * Called when the process continues after being suspended. Raw mode has already been
    * applied again; the screen may have been changed while termde was stopped, so the
    * listener should redraw all of it.
    * </summary>
    */
    void OnResumed();
}

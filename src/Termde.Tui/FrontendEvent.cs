/**
* FrontendEvent.cs
* Author: Eric Hooks, 2026
* Purpose: The events the terminal frontend's loop waits for: input, the end of input, a
* resize, a resume after suspend, a stop request from the host, a quit request from the
* core, and continuations of asynchronous work started on the loop.
*/

namespace Termde.Tui;

/**
* <summary>
* One event for the frontend's loop. Events are posted from any thread and handled one at a
* time, in order, on the thread that runs the loop.
* </summary>
*/
internal abstract record FrontendEvent
{
    /**
    * <summary>
    * Raw bytes read from the terminal.
    * </summary>
    * <param name="Bytes">A copy of the bytes.</param>
    */
    public sealed record Input(byte[] Bytes) : FrontendEvent;

    /** <summary>Terminal input ended.</summary> */
    public sealed record InputClosed : FrontendEvent;

    /** <summary>The terminal window changed size.</summary> */
    public sealed record Resized : FrontendEvent;

    /** <summary>The process continued after a suspend.</summary> */
    public sealed record Resumed : FrontendEvent;

    /** <summary>The host asked the frontend to stop.</summary> */
    public sealed record StopRequested : FrontendEvent;

    /** <summary>The user asked to quit (the quit command ran).</summary> */
    public sealed record QuitRequested : FrontendEvent;

    /**
    * <summary>
    * The key sequence in progress waited its full timeout.
    * </summary>
    * <param name="Generation">The timer that fired; only the latest one counts.</param>
    */
    public sealed record SequenceTimedOut(int Generation) : FrontendEvent;

    /**
    * <summary>
    * Input bytes waited their full escape timeout without the rest of their sequence.
    * </summary>
    * <param name="Generation">The timer that fired; only the latest one counts.</param>
    */
    public sealed record EscapeTimedOut(int Generation) : FrontendEvent;

    /**
    * <summary>
    * Work to run on the loop thread, posted through <see cref="FrontendSynchronizationContext"/>.
    * </summary>
    * <param name="Work">The callback.</param>
    * <param name="State">Its argument.</param>
    */
    public sealed record Callback(SendOrPostCallback Work, object? State) : FrontendEvent;
}

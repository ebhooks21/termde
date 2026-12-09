/**
* FrontendExitReason.cs
* Author: Eric Hooks, 2026
* Purpose: Why the terminal frontend's event loop ended, so the host can choose the exit code.
*/

namespace Termde.Tui;

/**
* <summary>
* Why <see cref="TerminalFrontend.Run"/> returned.
* </summary>
*/
public enum FrontendExitReason
{
    /** <summary>The user quit (Ctrl+Q).</summary> */
    UserQuit,

    /** <summary>The host asked the frontend to stop, for example after a termination signal.</summary> */
    StopRequested,

    /** <summary>Terminal input ended: the terminal was closed or hung up.</summary> */
    TerminalClosed,
}

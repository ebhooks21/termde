/**
* TerminalCopyRequested.cs
* Author: Eric Hooks, 2026
* Purpose: The event that asks the frontend to put text on the clipboard of the terminal it
* runs in (OSC 52), for sessions with no clipboard tool, such as over SSH.
*/

namespace Termde.Sdk.Events;

/**
* <summary>
* Published when text is copied and no clipboard tool can reach the desktop's clipboard. A
* terminal frontend sends it to the terminal with OSC 52, which most terminals put on the
* clipboard of the machine they run on, also over SSH and, with tmux's set-clipboard on,
* inside tmux; a terminal without OSC 52 ignores it.
* </summary>
* <param name="Text">The text copied.</param>
*/
public sealed record TerminalCopyRequested(string Text);

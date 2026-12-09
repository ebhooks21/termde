/**
* InputEvents.cs
* Author: Eric Hooks, 2026
* Purpose: The input events a frontend publishes besides key presses (which go to
* IKeyInput): text pasted into the terminal, and the terminal gaining or losing the focus.
*/

namespace Termde.Sdk.Input;

/**
* <summary>
* Published on the editor's loop thread when text is pasted into the terminal (bracketed
* paste). The text is exactly as pasted: line breaks as the terminal sent them (often
* carriage returns), and no key bindings run for it. A key sequence in progress ends first.
* </summary>
* <param name="Text">The text.</param>
*/
public sealed record TextPasted(string Text);

/**
* <summary>
* Published on the editor's loop thread when the terminal window gains or loses the focus,
* for terminals that report it.
* </summary>
* <param name="HasFocus">True when it gained the focus.</param>
*/
public sealed record TerminalFocusChanged(bool HasFocus);

/**
* TerminalInput.cs
* Author: Eric Hooks, 2026
* Purpose: The events the terminal input parser produces: keys, pasted text, mouse reports,
* focus reports, the terminal's replies to queries, and input that was not recognized.
*/

using Termde.Sdk.Keys;

namespace Termde.Tui.Input;

/**
* <summary>
* What a mouse report says happened.
* </summary>
*/
public enum MouseAction
{
    /** <summary>A button was pressed, or the wheel turned.</summary> */
    Press,

    /** <summary>A button was released.</summary> */
    Release,

    /** <summary>The mouse moved with a button held.</summary> */
    Drag,

    /** <summary>The mouse moved with no button held (reported only with any-motion tracking).</summary> */
    Move,
}

/**
* <summary>
* The mouse button or wheel direction of a mouse report.
* </summary>
*/
public enum MouseButton
{
    /** <summary>No button (a move without a button held, or a legacy release).</summary> */
    None,

    /** <summary>The left button.</summary> */
    Left,

    /** <summary>The middle button.</summary> */
    Middle,

    /** <summary>The right button.</summary> */
    Right,

    /** <summary>The wheel turned up.</summary> */
    WheelUp,

    /** <summary>The wheel turned down.</summary> */
    WheelDown,

    /** <summary>The wheel turned left.</summary> */
    WheelLeft,

    /** <summary>The wheel turned right.</summary> */
    WheelRight,
}

/**
* <summary>
* One event read from the terminal.
* </summary>
*/
internal abstract record TerminalInput
{
    /**
    * <summary>
    * A key press.
    * </summary>
    * <param name="Chord">The key and its modifiers.</param>
    */
    public sealed record Key(KeyChord Chord) : TerminalInput;

    /**
    * <summary>
    * Text pasted into the terminal, between the bracketed paste markers, exactly as received.
    * </summary>
    * <param name="Text">The text.</param>
    */
    public sealed record Paste(string Text) : TerminalInput;

    /**
    * <summary>
    * A mouse report.
    * </summary>
    * <param name="Action">What happened.</param>
    * <param name="Button">The button or wheel direction.</param>
    * <param name="Column">The column, from 0.</param>
    * <param name="Row">The row, from 0.</param>
    * <param name="Modifiers">The modifiers held (Shift, Alt, Ctrl).</param>
    */
    public sealed record Mouse(MouseAction Action, MouseButton Button, int Column, int Row, KeyModifiers Modifiers) : TerminalInput;

    /**
    * <summary>
    * The terminal window gained or lost the focus.
    * </summary>
    * <param name="HasFocus">True when it gained the focus.</param>
    */
    public sealed record Focus(bool HasFocus) : TerminalInput;

    /**
    * <summary>
    * The reply to the kitty keyboard protocol query: the terminal supports the protocol.
    * </summary>
    * <param name="Flags">The protocol flags in effect.</param>
    */
    public sealed record KeyboardProtocolReply(int Flags) : TerminalInput;

    /**
    * <summary>
    * The reply to the primary device attributes query, which every terminal answers.
    * </summary>
    * <param name="Attributes">The parameters of the reply, such as "62;22".</param>
    */
    public sealed record DeviceAttributesReply(string Attributes) : TerminalInput;

    /**
    * <summary>
    * Input that was not recognized, or that termde does not use, such as other replies.
    * </summary>
    * <param name="Text">The bytes, readable: Escape as \e, other control bytes in hex.</param>
    */
    public sealed record Unrecognized(string Text) : TerminalInput;
}

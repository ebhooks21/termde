/**
* InputEvents.cs
* Author: Eric Hooks, 2026
* Purpose: The input events the spike's own terminal input parser produces: keys, mouse,
* bracketed paste, focus changes, and replies to terminal queries.
*/

using System.Text;

namespace SpectreTuiSpike.Input;

/**
* <summary>
* Modifier keys held during a key press or mouse event. Values follow the xterm modifier
* encoding (the number a terminal sends, minus one), so they can be read straight from
* escape sequences.
* </summary>
*/
[Flags]
public enum KeyModifiers
{
    /** <summary>No modifier.</summary> */
    None = 0,

    /** <summary>Shift.</summary> */
    Shift = 1,

    /** <summary>Alt (Option on macOS, Meta in some terminals).</summary> */
    Alt = 2,

    /** <summary>Control.</summary> */
    Ctrl = 4,

    /** <summary>Super (Windows or Command key), reported only by some terminals.</summary> */
    Super = 8,
}

/**
* <summary>
* The keys the parser recognizes. Printable keys are <see cref="Character"/>, with the character
* carried separately.
* </summary>
*/
public enum KeyCode
{
    /** <summary>A printable character, or a Ctrl/Alt chord with a character.</summary> */
    Character,

    /** <summary>Enter or Return.</summary> */
    Enter,

    /** <summary>Tab.</summary> */
    Tab,

    /** <summary>Backspace.</summary> */
    Backspace,

    /** <summary>Escape.</summary> */
    Escape,

    /** <summary>Arrow up.</summary> */
    Up,

    /** <summary>Arrow down.</summary> */
    Down,

    /** <summary>Arrow left.</summary> */
    Left,

    /** <summary>Arrow right.</summary> */
    Right,

    /** <summary>Home.</summary> */
    Home,

    /** <summary>End.</summary> */
    End,

    /** <summary>Page up.</summary> */
    PageUp,

    /** <summary>Page down.</summary> */
    PageDown,

    /** <summary>Insert.</summary> */
    Insert,

    /** <summary>Delete.</summary> */
    Delete,

    /** <summary>F1.</summary> */
    F1,

    /** <summary>F2.</summary> */
    F2,

    /** <summary>F3.</summary> */
    F3,

    /** <summary>F4.</summary> */
    F4,

    /** <summary>F5.</summary> */
    F5,

    /** <summary>F6.</summary> */
    F6,

    /** <summary>F7.</summary> */
    F7,

    /** <summary>F8.</summary> */
    F8,

    /** <summary>F9.</summary> */
    F9,

    /** <summary>F10.</summary> */
    F10,

    /** <summary>F11.</summary> */
    F11,

    /** <summary>F12.</summary> */
    F12,
}

/**
* <summary>
* Base type for every event the input parser produces.
* </summary>
*/
public abstract record InputEvent
{
    /**
    * <summary>
    * A short, human-readable description used by the key inspector and the logs.
    * </summary>
    * <returns>The description.</returns>
    */
    public abstract string Describe();
}

/**
* <summary>
* A key press.
* </summary>
* <param name="Key">The key.</param>
* <param name="Character">The character for <see cref="KeyCode.Character"/> keys; otherwise null.</param>
* <param name="Modifiers">The modifiers held.</param>
*/
public sealed record KeyEvent(KeyCode Key, Rune? Character, KeyModifiers Modifiers) : InputEvent
{
    /**
    * <summary>
    * Describes the key as a chord, such as "Ctrl+Left" or "Alt+x".
    * </summary>
    * <returns>The chord text.</returns>
    */
    public override string Describe()
    {
        StringBuilder text = new();

        // Modifiers first, in a fixed order so chords always read the same way
        if (Modifiers.HasFlag(KeyModifiers.Ctrl))
        {
            text.Append("Ctrl+");
        }

        if (Modifiers.HasFlag(KeyModifiers.Alt))
        {
            text.Append("Alt+");
        }

        if (Modifiers.HasFlag(KeyModifiers.Shift))
        {
            text.Append("Shift+");
        }

        if (Modifiers.HasFlag(KeyModifiers.Super))
        {
            text.Append("Super+");
        }

        if (Key == KeyCode.Character && Character is Rune rune)
        {
            text.Append(rune.Value == ' ' ? "Space" : rune.ToString());
        }
        else
        {
            text.Append(Key);
        }

        return text.ToString();
    }
}

/**
* <summary>
* What happened with the mouse.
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

    /** <summary>The mouse moved with no button held (only when all-motion tracking is on).</summary> */
    Move,
}

/**
* <summary>
* The mouse button or wheel direction involved in a mouse event.
* </summary>
*/
public enum MouseButton
{
    /** <summary>No button (plain motion).</summary> */
    None,

    /** <summary>Left button.</summary> */
    Left,

    /** <summary>Middle button.</summary> */
    Middle,

    /** <summary>Right button.</summary> */
    Right,

    /** <summary>Wheel scrolled up.</summary> */
    WheelUp,

    /** <summary>Wheel scrolled down.</summary> */
    WheelDown,

    /** <summary>Wheel scrolled left.</summary> */
    WheelLeft,

    /** <summary>Wheel scrolled right.</summary> */
    WheelRight,
}

/**
* <summary>
* A mouse event in SGR (1006) encoding.
* </summary>
* <param name="Action">What happened.</param>
* <param name="Button">Which button or wheel direction.</param>
* <param name="X">Zero-based column.</param>
* <param name="Y">Zero-based row.</param>
* <param name="Modifiers">Modifiers held.</param>
*/
public sealed record MouseEvent(MouseAction Action, MouseButton Button, int X, int Y, KeyModifiers Modifiers) : InputEvent
{
    /**
    * <summary>
    * Describes the event, such as "Mouse Press Left at 10,4".
    * </summary>
    * <returns>The description.</returns>
    */
    public override string Describe()
    {
        string modifiers = Modifiers == KeyModifiers.None ? string.Empty : $" with {Modifiers}";
        return $"Mouse {Action} {Button} at {X},{Y}{modifiers}";
    }
}

/**
* <summary>
* Text pasted while bracketed paste mode was on.
* </summary>
* <param name="Text">The pasted text, exactly as received.</param>
*/
public sealed record PasteEvent(string Text) : InputEvent
{
    /**
    * <summary>
    * Describes the paste with its length and a short preview.
    * </summary>
    * <returns>The description.</returns>
    */
    public override string Describe()
    {
        string preview = Text.Length > 24 ? Text[..24] + "…" : Text;
        return $"Paste ({Text.Length} chars): {preview.ReplaceLineEndings("⏎")}";
    }
}

/**
* <summary>
* The terminal window gained or lost focus (focus reporting, mode 1004).
* </summary>
* <param name="Gained">True when focus was gained.</param>
*/
public sealed record FocusEvent(bool Gained) : InputEvent
{
    /**
    * <summary>
    * Describes the focus change.
    * </summary>
    * <returns>"Focus in" or "Focus out".</returns>
    */
    public override string Describe()
    {
        return Gained ? "Focus in" : "Focus out";
    }
}

/**
* <summary>
* The terminal's reply to a kitty keyboard protocol query (CSI ? u), which means the terminal
* supports the protocol.
* </summary>
* <param name="Flags">The protocol flags currently active.</param>
*/
public sealed record KittyKeyboardReplyEvent(int Flags) : InputEvent
{
    /**
    * <summary>
    * Describes the reply.
    * </summary>
    * <returns>The description.</returns>
    */
    public override string Describe()
    {
        return $"Kitty keyboard protocol supported (flags {Flags})";
    }
}

/**
* <summary>
* A device control string (DCS) reply from the terminal, such as the XTVERSION answer that
* names the terminal.
* </summary>
* <param name="Text">The text between the DCS introducer and the string terminator.</param>
*/
public sealed record DeviceControlEvent(string Text) : InputEvent
{
    /**
    * <summary>
    * Describes the reply.
    * </summary>
    * <returns>The description.</returns>
    */
    public override string Describe()
    {
        return $"Terminal reply: {Text}";
    }
}

/**
* <summary>
* Input the parser did not recognize. Kept so the inspector can show it.
* </summary>
* <param name="Sequence">The unrecognized bytes, made printable.</param>
*/
public sealed record UnknownEvent(string Sequence) : InputEvent
{
    /**
    * <summary>
    * Describes the unrecognized input.
    * </summary>
    * <returns>The description.</returns>
    */
    public override string Describe()
    {
        return $"Unknown: {Sequence}";
    }
}

/**
* <summary>
* A parsed event together with the raw bytes it came from.
* </summary>
* <param name="Event">The parsed event.</param>
* <param name="Raw">The bytes the terminal sent for it.</param>
*/
public sealed record ParsedInput(InputEvent Event, byte[] Raw);

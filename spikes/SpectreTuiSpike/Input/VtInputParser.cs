/**
* VtInputParser.cs
* Author: Eric Hooks, 2026
* Purpose: Turns the raw bytes a terminal sends into input events. Handles control keys,
* UTF-8 text, Alt chords, CSI and SS3 key sequences with modifiers, SGR mouse reports,
* bracketed paste, focus reports, the kitty keyboard protocol, and DCS replies.
*/

using System.Buffers;
using System.Globalization;
using System.Text;

namespace SpectreTuiSpike.Input;

/**
* <summary>
* Incremental parser for terminal input. Bytes are fed in as they arrive; complete events
* are returned and incomplete sequences are kept until more bytes arrive. A lone Escape is
* ambiguous (it also starts every sequence), so the caller calls <see cref="FlushPending"/>
* when no more bytes arrive within a short timeout.
* </summary>
*/
public sealed class VtInputParser
{
    /** <summary>The Escape byte that starts every sequence.</summary> */
    private const byte Esc = 0x1B;

    /** <summary>Longest sequence accepted before giving up on finding its end.</summary> */
    private const int MaxSequenceLength = 256;

    /** <summary>Marks the start of bracketed paste content.</summary> */
    private static readonly byte[] _pasteStart = "\e[200~"u8.ToArray();

    /** <summary>Marks the end of bracketed paste content.</summary> */
    private static readonly byte[] _pasteEnd = "\e[201~"u8.ToArray();

    /** <summary>Bytes received but not yet turned into events.</summary> */
    private readonly List<byte> _pending = [];

    /** <summary>The outcome of trying to parse one event from the pending bytes.</summary> */
    private enum ParseStatus
    {
        /** <summary>An event was parsed.</summary> */
        Complete,

        /** <summary>More bytes are needed to decide.</summary> */
        Incomplete,
    }

    /**
    * <summary>
    * True when bytes are waiting that could not yet be turned into an event.
    * </summary>
    */
    public bool HasPending => _pending.Count > 0;

    /**
    * <summary>
    * Adds newly received bytes and returns every event that is now complete.
    * </summary>
    * <param name="bytes">The bytes read from the terminal.</param>
    * <returns>The complete events, in order.</returns>
    */
    public IReadOnlyList<ParsedInput> Feed(ReadOnlySpan<byte> bytes)
    {
        _pending.AddRange(bytes);
        return ParseAvailable(flushing: false);
    }

    /**
    * <summary>
    * Called when no more bytes arrived within the Escape timeout: whatever is pending is
    * resolved as plain keys (a lone Escape becomes the Escape key).
    * </summary>
    * <returns>The events produced from the pending bytes.</returns>
    */
    public IReadOnlyList<ParsedInput> FlushPending()
    {
        return ParseAvailable(flushing: true);
    }

    /**
    * <summary>
    * Parses as many events as possible from the pending bytes.
    * </summary>
    * <param name="flushing">True when no more bytes are coming, so incomplete input must be resolved.</param>
    * <returns>The parsed events.</returns>
    */
    private List<ParsedInput> ParseAvailable(bool flushing)
    {
        List<ParsedInput> events = [];
        byte[] buffer = [.. _pending];
        int offset = 0;

        while (offset < buffer.Length)
        {
            ReadOnlySpan<byte> rest = buffer.AsSpan(offset);
            ParseStatus status = TryParse(rest, flushing, out InputEvent? parsed, out int consumed);
            if (status == ParseStatus.Incomplete)
            {
                break;
            }

            events.Add(new ParsedInput(parsed!, rest[..consumed].ToArray()));
            offset += consumed;
        }

        _pending.RemoveRange(0, offset);
        return events;
    }

    /**
    * <summary>
    * Parses one event from the start of the input.
    * </summary>
    * <param name="input">The pending bytes.</param>
    * <param name="flushing">True when no more bytes are coming.</param>
    * <param name="parsed">The event, when complete.</param>
    * <param name="consumed">How many bytes the event used.</param>
    * <returns>Whether an event was parsed or more bytes are needed.</returns>
    */
    private static ParseStatus TryParse(ReadOnlySpan<byte> input, bool flushing, out InputEvent? parsed, out int consumed)
    {
        // Bracketed paste: everything up to the end marker is literal text
        if (input.StartsWith(_pasteStart))
        {
            return TryParsePaste(input, out parsed, out consumed);
        }

        if (input[0] != Esc)
        {
            return TryParseSingleKey(input, flushing, KeyModifiers.None, out parsed, out consumed);
        }

        // A lone Escape: wait for the timeout before deciding it is the Escape key
        if (input.Length == 1)
        {
            return Resolve(flushing, new KeyEvent(KeyCode.Escape, null, KeyModifiers.None), 1, out parsed, out consumed);
        }

        ParseStatus status = input[1] switch
        {
            (byte)'[' => TryParseCsi(input, out parsed, out consumed),
            (byte)'O' => TryParseSs3(input, out parsed, out consumed),
            (byte)'P' => TryParseDcs(input, out parsed, out consumed),
            Esc => Complete(new KeyEvent(KeyCode.Escape, null, KeyModifiers.Alt), 2, out parsed, out consumed),
            _ => TryParseAltKey(input, flushing, out parsed, out consumed),
        };

        // An unfinished sequence after the timeout was really Alt plus a key ("Alt+[" or "Alt+O")
        if (status == ParseStatus.Incomplete && flushing)
        {
            status = input.Length == 2
                ? TryParseAltKey(input, flushing, out parsed, out consumed)
                : Complete(new UnknownEvent(Printable(input)), input.Length, out parsed, out consumed);
        }

        return status;
    }

    /**
    * <summary>
    * Parses Escape followed by a key as that key with Alt held.
    * </summary>
    * <param name="input">Bytes starting with Escape.</param>
    * <param name="flushing">True when no more bytes are coming.</param>
    * <param name="parsed">The event, when complete.</param>
    * <param name="consumed">How many bytes the event used.</param>
    * <returns>The parse status.</returns>
    */
    private static ParseStatus TryParseAltKey(ReadOnlySpan<byte> input, bool flushing, out InputEvent? parsed, out int consumed)
    {
        ParseStatus status = TryParseSingleKey(input[1..], flushing, KeyModifiers.Alt, out parsed, out consumed);
        consumed++;
        return status;
    }

    /**
    * <summary>
    * Parses a single control byte or UTF-8 character.
    * </summary>
    * <param name="input">The bytes, starting at the key.</param>
    * <param name="flushing">True when no more bytes are coming.</param>
    * <param name="modifiers">Modifiers already known (Alt when preceded by Escape).</param>
    * <param name="parsed">The event, when complete.</param>
    * <param name="consumed">How many bytes the event used.</param>
    * <returns>The parse status.</returns>
    */
    private static ParseStatus TryParseSingleKey(ReadOnlySpan<byte> input, bool flushing, KeyModifiers modifiers, out InputEvent? parsed, out int consumed)
    {
        byte first = input[0];

        // Control bytes: a few have their own keys, the rest are Ctrl plus a character
        KeyEvent? control = first switch
        {
            0x0D => new KeyEvent(KeyCode.Enter, null, modifiers),
            0x09 => new KeyEvent(KeyCode.Tab, null, modifiers),
            0x7F => new KeyEvent(KeyCode.Backspace, null, modifiers),
            0x00 => new KeyEvent(KeyCode.Character, new Rune(' '), modifiers | KeyModifiers.Ctrl),
            >= 0x01 and <= 0x1A => new KeyEvent(KeyCode.Character, new Rune('a' + first - 1), modifiers | KeyModifiers.Ctrl),
            0x1C => new KeyEvent(KeyCode.Character, new Rune('\\'), modifiers | KeyModifiers.Ctrl),
            0x1D => new KeyEvent(KeyCode.Character, new Rune(']'), modifiers | KeyModifiers.Ctrl),
            0x1E => new KeyEvent(KeyCode.Character, new Rune('^'), modifiers | KeyModifiers.Ctrl),
            0x1F => new KeyEvent(KeyCode.Character, new Rune('_'), modifiers | KeyModifiers.Ctrl),
            _ => null,
        };

        if (control != null)
        {
            return Complete(control, 1, out parsed, out consumed);
        }

        // Printable text: decode one UTF-8 character, waiting for the rest of a multi-byte one
        OperationStatus decode = Rune.DecodeFromUtf8(input, out Rune rune, out int length);
        if (decode == OperationStatus.Done)
        {
            return Complete(new KeyEvent(KeyCode.Character, rune, modifiers), length, out parsed, out consumed);
        }

        if (decode == OperationStatus.NeedMoreData && !flushing)
        {
            parsed = null;
            consumed = 0;
            return ParseStatus.Incomplete;
        }

        return Complete(new UnknownEvent(Printable(input[..1])), 1, out parsed, out consumed);
    }

    /**
    * <summary>
    * Parses a CSI sequence (Escape, '[', parameters, final byte): keys with modifiers,
    * SGR mouse reports, focus reports, and kitty keyboard protocol keys and replies.
    * </summary>
    * <param name="input">Bytes starting with Escape '['.</param>
    * <param name="parsed">The event, when complete.</param>
    * <param name="consumed">How many bytes the event used.</param>
    * <returns>The parse status.</returns>
    */
    private static ParseStatus TryParseCsi(ReadOnlySpan<byte> input, out InputEvent? parsed, out int consumed)
    {
        // Find the final byte (0x40 to 0x7E) that ends the sequence
        int end = 2;
        while (end < input.Length && (input[end] < 0x40 || input[end] > 0x7E))
        {
            end++;
        }

        if (end >= input.Length)
        {
            if (input.Length > MaxSequenceLength)
            {
                return Complete(new UnknownEvent(Printable(input)), input.Length, out parsed, out consumed);
            }

            parsed = null;
            consumed = 0;
            return ParseStatus.Incomplete;
        }

        string parameters = Encoding.ASCII.GetString(input[2..end]);
        char final = (char)input[end];
        int length = end + 1;

        InputEvent result = parameters.StartsWith('<') && final is 'M' or 'm'
            ? (InputEvent?)ParseSgrMouse(parameters[1..], final == 'M') ?? new UnknownEvent(Printable(input[..length]))
            : ParseCsiKey(parameters, final) ?? new UnknownEvent(Printable(input[..length]));

        return Complete(result, length, out parsed, out consumed);
    }

    /**
    * <summary>
    * Turns the parameters and final byte of a non-mouse CSI sequence into an event.
    * </summary>
    * <param name="parameters">The parameter text between '[' and the final byte.</param>
    * <param name="final">The final byte.</param>
    * <returns>The event, or null when the sequence is not recognized.</returns>
    */
    private static InputEvent? ParseCsiKey(string parameters, char final)
    {
        // Replies to queries and focus reports
        if (parameters.StartsWith('?') && final == 'u')
        {
            return new KittyKeyboardReplyEvent(ParseNumber(parameters[1..], 0));
        }

        if (parameters.Length == 0 && final is 'I' or 'O')
        {
            return new FocusEvent(final == 'I');
        }

        string[] fields = parameters.Split(';');
        int first = ParseNumber(fields[0].Split(':')[0], 1);
        KeyModifiers modifiers = fields.Length > 1 ? ParseModifiers(fields[1]) : KeyModifiers.None;

        return final switch
        {
            // xterm modifyOtherKeys: CSI 27 ; modifiers ; code ~
            '~' when first == 27 && fields.Length >= 3 => CodePointKey(ParseNumber(fields[2], 0), modifiers),
            '~' => TildeKey(first, modifiers),

            // kitty keyboard protocol: CSI code ; modifiers u
            'u' => CodePointKey(first, modifiers),

            // Cursor and function keys, optionally with "1;modifiers"
            'A' => new KeyEvent(KeyCode.Up, null, modifiers),
            'B' => new KeyEvent(KeyCode.Down, null, modifiers),
            'C' => new KeyEvent(KeyCode.Right, null, modifiers),
            'D' => new KeyEvent(KeyCode.Left, null, modifiers),
            'H' => new KeyEvent(KeyCode.Home, null, modifiers),
            'F' => new KeyEvent(KeyCode.End, null, modifiers),
            'P' => new KeyEvent(KeyCode.F1, null, modifiers),
            'Q' => new KeyEvent(KeyCode.F2, null, modifiers),
            'R' => new KeyEvent(KeyCode.F3, null, modifiers),
            'S' => new KeyEvent(KeyCode.F4, null, modifiers),
            'Z' => new KeyEvent(KeyCode.Tab, null, KeyModifiers.Shift),
            _ => null,
        };
    }

    /**
    * <summary>
    * Maps the number in a "CSI number ~" sequence to its key.
    * </summary>
    * <param name="number">The key number.</param>
    * <param name="modifiers">The modifiers.</param>
    * <returns>The key event, or null for unknown numbers.</returns>
    */
    private static KeyEvent? TildeKey(int number, KeyModifiers modifiers)
    {
        KeyCode? key = number switch
        {
            1 or 7 => KeyCode.Home,
            2 => KeyCode.Insert,
            3 => KeyCode.Delete,
            4 or 8 => KeyCode.End,
            5 => KeyCode.PageUp,
            6 => KeyCode.PageDown,
            11 => KeyCode.F1,
            12 => KeyCode.F2,
            13 => KeyCode.F3,
            14 => KeyCode.F4,
            15 => KeyCode.F5,
            17 => KeyCode.F6,
            18 => KeyCode.F7,
            19 => KeyCode.F8,
            20 => KeyCode.F9,
            21 => KeyCode.F10,
            23 => KeyCode.F11,
            24 => KeyCode.F12,
            _ => null,
        };

        return key is KeyCode code ? new KeyEvent(code, null, modifiers) : null;
    }

    /**
    * <summary>
    * Turns a Unicode code point reported by the kitty protocol or modifyOtherKeys into a key.
    * </summary>
    * <param name="codePoint">The code point.</param>
    * <param name="modifiers">The modifiers.</param>
    * <returns>The key event, or null when the code point is not a valid character.</returns>
    */
    private static KeyEvent? CodePointKey(int codePoint, KeyModifiers modifiers)
    {
        return codePoint switch
        {
            9 => new KeyEvent(KeyCode.Tab, null, modifiers),
            13 => new KeyEvent(KeyCode.Enter, null, modifiers),
            27 => new KeyEvent(KeyCode.Escape, null, modifiers),
            127 => new KeyEvent(KeyCode.Backspace, null, modifiers),
            _ when Rune.IsValid(codePoint) => new KeyEvent(KeyCode.Character, new Rune(codePoint), modifiers),
            _ => null,
        };
    }

    /**
    * <summary>
    * Parses the parameters of an SGR mouse report: "button;column;row".
    * </summary>
    * <param name="parameters">The parameters after '&lt;'.</param>
    * <param name="pressed">True for the 'M' final byte (press or motion), false for 'm' (release).</param>
    * <returns>The mouse event, or null when malformed.</returns>
    */
    private static MouseEvent? ParseSgrMouse(string parameters, bool pressed)
    {
        string[] fields = parameters.Split(';');
        if (fields.Length != 3)
        {
            return null;
        }

        int code = ParseNumber(fields[0], -1);
        int column = ParseNumber(fields[1], 0) - 1;
        int row = ParseNumber(fields[2], 0) - 1;
        if (code < 0)
        {
            return null;
        }

        // Bits 2 to 4 carry Shift, Alt, and Ctrl; bit 5 marks motion; bit 6 marks the wheel
        KeyModifiers modifiers = KeyModifiers.None;
        modifiers |= (code & 4) != 0 ? KeyModifiers.Shift : KeyModifiers.None;
        modifiers |= (code & 8) != 0 ? KeyModifiers.Alt : KeyModifiers.None;
        modifiers |= (code & 16) != 0 ? KeyModifiers.Ctrl : KeyModifiers.None;
        bool motion = (code & 32) != 0;
        bool wheel = (code & 64) != 0;
        int buttonBits = code & 3;

        if (wheel)
        {
            MouseButton direction = buttonBits switch
            {
                0 => MouseButton.WheelUp,
                1 => MouseButton.WheelDown,
                2 => MouseButton.WheelLeft,
                _ => MouseButton.WheelRight,
            };
            return new MouseEvent(MouseAction.Press, direction, column, row, modifiers);
        }

        MouseButton button = buttonBits switch
        {
            0 => MouseButton.Left,
            1 => MouseButton.Middle,
            2 => MouseButton.Right,
            _ => MouseButton.None,
        };

        MouseAction action = (motion, pressed) switch
        {
            (true, _) when button == MouseButton.None => MouseAction.Move,
            (true, _) => MouseAction.Drag,
            (false, true) => MouseAction.Press,
            (false, false) => MouseAction.Release,
        };

        return new MouseEvent(action, button, column, row, modifiers);
    }

    /**
    * <summary>
    * Parses an SS3 sequence (Escape, 'O', key): arrows, Home, End, and F1 to F4 as sent in
    * application cursor mode.
    * </summary>
    * <param name="input">Bytes starting with Escape 'O'.</param>
    * <param name="parsed">The event, when complete.</param>
    * <param name="consumed">How many bytes the event used.</param>
    * <returns>The parse status.</returns>
    */
    private static ParseStatus TryParseSs3(ReadOnlySpan<byte> input, out InputEvent? parsed, out int consumed)
    {
        if (input.Length < 3)
        {
            parsed = null;
            consumed = 0;
            return ParseStatus.Incomplete;
        }

        KeyCode? key = (char)input[2] switch
        {
            'A' => KeyCode.Up,
            'B' => KeyCode.Down,
            'C' => KeyCode.Right,
            'D' => KeyCode.Left,
            'H' => KeyCode.Home,
            'F' => KeyCode.End,
            'P' => KeyCode.F1,
            'Q' => KeyCode.F2,
            'R' => KeyCode.F3,
            'S' => KeyCode.F4,
            _ => null,
        };

        InputEvent result = key is KeyCode code
            ? new KeyEvent(code, null, KeyModifiers.None)
            : new UnknownEvent(Printable(input[..3]));

        return Complete(result, 3, out parsed, out consumed);
    }

    /**
    * <summary>
    * Parses a device control string (Escape 'P' ... Escape '\'), such as the XTVERSION reply.
    * </summary>
    * <param name="input">Bytes starting with Escape 'P'.</param>
    * <param name="parsed">The event, when complete.</param>
    * <param name="consumed">How many bytes the event used.</param>
    * <returns>The parse status.</returns>
    */
    private static ParseStatus TryParseDcs(ReadOnlySpan<byte> input, out InputEvent? parsed, out int consumed)
    {
        int terminator = input[2..].IndexOf("\e\\"u8);
        if (terminator < 0)
        {
            parsed = null;
            consumed = 0;
            return input.Length > MaxSequenceLength
                ? Complete(new UnknownEvent(Printable(input)), input.Length, out parsed, out consumed)
                : ParseStatus.Incomplete;
        }

        string text = Encoding.UTF8.GetString(input.Slice(2, terminator));
        return Complete(new DeviceControlEvent(text), terminator + 4, out parsed, out consumed);
    }

    /**
    * <summary>
    * Collects bracketed paste content up to the end marker.
    * </summary>
    * <param name="input">Bytes starting with the paste start marker.</param>
    * <param name="parsed">The event, when complete.</param>
    * <param name="consumed">How many bytes the event used.</param>
    * <returns>The parse status. A paste stays incomplete until its end marker arrives.</returns>
    */
    private static ParseStatus TryParsePaste(ReadOnlySpan<byte> input, out InputEvent? parsed, out int consumed)
    {
        ReadOnlySpan<byte> content = input[_pasteStart.Length..];
        int end = content.IndexOf(_pasteEnd);
        if (end < 0)
        {
            parsed = null;
            consumed = 0;
            return ParseStatus.Incomplete;
        }

        string text = Encoding.UTF8.GetString(content[..end]);
        return Complete(new PasteEvent(text), _pasteStart.Length + end + _pasteEnd.Length, out parsed, out consumed);
    }

    /**
    * <summary>
    * Reads an xterm modifier parameter ("1 + bit mask") into modifier flags.
    * </summary>
    * <param name="field">The modifier field, which may carry ":event type" after it.</param>
    * <returns>The modifiers.</returns>
    */
    private static KeyModifiers ParseModifiers(string field)
    {
        int value = ParseNumber(field.Split(':')[0], 1) - 1;
        return (KeyModifiers)(value & 0b1111);
    }

    /**
    * <summary>
    * Parses a decimal number, returning a fallback when the text is empty or invalid.
    * </summary>
    * <param name="text">The text to parse.</param>
    * <param name="fallback">The value to use when parsing fails.</param>
    * <returns>The number.</returns>
    */
    private static int ParseNumber(string text, int fallback)
    {
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int value) ? value : fallback;
    }

    /**
    * <summary>
    * Completes a parse when the caller is flushing; otherwise waits for more bytes.
    * Used for input that is only final once the Escape timeout has passed.
    * </summary>
    * <param name="flushing">True when no more bytes are coming.</param>
    * <param name="result">The event to produce when flushing.</param>
    * <param name="length">The bytes it uses.</param>
    * <param name="parsed">The event, when complete.</param>
    * <param name="consumed">How many bytes the event used.</param>
    * <returns>The parse status.</returns>
    */
    private static ParseStatus Resolve(bool flushing, InputEvent result, int length, out InputEvent? parsed, out int consumed)
    {
        if (flushing)
        {
            return Complete(result, length, out parsed, out consumed);
        }

        parsed = null;
        consumed = 0;
        return ParseStatus.Incomplete;
    }

    /**
    * <summary>
    * Produces a complete parse result.
    * </summary>
    * <param name="result">The event.</param>
    * <param name="length">The bytes it uses.</param>
    * <param name="parsed">Receives the event.</param>
    * <param name="consumed">Receives the length.</param>
    * <returns><see cref="ParseStatus.Complete"/>.</returns>
    */
    private static ParseStatus Complete(InputEvent result, int length, out InputEvent? parsed, out int consumed)
    {
        parsed = result;
        consumed = length;
        return ParseStatus.Complete;
    }

    /**
    * <summary>
    * Makes raw bytes readable for logs: Escape becomes "\e" and other control bytes become hex.
    * </summary>
    * <param name="bytes">The bytes.</param>
    * <returns>The printable text.</returns>
    */
    public static string Printable(ReadOnlySpan<byte> bytes)
    {
        StringBuilder text = new();
        foreach (byte value in bytes)
        {
            text.Append(value switch
            {
                Esc => "\\e",
                < 0x20 or 0x7F => $"\\x{value:X2}",
                < 0x80 => ((char)value).ToString(),
                _ => $"\\x{value:X2}",
            });
        }

        return text.ToString();
    }
}

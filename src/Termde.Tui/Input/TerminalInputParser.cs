/**
* TerminalInputParser.cs
* Author: Eric Hooks, 2026
* Purpose: Turns the bytes a terminal sends into input events: control keys and UTF-8 text,
* Alt chords, CSI and SS3 keys with modifiers, the kitty keyboard protocol and xterm's
* modifyOtherKeys, SGR and legacy mouse reports, bracketed paste, focus reports, and the
* terminal's replies, including sequences split across reads.
*/

using System.Buffers;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Termde.Sdk.Input;
using Termde.Sdk.Keys;

namespace Termde.Tui.Input;

/**
* <summary>
* Parses terminal input incrementally: bytes are fed as they are read, complete events come
* out, and an incomplete sequence waits for the next read. A lone Escape is ambiguous (it
* also starts every sequence), so when bytes are left waiting (<see cref="HasPending"/>)
* and no more arrive within the escape timeout, the caller calls <see cref="Flush"/>: an
* Escape then becomes the Escape key, or Alt with the key after it, as in Vim after
* 'ttimeoutlen'. Pasted text waits for its end marker however long it takes. Not
* thread-safe: used on the frontend's loop thread.
* </summary>
*/
internal sealed class TerminalInputParser
{
    /** <summary>The Escape byte, which starts every sequence.</summary> */
    private const byte Esc = 0x1B;

    /** <summary>The BEL byte, which may end an operating system command string.</summary> */
    private const byte Bel = 0x07;

    /** <summary>The longest CSI or SS3 sequence waited for before it is given up as unrecognized.</summary> */
    private const int MaxSequenceLength = 256;

    /** <summary>The longest control string (a reply such as a clipboard read) waited for.</summary> */
    private const int MaxStringLength = 1 << 20;

    /** <summary>The first private-use code point of the kitty keyboard protocol's functional keys (Caps Lock).</summary> */
    private const int FirstKittyFunctionalKey = 57358;

    /** <summary>The last private-use code point of the kitty keyboard protocol's functional keys.</summary> */
    private const int LastKittyFunctionalKey = 57454;

    /** <summary>The kitty keyboard protocol's code point of F13; F14 to F35 follow.</summary> */
    private const int KittyF13 = 57376;

    /** <summary>The kitty keyboard protocol's code point of keypad 0; the keypad keys follow.</summary> */
    private const int KittyKeypad0 = 57399;

    /** <summary>A parse result that produces no event, such as a key release.</summary> */
    private static readonly TerminalInput Ignored = new TerminalInput.Unrecognized(string.Empty);

    /** <summary>The keypad keys of the kitty keyboard protocol after keypad 9, in code point order.</summary> */
    private static readonly string[] KittyKeypadKeys = [".", "/", "*", "-", "+", "enter", "=", ",", "left", "right", "up", "down", "pageup", "pagedown", "home", "end", "insert", "delete"];

    /** <summary>Bytes of an incomplete sequence, waiting for more input or the escape timeout.</summary> */
    private readonly List<byte> _pending = [];

    /** <summary>The pasted bytes received so far while a bracketed paste is open; null otherwise.</summary> */
    private List<byte>? _paste;

    /** <summary>True when bytes wait that the escape timeout must resolve.</summary> */
    public bool HasPending => _pending.Count > 0;

    /** <summary>True while a bracketed paste is open, waiting for its end marker.</summary> */
    public bool IsPasting => _paste is not null;

    /** <summary>The start marker of bracketed paste.</summary> */
    private static ReadOnlySpan<byte> PasteStart => "\e[200~"u8;

    /** <summary>The end marker of bracketed paste.</summary> */
    private static ReadOnlySpan<byte> PasteEnd => "\e[201~"u8;

    /**
    * <summary>
    * Parses bytes read from the terminal.
    * </summary>
    * <param name="bytes">The bytes.</param>
    * <param name="output">Receives the complete events, in order.</param>
    */
    public void Parse(ReadOnlySpan<byte> bytes, List<TerminalInput> output)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (_paste is not null)
        {
            if (!ContinuePaste(bytes, output, out int used))
            {
                return;
            }

            bytes = bytes[used..];
        }

        if (_pending.Count == 0)
        {
            ParseFrom(bytes, flushing: false, output);
            return;
        }

        byte[] joined = [.. _pending, .. bytes];
        _pending.Clear();
        ParseFrom(joined, flushing: false, output);
    }

    /**
    * <summary>
    * Resolves the waiting bytes after the escape timeout: no more of them are coming.
    * </summary>
    * <param name="output">Receives the events.</param>
    */
    public void Flush(List<TerminalInput> output)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (_pending.Count == 0)
        {
            return;
        }

        byte[] pending = [.. _pending];
        _pending.Clear();
        ParseFrom(pending, flushing: true, output);
    }

    /**
    * <summary>
    * Makes bytes readable for logs: Escape as \e, other control bytes and bytes above ASCII
    * in hex.
    * </summary>
    * <param name="bytes">The bytes.</param>
    * <returns>The text.</returns>
    */
    public static string Printable(ReadOnlySpan<byte> bytes)
    {
        StringBuilder text = new();
        foreach (byte value in bytes)
        {
            _ = value switch
            {
                Esc => text.Append("\\e"),
                < 0x20 or >= 0x7F => text.Append(CultureInfo.InvariantCulture, $"\\x{value:X2}"),
                _ => text.Append((char)value),
            };
        }

        return text.ToString();
    }

    /**
    * <summary>
    * Parses events until the bytes end or an incomplete sequence remains, which is kept.
    * </summary>
    * <param name="bytes">The bytes.</param>
    * <param name="flushing">True when no more bytes are coming, so nothing may wait.</param>
    * <param name="output">Receives the events.</param>
    */
    private void ParseFrom(ReadOnlySpan<byte> bytes, bool flushing, List<TerminalInput> output)
    {
        int offset = 0;
        while (offset < bytes.Length)
        {
            ReadOnlySpan<byte> rest = bytes[offset..];
            if (rest.StartsWith(PasteStart))
            {
                _paste = [];
                offset += PasteStart.Length;
                if (!ContinuePaste(bytes[offset..], output, out int used))
                {
                    return;
                }

                offset += used;
                continue;
            }

            int consumed = ParseOne(rest, flushing, output);
            if (consumed == 0)
            {
                _pending.AddRange(rest);
                return;
            }

            offset += consumed;
        }
    }

    /**
    * <summary>
    * Adds bytes to the open paste and ends it at its end marker, which may have been split
    * across reads.
    * </summary>
    * <param name="bytes">The bytes read.</param>
    * <param name="output">Receives the paste once it ends.</param>
    * <param name="used">How many of the bytes belong to the paste, its end marker included.</param>
    * <returns>True when the paste ended.</returns>
    */
    private bool ContinuePaste(ReadOnlySpan<byte> bytes, List<TerminalInput> output, out int used)
    {
        List<byte> paste = _paste!;
        int previous = paste.Count;
        int searchFrom = Math.Max(0, previous - (PasteEnd.Length - 1));
        paste.AddRange(bytes);
        int found = CollectionsMarshal.AsSpan(paste)[searchFrom..].IndexOf(PasteEnd);
        if (found < 0)
        {
            used = bytes.Length;
            return false;
        }

        // The end marker was not complete before these bytes, so it ends within them
        int end = searchFrom + found;
        output.Add(new TerminalInput.Paste(Encoding.UTF8.GetString(CollectionsMarshal.AsSpan(paste)[..end])));
        used = end + PasteEnd.Length - previous;
        _paste = null;
        return true;
    }

    /**
    * <summary>
    * Parses one event from the start of the bytes.
    * </summary>
    * <param name="input">The bytes, not empty.</param>
    * <param name="flushing">True when no more bytes are coming.</param>
    * <param name="output">Receives the event, if any.</param>
    * <returns>The bytes used, or 0 when more are needed.</returns>
    */
    private static int ParseOne(ReadOnlySpan<byte> input, bool flushing, List<TerminalInput> output)
    {
        if (input[0] != Esc)
        {
            return ParseKey(input, flushing, KeyModifiers.None, output);
        }

        if (input.Length == 1)
        {
            if (!flushing)
            {
                return 0;
            }

            output.Add(Key("escape", KeyModifiers.None));
            return 1;
        }

        int consumed = input[1] switch
        {
            (byte)'[' => ParseCsi(input, output),
            (byte)'O' => ParseSs3(input, output),
            // DCS, OSC, and APC strings carry replies; SOS and PM are never sent, so Alt+Shift+X and Alt+^ need no wait
            (byte)'P' or (byte)']' or (byte)'_' => ParseString(input, output),
            Esc => ParseEscapeBeforeEscape(input, flushing, output),
            _ => ParseAlt(input, flushing, output),
        };

        // The rest of the sequence never came: the Escape was Alt held with the next key
        return consumed == 0 && flushing ? ParseAlt(input, flushing: true, output) : consumed;
    }

    /**
    * <summary>
    * Parses a control byte or a UTF-8 character.
    * </summary>
    * <param name="input">The bytes, starting at the key.</param>
    * <param name="flushing">True when no more bytes are coming.</param>
    * <param name="modifiers">Modifiers already known: Alt after an Escape.</param>
    * <param name="output">Receives the event.</param>
    * <returns>The bytes used, or 0 when more are needed.</returns>
    */
    private static int ParseKey(ReadOnlySpan<byte> input, bool flushing, KeyModifiers modifiers, List<TerminalInput> output)
    {
        byte first = input[0];
        if (first < 0x20 || first == 0x7F)
        {
            output.Add(ControlKey(first, modifiers));
            return 1;
        }

        OperationStatus status = Rune.DecodeFromUtf8(input, out Rune rune, out int length);
        if (status == OperationStatus.NeedMoreData && !flushing)
        {
            return 0;
        }

        if (status == OperationStatus.Done && !Rune.IsControl(rune))
        {
            output.Add(new TerminalInput.Key(new KeyChord(rune.ToString(), modifiers)));
            return length;
        }

        length = Math.Max(1, length);
        output.Add(new TerminalInput.Unrecognized(Printable(input[..length])));
        return length;
    }

    /**
    * <summary>
    * Decodes a control byte as the legacy encoding defines it.
    * </summary>
    * <param name="value">A byte below 0x20, or 0x7F.</param>
    * <param name="modifiers">Modifiers already known.</param>
    * <returns>The key.</returns>
    */
    private static TerminalInput.Key ControlKey(byte value, KeyModifiers modifiers)
    {
        return value switch
        {
            0x00 => Key("space", modifiers | KeyModifiers.Ctrl),
            0x09 => Key("tab", modifiers),
            0x0D => Key("enter", modifiers),
            0x1B => Key("escape", modifiers),
            0x7F => Key("backspace", modifiers),

            // 0x08 is also what many terminals send for Ctrl+Backspace (findings/0011)
            >= 0x01 and <= 0x1A => Key(((char)('a' + value - 1)).ToString(), modifiers | KeyModifiers.Ctrl),
            0x1C => Key("\\", modifiers | KeyModifiers.Ctrl),
            0x1D => Key("]", modifiers | KeyModifiers.Ctrl),
            0x1E => Key("^", modifiers | KeyModifiers.Ctrl),
            _ => Key("_", modifiers | KeyModifiers.Ctrl),
        };
    }

    /**
    * <summary>
    * Parses Escape followed by a key as that key with Alt held.
    * </summary>
    * <param name="input">The bytes, starting with Escape and one more byte.</param>
    * <param name="flushing">True when no more bytes are coming.</param>
    * <param name="output">Receives the event.</param>
    * <returns>The bytes used, or 0 when more are needed.</returns>
    */
    private static int ParseAlt(ReadOnlySpan<byte> input, bool flushing, List<TerminalInput> output)
    {
        int consumed = ParseKey(input[1..], flushing, KeyModifiers.Alt, output);
        return consumed == 0 ? 0 : consumed + 1;
    }

    /**
    * <summary>
    * Parses Escape followed by another Escape. Before a key sequence it is Alt with that
    * key, as some terminals send Alt with arrows; otherwise the first is the Escape key.
    * </summary>
    * <param name="input">The bytes, starting with two Escapes.</param>
    * <param name="flushing">True when no more bytes are coming.</param>
    * <param name="output">Receives the event.</param>
    * <returns>The bytes used, or 0 when more are needed.</returns>
    */
    private static int ParseEscapeBeforeEscape(ReadOnlySpan<byte> input, bool flushing, List<TerminalInput> output)
    {
        if (input.Length > 2 && input[2] is (byte)'[' or (byte)'O')
        {
            List<TerminalInput> inner = [];
            int consumed = ParseOne(input[1..], flushing, inner);
            if (consumed == 0)
            {
                return 0;
            }

            if (inner is [TerminalInput.Key key])
            {
                output.Add(new TerminalInput.Key(new KeyChord(key.Chord.Key, key.Chord.Modifiers | KeyModifiers.Alt)));
                return consumed + 1;
            }
        }
        else if (input.Length == 2 && !flushing)
        {
            return 0;
        }

        output.Add(Key("escape", KeyModifiers.None));
        return 1;
    }

    /**
    * <summary>
    * Parses a CSI sequence: Escape, '[', parameters, and a final byte.
    * </summary>
    * <param name="input">The bytes, starting with Escape '['.</param>
    * <param name="output">Receives the event, if any.</param>
    * <returns>The bytes used, or 0 when more are needed.</returns>
    */
    private static int ParseCsi(ReadOnlySpan<byte> input, List<TerminalInput> output)
    {
        int end = 2;
        while (end < input.Length && input[end] is < 0x40 or > 0x7E)
        {
            // A control byte or non-ASCII byte cannot be part of the sequence
            if (input[end] is < 0x20 or > 0x7E)
            {
                if (end == 2)
                {
                    output.Add(Key("[", KeyModifiers.Alt));
                    return 2;
                }

                output.Add(new TerminalInput.Unrecognized(Printable(input[..end])));
                return end;
            }

            end++;
        }

        if (end >= input.Length)
        {
            return GiveUpWhenTooLong(input, MaxSequenceLength, output);
        }

        byte final = input[end];
        if (end == 2 && final == (byte)'M')
        {
            return ParseLegacyMouse(input, output);
        }

        if (end == 2 && final == (byte)'[')
        {
            return ParseLinuxConsoleKey(input, output);
        }

        int length = end + 1;
        TerminalInput? result = DecodeCsi(Encoding.ASCII.GetString(input[2..end]), (char)final);
        if (!ReferenceEquals(result, Ignored))
        {
            output.Add(result ?? new TerminalInput.Unrecognized(Printable(input[..length])));
        }

        return length;
    }

    /**
    * <summary>
    * Decodes the parameters and final byte of a CSI sequence.
    * </summary>
    * <param name="parameters">The parameters between '[' and the final byte.</param>
    * <param name="final">The final byte.</param>
    * <returns>The event, <see cref="Ignored"/>, or null when not recognized.</returns>
    */
    private static TerminalInput? DecodeCsi(string parameters, char final)
    {
        if (final is 'M' or 'm' && parameters.StartsWith('<'))
        {
            return ParseSgrMouse(parameters[1..], final == 'M');
        }

        if (parameters.StartsWith('?'))
        {
            return final switch
            {
                'u' => new TerminalInput.KeyboardProtocolReply(ParseNumber(parameters[1..], 0)),
                'c' => new TerminalInput.DeviceAttributesReply(parameters[1..]),
                _ => null,
            };
        }

        // Other private markers ('>', '=', '<') are replies termde does not ask for
        if (parameters.Length > 0 && !char.IsAsciiDigit(parameters[0]) && parameters[0] is not (';' or ':'))
        {
            return null;
        }

        if (parameters.Length == 0 && final is 'I' or 'O')
        {
            return new TerminalInput.Focus(final == 'I');
        }

        string[] fields = parameters.Split(';');
        int number = ParseNumber(fields[0].Split(':')[0], 1);
        KeyModifiers modifiers = KeyModifiers.None;
        if (fields.Length > 1)
        {
            string[] modifierParts = fields[1].Split(':');
            modifiers = FromModifierParameter(ParseNumber(modifierParts[0], 1));

            // The kitty protocol's event type: 1 press, 2 repeat, 3 release
            if (modifierParts.Length > 1 && ParseNumber(modifierParts[1], 1) == 3)
            {
                return Ignored;
            }
        }

        string? named = final switch
        {
            'A' => "up",
            'B' => "down",
            'C' => "right",
            'D' => "left",
            'H' => "home",
            'F' => "end",
            'P' => "f1",
            'Q' => "f2",
            'R' => "f3",
            'S' => "f4",
            'Z' => "tab",
            _ => null,
        };

        if (named is not null)
        {
            return Key(named, final == 'Z' ? modifiers | KeyModifiers.Shift : modifiers);
        }

        return final switch
        {
            // xterm's modifyOtherKeys: CSI 27 ; modifiers ; code ~
            '~' when number == 27 && fields.Length >= 3 => CodePointKey(ParseNumber(fields[2], -1), modifiers),
            '~' => TildeKey(number, modifiers),

            // The kitty keyboard protocol: CSI code ; modifiers u
            'u' => CodePointKey(number, modifiers),
            _ => null,
        };
    }

    /**
    * <summary>
    * Maps the number of a "CSI number ~" key.
    * </summary>
    * <param name="number">The number.</param>
    * <param name="modifiers">The modifiers.</param>
    * <returns>The key, <see cref="Ignored"/> for the keypad's middle key, or null when unknown.</returns>
    */
    private static TerminalInput? TildeKey(int number, KeyModifiers modifiers)
    {
        string? key = number switch
        {
            1 or 7 => "home",
            2 => "insert",
            3 => "delete",
            4 or 8 => "end",
            5 => "pageup",
            6 => "pagedown",
            >= 11 and <= 15 => $"f{number - 10}",
            >= 17 and <= 21 => $"f{number - 11}",
            23 or 24 => $"f{number - 12}",
            25 or 26 => $"f{number - 12}",
            28 or 29 => $"f{number - 13}",
            >= 31 and <= 34 => $"f{number - 14}",
            _ => null,
        };

        if (key is not null)
        {
            return Key(key, modifiers);
        }

        return number is >= FirstKittyFunctionalKey and <= LastKittyFunctionalKey ? Ignored : null;
    }

    /**
    * <summary>
    * Maps a key reported by its Unicode code point (the kitty protocol and modifyOtherKeys),
    * including the kitty protocol's private-use codes for F13 and up and the keypad.
    * </summary>
    * <param name="codePoint">The code point.</param>
    * <param name="modifiers">The modifiers.</param>
    * <returns>The key, <see cref="Ignored"/> for keys termde does not use (Caps Lock, media and modifier keys), or null when invalid.</returns>
    */
    private static TerminalInput? CodePointKey(int codePoint, KeyModifiers modifiers)
    {
        switch (codePoint)
        {
            case 8 or 127:
                return Key("backspace", modifiers);
            case 9:
                return Key("tab", modifiers);
            case 13:
                return Key("enter", modifiers);
            case 27:
                return Key("escape", modifiers);
            case >= KittyF13 and < KittyF13 + 12:
                return Key($"f{codePoint - KittyF13 + 13}", modifiers);
            case >= KittyKeypad0 and < KittyKeypad0 + 10:
                return Key(((char)('0' + codePoint - KittyKeypad0)).ToString(), modifiers);
            case >= KittyKeypad0 + 10 and < KittyKeypad0 + 10 + 18:
                return Key(KittyKeypadKeys[codePoint - KittyKeypad0 - 10], modifiers);
            case >= FirstKittyFunctionalKey and <= LastKittyFunctionalKey:
                return Ignored;
        }

        return Rune.IsValid(codePoint) && !Rune.IsControl(new Rune(codePoint))
            ? new TerminalInput.Key(new KeyChord(new Rune(codePoint).ToString(), modifiers))
            : null;
    }

    /**
    * <summary>
    * Parses an SGR mouse report: "button;column;row", pressed or released.
    * </summary>
    * <param name="parameters">The parameters after '&lt;'.</param>
    * <param name="pressed">True for the final byte 'M' (press or motion), false for 'm' (release).</param>
    * <returns>The mouse event, or null when malformed.</returns>
    */
    private static TerminalInput.Mouse? ParseSgrMouse(string parameters, bool pressed)
    {
        string[] fields = parameters.Split(';');
        if (fields.Length != 3)
        {
            return null;
        }

        int code = ParseNumber(fields[0], -1);
        int column = ParseNumber(fields[1], 0);
        int row = ParseNumber(fields[2], 0);
        return code < 0 || column < 1 || row < 1 ? null : Mouse(code, pressed, column - 1, row - 1);
    }

    /**
    * <summary>
    * Parses a legacy (X10 encoded) mouse report: CSI M and three bytes, each a value plus 32.
    * Terminals send it when they do not support SGR reports.
    * </summary>
    * <param name="input">The bytes, starting with Escape '[' 'M'.</param>
    * <param name="output">Receives the event.</param>
    * <returns>The bytes used, or 0 when more are needed.</returns>
    */
    private static int ParseLegacyMouse(ReadOnlySpan<byte> input, List<TerminalInput> output)
    {
        if (input.Length < 6)
        {
            return 0;
        }

        if (input[3] < 32 || input[4] < 33 || input[5] < 33)
        {
            output.Add(new TerminalInput.Unrecognized(Printable(input[..6])));
            return 6;
        }

        // Button bits 3 without motion or wheel mean a release, of a button the report does not say
        int code = input[3] - 32;
        bool released = (code & 3) == 3 && (code & 96) == 0;
        output.Add(Mouse(code, !released, input[4] - 33, input[5] - 33));
        return 6;
    }

    /**
    * <summary>
    * Builds a mouse event from the button code of a report.
    * </summary>
    * <param name="code">The code: button bits 0 and 1, Shift 4, Alt 8, Ctrl 16, motion 32, wheel 64.</param>
    * <param name="pressed">False for a release.</param>
    * <param name="column">The column, from 0.</param>
    * <param name="row">The row, from 0.</param>
    * <returns>The event.</returns>
    */
    private static TerminalInput.Mouse Mouse(int code, bool pressed, int column, int row)
    {
        KeyModifiers modifiers = KeyModifiers.None;
        modifiers |= (code & 4) != 0 ? KeyModifiers.Shift : KeyModifiers.None;
        modifiers |= (code & 8) != 0 ? KeyModifiers.Alt : KeyModifiers.None;
        modifiers |= (code & 16) != 0 ? KeyModifiers.Ctrl : KeyModifiers.None;
        int buttonBits = code & 3;

        if ((code & 64) != 0)
        {
            MouseButton direction = buttonBits switch
            {
                0 => MouseButton.WheelUp,
                1 => MouseButton.WheelDown,
                2 => MouseButton.WheelLeft,
                _ => MouseButton.WheelRight,
            };
            return new TerminalInput.Mouse(MouseAction.Press, direction, column, row, modifiers);
        }

        MouseButton button = buttonBits switch
        {
            0 => MouseButton.Left,
            1 => MouseButton.Middle,
            2 => MouseButton.Right,
            _ => MouseButton.None,
        };

        MouseAction action = (code & 32) != 0
            ? button == MouseButton.None ? MouseAction.Move : MouseAction.Drag
            : pressed ? MouseAction.Press : MouseAction.Release;
        return new TerminalInput.Mouse(action, button, column, row, modifiers);
    }

    /**
    * <summary>
    * Parses the Linux console's F1 to F5: Escape '[' '[' and a letter from A to E.
    * </summary>
    * <param name="input">The bytes, starting with Escape '[' '['.</param>
    * <param name="output">Receives the event.</param>
    * <returns>The bytes used, or 0 when more are needed.</returns>
    */
    private static int ParseLinuxConsoleKey(ReadOnlySpan<byte> input, List<TerminalInput> output)
    {
        if (input.Length < 4)
        {
            return 0;
        }

        output.Add(input[3] is >= (byte)'A' and <= (byte)'E'
            ? Key($"f{input[3] - 'A' + 1}", KeyModifiers.None)
            : new TerminalInput.Unrecognized(Printable(input[..4])));
        return 4;
    }

    /**
    * <summary>
    * Parses an SS3 sequence (Escape, 'O', an optional modifier digit, and a key), which
    * terminals send for arrows, Home, End, F1 to F4, and the keypad in application mode.
    * </summary>
    * <param name="input">The bytes, starting with Escape 'O'.</param>
    * <param name="output">Receives the event.</param>
    * <returns>The bytes used, or 0 when more are needed.</returns>
    */
    private static int ParseSs3(ReadOnlySpan<byte> input, List<TerminalInput> output)
    {
        int index = 2;
        KeyModifiers modifiers = KeyModifiers.None;
        if (input.Length > index && char.IsAsciiDigit((char)input[index]))
        {
            modifiers = FromModifierParameter(input[index] - '0');
            index++;
        }

        if (input.Length <= index)
        {
            return 0;
        }

        // Not a key sequence: the Escape was Alt with 'O' (Alt+Shift+O)
        byte final = input[index];
        if (final is < 0x40 or > 0x7E)
        {
            output.Add(Key("O", KeyModifiers.Alt));
            return 2;
        }

        string? key = (char)final switch
        {
            'A' => "up",
            'B' => "down",
            'C' => "right",
            'D' => "left",
            'H' => "home",
            'F' => "end",
            'P' => "f1",
            'Q' => "f2",
            'R' => "f3",
            'S' => "f4",
            'M' => "enter",
            'I' => "tab",
            'X' => "=",
            'j' => "*",
            'k' => "+",
            'l' => ",",
            'm' => "-",
            'n' => ".",
            'o' => "/",
            >= 'p' and <= 'y' => ((char)('0' + final - 'p')).ToString(),
            _ => null,
        };

        output.Add(key is null ? new TerminalInput.Unrecognized(Printable(input[..(index + 1)])) : Key(key, modifiers));
        return index + 1;
    }

    /**
    * <summary>
    * Parses a control string (DCS, OSC, or APC), which ends with ST (Escape '\')
    * or BEL. Terminals send them as replies, such as the terminal's version or a clipboard
    * read; termde does not use any yet.
    * </summary>
    * <param name="input">The bytes, starting with Escape and the string's introducer.</param>
    * <param name="output">Receives the event.</param>
    * <returns>The bytes used, or 0 when more are needed.</returns>
    */
    private static int ParseString(ReadOnlySpan<byte> input, List<TerminalInput> output)
    {
        for (int index = 2; index < input.Length; index++)
        {
            if (input[index] == Bel)
            {
                output.Add(new TerminalInput.Unrecognized(Printable(input[..(index + 1)])));
                return index + 1;
            }

            if (input[index] != Esc)
            {
                continue;
            }

            if (index + 1 >= input.Length)
            {
                break;
            }

            // An Escape other than ST cancels the string
            int length = input[index + 1] == (byte)'\\' ? index + 2 : index;
            output.Add(new TerminalInput.Unrecognized(Printable(input[..length])));
            return length;
        }

        return GiveUpWhenTooLong(input, MaxStringLength, output);
    }

    /**
    * <summary>
    * Waits for the rest of an unfinished sequence, unless it is already too long to be one.
    * </summary>
    * <param name="input">The unfinished sequence.</param>
    * <param name="limit">The longest it may be.</param>
    * <param name="output">Receives the sequence as unrecognized when too long.</param>
    * <returns>0 to wait, or the bytes used.</returns>
    */
    private static int GiveUpWhenTooLong(ReadOnlySpan<byte> input, int limit, List<TerminalInput> output)
    {
        if (input.Length <= limit)
        {
            return 0;
        }

        output.Add(new TerminalInput.Unrecognized(Printable(input[..Math.Min(input.Length, 64)]) + "..."));
        return input.Length;
    }

    /**
    * <summary>
    * Converts an xterm modifier parameter (1 plus a bit mask) to modifiers; Hyper, Meta,
    * Caps Lock, and Num Lock are left out.
    * </summary>
    * <param name="value">The parameter.</param>
    * <returns>The modifiers.</returns>
    */
    private static KeyModifiers FromModifierParameter(int value)
    {
        return (KeyModifiers)(Math.Max(0, value - 1) & 0b1111);
    }

    /**
    * <summary>
    * Parses a decimal number of ASCII digits.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="fallback">The value when the text is empty or not a number.</param>
    * <returns>The number.</returns>
    */
    private static int ParseNumber(string text, int fallback)
    {
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int value) ? value : fallback;
    }

    /**
    * <summary>
    * Creates a key event.
    * </summary>
    * <param name="key">The key name or character.</param>
    * <param name="modifiers">The modifiers.</param>
    * <returns>The event.</returns>
    */
    private static TerminalInput.Key Key(string key, KeyModifiers modifiers)
    {
        return new TerminalInput.Key(new KeyChord(key, modifiers));
    }
}

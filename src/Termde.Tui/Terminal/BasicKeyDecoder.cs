/**
* BasicKeyDecoder.cs
* Author: Eric Hooks, 2026
* Purpose: Turns the simplest terminal input into key chords: single control bytes (Ctrl+letter,
* Tab, Enter, Backspace, a lone Escape) and UTF-8 text. Escape sequences (arrows, function
* keys, Alt chords, mouse) are skipped. The input-pipeline feature replaces it with the full
* VT input parser.
*/

using System.Buffers;
using System.Text;
using Termde.Sdk.Keys;

namespace Termde.Tui.Terminal;

/**
* <summary>
* Decodes raw terminal input bytes into key chords, keeping a UTF-8 character split across
* two reads. Not thread-safe: used on the frontend's loop thread.
* </summary>
*/
internal sealed class BasicKeyDecoder
{
    /** <summary>The escape byte, which starts escape sequences.</summary> */
    private const byte Escape = 0x1B;

    /** <summary>The start of a UTF-8 character left incomplete by the previous read.</summary> */
    private readonly List<byte> _incomplete = [];

    /**
    * <summary>
    * Decodes one read of terminal input.
    * </summary>
    * <param name="bytes">The bytes read.</param>
    * <param name="skipped">The number of bytes of escape sequences or invalid UTF-8 skipped.</param>
    * <returns>The keys, in order.</returns>
    */
    public IReadOnlyList<KeyChord> Decode(ReadOnlySpan<byte> bytes, out int skipped)
    {
        List<KeyChord> keys = [];
        skipped = 0;

        byte[]? joined = null;
        if (_incomplete.Count > 0)
        {
            joined = [.. _incomplete, .. bytes];
            bytes = joined;
            _incomplete.Clear();
        }

        int index = 0;
        while (index < bytes.Length)
        {
            byte value = bytes[index];
            if (value == Escape)
            {
                // A lone Escape is the Escape key; anything after it in the same read is an
                // escape sequence, which the input pipeline will parse
                if (index == bytes.Length - 1)
                {
                    keys.Add(new KeyChord("escape"));
                }
                else
                {
                    skipped += bytes.Length - index;
                }

                break;
            }

            if (value < 0x20 || value == 0x7F)
            {
                keys.Add(DecodeControl(value));
                index++;
                continue;
            }

            OperationStatus status = Rune.DecodeFromUtf8(bytes[index..], out Rune rune, out int consumed);
            if (status == OperationStatus.NeedMoreData)
            {
                _incomplete.AddRange(bytes[index..]);
                break;
            }

            if (status == OperationStatus.Done && !Rune.IsControl(rune))
            {
                keys.Add(new KeyChord(rune.ToString()));
            }
            else
            {
                skipped += consumed;
            }

            index += consumed;
        }

        return keys;
    }

    /**
    * <summary>
    * Decodes a control byte as the legacy encoding defines it.
    * </summary>
    * <param name="value">A byte below 0x20, or 0x7F.</param>
    * <returns>The key.</returns>
    */
    private static KeyChord DecodeControl(byte value)
    {
        return value switch
        {
            0x00 => new KeyChord("space", KeyModifiers.Ctrl),
            0x09 => new KeyChord("tab"),
            0x0D => new KeyChord("enter"),
            0x7F => new KeyChord("backspace"),

            // 0x08 is also what most terminals send for Ctrl+Backspace (findings/0011)
            >= 0x01 and <= 0x1A => new KeyChord(((char)('a' + value - 1)).ToString(), KeyModifiers.Ctrl),
            0x1C => new KeyChord("\\", KeyModifiers.Ctrl),
            0x1D => new KeyChord("]", KeyModifiers.Ctrl),
            0x1E => new KeyChord("^", KeyModifiers.Ctrl),
            _ => new KeyChord("_", KeyModifiers.Ctrl),
        };
    }
}

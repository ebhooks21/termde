/**
* KeyChordLimits.cs
* Author: Eric Hooks, 2026
* Purpose: Knows which key chords terminals cannot tell apart from others, or never send, and
* which ones window managers and terminals tend to keep for themselves (findings/0011), so
* bindings to them can be reported and kept out of the defaults.
*/

using Termde.Sdk.Keys;

namespace Termde.Core.Keymaps;

/**
* <summary>
* What terminals and window managers do to key chords.
* </summary>
*/
public static class KeyChordLimits
{
    /** <summary>Ctrl, Alt, and Super.</summary> */
    private const KeyModifiers CommandModifiers = KeyModifiers.Ctrl | KeyModifiers.Alt | KeyModifiers.Super;

    /**
    * <summary>
    * Describes why a chord may not arrive as itself in a terminal, or returns null when it
    * does. The legacy encoding most terminals use cannot express every chord: some arrive as
    * another chord, and some only with the kitty keyboard protocol.
    * </summary>
    * <param name="chord">The chord.</param>
    * <param name="neverArrives">True when the chord cannot arrive at all, even with the kitty keyboard protocol.</param>
    * <returns>The reason, as a sentence, or null.</returns>
    */
    public static string? DescribeTerminalLimit(KeyChord chord, out bool neverArrives)
    {
        neverArrives = false;
        KeyModifiers modifiers = chord.Modifiers;
        string key = chord.Key;

        // A shifted character arrives as the character it types: shift+1 is "!"
        if (!chord.IsNamedKey && (modifiers & KeyModifiers.Shift) != 0 && (modifiers & CommandModifiers) == 0)
        {
            neverArrives = true;
            return "Terminals send the character a shifted key types instead (such as '!' for shift+1): bind that character.";
        }

        if ((modifiers & KeyModifiers.Super) != 0)
        {
            return "Only terminals using the kitty keyboard protocol report Super.";
        }

        if (SentInstead(chord) is { } sentAs)
        {
            return $"Most terminals send {chord} as {sentAs}, unless they use the kitty keyboard protocol.";
        }

        if (modifiers == KeyModifiers.Ctrl && key.Length == 1 && char.IsAsciiDigit(key[0]))
        {
            return $"Most terminals send no key of its own for {chord}, unless they use the kitty keyboard protocol.";
        }

        return null;
    }

    /**
    * <summary>
    * Gets the chord most terminals send in place of one their legacy encoding cannot
    * express, unless they use the kitty keyboard protocol: ctrl+i arrives as tab,
    * ctrl+shift+p as ctrl+p, and ctrl+6 as ctrl+^ (Ctrl+2 to Ctrl+8 send the control
    * characters of the old terminals' keyboards). A command bound to both chords works in
    * every terminal.
    * </summary>
    * <param name="chord">The chord.</param>
    * <returns>The chord sent instead; null when the chord arrives as itself, or as no key of its own.</returns>
    */
    public static KeyChord? SentInstead(KeyChord chord)
    {
        KeyModifiers modifiers = chord.Modifiers;
        string key = chord.Key;
        if (modifiers == (KeyModifiers.Ctrl | KeyModifiers.Shift) && !chord.IsNamedKey)
        {
            return new KeyChord(key, KeyModifiers.Ctrl);
        }

        string? sentAs = (key, modifiers) switch
        {
            ("i", KeyModifiers.Ctrl) => "tab",
            ("m", KeyModifiers.Ctrl) => "enter",
            ("[", KeyModifiers.Ctrl) => "escape",
            ("backspace", KeyModifiers.Ctrl) => "ctrl+h",
            ("enter" or "escape", KeyModifiers.Ctrl or KeyModifiers.Shift) => key,
            ("tab", KeyModifiers.Ctrl) => key,
            ("backspace" or "space", KeyModifiers.Shift) => key,
            ("2", KeyModifiers.Ctrl) => "ctrl+space",
            ("3", KeyModifiers.Ctrl) => "escape",
            ("4", KeyModifiers.Ctrl) => "ctrl+\\",
            ("5", KeyModifiers.Ctrl) => "ctrl+]",
            ("6", KeyModifiers.Ctrl) => "ctrl+^",
            ("7", KeyModifiers.Ctrl) => "ctrl+_",
            ("8", KeyModifiers.Ctrl) => "backspace",
            _ => null,
        };
        return sentAs is null ? null : KeyChord.Parse(sentAs);
    }

    /**
    * <summary>
    * Checks whether a chord uses modifiers that window managers and terminals often keep for
    * themselves: Alt (the modifier of i3 and other tiling window managers), Ctrl+Shift
    * (terminals' tabs, panes, palettes, copy and paste), and Super (the desktop's). Default
    * bindings with such a chord must have an alternative without one.
    * </summary>
    * <param name="chord">The chord.</param>
    * <returns>True when the chord uses Alt, Ctrl+Shift, or Super.</returns>
    */
    public static bool IsOftenTaken(KeyChord chord)
    {
        KeyModifiers modifiers = chord.Modifiers;
        return (modifiers & (KeyModifiers.Alt | KeyModifiers.Super)) != 0
            || (modifiers & (KeyModifiers.Ctrl | KeyModifiers.Shift)) == (KeyModifiers.Ctrl | KeyModifiers.Shift);
    }
}

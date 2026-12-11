/**
* KeyChord.cs
* Author: Eric Hooks, 2026
* Purpose: One key press with its modifiers (such as ctrl+s or shift+tab), in one canonical
* form, so key bindings from code, configuration, and the terminal compare equal.
*/

using System.Collections.Frozen;
using System.Text;

namespace Termde.Sdk.Keys;

/**
* <summary>
* Modifier keys held during a key press.
* </summary>
*/
[Flags]
public enum KeyModifiers
{
    /** <summary>No modifier.</summary> */
    None = 0,

    /** <summary>Shift.</summary> */
    Shift = 1,

    /** <summary>Alt (Option on macOS, Meta in Emacs terms).</summary> */
    Alt = 2,

    /** <summary>Ctrl.</summary> */
    Ctrl = 4,

    /** <summary>Super (the Windows or Command key); only terminals with the kitty keyboard protocol report it.</summary> */
    Super = 8,
}

/**
* <summary>
* One key press with its modifiers. The key is either a named key ("enter", "tab", "up",
* "f5", "space", and so on) or a single character ("a", "G", "/", "é").
* <para>
* A letter's case carries Shift when no other modifier is held: "G" is Shift+g, so binding
* "G" and binding "shift+g" mean the same, as in Vim. With Ctrl, Alt, or Super the letter
* is lowercase and Shift is a modifier: ctrl+shift+s.
* </para>
* <para>
* Text form: modifiers then the key, joined with "+", in the order ctrl, alt, shift, super,
* such as "ctrl+shift+s", "alt+enter", "G", "shift+tab", or "ctrl++" for Ctrl and the plus key.
* </para>
* </summary>
*/
public readonly record struct KeyChord
{
    /** <summary>The named keys by every accepted spelling, lowercase, mapped to their canonical name.</summary> */
    private static readonly FrozenDictionary<string, string> KeyNames = CreateKeyNames();

    /** <summary>The modifiers by every accepted spelling, lowercase.</summary> */
    private static readonly FrozenDictionary<string, KeyModifiers> ModifierNames = new Dictionary<string, KeyModifiers>(StringComparer.Ordinal)
    {
        ["ctrl"] = KeyModifiers.Ctrl,
        ["control"] = KeyModifiers.Ctrl,
        ["alt"] = KeyModifiers.Alt,
        ["meta"] = KeyModifiers.Alt,
        ["option"] = KeyModifiers.Alt,
        ["shift"] = KeyModifiers.Shift,
        ["super"] = KeyModifiers.Super,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /** <summary>Ctrl, Alt, and Super: the modifiers that make a letter's case irrelevant.</summary> */
    private const KeyModifiers CommandModifiers = KeyModifiers.Ctrl | KeyModifiers.Alt | KeyModifiers.Super;

    /** <summary>Every defined modifier.</summary> */
    private const KeyModifiers AllModifiers = KeyModifiers.Shift | CommandModifiers;

    /**
    * <summary>
    * Creates a chord, normalizing it: named keys take their canonical name, a space
    * character becomes "space", and a letter's case and Shift are combined as described
    * for <see cref="KeyChord"/> (so an uppercase letter with Ctrl means Ctrl+Shift).
    * </summary>
    * <param name="key">A named key (any accepted spelling, any case) or a single character.</param>
    * <param name="modifiers">The modifiers held.</param>
    * <exception cref="ArgumentException">The key is empty, unknown, a control character, or more than one character.</exception>
    */
    public KeyChord(string key, KeyModifiers modifiers = KeyModifiers.None)
    {
        if (!TryNormalize(key, modifiers, out string normalizedKey, out KeyModifiers normalizedModifiers, out string error))
        {
            throw new ArgumentException(error, nameof(key));
        }

        Key = normalizedKey;
        Modifiers = normalizedModifiers;
    }

    /** <summary>The key: a canonical named key such as "enter", or a single character.</summary> */
    public string Key { get; }

    /** <summary>The modifiers held.</summary> */
    public KeyModifiers Modifiers { get; }

    /** <summary>True when the key is a named key rather than a character.</summary> */
    public bool IsNamedKey => Key is not null && KeyNames.ContainsKey(Key);

    /**
    * <summary>
    * The text the key types: its character when no modifier is held (a letter's case
    * carries Shift), or a space for the space key alone or with Shift; null for the other
    * named keys and for chords with a modifier, which are commands rather than text.
    * </summary>
    */
    public string? Text => Key switch
    {
        null => null,
        "space" when (Modifiers & ~KeyModifiers.Shift) == KeyModifiers.None => " ",
        _ when Modifiers != KeyModifiers.None || IsNamedKey => null,
        _ => Key,
    };

    /** <summary>The canonical names of the named keys.</summary> */
    public static IEnumerable<string> NamedKeys => KeyNames.Values.Where(name => name.Length > 1).Distinct(StringComparer.Ordinal);

    /**
    * <summary>
    * Parses a chord from its text form. Modifier and named key names are not case-sensitive;
    * a letter with Ctrl, Alt, or Super is not either ("Ctrl+S" is ctrl+s, and Shift must be
    * written), while a letter alone keeps its case ("G" is Shift+g).
    * </summary>
    * <param name="text">The text, such as "ctrl+shift+s".</param>
    * <returns>The chord.</returns>
    * <exception cref="FormatException">The text is not a valid chord; the message says why.</exception>
    */
    public static KeyChord Parse(string text)
    {
        return TryParse(text, out KeyChord chord, out string error) ? chord : throw new FormatException(error);
    }

    /**
    * <summary>
    * Parses a chord from its text form, as <see cref="Parse"/> does, without throwing.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="chord">The chord, when the text is valid.</param>
    * <param name="error">Why the text is not valid, otherwise empty.</param>
    * <returns>True when the text is a valid chord.</returns>
    */
    public static bool TryParse(string? text, out KeyChord chord, out string error)
    {
        chord = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            error = "The key is empty.";
            return false;
        }

        text = text.Trim();
        if (text.Any(char.IsWhiteSpace))
        {
            error = $"'{text}' contains a space: a chord is one key with its modifiers.";
            return false;
        }

        // The plus key itself: "+", or "ctrl++"
        string keyPart;
        string[] modifierParts;
        if (text == "+")
        {
            keyPart = "+";
            modifierParts = [];
        }
        else if (text.EndsWith("++", StringComparison.Ordinal))
        {
            keyPart = "+";
            modifierParts = text[..^2].Split('+');
        }
        else
        {
            string[] parts = text.Split('+');
            keyPart = parts[^1];
            modifierParts = parts[..^1];
        }

        if (keyPart.Length == 0 || modifierParts.Any(part => part.Length == 0))
        {
            error = $"'{text}' has an empty part: write modifiers and a key joined with '+', such as 'ctrl+s'.";
            return false;
        }

        KeyModifiers modifiers = KeyModifiers.None;
        foreach (string part in modifierParts)
        {
            if (!ModifierNames.TryGetValue(part.ToLowerInvariant(), out KeyModifiers modifier))
            {
                error = $"Unknown modifier '{part}' in '{text}': use ctrl, alt, shift, or super.";
                return false;
            }

            modifiers |= modifier;
        }

        if (ModifierNames.ContainsKey(keyPart.ToLowerInvariant()))
        {
            error = $"'{text}' has no key, only modifiers: add the key, such as '{text}+s'.";
            return false;
        }

        // With Ctrl, Alt, or Super a letter's case is not significant: Shift must be written
        if ((modifiers & CommandModifiers) != 0 && !KeyNames.ContainsKey(keyPart.ToLowerInvariant()))
        {
            keyPart = keyPart.ToLowerInvariant();
        }

        if (!TryNormalize(keyPart, modifiers, out string key, out KeyModifiers normalized, out error))
        {
            if (modifierParts.Length == 0 && keyPart.Length > 1 && keyPart.All(char.IsLetter))
            {
                // "gg" is a common mistake for the sequence "g g"
                error = $"Unknown key '{keyPart}': separate the keys of a sequence with spaces, such as '{string.Join(' ', keyPart.ToCharArray())}'.";
            }
            else if (text != keyPart)
            {
                error = $"{error.TrimEnd('.')} in '{text}'.";
            }

            return false;
        }

        chord = new KeyChord(key, normalized);
        return true;
    }

    /**
    * <summary>
    * Returns the chord's text form, such as "ctrl+shift+s".
    * </summary>
    * <returns>The text form, which <see cref="Parse"/> reads back as the same chord.</returns>
    */
    public override string ToString()
    {
        StringBuilder text = new();
        AppendModifier(text, KeyModifiers.Ctrl, "ctrl");
        AppendModifier(text, KeyModifiers.Alt, "alt");
        AppendModifier(text, KeyModifiers.Shift, "shift");
        AppendModifier(text, KeyModifiers.Super, "super");
        return text.Append(Key).ToString();
    }

    /**
    * <summary>
    * Appends a modifier's name and "+" when it is held.
    * </summary>
    * <param name="text">The text being built.</param>
    * <param name="modifier">The modifier.</param>
    * <param name="name">Its name.</param>
    */
    private void AppendModifier(StringBuilder text, KeyModifiers modifier, string name)
    {
        if ((Modifiers & modifier) != 0)
        {
            text.Append(name).Append('+');
        }
    }

    /**
    * <summary>
    * Normalizes a key and its modifiers.
    * </summary>
    * <param name="key">The key as given.</param>
    * <param name="modifiers">The modifiers as given.</param>
    * <param name="normalizedKey">The canonical key.</param>
    * <param name="normalizedModifiers">The modifiers, with Shift folded into or out of a letter.</param>
    * <param name="error">Why the key is not valid, otherwise empty.</param>
    * <returns>True when the key is valid.</returns>
    */
    private static bool TryNormalize(string? key, KeyModifiers modifiers, out string normalizedKey, out KeyModifiers normalizedModifiers, out string error)
    {
        normalizedKey = string.Empty;
        normalizedModifiers = modifiers;
        error = string.Empty;

        if ((modifiers & ~AllModifiers) != 0)
        {
            error = $"Unknown modifier value {(int)modifiers}.";
            return false;
        }

        if (string.IsNullOrEmpty(key))
        {
            error = "The key is empty.";
            return false;
        }

        if (KeyNames.TryGetValue(key.ToLowerInvariant(), out string? named))
        {
            // A spelled-out plus ("plus") is the character key "+"
            key = named;
            if (named.Length > 1)
            {
                normalizedKey = named;
                return true;
            }
        }

        if (Rune.DecodeFromUtf16(key, out Rune rune, out int length) != System.Buffers.OperationStatus.Done || length != key.Length)
        {
            error = $"Unknown key '{key}'.";
            return false;
        }

        if (Rune.IsControl(rune))
        {
            error = $"The control character U+{rune.Value:X4} is not a key: use its name, such as 'tab' or 'enter'.";
            return false;
        }

        Rune upper = Rune.ToUpperInvariant(rune);
        Rune lower = Rune.ToLowerInvariant(rune);
        if (Rune.IsLetter(rune) && upper != lower)
        {
            if ((modifiers & CommandModifiers) != 0)
            {
                if (rune == upper)
                {
                    normalizedModifiers |= KeyModifiers.Shift;
                }

                rune = lower;
            }
            else if ((modifiers & KeyModifiers.Shift) != 0)
            {
                rune = upper;
                normalizedModifiers &= ~KeyModifiers.Shift;
            }
        }

        normalizedKey = rune.ToString();
        return true;
    }

    /**
    * <summary>
    * Builds the table of named keys and their accepted spellings.
    * </summary>
    * <returns>The table.</returns>
    */
    private static FrozenDictionary<string, string> CreateKeyNames()
    {
        Dictionary<string, string> names = new(StringComparer.Ordinal);
        foreach (string name in new[] { "escape", "enter", "tab", "backspace", "delete", "insert", "home", "end", "pageup", "pagedown", "up", "down", "left", "right", "space" })
        {
            names[name] = name;
        }

        for (int number = 1; number <= 24; number++)
        {
            string name = $"f{number}";
            names[name] = name;
        }

        names["esc"] = "escape";
        names["return"] = "enter";
        names["del"] = "delete";
        names["ins"] = "insert";
        names["pgup"] = "pageup";
        names["pgdn"] = "pagedown";
        names[" "] = "space";
        names["plus"] = "+";
        return names.ToFrozenDictionary(StringComparer.Ordinal);
    }
}

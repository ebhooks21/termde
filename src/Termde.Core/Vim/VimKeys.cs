/**
* VimKeys.cs
* Author: Eric Hooks, 2026
* Purpose: Keys as text and back, so a recorded macro is an ordinary register: it can be put
* in a file, changed there, copied back, and played.
*/

using System.Text;
using Termde.Sdk.Keys;

namespace Termde.Core.Vim;

/**
* <summary>
* Writes keys as text: a key that types a character as that character, Enter as a line break,
* Escape and Ctrl with a letter as their control characters, as in Vim, and any other key by
* its name between two marks.
* </summary>
*/
internal static class VimKeys
{
    /** <summary>What goes around the name of a key that has no character; the control character Vim uses for the same.</summary> */
    private const char Mark = '\u0080';

    /** <summary>The control characters that are keys of their own.</summary> */
    private static readonly (string Key, char Character)[] Controls = [("enter", '\n'), ("tab", '\t'), ("escape", '\u001b'), ("backspace", '\b')];

    /**
    * <summary>
    * Writes keys as text.
    * </summary>
    * <param name="keys">The keys.</param>
    * <returns>The text.</returns>
    */
    public static string Write(IEnumerable<KeyChord> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        StringBuilder text = new();
        foreach (KeyChord key in keys)
        {
            if (key.Text is { } typed)
            {
                text.Append(typed);
            }
            else if (Array.Find(Controls, control => key.Modifiers == KeyModifiers.None && control.Key == key.Key) is { Key: not null } named)
            {
                text.Append(named.Character);
            }
            else if (key.Modifiers == KeyModifiers.Ctrl && key.Key is [>= 'a' and <= 'z' and not ('h' or 'i' or 'j' or 'm') and char letter])
            {
                text.Append((char)(letter - 'a' + 1));
            }
            else
            {
                text.Append(Mark).Append(key).Append(Mark);
            }
        }

        return text.ToString();
    }

    /**
    * <summary>
    * Reads keys from text. What is no key is left out.
    * </summary>
    * <param name="text">The text.</param>
    * <returns>The keys.</returns>
    */
    public static IReadOnlyList<KeyChord> Read(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        List<KeyChord> keys = [];
        for (int index = 0; index < text.Length; index++)
        {
            char character = text[index];
            string name;
            if (character == Mark && text.IndexOf(Mark, index + 1) is > 0 and int end)
            {
                name = text[(index + 1)..end];
                index = end;
            }
            else if (character == '\r')
            {
                name = "enter";
            }
            else if (Array.Find(Controls, control => control.Character == character) is { Key: { } named })
            {
                name = named;
            }
            else if (character is >= '\u0001' and <= '\u001a')
            {
                name = $"ctrl+{(char)('a' + character - 1)}";
            }
            else if (char.IsHighSurrogate(character) && index + 1 < text.Length)
            {
                name = text.Substring(index, 2);
                index++;
            }
            else
            {
                name = character == ' ' ? "space" : character.ToString();
            }

            if (KeyChord.TryParse(name, out KeyChord key, out _))
            {
                keys.Add(key);
            }
        }

        return keys;
    }
}

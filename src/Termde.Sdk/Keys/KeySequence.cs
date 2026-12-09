/**
* KeySequence.cs
* Author: Eric Hooks, 2026
* Purpose: One or more key chords pressed one after another, such as "ctrl+k ctrl+s" or
* Vim's "g g", which a key binding is made of.
*/

namespace Termde.Sdk.Keys;

/**
* <summary>
* Chords pressed in order. Text form: the chords' text forms separated by spaces, such as
* "ctrl+k ctrl+s" or "g g". Instances are immutable and compare by their chords.
* </summary>
*/
public sealed class KeySequence : IEquatable<KeySequence>
{
    /** <summary>The chords.</summary> */
    private readonly KeyChord[] _chords;

    /**
    * <summary>
    * Creates a sequence.
    * </summary>
    * <param name="chords">The chords, in order.</param>
    */
    public KeySequence(IEnumerable<KeyChord> chords)
    {
        ArgumentNullException.ThrowIfNull(chords);
        _chords = [.. chords];
    }

    /** <summary>The sequence without chords: no key pressed yet.</summary> */
    public static KeySequence Empty { get; } = new([]);

    /** <summary>The chords, in order.</summary> */
    public IReadOnlyList<KeyChord> Chords => _chords;

    /** <summary>The number of chords.</summary> */
    public int Count => _chords.Length;

    /**
    * <summary>
    * Parses a sequence from its text form.
    * </summary>
    * <param name="text">The text, such as "ctrl+k ctrl+s".</param>
    * <returns>The sequence.</returns>
    * <exception cref="FormatException">The text is not a valid sequence; the message says why.</exception>
    */
    public static KeySequence Parse(string text)
    {
        return TryParse(text, out KeySequence? sequence, out string error) ? sequence : throw new FormatException(error);
    }

    /**
    * <summary>
    * Parses a sequence from its text form without throwing.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="sequence">The sequence, when the text is valid.</param>
    * <param name="error">Why the text is not valid, otherwise empty.</param>
    * <returns>True when the text is a valid sequence.</returns>
    */
    public static bool TryParse(string? text, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out KeySequence? sequence, out string error)
    {
        sequence = null;
        string[] parts = (text ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            error = "The keys are empty.";
            return false;
        }

        List<KeyChord> chords = [];
        foreach (string part in parts)
        {
            if (!KeyChord.TryParse(part, out KeyChord chord, out error))
            {
                return false;
            }

            chords.Add(chord);
        }

        sequence = new KeySequence(chords);
        error = string.Empty;
        return true;
    }

    /**
    * <summary>
    * Returns this sequence followed by one more chord.
    * </summary>
    * <param name="chord">The chord.</param>
    * <returns>The longer sequence.</returns>
    */
    public KeySequence Append(KeyChord chord)
    {
        return new KeySequence([.. _chords, chord]);
    }

    /**
    * <summary>
    * Checks whether this sequence begins with another (or equals it).
    * </summary>
    * <param name="prefix">The possible beginning.</param>
    * <returns>True when the first chords of this sequence are those of <paramref name="prefix"/>.</returns>
    */
    public bool StartsWith(KeySequence prefix)
    {
        ArgumentNullException.ThrowIfNull(prefix);
        return prefix.Count <= Count && _chords.AsSpan(0, prefix.Count).SequenceEqual(prefix._chords);
    }

    /** <inheritdoc/> */
    public bool Equals(KeySequence? other)
    {
        return other is not null && _chords.AsSpan().SequenceEqual(other._chords);
    }

    /** <inheritdoc/> */
    public override bool Equals(object? obj)
    {
        return Equals(obj as KeySequence);
    }

    /** <inheritdoc/> */
    public override int GetHashCode()
    {
        HashCode hash = default;
        foreach (KeyChord chord in _chords)
        {
            hash.Add(chord);
        }

        return hash.ToHashCode();
    }

    /**
    * <summary>
    * Returns the text form, such as "ctrl+k ctrl+s".
    * </summary>
    * <returns>The text form, which <see cref="Parse"/> reads back as the same sequence.</returns>
    */
    public override string ToString()
    {
        return string.Join(' ', _chords);
    }

    /**
    * <summary>
    * Compares two sequences by their chords.
    * </summary>
    * <param name="left">The first sequence.</param>
    * <param name="right">The second sequence.</param>
    * <returns>True when both have the same chords, or both are null.</returns>
    */
    public static bool operator ==(KeySequence? left, KeySequence? right)
    {
        return left?.Equals(right) ?? right is null;
    }

    /**
    * <summary>
    * Compares two sequences by their chords.
    * </summary>
    * <param name="left">The first sequence.</param>
    * <param name="right">The second sequence.</param>
    * <returns>True when they differ.</returns>
    */
    public static bool operator !=(KeySequence? left, KeySequence? right)
    {
        return !(left == right);
    }
}

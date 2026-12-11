/**
* KeyChordTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for key chords and sequences: parsing, the canonical form, letter case and
* Shift, the plus key, the text a key types, error messages, and equality.
*/

using Termde.Sdk.Keys;

namespace Termde.Core.Tests.Keymaps;

/**
* <summary>
* Tests for <see cref="KeyChord"/> and <see cref="KeySequence"/>.
* </summary>
*/
public sealed class KeyChordTests
{
    /**
    * <summary>
    * Chords in any accepted spelling parse to one canonical form.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="canonical">Its canonical form.</param>
    */
    [Theory]
    [InlineData("ctrl+s", "ctrl+s")]
    [InlineData("Ctrl+S", "ctrl+s")]
    [InlineData("control+s", "ctrl+s")]
    [InlineData("shift+ctrl+s", "ctrl+shift+s")]
    [InlineData("ctrl+shift+S", "ctrl+shift+s")]
    [InlineData("super+shift+alt+ctrl+x", "ctrl+alt+shift+super+x")]
    [InlineData("meta+x", "alt+x")]
    [InlineData("option+x", "alt+x")]
    [InlineData("G", "G")]
    [InlineData("shift+g", "G")]
    [InlineData("shift+G", "G")]
    [InlineData("g", "g")]
    [InlineData("alt+G", "alt+g")]
    [InlineData("alt+shift+g", "alt+shift+g")]
    [InlineData("Esc", "escape")]
    [InlineData("ESCAPE", "escape")]
    [InlineData("return", "enter")]
    [InlineData("PgUp", "pageup")]
    [InlineData("pgdn", "pagedown")]
    [InlineData("del", "delete")]
    [InlineData("shift+tab", "shift+tab")]
    [InlineData("ctrl+F12", "ctrl+f12")]
    [InlineData("alt+enter", "alt+enter")]
    [InlineData("space", "space")]
    [InlineData("ctrl+space", "ctrl+space")]
    [InlineData("+", "+")]
    [InlineData("plus", "+")]
    [InlineData("ctrl++", "ctrl++")]
    [InlineData("ctrl+plus", "ctrl++")]
    [InlineData("ctrl+-", "ctrl+-")]
    [InlineData("/", "/")]
    [InlineData("ctrl+/", "ctrl+/")]
    [InlineData("é", "é")]
    [InlineData("É", "É")]
    [InlineData("shift+é", "É")]
    [InlineData("ctrl+É", "ctrl+é")]
    [InlineData("  ctrl+s  ", "ctrl+s")]
    public void ParsesToTheCanonicalForm(string text, string canonical)
    {
        KeyChord chord = KeyChord.Parse(text);

        Assert.Equal(canonical, chord.ToString());
        Assert.Equal(chord, KeyChord.Parse(chord.ToString()));
    }

    /**
    * <summary>
    * A chord built in code follows the same rules, so terminal input compares equal to
    * bindings: an uppercase letter with Ctrl means Ctrl+Shift, and a space is "space".
    * </summary>
    */
    [Fact]
    public void ConstructedChordsAreNormalizedLikeParsedOnes()
    {
        Assert.Equal(KeyChord.Parse("ctrl+shift+s"), new KeyChord("S", KeyModifiers.Ctrl));
        Assert.Equal(KeyChord.Parse("ctrl+s"), new KeyChord("s", KeyModifiers.Ctrl));
        Assert.Equal(KeyChord.Parse("G"), new KeyChord("g", KeyModifiers.Shift));
        Assert.Equal(KeyChord.Parse("space"), new KeyChord(" "));
        Assert.Equal(KeyChord.Parse("escape"), new KeyChord("Esc"));
        Assert.Equal(KeyChord.Parse("+"), new KeyChord("+"));
        Assert.NotEqual(KeyChord.Parse("g"), KeyChord.Parse("G"));
        Assert.True(new KeyChord("enter").IsNamedKey);
        Assert.False(new KeyChord("+").IsNamedKey);
        Assert.False(new KeyChord("e").IsNamedKey);
    }

    /**
    * <summary>
    * A key types its character alone (a capital letter carries Shift), and the space key a
    * space alone or with Shift; other named keys and chords with modifiers type nothing.
    * </summary>
    * <param name="text">The chord.</param>
    * <param name="expected">The text it types; null for none.</param>
    */
    [Theory]
    [InlineData("a", "a")]
    [InlineData("G", "G")]
    [InlineData("shift+g", "G")]
    [InlineData("é", "é")]
    [InlineData("!", "!")]
    [InlineData("+", "+")]
    [InlineData("space", " ")]
    [InlineData("shift+space", " ")]
    [InlineData("ctrl+space", null)]
    [InlineData("ctrl+a", null)]
    [InlineData("alt+a", null)]
    [InlineData("shift+1", null)]
    [InlineData("enter", null)]
    [InlineData("tab", null)]
    [InlineData("f1", null)]
    public void KeysTypeTheirText(string text, string? expected)
    {
        Assert.Equal(expected, KeyChord.Parse(text).Text);
        Assert.Null(default(KeyChord).Text);
    }

    /**
    * <summary>
    * Every named key, with every combination of modifiers, reads back as itself.
    * </summary>
    */
    [Fact]
    public void EveryNamedKeyRoundTrips()
    {
        KeyModifiers[] combinations = [.. Enumerable.Range(0, 16).Select(bits => (KeyModifiers)bits)];
        foreach (string key in KeyChord.NamedKeys)
        {
            foreach (KeyModifiers modifiers in combinations)
            {
                KeyChord chord = new(key, modifiers);
                Assert.Equal(chord, KeyChord.Parse(chord.ToString()));
                Assert.Equal(modifiers, chord.Modifiers);
            }
        }

        Assert.Contains("f24", KeyChord.NamedKeys);
        Assert.DoesNotContain("+", KeyChord.NamedKeys);
        Assert.DoesNotContain("esc", KeyChord.NamedKeys);
    }

    /**
    * <summary>
    * Invalid chords are refused with a message that says what is wrong.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="expected">A part of the message.</param>
    */
    [Theory]
    [InlineData("", "The key is empty.")]
    [InlineData("   ", "The key is empty.")]
    [InlineData("ctrl+", "has an empty part")]
    [InlineData("+ctrl", "has an empty part")]
    [InlineData("ctrl", "has no key, only modifiers: add the key, such as 'ctrl+s'.")]
    [InlineData("ctrl+shift", "has no key, only modifiers")]
    [InlineData("hyper+s", "Unknown modifier 'hyper' in 'hyper+s': use ctrl, alt, shift, or super.")]
    [InlineData("gg", "Unknown key 'gg': separate the keys of a sequence with spaces, such as 'g g'.")]
    [InlineData("ctrl+ks", "Unknown key 'ks' in 'ctrl+ks'.")]
    [InlineData("f25", "Unknown key 'f25'.")]
    [InlineData("ctrl+s x", "contains a space: a chord is one key with its modifiers.")]
    public void RefusesInvalidChords(string text, string expected)
    {
        Assert.False(KeyChord.TryParse(text, out _, out string error));
        Assert.Contains(expected, error, StringComparison.Ordinal);
        FormatException exception = Assert.Throws<FormatException>(() => KeyChord.Parse(text));
        Assert.Equal(error, exception.Message);
    }

    /**
    * <summary>
    * Building a chord from an invalid key throws.
    * </summary>
    */
    [Fact]
    public void RefusesInvalidKeysInCode()
    {
        Assert.Throws<ArgumentException>(() => new KeyChord("\t"));
        Assert.Throws<ArgumentException>(() => new KeyChord("ab"));
        Assert.Throws<ArgumentException>(() => new KeyChord(string.Empty));
        Assert.Throws<ArgumentException>(() => new KeyChord("a", (KeyModifiers)64));
    }

    /**
    * <summary>
    * Sequences parse from chords separated by any whitespace and compare by their chords.
    * </summary>
    */
    [Fact]
    public void SequencesParseAndCompare()
    {
        KeySequence sequence = KeySequence.Parse(" ctrl+k   Ctrl+S ");

        Assert.Equal("ctrl+k ctrl+s", sequence.ToString());
        Assert.Equal(2, sequence.Count);
        Assert.Equal(KeySequence.Parse("ctrl+k ctrl+s"), sequence);
        Assert.True(KeySequence.Parse("ctrl+k ctrl+s") == sequence);
        Assert.Equal(KeySequence.Parse("ctrl+k ctrl+s").GetHashCode(), sequence.GetHashCode());
        Assert.NotEqual(KeySequence.Parse("ctrl+s ctrl+k"), sequence);
        Assert.True(sequence.StartsWith(KeySequence.Parse("ctrl+k")));
        Assert.True(sequence.StartsWith(sequence));
        Assert.True(sequence.StartsWith(KeySequence.Empty));
        Assert.False(KeySequence.Parse("ctrl+k").StartsWith(sequence));
        Assert.Equal(sequence, KeySequence.Parse("ctrl+k").Append(KeyChord.Parse("ctrl+s")));
        Assert.Equal("g g", KeySequence.Parse("g g").ToString());
        Assert.Equal(0, KeySequence.Empty.Count);
    }

    /**
    * <summary>
    * Invalid sequences are refused with the problem of the chord that is wrong.
    * </summary>
    */
    [Fact]
    public void RefusesInvalidSequences()
    {
        Assert.False(KeySequence.TryParse("  ", out _, out string empty));
        Assert.Equal("The keys are empty.", empty);
        Assert.False(KeySequence.TryParse("ctrl+k ctrl+", out _, out string error));
        Assert.Contains("'ctrl+' has an empty part", error, StringComparison.Ordinal);
        Assert.Throws<FormatException>(() => KeySequence.Parse("gg"));
    }
}

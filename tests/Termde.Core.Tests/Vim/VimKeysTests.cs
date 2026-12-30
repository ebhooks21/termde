/**
* VimKeysTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for keys written as text and read back, as a macro in a register is.
*/

using Termde.Core.Vim;
using Termde.Sdk.Keys;

namespace Termde.Core.Tests.Vim;

/**
* <summary>
* Tests for <see cref="VimKeys"/>.
* </summary>
*/
public sealed class VimKeysTests
{
    /**
    * <summary>
    * Keys are the text Vim writes for them, and those Vim has no character for their name;
    * reading gives the keys again.
    * </summary>
    * <param name="keys">The keys, with commas between them.</param>
    * <param name="text">The text.</param>
    */
    [Theory]
    [InlineData("a,A,space,1", "aA 1")]
    [InlineData("escape,enter,tab,backspace", "\u001b\n\t\b")]
    [InlineData("ctrl+v,ctrl+a", "\u0016\u0001")]
    [InlineData("é,😀", "é😀")]
    [InlineData("left,shift+tab,x", "\u0080left\u0080\u0080shift+tab\u0080x")]
    [InlineData("ctrl+shift+z", "\u0080ctrl+shift+z\u0080")]
    public void WritesAndReadsKeys(string keys, string text)
    {
        KeyChord[] chords = [.. keys.Split(',').Select(KeyChord.Parse)];

        Assert.Equal(text, VimKeys.Write(chords));
        Assert.Equal(chords, VimKeys.Read(text));
    }

    /** <summary>A carriage return is Enter too, and what names no key is left out.</summary> */
    [Fact]
    public void ReadsWhatItCan()
    {
        Assert.Equal(["a", "enter", "b"], VimKeys.Read("a\r\u0080nokey\u0080b\0").Select(key => key.ToString()));
    }
}

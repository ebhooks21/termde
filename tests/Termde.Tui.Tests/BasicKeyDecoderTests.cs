/**
* BasicKeyDecoderTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the temporary key decoder: control bytes, text, characters split across
* reads, a lone Escape, and the escape sequences it skips.
*/

using Termde.Sdk.Keys;
using Termde.Tui.Terminal;

namespace Termde.Tui.Tests;

/**
* <summary>
* Tests for <see cref="BasicKeyDecoder"/>.
* </summary>
*/
public sealed class BasicKeyDecoderTests
{
    /** <summary>The decoder under test.</summary> */
    private readonly BasicKeyDecoder _decoder = new();

    /**
    * <summary>
    * Control bytes decode as the legacy encoding defines them.
    * </summary>
    * <param name="value">The byte.</param>
    * <param name="expected">The key.</param>
    */
    [Theory]
    [InlineData(0x11, "ctrl+q")]
    [InlineData(0x01, "ctrl+a")]
    [InlineData(0x1A, "ctrl+z")]
    [InlineData(0x03, "ctrl+c")]
    [InlineData(0x08, "ctrl+h")]
    [InlineData(0x0A, "ctrl+j")]
    [InlineData(0x09, "tab")]
    [InlineData(0x0D, "enter")]
    [InlineData(0x7F, "backspace")]
    [InlineData(0x00, "ctrl+space")]
    [InlineData(0x1C, "ctrl+\\")]
    [InlineData(0x1D, "ctrl+]")]
    [InlineData(0x1E, "ctrl+^")]
    [InlineData(0x1F, "ctrl+_")]
    [InlineData(0x1B, "escape")]
    public void DecodesControlBytes(byte value, string expected)
    {
        Assert.Equal([KeyChord.Parse(expected)], _decoder.Decode([value], out int skipped));
        Assert.Equal(0, skipped);
    }

    /**
    * <summary>
    * Text decodes character by character, with an uppercase letter as Shift and the space
    * as the space key.
    * </summary>
    */
    [Fact]
    public void DecodesText()
    {
        IReadOnlyList<KeyChord> keys = _decoder.Decode("Hé y!\u0011"u8, out int skipped);

        Assert.Equal(["H", "é", "space", "y", "!", "ctrl+q"], keys.Select(key => key.ToString()));
        Assert.Equal(0, skipped);
    }

    /**
    * <summary>
    * A character split across two reads is kept until its last byte arrives.
    * </summary>
    */
    [Fact]
    public void KeepsACharacterSplitAcrossReads()
    {
        byte[] bytes = "€"u8.ToArray();

        Assert.Empty(_decoder.Decode(bytes.AsSpan(0, 1), out _));
        Assert.Empty(_decoder.Decode(bytes.AsSpan(1, 1), out _));
        Assert.Equal([new KeyChord("€"), new KeyChord("x")], _decoder.Decode([bytes[2], (byte)'x'], out int skipped));
        Assert.Equal(0, skipped);
    }

    /**
    * <summary>
    * Escape sequences (here the Up arrow and an Alt chord) are skipped until the input
    * pipeline parses them; the keys before them still count.
    * </summary>
    */
    [Fact]
    public void SkipsEscapeSequences()
    {
        Assert.Empty(_decoder.Decode("\u001b[A"u8, out int arrow));
        Assert.Equal(3, arrow);

        Assert.Equal([new KeyChord("a")], _decoder.Decode("a\u001bx"u8, out int alt));
        Assert.Equal(2, alt);
    }

    /**
    * <summary>
    * Invalid UTF-8 is skipped, and decoding goes on after it.
    * </summary>
    */
    [Fact]
    public void SkipsInvalidText()
    {
        Assert.Equal([new KeyChord("a"), new KeyChord("b")], _decoder.Decode([(byte)'a', 0xFF, (byte)'b'], out int skipped));
        Assert.Equal(1, skipped);
    }
}

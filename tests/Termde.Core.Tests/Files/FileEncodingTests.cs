/**
* FileEncodingTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for file encodings: names as settings and .editorconfig write them, display
* names, byte order marks, and which encodings keep every byte for files that are not UTF-8.
*/

using Termde.Core.Files;

namespace Termde.Core.Tests.Files;

/**
* <summary>
* Tests for <see cref="FileEncoding"/>.
* </summary>
*/
public sealed class FileEncodingTests
{
    /**
    * <summary>
    * Encodings are found by the names settings and .editorconfig use, in any case.
    * </summary>
    * <param name="name">The name.</param>
    * <param name="displayName">The encoding's display name.</param>
    */
    [Theory]
    [InlineData("utf-8", "UTF-8")]
    [InlineData("UTF8", "UTF-8")]
    [InlineData("utf-8-bom", "UTF-8 with BOM")]
    [InlineData("utf-16le", "UTF-16 LE")]
    [InlineData("utf-16be", "UTF-16 BE")]
    [InlineData("utf-32le", "UTF-32 LE")]
    [InlineData("utf-32be", "UTF-32 BE")]
    [InlineData("latin1", "ISO-8859-1")]
    [InlineData("windows-1252", "Windows-1252")]
    [InlineData(" ISO-8859-15 ", "ISO-8859-15")]
    [InlineData("shift_jis", "SHIFT_JIS")]
    public void EncodingsAreFoundByName(string name, string displayName)
    {
        Assert.True(FileEncoding.TryParse(name, out FileEncoding? encoding));
        Assert.Equal(displayName, encoding.DisplayName);
        Assert.Equal(displayName, encoding.ToString());
    }

    /**
    * <summary>
    * Unknown names, and Unicode names that leave the byte order open, are not encodings.
    * </summary>
    * <param name="name">The name.</param>
    */
    [Theory]
    [InlineData("klingon")]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("utf-16")]
    [InlineData("unicode")]
    public void UnknownNamesAreNotEncodings(string? name)
    {
        Assert.False(FileEncoding.TryParse(name, out _));
    }

    /**
    * <summary>
    * Unicode encodings come with or without a byte order mark; code pages never have one.
    * </summary>
    */
    [Fact]
    public void ByteOrderMarksAreOptional()
    {
        Assert.Equal(FileEncoding.Utf8Bom, FileEncoding.Utf8.WithByteOrderMark(true));
        Assert.Equal("UTF-16 LE without BOM", FileEncoding.Utf16LE.WithByteOrderMark(false).DisplayName);
        Assert.Same(FileEncoding.Windows1252, FileEncoding.Windows1252.WithByteOrderMark(true));
        Assert.True(FileEncoding.Utf32BE.IsUnicode);
        Assert.False(FileEncoding.Latin1.IsUnicode);
    }

    /**
    * <summary>
    * Each Unicode encoding writes its own byte order mark.
    * </summary>
    */
    [Fact]
    public void ByteOrderMarksAreTheEncodings()
    {
        Assert.Equal([0xEF, 0xBB, 0xBF], FileEncoding.Utf8Bom.GetPreamble());
        Assert.Equal([0xFF, 0xFE], FileEncoding.Utf16LE.GetPreamble());
        Assert.Equal([0xFE, 0xFF], FileEncoding.Utf16BE.GetPreamble());
        Assert.Equal([0xFF, 0xFE, 0x00, 0x00], FileEncoding.Utf32LE.GetPreamble());
        Assert.Equal([0x00, 0x00, 0xFE, 0xFF], FileEncoding.Utf32BE.GetPreamble());
        Assert.Empty(FileEncoding.Utf8.GetPreamble());
        Assert.Empty(FileEncoding.Windows1252.GetPreamble());
    }

    /**
    * <summary>
    * Single-byte code pages that map all 256 bytes keep every byte; others do not.
    * </summary>
    * <param name="name">The encoding's name.</param>
    * <param name="keeps">Whether it keeps every byte.</param>
    */
    [Theory]
    [InlineData("windows-1252", true)]
    [InlineData("latin1", true)]
    [InlineData("iso-8859-15", true)]
    [InlineData("utf-8", false)]
    [InlineData("us-ascii", false)]
    [InlineData("shift_jis", false)]
    public void SomeEncodingsKeepEveryByte(string name, bool keeps)
    {
        Assert.True(FileEncoding.TryParse(name, out FileEncoding? encoding));
        Assert.Equal(keeps, encoding.KeepsEveryByte());
    }
}

/**
* TextFileRoundTripTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for reading and writing text files: every kind of file reads with the right
* encoding and text and writes back byte for byte (byte order marks, UTF-16 and UTF-32,
* CRLF and CR endings, files that are not UTF-8, invalid bytes found late), binary files,
* chosen encodings, and characters an encoding cannot hold.
*/

using System.Text;
using Termde.Core.Files;
using Termde.Core.Text;
using Termde.Sdk.Text;

namespace Termde.Core.Tests.Files;

/**
* <summary>
* Tests for <see cref="TextFileReader"/> and <see cref="TextFileWriter"/>.
* </summary>
*/
public sealed class TextFileRoundTripTests
{
    /**
    * <summary>
    * Files of every kind, with the encoding and text they read as.
    * </summary>
    */
    public static TheoryData<string, byte[], string, string> Files => new()
    {
        { "UTF-8", Encoding.UTF8.GetBytes("héllo\nwörld\n"), "UTF-8", "héllo\nwörld\n" },
        { "UTF-8 with a mark and CRLF", [0xEF, 0xBB, 0xBF, .. "hello\r\nworld\r\n"u8], "UTF-8 with BOM", "hello\nworld\n" },
        { "UTF-16 LE with a mark", [0xFF, 0xFE, .. Encoding.Unicode.GetBytes("a\r\nb")], "UTF-16 LE", "a\nb" },
        { "UTF-16 BE with a mark", [0xFE, 0xFF, .. Encoding.BigEndianUnicode.GetBytes("日本\n")], "UTF-16 BE", "日本\n" },
        { "UTF-16 LE without a mark", Encoding.Unicode.GetBytes("hello world\n"), "UTF-16 LE without BOM", "hello world\n" },
        { "UTF-16 BE without a mark", Encoding.BigEndianUnicode.GetBytes("hello world\n"), "UTF-16 BE without BOM", "hello world\n" },
        { "UTF-32 LE with a mark", [0xFF, 0xFE, 0x00, 0x00, .. Encoding.UTF32.GetBytes("x\U0001F600\n")], "UTF-32 LE", "x\U0001F600\n" },
        { "UTF-32 BE with a mark", [0x00, 0x00, 0xFE, 0xFF, .. new UTF32Encoding(true, false).GetBytes("x\n")], "UTF-32 BE", "x\n" },
        { "Windows-1252", [.. "caf"u8, 0xE9, 0x20, 0x93, 0x71, 0x94], "Windows-1252", "café “q”" },
        { "Every byte but zero and CR", [.. Enumerable.Range(1, 255).Where(value => value != 0x0D).Select(value => (byte)value)], "Windows-1252", null! },
        { "CR endings", "a\rb\rc"u8.ToArray(), "UTF-8", "a\nb\nc" },
        { "No final line break", "a\nb"u8.ToArray(), "UTF-8", "a\nb" },
        { "Empty", [], "UTF-8", string.Empty },
        { "Only a mark", [0xEF, 0xBB, 0xBF], "UTF-8 with BOM", string.Empty },
        { "Invalid UTF-8 after the first 64 KB", [.. Enumerable.Repeat((byte)'a', 70_000), 0xFF, (byte)'b'], "Windows-1252", null! },
        { "A character cut by the first 64 KB", [.. Enumerable.Repeat((byte)'a', EncodingDetector.SampleLength - 1), 0xC3, 0xA9, (byte)'b'], "UTF-8", null! },
        { "A mark, then invalid UTF-8", [0xEF, 0xBB, 0xBF, 0xFF], "Windows-1252", "ï»¿ÿ" },
    };

    /**
    * <summary>
    * Each file reads in its encoding, as its text, and writes back byte for byte.
    * </summary>
    * <param name="name">What the file is.</param>
    * <param name="bytes">The file.</param>
    * <param name="encoding">The encoding it reads in.</param>
    * <param name="text">The text it reads as, or null to skip checking it.</param>
    */
    [Theory]
    [MemberData(nameof(Files))]
    public void FilesRoundTripByteForByte(string name, byte[] bytes, string encoding, string? text)
    {
        TextFileReadResult result = Read(bytes);

        Assert.True(encoding == result.Encoding.DisplayName, name);
        if (text is not null)
        {
            Assert.Equal(text, result.Buffer.Current.GetText());
        }

        Assert.Equal(encoding == "Windows-1252", result.UsedFallbackEncoding);
        Assert.Equal(bytes, Write(result));
    }

    /**
    * <summary>
    * Line endings are detected and written back.
    * </summary>
    */
    [Fact]
    public void LineEndingsAreKept()
    {
        Assert.Equal(LineEnding.CrLf, Read([0xEF, 0xBB, 0xBF, .. "a\r\nb"u8]).Buffer.LineEnding);
        Assert.Equal(LineEnding.Cr, Read("a\rb"u8.ToArray()).Buffer.LineEnding);
        Assert.Equal(LineEnding.CrLf, Read("ab"u8.ToArray(), new TextFileReadOptions { FallbackLineEnding = LineEnding.CrLf }).Buffer.LineEnding);
        Assert.True(Read("a\r\nb\nc"u8.ToArray()).Buffer.MixedLineEndings);
    }

    /**
    * <summary>
    * A file with zero bytes that are not UTF-16 is binary, and reads in the fallback
    * encoding, byte for byte, only when asked.
    * </summary>
    */
    [Fact]
    public void BinaryFilesAreReadOnlyWhenAsked()
    {
        byte[] bytes = [.. "ab"u8, 0x00, .. "cd"u8, 0xFF];

        Assert.Throws<NotTextFileException>(() => Read(bytes));
        TextFileReadResult result = Read(bytes, new TextFileReadOptions { AllowBinary = true });
        Assert.True(result.UsedFallbackEncoding);
        Assert.Equal("ab\0cdÿ", result.Buffer.Current.GetText());
        Assert.Equal(bytes, Write(result));
    }

    /**
    * <summary>
    * A chosen encoding reads files without a byte order mark; a mark still decides.
    * </summary>
    */
    [Fact]
    public void ChosenEncodingsGiveWayToMarks()
    {
        TextFileReadResult latin = Read("é"u8.ToArray(), new TextFileReadOptions { Encoding = FileEncoding.Latin1 });
        TextFileReadResult marked = Read([0xFF, 0xFE, .. Encoding.Unicode.GetBytes("a")], new TextFileReadOptions { Encoding = FileEncoding.Utf8 });
        TextFileReadResult unmarked = Read("a"u8.ToArray(), new TextFileReadOptions { Encoding = FileEncoding.Utf8Bom });

        Assert.Equal("Ã©", latin.Buffer.Current.GetText());
        Assert.Equal(FileEncoding.Latin1, latin.Encoding);
        Assert.Equal(FileEncoding.Utf16LE, marked.Encoding);
        Assert.Equal(FileEncoding.Utf8, unmarked.Encoding);
    }

    /**
    * <summary>
    * Files are read from streams that can seek, to start over in the fallback encoding.
    * </summary>
    */
    [Fact]
    public void StreamsMustSeek()
    {
        using UnseekableStream stream = new("a"u8.ToArray());

        Assert.Throws<ArgumentException>(() => TextFileReader.Read(stream, new TextFileReadOptions()));
    }

    /**
    * <summary>
    * Text is written with the encoding's mark and the line ending asked for.
    * </summary>
    */
    [Fact]
    public void TextIsWrittenInTheFormatAskedFor()
    {
        TextSnapshot text = TextBuffer.FromText("a\nb").Current;

        Assert.Equal([0xFE, 0xFF, 0x00, (byte)'a', 0x00, 0x0D, 0x00, 0x0A, 0x00, (byte)'b'], Write(text, FileEncoding.Utf16BE, LineEnding.CrLf));
        Assert.Equal("a\rb"u8.ToArray(), Write(text, FileEncoding.Utf8, LineEnding.Cr));
    }

    /**
    * <summary>
    * Characters an encoding cannot hold are found before writing, with where they are.
    * </summary>
    */
    [Fact]
    public void UnencodableCharactersAreFound()
    {
        TextSnapshot euro = TextBuffer.FromText("ab\nc€d").Current;

        Assert.Equal(4, TextFileWriter.FindUnencodable(euro, FileEncoding.Latin1));
        Assert.Equal(-1, TextFileWriter.FindUnencodable(euro, FileEncoding.Windows1252));
        Assert.Equal(-1, TextFileWriter.FindUnencodable(euro, FileEncoding.Utf8));
        UnencodableTextException exception = Assert.Throws<UnencodableTextException>(() => TextFileWriter.CheckEncodable(euro, FileEncoding.Latin1));
        Assert.Equal(new TextPosition(1, 1), exception.Position);
        Assert.Equal("€", exception.Character);
        Assert.Equal("ISO-8859-1 cannot hold the character '€' (U+20AC) at line 2, column 2; save the file in another encoding, such as UTF-8.", exception.Message);
    }

    /**
    * <summary>
    * Half a surrogate pair cannot be saved in any encoding, also at the end of a chunk of
    * the buffer, but a whole pair split between two chunks can.
    * </summary>
    */
    [Fact]
    public void SurrogatePairsAreFoundAcrossChunks()
    {
        TextSnapshot split = TextBuffer.FromText(new string('a', 65_535) + "\U0001F600b").Current;
        TextSnapshot lone = TextBuffer.FromText("ab\uD800c").Current;
        TextSnapshot ending = TextBuffer.FromText("ab\uD800").Current;
        TextSnapshot loneAtChunkEnd = TextBuffer.FromText(new string('a', 65_535) + "\uD800b").Current;

        Assert.Equal(-1, TextFileWriter.FindUnencodable(split, FileEncoding.Utf8));
        Assert.Equal(2, TextFileWriter.FindUnencodable(lone, FileEncoding.Utf8));
        Assert.Equal(2, TextFileWriter.FindUnencodable(ending, FileEncoding.Utf16LE));
        Assert.Equal(65_535, TextFileWriter.FindUnencodable(loneAtChunkEnd, FileEncoding.Utf8));
        Assert.Equal("(U+D800)", TextFileWriter.Describe("\uD800"));
        Assert.Equal("'\U0001F600' (U+1F600)", TextFileWriter.Describe("\U0001F600"));
    }

    /**
    * <summary>
    * Reads bytes as a text file.
    * </summary>
    * <param name="bytes">The file.</param>
    * <param name="options">How to read it.</param>
    * <returns>What was read.</returns>
    */
    private static TextFileReadResult Read(byte[] bytes, TextFileReadOptions? options = null)
    {
        using MemoryStream stream = new(bytes);
        return TextFileReader.Read(stream, options ?? new TextFileReadOptions());
    }

    /**
    * <summary>
    * Writes what was read back to bytes, in the format it was read in.
    * </summary>
    * <param name="result">What was read.</param>
    * <returns>The bytes.</returns>
    */
    private static byte[] Write(TextFileReadResult result)
    {
        return Write(result.Buffer.Current, result.Encoding, result.Buffer.LineEnding);
    }

    /**
    * <summary>
    * Writes text to bytes.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="encoding">The encoding.</param>
    * <param name="lineEnding">The line ending.</param>
    * <returns>The bytes.</returns>
    */
    private static byte[] Write(TextSnapshot text, FileEncoding encoding, LineEnding lineEnding)
    {
        using MemoryStream stream = new();
        TextFileWriter.Write(stream, text, encoding, lineEnding);
        return stream.ToArray();
    }

    /**
    * <summary>
    * A stream that cannot seek.
    * </summary>
    * <param name="bytes">What it holds.</param>
    */
    private sealed class UnseekableStream(byte[] bytes) : MemoryStream(bytes)
    {
        /** <inheritdoc/> */
        public override bool CanSeek => false;
    }
}

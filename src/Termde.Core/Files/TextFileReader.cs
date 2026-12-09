/**
* TextFileReader.cs
* Author: Eric Hooks, 2026
* Purpose: Reads a file's bytes into a text buffer: finds the encoding (a byte order mark,
* UTF-16 without one, valid UTF-8, or else the fallback code page), decodes strictly, and
* starts over with the fallback when UTF-8 turns out invalid further on, so every file reads
* and saves back byte for byte.
*/

using System.Text;
using Termde.Core.Text;
using Termde.Sdk.Text;

namespace Termde.Core.Files;

/**
* <summary>
* How to read a text file.
* </summary>
*/
public sealed record TextFileReadOptions
{
    /** <summary>The encoding of files without a byte order mark, as .editorconfig's charset or the user chose it; null to detect it.</summary> */
    public FileEncoding? Encoding { get; init; }

    /** <summary>The encoding of files that are not valid in the detected or chosen one; it should keep every byte (<see cref="FileEncoding.KeepsEveryByte"/>).</summary> */
    public FileEncoding FallbackEncoding { get; init; } = FileEncoding.Windows1252;

    /** <summary>The line ending of a file without line breaks.</summary> */
    public LineEnding FallbackLineEnding { get; init; } = LineEnding.Lf;

    /** <summary>Whether to read a file that looks binary, in the fallback encoding.</summary> */
    public bool AllowBinary { get; init; }
}

/**
* <summary>
* A text file read into a buffer.
* </summary>
* <param name="Buffer">The text, with its line ending detected.</param>
* <param name="Encoding">The encoding it was read in, with whether it had a byte order mark.</param>
* <param name="UsedFallbackEncoding">Whether it was read in the fallback encoding, because it was not valid in the detected or chosen one, or looked binary.</param>
*/
public sealed record TextFileReadResult(TextBuffer Buffer, FileEncoding Encoding, bool UsedFallbackEncoding)
{
    /** <summary>The encoding the file was not valid in, when it was read in the fallback encoding for that reason.</summary> */
    public FileEncoding? InvalidEncoding { get; init; }

    /** <summary>Whether the file looked binary: it has zero bytes that are not UTF-16 text.</summary> */
    public bool LooksBinary { get; init; }
}

/**
* <summary>
* Reads text files.
* </summary>
*/
public static class TextFileReader
{
    /** <summary>How many bytes are decoded at a time.</summary> */
    private const int BufferSize = 64 * 1024;

    /**
    * <summary>
    * Reads a text file from its current position.
    * </summary>
    * <param name="stream">The file; it must be able to seek, to start over in the fallback encoding.</param>
    * <param name="options">How to read it.</param>
    * <returns>The text and how it was stored.</returns>
    * <exception cref="NotTextFileException">The file looks binary and <see cref="TextFileReadOptions.AllowBinary"/> is not set.</exception>
    * <exception cref="TextTooLongException">The text is longer than a buffer holds.</exception>
    * <exception cref="DecoderFallbackException">The file is not valid in the fallback encoding, which does not keep every byte.</exception>
    * <exception cref="IOException">The file cannot be read.</exception>
    */
    public static TextFileReadResult Read(Stream stream, TextFileReadOptions options)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);
        if (!stream.CanSeek)
        {
            throw new ArgumentException("Text files are read from streams that can seek.", nameof(stream));
        }

        long start = stream.Position;
        byte[] sample = new byte[EncodingDetector.SampleLength];
        int length = stream.ReadAtLeast(sample, sample.Length, throwOnEndOfStream: false);
        DetectedEncoding detected = EncodingDetector.Detect(sample.AsSpan(0, length), length < sample.Length);
        if (detected.IsBinary && !options.AllowBinary)
        {
            throw new NotTextFileException("The file looks binary: it has zero bytes that are not UTF-16 text.");
        }

        // A byte order mark decides; otherwise the chosen encoding, then the detected one
        FileEncoding? encoding = detected.ByteOrderMarkLength > 0
            ? detected.Encoding
            : options.Encoding?.WithByteOrderMark(false) ?? detected.Encoding;
        if (encoding is not null)
        {
            try
            {
                TextBuffer buffer = Decode(stream, start + detected.ByteOrderMarkLength, encoding, options.FallbackLineEnding);
                return new TextFileReadResult(buffer, encoding, false) { LooksBinary = detected.IsBinary };
            }
            catch (DecoderFallbackException)
            {
                // Not valid in that encoding after all: the fallback reads every byte, the mark's too
            }
        }

        // Text the detector found no encoding for is not valid UTF-8, the encoding it checks
        FileEncoding? invalid = encoding ?? (detected.IsBinary ? null : FileEncoding.Utf8);
        TextBuffer fallback = Decode(stream, start, options.FallbackEncoding, options.FallbackLineEnding);
        return new TextFileReadResult(fallback, options.FallbackEncoding, true) { InvalidEncoding = invalid, LooksBinary = detected.IsBinary };
    }

    /**
    * <summary>
    * Decodes a file into a buffer.
    * </summary>
    * <param name="stream">The file.</param>
    * <param name="position">Where its text starts, after any byte order mark.</param>
    * <param name="encoding">The encoding.</param>
    * <param name="fallbackLineEnding">The line ending when there are no line breaks.</param>
    * <returns>The buffer.</returns>
    */
    private static TextBuffer Decode(Stream stream, long position, FileEncoding encoding, LineEnding fallbackLineEnding)
    {
        stream.Position = position;
        using StreamReader reader = new(stream, encoding.CreateEncoding(), detectEncodingFromByteOrderMarks: false, BufferSize, leaveOpen: true);
        return TextBuffer.Load(reader, fallbackLineEnding);
    }
}

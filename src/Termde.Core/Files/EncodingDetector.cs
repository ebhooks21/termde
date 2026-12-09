/**
* EncodingDetector.cs
* Author: Eric Hooks, 2026
* Purpose: Guesses a file's encoding from its first bytes: a byte order mark if there is one,
* then UTF-16 without a mark from where its zero bytes fall, UTF-8 if the bytes are valid
* UTF-8, and binary when zero bytes appear otherwise, as Git decides.
*/

using System.Text.Unicode;

namespace Termde.Core.Files;

/**
* <summary>
* What the first bytes of a file say about it.
* </summary>
* <param name="Encoding">The encoding found, or null when the bytes are not valid UTF-8 and the fallback encoding is needed.</param>
* <param name="ByteOrderMarkLength">How many bytes the byte order mark takes; zero without one.</param>
* <param name="IsBinary">Whether the file looks binary: zero bytes that are not UTF-16 text.</param>
*/
internal readonly record struct DetectedEncoding(FileEncoding? Encoding, int ByteOrderMarkLength, bool IsBinary);

/**
* <summary>
* Detects encodings.
* </summary>
*/
internal static class EncodingDetector
{
    /** <summary>How many bytes from a file's start are looked at.</summary> */
    public const int SampleLength = 64 * 1024;

    /**
    * <summary>
    * Looks at the first bytes of a file.
    * </summary>
    * <param name="sample">The first bytes, up to <see cref="SampleLength"/>.</param>
    * <param name="wholeFile">Whether the sample is the whole file, so its last bytes end a character.</param>
    * <returns>What the bytes say.</returns>
    */
    public static DetectedEncoding Detect(ReadOnlySpan<byte> sample, bool wholeFile)
    {
        // Byte order marks, the longer UTF-32 ones first: they begin like UTF-16's
        if (sample.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE, 0x00, 0x00]))
        {
            return new DetectedEncoding(FileEncoding.Utf32LE, 4, false);
        }

        if (sample.StartsWith((ReadOnlySpan<byte>)[0x00, 0x00, 0xFE, 0xFF]))
        {
            return new DetectedEncoding(FileEncoding.Utf32BE, 4, false);
        }

        if (sample.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
        {
            return new DetectedEncoding(FileEncoding.Utf8Bom, 3, false);
        }

        if (sample.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE]))
        {
            return new DetectedEncoding(FileEncoding.Utf16LE, 2, false);
        }

        if (sample.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF]))
        {
            return new DetectedEncoding(FileEncoding.Utf16BE, 2, false);
        }

        if (!sample.Contains((byte)0))
        {
            return new DetectedEncoding(IsUtf8(sample, wholeFile) ? FileEncoding.Utf8 : null, 0, false);
        }

        // UTF-16 text mostly in the ASCII range has zeros in every other byte, and only there
        int evenZeros = 0;
        int oddZeros = 0;
        for (int index = 0; index + 1 < sample.Length; index += 2)
        {
            evenZeros += sample[index] == 0 ? 1 : 0;
            oddZeros += sample[index + 1] == 0 ? 1 : 0;
        }

        int characters = sample.Length / 2;
        if (evenZeros == 0 && oddZeros * 2 >= characters)
        {
            return new DetectedEncoding(FileEncoding.Utf16LE.WithByteOrderMark(false), 0, false);
        }

        if (oddZeros == 0 && evenZeros * 2 >= characters)
        {
            return new DetectedEncoding(FileEncoding.Utf16BE.WithByteOrderMark(false), 0, false);
        }

        return new DetectedEncoding(null, 0, true);
    }

    /**
    * <summary>
    * Whether bytes are valid UTF-8, leaving out a character the sample may cut at its end.
    * </summary>
    * <param name="sample">The bytes.</param>
    * <param name="wholeFile">Whether they are the whole file.</param>
    * <returns>True when they are valid.</returns>
    */
    private static bool IsUtf8(ReadOnlySpan<byte> sample, bool wholeFile)
    {
        if (!wholeFile)
        {
            // The last character starts within the last four bytes: at a byte that does not continue one
            for (int index = sample.Length - 1; index >= Math.Max(0, sample.Length - 4); index--)
            {
                if ((sample[index] & 0xC0) != 0x80)
                {
                    sample = sample[..index];
                    break;
                }
            }
        }

        return Utf8.IsValid(sample);
    }
}

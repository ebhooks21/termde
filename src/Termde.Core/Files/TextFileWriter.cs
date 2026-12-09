/**
* TextFileWriter.cs
* Author: Eric Hooks, 2026
* Purpose: Writes text to a file's bytes in an encoding, with its byte order mark and line
* ending, and finds characters an encoding cannot hold before anything is written, so a
* save never turns them into question marks.
*/

using System.Buffers;
using System.Globalization;
using System.Text;
using Termde.Sdk.Text;

namespace Termde.Core.Files;

/**
* <summary>
* Writes text files.
* </summary>
*/
public static class TextFileWriter
{
    /** <summary>How many characters are encoded at a time.</summary> */
    private const int BufferSize = 64 * 1024;

    /**
    * <summary>
    * Writes text: the encoding's byte order mark if it has one, then the text with its line
    * breaks written as <paramref name="lineEnding"/>.
    * </summary>
    * <param name="stream">Where to write.</param>
    * <param name="text">The text.</param>
    * <param name="encoding">The encoding.</param>
    * <param name="lineEnding">The line ending.</param>
    * <exception cref="EncoderFallbackException">The encoding cannot hold a character; <see cref="CheckEncodable"/> finds it first.</exception>
    * <exception cref="IOException">The stream cannot be written.</exception>
    */
    public static void Write(Stream stream, ITextSnapshot text, FileEncoding encoding, LineEnding lineEnding)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(encoding);
        stream.Write(encoding.GetPreamble());
        using StreamWriter writer = new(stream, encoding.CreateEncoding(), BufferSize, leaveOpen: true);
        text.WriteTo(writer, lineEnding);
    }

    /**
    * <summary>
    * Checks that an encoding can hold every character of a text.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="encoding">The encoding.</param>
    * <exception cref="UnencodableTextException">A character cannot be held; the exception says which and where.</exception>
    */
    public static void CheckEncodable(ITextSnapshot text, FileEncoding encoding)
    {
        int offset = FindUnencodable(text, encoding);
        if (offset >= 0)
        {
            int length = offset + 1 < text.Length && char.IsSurrogatePair(text[offset], text[offset + 1]) ? 2 : 1;
            throw new UnencodableTextException(encoding, offset, text.GetPosition(offset), text.GetText(offset, length));
        }
    }

    /**
    * <summary>
    * Finds the first character an encoding cannot hold, such as "€" in Latin-1, or half of
    * a surrogate pair in any encoding.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="encoding">The encoding.</param>
    * <returns>The character's offset, or -1 when the encoding holds them all.</returns>
    */
    public static int FindUnencodable(ITextSnapshot text, FileEncoding encoding)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(encoding);
        Encoder encoder = encoding.CreateEncoding().GetEncoder();
        byte[] bytes = ArrayPool<byte>.Shared.Rent(BufferSize);
        try
        {
            int offset = 0;
            foreach (ReadOnlyMemory<char> chunk in text.GetChunks(0, text.Length))
            {
                // Converting keeps the encoder's state, so a surrogate pair split between chunks is still a pair
                ReadOnlySpan<char> characters = chunk.Span;
                for (int done = 0; done < characters.Length;)
                {
                    try
                    {
                        encoder.Convert(characters[done..], bytes, flush: false, out int used, out _, out _);
                        done += used;
                    }
                    catch (EncoderFallbackException exception)
                    {
                        // An index of -1 blames the high surrogate the encoder kept from the characters before
                        return exception.Index < 0 ? offset + done - 1 : offset + done + exception.Index;
                    }
                }

                offset += characters.Length;
            }

            try
            {
                encoder.Convert([], bytes, flush: true, out _, out _, out _);
            }
            catch (EncoderFallbackException)
            {
                return text.Length - 1;
            }

            return -1;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(bytes);
        }
    }

    /**
    * <summary>
    * Describes a character for a message: itself and its code point, such as "'€' (U+20AC)".
    * </summary>
    * <param name="character">The character, one or two code units.</param>
    * <returns>The description.</returns>
    */
    internal static string Describe(string character)
    {
        int codePoint = character.Length == 2 && char.IsSurrogatePair(character[0], character[1]) ? char.ConvertToUtf32(character[0], character[1]) : character[0];
        string shown = char.IsSurrogate(character[0]) && character.Length == 1 ? string.Empty : $"'{character}' ";
        return shown + "(U+" + codePoint.ToString("X4", CultureInfo.InvariantCulture) + ")";
    }
}

/**
* FileEncoding.cs
* Author: Eric Hooks, 2026
* Purpose: How a file's text is stored as bytes: UTF-8, UTF-16, and UTF-32 with or without a
* byte order mark, or a legacy code page such as Windows-1252. Encodings read and write
* strictly, so text is never silently changed: bytes that do not decode, and characters an
* encoding cannot hold, are errors to handle rather than question marks.
*/

using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace Termde.Core.Files;

/**
* <summary>
* A file's encoding, and whether the file starts with a byte order mark.
* </summary>
*/
public sealed record FileEncoding
{
    /**
    * <summary>
    * Creates an encoding.
    * </summary>
    * <param name="name">The encoding's name.</param>
    * <param name="byteOrderMark">Whether files start with a byte order mark.</param>
    */
    private FileEncoding(string name, bool byteOrderMark)
    {
        Name = name;
        ByteOrderMark = byteOrderMark;
    }

    /** <summary>UTF-8 without a byte order mark, for new files.</summary> */
    public static FileEncoding Utf8 { get; } = new("utf-8", false);

    /** <summary>UTF-8 with a byte order mark.</summary> */
    public static FileEncoding Utf8Bom { get; } = new("utf-8", true);

    /** <summary>UTF-16 little-endian with a byte order mark.</summary> */
    public static FileEncoding Utf16LE { get; } = new("utf-16le", true);

    /** <summary>UTF-16 big-endian with a byte order mark.</summary> */
    public static FileEncoding Utf16BE { get; } = new("utf-16be", true);

    /** <summary>UTF-32 little-endian with a byte order mark.</summary> */
    public static FileEncoding Utf32LE { get; } = new("utf-32le", true);

    /** <summary>UTF-32 big-endian with a byte order mark.</summary> */
    public static FileEncoding Utf32BE { get; } = new("utf-32be", true);

    /** <summary>ISO-8859-1 (Latin-1): one byte for each of the first 256 characters.</summary> */
    public static FileEncoding Latin1 { get; } = new("iso-8859-1", false);

    /** <summary>Windows-1252, the usual encoding of older Western European text.</summary> */
    public static FileEncoding Windows1252 { get; } = new("windows-1252", false);

    /**
    * <summary>
    * The encoding's name: "utf-8", "utf-16le", "utf-16be", "utf-32le", "utf-32be", or a
    * code page's name, such as "windows-1252".
    * </summary>
    */
    public string Name { get; }

    /** <summary>Whether files start with a byte order mark.</summary> */
    public bool ByteOrderMark { get; }

    /** <summary>Whether this is a Unicode encoding, which can hold every character.</summary> */
    public bool IsUnicode => Name.StartsWith("utf-", StringComparison.Ordinal);

    /** <summary>The name to show, such as "UTF-8 with BOM" or "Windows-1252".</summary> */
    public string DisplayName
    {
        get
        {
            string name = Name switch
            {
                "utf-8" => "UTF-8",
                "utf-16le" => "UTF-16 LE",
                "utf-16be" => "UTF-16 BE",
                "utf-32le" => "UTF-32 LE",
                "utf-32be" => "UTF-32 BE",
                _ when Name.StartsWith("windows-", StringComparison.Ordinal) => "Windows-" + Name["windows-".Length..],
                _ => Name.ToUpperInvariant(),
            };

            // UTF-8 is written without a mark unless asked; UTF-16 and UTF-32 with one unless it was missing
            return (Name, ByteOrderMark) switch
            {
                ("utf-8", true) => name + " with BOM",
                (not "utf-8", false) when IsUnicode => name + " without BOM",
                _ => name,
            };
        }
    }

    /**
    * <summary>
    * Finds an encoding by name, as written in settings and .editorconfig files:
    * "utf-8", "utf-8-bom", "utf-16le", "utf-16be", "utf-32le", "utf-32be" (UTF-16 and UTF-32
    * with a byte order mark), "latin1", or the name of a code page .NET knows, such as
    * "windows-1252" or "iso-8859-15". Names are not case-sensitive.
    * </summary>
    * <param name="name">The name.</param>
    * <param name="encoding">The encoding, when the name is known.</param>
    * <returns>True when the name is known.</returns>
    */
    public static bool TryParse(string? name, [NotNullWhen(true)] out FileEncoding? encoding)
    {
        encoding = name?.Trim().ToLowerInvariant() switch
        {
            null or "" => null,
            "utf-8" or "utf8" => Utf8,
            "utf-8-bom" or "utf8bom" => Utf8Bom,
            "utf-16le" or "utf16le" => Utf16LE,
            "utf-16be" or "utf16be" => Utf16BE,
            "utf-32le" or "utf32le" => Utf32LE,
            "utf-32be" or "utf32be" => Utf32BE,
            "latin1" => Latin1,
            string other => FindCodePage(other),
        };
        return encoding is not null;
    }

    /**
    * <summary>
    * Gives the same encoding with or without a byte order mark. Code pages never have one.
    * </summary>
    * <param name="byteOrderMark">Whether files start with a byte order mark.</param>
    * <returns>The encoding.</returns>
    */
    public FileEncoding WithByteOrderMark(bool byteOrderMark)
    {
        return byteOrderMark == ByteOrderMark || !IsUnicode ? this : new FileEncoding(Name, byteOrderMark);
    }

    /**
    * <summary>
    * The display name.
    * </summary>
    * <returns>The display name.</returns>
    */
    public override string ToString()
    {
        return DisplayName;
    }

    /**
    * <summary>
    * Whether every byte decodes in this encoding and encodes back to itself, as the encoding
    * that files which are not valid UTF-8 are read with needs: such files are then saved
    * byte for byte as they were read.
    * </summary>
    * <returns>True for single-byte code pages that map all 256 bytes, such as Windows-1252.</returns>
    */
    public bool KeepsEveryByte()
    {
        if (IsUnicode)
        {
            return false;
        }

        byte[] bytes = [.. Enumerable.Range(0, 256).Select(value => (byte)value)];
        try
        {
            Encoding encoding = CreateEncoding();
            return encoding.GetBytes(encoding.GetString(bytes)).AsSpan().SequenceEqual(bytes);
        }
        catch (Exception exception) when (exception is DecoderFallbackException or EncoderFallbackException)
        {
            return false;
        }
    }

    /**
    * <summary>
    * Creates the .NET encoding, strict both ways and without a byte order mark of its own
    * (the reader and writer handle the mark).
    * </summary>
    * <returns>The encoding.</returns>
    */
    internal Encoding CreateEncoding()
    {
        return Name switch
        {
            "utf-8" => new UTF8Encoding(false, true),
            "utf-16le" => new UnicodeEncoding(false, false, true),
            "utf-16be" => new UnicodeEncoding(true, false, true),
            "utf-32le" => new UTF32Encoding(false, false, true),
            "utf-32be" => new UTF32Encoding(true, false, true),
            _ => CodePagesEncodingProvider.Instance.GetEncoding(Name, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback)
                ?? Encoding.GetEncoding(Name, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback),
        };
    }

    /**
    * <summary>
    * Gets the byte order mark files in this encoding start with.
    * </summary>
    * <returns>The mark's bytes, or none.</returns>
    */
    internal byte[] GetPreamble()
    {
        if (!ByteOrderMark)
        {
            return [];
        }

        return Name switch
        {
            "utf-8" => [0xEF, 0xBB, 0xBF],
            "utf-16le" => [0xFF, 0xFE],
            "utf-16be" => [0xFE, 0xFF],
            "utf-32le" => [0xFF, 0xFE, 0x00, 0x00],
            _ => [0x00, 0x00, 0xFE, 0xFF],
        };
    }

    /**
    * <summary>
    * Finds a code page by name.
    * </summary>
    * <param name="name">The name, in lowercase.</param>
    * <returns>The encoding, or null when .NET does not know the name or it is a Unicode encoding by another name.</returns>
    */
    private static FileEncoding? FindCodePage(string name)
    {
        Encoding? encoding = CodePagesEncodingProvider.Instance.GetEncoding(name);
        if (encoding is null)
        {
            try
            {
                encoding = Encoding.GetEncoding(name);
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        // Other names for Unicode encodings ("utf-16", "unicode") would hide their byte order
        return encoding is UTF8Encoding or UnicodeEncoding or UTF32Encoding ? null : new FileEncoding(encoding.WebName, false);
    }
}

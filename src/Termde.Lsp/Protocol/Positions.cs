/**
* Positions.cs
* Author: Eric Hooks, 2026
* Purpose: Converts places in termde's texts, whose columns count UTF-16 code units, to those
* of a language server, which may count bytes of UTF-8 instead, and back.
*/

using System.Text;
using Termde.Sdk.Text;

namespace Termde.Lsp.Protocol;

/** <summary>What a language server counts columns in.</summary> */
public enum PositionEncoding
{
    /** <summary>UTF-16 code units, as termde does: what every server can.</summary> */
    Utf16,

    /** <summary>Bytes of UTF-8.</summary> */
    Utf8,
}

/**
* <summary>
* Converts places between termde and a language server. Lines are the same in both.
* </summary>
*/
public static class Positions
{
    /** <summary>The protocol's name for <see cref="PositionEncoding.Utf16"/>.</summary> */
    public const string Utf16Name = "utf-16";

    /** <summary>The protocol's name for <see cref="PositionEncoding.Utf8"/>.</summary> */
    public const string Utf8Name = "utf-8";

    /**
    * <summary>
    * Converts a place in a text to a server's.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="position">The place.</param>
    * <param name="encoding">What the server counts in.</param>
    * <returns>The server's place.</returns>
    */
    public static LspPosition ToServer(ITextSnapshot text, TextPosition position, PositionEncoding encoding)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (encoding == PositionEncoding.Utf16 || position.Column == 0)
        {
            return new LspPosition(position.Line, position.Column);
        }

        return new LspPosition(position.Line, Encoding.UTF8.GetByteCount(text.GetText(text.GetLineStart(position.Line), position.Column)));
    }

    /**
    * <summary>
    * Converts a server's place to one in a text. A place outside the text, as when the server
    * answers for an older one, becomes the nearest inside it, as the protocol says for
    * columns; one inside a character becomes the character's start.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="position">The server's place.</param>
    * <param name="encoding">What the server counts in.</param>
    * <returns>The place in the text.</returns>
    */
    public static TextPosition FromServer(ITextSnapshot text, LspPosition position, PositionEncoding encoding)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (position.Line < 0)
        {
            return default;
        }

        if (position.Line >= text.LineCount)
        {
            return new TextPosition(text.LineCount - 1, text.GetLineLength(text.LineCount - 1));
        }

        int length = text.GetLineLength(position.Line);
        if (encoding == PositionEncoding.Utf16)
        {
            return new TextPosition(position.Line, Math.Clamp(position.Character, 0, length));
        }

        int column = 0;
        int bytes = 0;
        foreach (Rune rune in text.GetLineText(position.Line).EnumerateRunes())
        {
            bytes += rune.Utf8SequenceLength;
            if (bytes > position.Character)
            {
                return new TextPosition(position.Line, column);
            }

            column += rune.Utf16SequenceLength;
        }

        return new TextPosition(position.Line, length);
    }

    /**
    * <summary>
    * Converts a server's range to one in a text.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="range">The server's range.</param>
    * <param name="encoding">What the server counts in.</param>
    * <returns>The range in the text.</returns>
    */
    public static TextRange FromServer(ITextSnapshot text, LspRange range, PositionEncoding encoding)
    {
        return new TextRange(FromServer(text, range.Start, encoding), FromServer(text, range.End, encoding));
    }
}

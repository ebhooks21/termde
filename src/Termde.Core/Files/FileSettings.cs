/**
* FileSettings.cs
* Author: Eric Hooks, 2026
* Purpose: The settings of opening and saving files: the encoding to read files without a byte
* order mark in, the fallback for files that are not valid in it, the line ending of new
* files, when a file counts as large, whether .editorconfig files apply, and whether saving
* trims trailing whitespace and adds a final line break.
*/

using Termde.Sdk.Configuration;

namespace Termde.Core.Files;

/**
* <summary>
* Defines and contributes the file settings.
* </summary>
*/
public sealed class FileSettings : ISettingContributor
{
    /** <summary>The encoding of files without a byte order mark, and of new files; auto detects it.</summary> */
    public static readonly Setting<string> Encoding = new(
        "files.encoding",
        "auto",
        "The encoding to read files without a byte order mark in, and to save new files in, such as utf-8 or windows-1252; auto detects UTF-8 and UTF-16 and saves new files as UTF-8.",
        value => value == "auto" || FileEncoding.TryParse(value, out _) ? null : "must be auto or an encoding, such as utf-8, utf-8-bom, utf-16le, latin1, or windows-1252");

    /** <summary>The encoding of files that are not valid in the detected or chosen one.</summary> */
    public static readonly Setting<string> FallbackEncoding = new(
        "files.fallback-encoding",
        "windows-1252",
        "The encoding to read files in when they are not valid in the detected or chosen one; it must give every byte a character, so they save back unchanged.",
        value => FileEncoding.TryParse(value, out FileEncoding? encoding) && encoding.KeepsEveryByte() ? null : "must be an encoding that gives every byte a character, such as windows-1252, latin1, or iso-8859-15");

    /** <summary>The line ending of new files and files without line breaks.</summary> */
    public static readonly Setting<string> LineEnding = new(
        "files.line-ending",
        "auto",
        "The line ending of new files and of files without line breaks: lf, crlf, cr, or auto for the system's (crlf on Windows, lf elsewhere). Files with line breaks keep theirs.",
        ["auto", "lf", "crlf", "cr"]);

    /** <summary>The size from which a file opens in large-file mode, in megabytes.</summary> */
    public static readonly Setting<long> LargeFileSize = new(
        "files.large-file-size",
        20,
        "The size from which a file opens in large-file mode, in megabytes: features that read the whole text, such as syntax highlighting and language servers, leave it alone.",
        value => value is >= 1 and <= 1024 ? null : "must be between 1 and 1024 megabytes");

    /** <summary>Whether .editorconfig files apply.</summary> */
    public static readonly Setting<bool> EditorConfig = new(
        "files.editorconfig",
        true,
        "Whether .editorconfig files apply: their charset, line ending, indentation, trailing whitespace, and final line break win over these settings.");

    /** <summary>Whether saving removes spaces and tabs at the ends of lines. VS Code's files.trimTrailingWhitespace.</summary> */
    public static readonly Setting<bool> TrimTrailingWhitespace = new(
        "files.trim-trailing-whitespace",
        false,
        "Whether saving removes spaces and tabs at the ends of lines; a file's .editorconfig trim_trailing_whitespace wins.")
    {
        PerFileType = true,
    };

    /** <summary>Whether saving ends the text with a line break. VS Code's files.insertFinalNewline.</summary> */
    public static readonly Setting<bool> InsertFinalNewline = new(
        "files.insert-final-newline",
        false,
        "Whether saving ends text that does not end with a line break with one; a file's .editorconfig insert_final_newline wins.")
    {
        PerFileType = true,
    };

    /** <inheritdoc/> */
    public IEnumerable<SettingDefinition> GetSettings()
    {
        yield return Encoding;
        yield return FallbackEncoding;
        yield return LineEnding;
        yield return LargeFileSize;
        yield return EditorConfig;
        yield return TrimTrailingWhitespace;
        yield return InsertFinalNewline;
    }
}

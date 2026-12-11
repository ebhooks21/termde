/**
* TextFileOptions.cs
* Author: Eric Hooks, 2026
* Purpose: How files are opened and saved, from the file settings: the encoding and its
* fallback, the line ending of new files, the large-file size, whether .editorconfig
* files apply, and the whitespace saving cleans up when .editorconfig does not say.
*/

using Termde.Sdk.Configuration;
using Termde.Sdk.Text;

namespace Termde.Core.Files;

/**
* <summary>
* How files are opened and saved.
* </summary>
*/
public sealed record TextFileOptions
{
    /** <summary>The encoding of files without a byte order mark, and of new files; null to detect it, saving new files as UTF-8.</summary> */
    public FileEncoding? Encoding { get; init; }

    /** <summary>The encoding of files that are not valid in the detected or chosen one.</summary> */
    public FileEncoding FallbackEncoding { get; init; } = FileEncoding.Windows1252;

    /** <summary>The line ending of new files and files without line breaks.</summary> */
    public LineEnding LineEnding { get; init; } = SystemLineEnding;

    /** <summary>The size from which a file opens in large-file mode, in bytes.</summary> */
    public long LargeFileSize { get; init; } = 20L * 1024 * 1024;

    /** <summary>Whether .editorconfig files apply.</summary> */
    public bool UseEditorConfig { get; init; } = true;

    /** <summary>Whether to open files that look binary, in the fallback encoding; otherwise they are refused.</summary> */
    public bool AllowBinary { get; init; }

    /** <summary>Whether saving removes spaces and tabs at the ends of lines, unless the file's .editorconfig says.</summary> */
    public bool TrimTrailingWhitespace { get; init; }

    /** <summary>Whether saving ends text that is not empty with a line break, unless the file's .editorconfig says.</summary> */
    public bool InsertFinalNewline { get; init; }

    /** <summary>The system's line ending: CRLF on Windows, LF elsewhere.</summary> */
    public static LineEnding SystemLineEnding => OperatingSystem.IsWindows() ? LineEnding.CrLf : LineEnding.Lf;

    /**
    * <summary>
    * Reads the options from the file settings.
    * </summary>
    * <param name="settings">The settings.</param>
    * <returns>The options.</returns>
    */
    public static TextFileOptions FromSettings(ISettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return new TextFileOptions
        {
            // "auto" is not an encoding, so it leaves the encoding to detection
            Encoding = FileEncoding.TryParse(settings.GetValue(FileSettings.Encoding), out FileEncoding? encoding) ? encoding : null,
            FallbackEncoding = FileEncoding.TryParse(settings.GetValue(FileSettings.FallbackEncoding), out FileEncoding? fallback) ? fallback : FileEncoding.Windows1252,
            LineEnding = settings.GetValue(FileSettings.LineEnding) switch
            {
                "lf" => LineEnding.Lf,
                "crlf" => LineEnding.CrLf,
                "cr" => LineEnding.Cr,
                _ => SystemLineEnding,
            },
            LargeFileSize = settings.GetValue(FileSettings.LargeFileSize) * 1024 * 1024,
            UseEditorConfig = settings.GetValue(FileSettings.EditorConfig),
            TrimTrailingWhitespace = settings.GetValue(FileSettings.TrimTrailingWhitespace),
            InsertFinalNewline = settings.GetValue(FileSettings.InsertFinalNewline),
        };
    }
}

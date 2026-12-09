/**
* LineEnding.cs
* Author: Eric Hooks, 2026
* Purpose: The line endings a file can use. Text inside termde always uses "\n"; a buffer
* remembers which ending its file uses, so saving writes the file back as it was.
*/

namespace Termde.Sdk.Text;

/**
* <summary>
* How lines end in a file. These are the three endings language servers recognize.
* </summary>
*/
public enum LineEnding
{
    /** <summary>"\n" (Linux, macOS, and most projects).</summary> */
    Lf,

    /** <summary>"\r\n" (Windows).</summary> */
    CrLf,

    /** <summary>"\r" alone (classic Mac OS).</summary> */
    Cr,
}

/**
* <summary>
* The text and display names of line endings.
* </summary>
*/
public static class LineEndingExtensions
{
    /**
    * <summary>
    * The characters of a line ending.
    * </summary>
    * <param name="lineEnding">The line ending.</param>
    * <returns>"\n", "\r\n", or "\r".</returns>
    */
    public static string ToText(this LineEnding lineEnding)
    {
        return lineEnding switch
        {
            LineEnding.CrLf => "\r\n",
            LineEnding.Cr => "\r",
            _ => "\n",
        };
    }

    /**
    * <summary>
    * The name shown for a line ending, as in the status bar.
    * </summary>
    * <param name="lineEnding">The line ending.</param>
    * <returns>"LF", "CRLF", or "CR".</returns>
    */
    public static string ToDisplayName(this LineEnding lineEnding)
    {
        return lineEnding switch
        {
            LineEnding.CrLf => "CRLF",
            LineEnding.Cr => "CR",
            _ => "LF",
        };
    }
}

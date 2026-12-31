/**
* MarkdownText.cs
* Author: Eric Hooks, 2026
* Purpose: Turns the Markdown language servers write documentation in into lines of text to
* read in a terminal: without its marks, with headings in their own style.
*/

using System.Text;
using System.Text.RegularExpressions;
using Termde.Sdk.Views;

namespace Termde.Core.Text;

/**
* <summary>
* Reads Markdown as far as documentation uses it. What it does not know stays as written.
* </summary>
*/
public static partial class MarkdownText
{
    /**
    * <summary>
    * Turns Markdown into lines: each paragraph is one, to be wrapped where it is shown; code
    * keeps its lines.
    * </summary>
    * <param name="markdown">The Markdown.</param>
    * <returns>The lines, without empty ones at the start and the end, or two in a row.</returns>
    */
    public static IReadOnlyList<StyledLine> ToLines(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        List<StyledLine> lines = [];
        StringBuilder paragraph = new();
        bool isCode = false;
        foreach (string written in markdown.ReplaceLineEndings("\n").Split('\n'))
        {
            string line = written.Trim();
            if (line.StartsWith("```", StringComparison.Ordinal) || line.StartsWith("~~~", StringComparison.Ordinal))
            {
                End();
                isCode = !isCode;
            }
            else if (isCode)
            {
                lines.Add(StyledLine.Plain(written.TrimEnd()));
            }
            else if (line.Length == 0)
            {
                End();
                lines.Add(StyledLine.Empty);
            }
            else if (Heading().Match(line) is { Success: true } heading)
            {
                End();
                lines.Add(StyledLine.Plain(Unmark(heading.Groups[1].Value), StyleTokens.Heading));
            }
            else
            {
                if (OwnLine().IsMatch(line))
                {
                    End();
                }

                paragraph.Append(paragraph.Length > 0 ? " " : string.Empty).Append(Unmark(line));

                // Two spaces, or a backslash, at the end break the line
                if (written.EndsWith("  ", StringComparison.Ordinal) || written.EndsWith('\\'))
                {
                    End();
                }
            }
        }

        End();
        return Tidy(lines);

        void End()
        {
            if (paragraph.Length > 0)
            {
                lines.Add(StyledLine.Plain(paragraph.ToString().TrimEnd('\\')));
                paragraph.Clear();
            }
        }
    }

    /**
    * <summary>
    * Turns plain text into lines.
    * </summary>
    * <param name="text">The text.</param>
    * <returns>The lines, without empty ones at the start and the end, or two in a row.</returns>
    */
    public static IReadOnlyList<StyledLine> PlainLines(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Tidy([.. text.ReplaceLineEndings("\n").Split('\n').Select(line => StyledLine.Plain(line.TrimEnd()))]);
    }

    /**
    * <summary>
    * Takes the marks out of a line.
    * </summary>
    * <param name="line">The line.</param>
    * <returns>Its text.</returns>
    */
    private static string Unmark(string line)
    {
        return Mark().Replace(line, mark =>
        {
            if (mark.Groups["escaped"].Success)
            {
                return mark.Groups["escaped"].Value;
            }

            if (mark.Groups["code"].Success)
            {
                return mark.Groups["code"].Value;
            }

            if (mark.Groups["link"].Success)
            {
                return mark.Groups["link"].Value.Replace("`", string.Empty, StringComparison.Ordinal);
            }

            return mark.Groups["entity"].Value switch
            {
                "nbsp" => " ",
                "lt" => "<",
                "gt" => ">",
                "amp" => "&",
                "quot" => "\"",
                "#39" => "'",
                _ => mark.Groups["strong"].Value,
            };
        });
    }

    /**
    * <summary>
    * Takes out empty lines that separate nothing.
    * </summary>
    * <param name="lines">The lines.</param>
    * <returns>The others.</returns>
    */
    private static List<StyledLine> Tidy(List<StyledLine> lines)
    {
        List<StyledLine> tidy = [];
        foreach (StyledLine line in lines)
        {
            if (!IsEmpty(line) || (tidy.Count > 0 && !IsEmpty(tidy[^1])))
            {
                tidy.Add(line);
            }
        }

        if (tidy.Count > 0 && IsEmpty(tidy[^1]))
        {
            tidy.RemoveAt(tidy.Count - 1);
        }

        return tidy;
    }

    /**
    * <summary>
    * Whether a line has nothing to read.
    * </summary>
    * <param name="line">The line.</param>
    * <returns>True when it has not.</returns>
    */
    private static bool IsEmpty(StyledLine line)
    {
        return line.Spans.All(span => string.IsNullOrWhiteSpace(span.Text));
    }

    /** <summary>A heading, and its text.</summary> */
    [GeneratedRegex(@"^#{1,6}\s+(.*?)(\s+#+)?$")]
    private static partial Regex Heading();

    /** <summary>The start of a line that does not go on the one before: an item of a list, a quotation, a row of a table, or a rule.</summary> */
    [GeneratedRegex(@"^([-*+]\s|\d+[.)]\s|>|\||@\w|---)")]
    private static partial Regex OwnLine();

    /** <summary>A mark within a line: an escaped character, code, a link, a character by its name, or text made strong or slanted.</summary> */
    [GeneratedRegex(@"\\(?<escaped>[!-/:-@\[-`{-~])|`(?<code>[^`]+)`|!?\[(?<link>[^\]]*)\](\([^)]*\)|\[[^\]]*\])|&(?<entity>nbsp|lt|gt|amp|quot|\#39);|\*\*(?<strong>[^*]+)\*\*|(?<![\w*])\*(?<strong>[^\s*][^*]*)\*(?![\w*])", RegexOptions.ExplicitCapture)]
    private static partial Regex Mark();
}

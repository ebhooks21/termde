/**
* SampleDocument.cs
* Author: Eric Hooks, 2026
* Purpose: Generated documents for the mock editor (a 10,000-line C# file, a README, and a
* file full of wide characters) and a tiny keyword highlighter for them.
*/

using System.Globalization;
using Spectre.Console;
using Spectre.Tui;

namespace SpectreTuiSpike.Screens;

/**
* <summary>
* A document shown in the mock editor, with its own cursor and scroll position.
* </summary>
*/
internal sealed class SampleDocument
{
    /** <summary>C# keywords the highlighter colors.</summary> */
    private static readonly HashSet<string> _keywords =
    [
        "using", "namespace", "public", "private", "internal", "static", "sealed", "class", "record",
        "void", "int", "string", "bool", "var", "return", "new", "if", "else", "foreach", "in", "for",
        "while", "true", "false", "null", "readonly", "async", "await", "this",
    ];

    /**
    * <summary>
    * Creates a document.
    * </summary>
    * <param name="name">The file name shown on the tab.</param>
    * <param name="path">The path shown in the status bar.</param>
    * <param name="fileType">The file type shown in the status bar.</param>
    * <param name="lines">The document lines.</param>
    */
    private SampleDocument(string name, string path, string fileType, IReadOnlyList<string> lines)
    {
        Name = name;
        Path = path;
        FileType = fileType;
        Lines = lines;
    }

    /** <summary>The file name shown on the tab.</summary> */
    public string Name { get; }

    /** <summary>The path shown in the status bar.</summary> */
    public string Path { get; }

    /** <summary>The file type shown in the status bar.</summary> */
    public string FileType { get; }

    /** <summary>The document lines.</summary> */
    public IReadOnlyList<string> Lines { get; }

    /** <summary>The first visible line (zero-based).</summary> */
    public int TopLine { get; set; }

    /** <summary>The cursor line (zero-based).</summary> */
    public int CursorLine { get; set; }

    /** <summary>The cursor column, in characters (zero-based).</summary> */
    public int CursorColumn { get; set; }

    /**
    * <summary>
    * Generates a C# file of the given length by repeating a block of methods.
    * </summary>
    * <param name="lineCount">How many lines to generate.</param>
    * <returns>The document.</returns>
    */
    public static SampleDocument CreateLargeCSharp(int lineCount)
    {
        List<string> lines =
        [
            "// Generated sample used to measure scrolling and rendering speed",
            "using System.Text;",
            string.Empty,
            "namespace Termde.Samples;",
            string.Empty,
            "public sealed class LargeFile",
            "{",
        ];

        int method = 0;
        while (lines.Count < lineCount - 1)
        {
            string number = method.ToString(CultureInfo.InvariantCulture);
            lines.Add($"    // Method {number} builds a greeting and counts its characters");
            lines.Add($"    public static int Method{number}(string name, int repeat)");
            lines.Add("    {");
            lines.Add("        StringBuilder text = new();");
            lines.Add($"        for (int i = 0; i < repeat + {number}; i++)");
            lines.Add("        {");
            lines.Add("            text.Append(\"Hello, \").Append(name).Append('!');");
            lines.Add("        }");
            lines.Add(string.Empty);
            lines.Add("        return text.Length;");
            lines.Add("    }");
            lines.Add(string.Empty);
            method++;
        }

        lines = lines.Take(lineCount - 1).ToList();
        lines.Add("}");
        return new SampleDocument("LargeFile.cs", "/home/user/projects/termde/src/Termde.Samples/Generated/LargeFile.cs", "C#", lines);
    }

    /**
    * <summary>
    * Creates a short Markdown document.
    * </summary>
    * <returns>The document.</returns>
    */
    public static SampleDocument CreateReadme()
    {
        string[] lines =
        [
            "# termde",
            "Terminal Based Generic IDE",
            string.Empty,
            "This tab is short on purpose: switching to it from the 10,000-line file",
            "should redraw only the cells that differ.",
        ];
        return new SampleDocument("README.md", "/home/user/projects/termde/README.md", "Markdown", lines);
    }

    /**
    * <summary>
    * Creates a document of wide and combined characters to check that columns line up.
    * Each line ends with a '|' that should form a straight vertical line.
    * </summary>
    * <returns>The document.</returns>
    */
    public static SampleDocument CreateWideCharacters()
    {
        string[] lines =
        [
            "ASCII      abcdefgh|",
            "CJK        漢字かな|",
            "Hangul     한국어요|",
            "Emoji      😀🎉🚀👍|",
            "Box        ─│┌┐└┘├┤|",
            "Combining  éèêëéèab|",
        ];
        return new SampleDocument("漢字-wide.txt", "/home/user/projects/termde/漢字-wide.txt", "Text", lines);
    }

    /**
    * <summary>
    * Splits a line into colored spans: comments, strings, numbers, keywords, and type names.
    * Spectre.Tui replaces a cell's whole style when text is drawn, so every span carries the
    * background it sits on (the editor background, or the current-line highlight).
    * </summary>
    * <param name="line">The line text.</param>
    * <param name="background">The background color behind the line.</param>
    * <returns>The colored line.</returns>
    */
    public static TextLine Highlight(string line, Color background)
    {
        List<TextSpan> spans = [];
        int index = 0;
        while (index < line.Length)
        {
            char current = line[index];
            int start = index;

            // A comment runs to the end of the line
            if (current == '/' && index + 1 < line.Length && line[index + 1] == '/')
            {
                spans.Add(new TextSpan(line[index..], SpikeStyles.Comment with { Background = background }));
                break;
            }

            if (current == '"')
            {
                index = line.IndexOf('"', index + 1);
                index = index < 0 ? line.Length : index + 1;
                spans.Add(new TextSpan(line[start..index], SpikeStyles.String with { Background = background }));
                continue;
            }

            if (char.IsLetterOrDigit(current) || current == '_')
            {
                while (index < line.Length && (char.IsLetterOrDigit(line[index]) || line[index] == '_'))
                {
                    index++;
                }

                string word = line[start..index];
                spans.Add(new TextSpan(word, StyleOfWord(word) with { Background = background }));
                continue;
            }

            // Everything else (spaces and punctuation) up to the next interesting character
            while (index < line.Length && !char.IsLetterOrDigit(line[index]) && line[index] is not '"' and not '_' and not '/')
            {
                index++;
            }

            index = Math.Max(index, start + 1);
            spans.Add(new TextSpan(line[start..index], SpikeStyles.Text with { Background = background }));
        }

        return new TextLine(spans);
    }

    /**
    * <summary>
    * Chooses the style of a word.
    * </summary>
    * <param name="word">The word.</param>
    * <returns>Its style.</returns>
    */
    private static Style StyleOfWord(string word)
    {
        if (_keywords.Contains(word))
        {
            return SpikeStyles.Keyword;
        }

        if (char.IsDigit(word[0]))
        {
            return SpikeStyles.Number;
        }

        return char.IsUpper(word[0]) ? SpikeStyles.Type : SpikeStyles.Text;
    }
}

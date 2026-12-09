/**
* EditorConfigGlob.cs
* Author: Eric Hooks, 2026
* Purpose: The globs of .editorconfig section names, as the EditorConfig specification
* defines them: * and ** (within and across folders), ?, [character sets], {alternatives},
* {number..ranges}, and escapes; a glob without a slash matches in any folder below the file.
*/

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Termde.Core.Files;

/**
* <summary>
* One section glob, matched against paths relative to the .editorconfig file's folder.
* </summary>
*/
internal sealed partial class EditorConfigGlob
{
    /** <summary>The glob as a regular expression.</summary> */
    private readonly Regex? _regex;

    /** <summary>The number ranges, in the order of their groups.</summary> */
    private readonly List<(int Min, int Max)> _ranges;

    /**
    * <summary>
    * Creates a glob from its regular expression.
    * </summary>
    * <param name="regex">The expression, or null for a glob that matches nothing.</param>
    * <param name="ranges">The number ranges.</param>
    */
    private EditorConfigGlob(Regex? regex, List<(int Min, int Max)> ranges)
    {
        _regex = regex;
        _ranges = ranges;
    }

    /**
    * <summary>
    * Reads a glob.
    * </summary>
    * <param name="glob">The section name.</param>
    * <returns>The glob; one that matches nothing if it cannot be read.</returns>
    */
    public static EditorConfigGlob Parse(string glob)
    {
        ArgumentNullException.ThrowIfNull(glob);
        List<(int Min, int Max)> ranges = [];
        StringBuilder pattern = new("^");

        // Without a slash a glob matches in any folder; with one it is relative to the file's folder
        if (!glob.Contains('/', StringComparison.Ordinal))
        {
            pattern.Append("(?:.*/)?");
        }
        else if (glob.StartsWith('/'))
        {
            glob = glob[1..];
        }

        Convert(glob, pattern, ranges);
        pattern.Append('$');
        try
        {
            return new EditorConfigGlob(new Regex(pattern.ToString(), RegexOptions.CultureInvariant | RegexOptions.Singleline), ranges);
        }
        catch (ArgumentException)
        {
            return new EditorConfigGlob(null, ranges);
        }
    }

    /**
    * <summary>
    * Whether a path matches.
    * </summary>
    * <param name="path">The path relative to the .editorconfig file's folder, with "/" between folders.</param>
    * <returns>True when it matches.</returns>
    */
    public bool IsMatch(string path)
    {
        Match? match = _regex?.Match(path);
        if (match is null || !match.Success)
        {
            return false;
        }

        for (int index = 0; index < _ranges.Count; index++)
        {
            Group group = match.Groups["n" + index.ToString(CultureInfo.InvariantCulture)];
            if (group.Success && (!int.TryParse(group.Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int number) || number < _ranges[index].Min || number > _ranges[index].Max))
            {
                return false;
            }
        }

        return true;
    }

    /**
    * <summary>
    * Converts part of a glob to a regular expression.
    * </summary>
    * <param name="glob">The part.</param>
    * <param name="pattern">The expression so far.</param>
    * <param name="ranges">The number ranges so far.</param>
    */
    private static void Convert(string glob, StringBuilder pattern, List<(int Min, int Max)> ranges)
    {
        for (int index = 0; index < glob.Length; index++)
        {
            char character = glob[index];
            switch (character)
            {
                case '\\' when index + 1 < glob.Length:
                    pattern.Append(Regex.Escape(glob[++index].ToString()));
                    break;

                case '*' when index + 1 < glob.Length && glob[index + 1] == '*':
                    index++;

                    // "**/" after a slash or at the start may also match no folder at all
                    bool wholeFolders = (index == 1 || glob[index - 2] == '/') && index + 1 < glob.Length && glob[index + 1] == '/';
                    pattern.Append(wholeFolders ? "(?:.*/)?" : ".*");
                    index += wholeFolders ? 1 : 0;
                    break;

                case '*':
                    pattern.Append("[^/]*");
                    break;

                case '?':
                    pattern.Append("[^/]");
                    break;

                case '[':
                    index = ConvertSet(glob, index, pattern);
                    break;

                case '{':
                    index = ConvertBraces(glob, index, pattern, ranges);
                    break;

                default:
                    pattern.Append(Regex.Escape(character.ToString()));
                    break;
            }
        }
    }

    /**
    * <summary>
    * Converts a character set, such as [abc], [a-z], or [!abc]; a "[" without its "]" is itself.
    * </summary>
    * <param name="glob">The glob.</param>
    * <param name="start">Where the "[" is.</param>
    * <param name="pattern">The expression so far.</param>
    * <returns>Where the set ends.</returns>
    */
    private static int ConvertSet(string glob, int start, StringBuilder pattern)
    {
        int end = glob.IndexOf(']', start + 1);
        string set = end < 0 ? string.Empty : glob[(start + 1)..end];
        if (end < 0 || set.Length == 0 || set.Contains('/', StringComparison.Ordinal))
        {
            pattern.Append(@"\[");
            return start;
        }

        bool negated = set[0] is '!' or '^';
        pattern.Append(negated ? "[^" : "[");
        foreach (char character in negated ? set[1..] : set)
        {
            pattern.Append(character is '\\' or '[' or ']' or '^' ? "\\" + character : character.ToString());
        }

        pattern.Append(']');
        return end;
    }

    /**
    * <summary>
    * Converts braces: {a,b,c} matches any one of its parts, {1..10} a number in the range,
    * and braces with one part are themselves.
    * </summary>
    * <param name="glob">The glob.</param>
    * <param name="start">Where the "{" is.</param>
    * <param name="pattern">The expression so far.</param>
    * <param name="ranges">The number ranges so far.</param>
    * <returns>Where the braces end.</returns>
    */
    private static int ConvertBraces(string glob, int start, StringBuilder pattern, List<(int Min, int Max)> ranges)
    {
        int end = FindClosingBrace(glob, start);
        if (end < 0)
        {
            pattern.Append(@"\{");
            return start;
        }

        string inner = glob[(start + 1)..end];
        Match range = NumberRange().Match(inner);
        if (range.Success)
        {
            int first = int.Parse(range.Groups[1].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
            int last = int.Parse(range.Groups[2].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
            pattern.Append("(?<n").Append(ranges.Count.ToString(CultureInfo.InvariantCulture)).Append(@">[+-]?\d+)");
            ranges.Add((Math.Min(first, last), Math.Max(first, last)));
            return end;
        }

        List<string> parts = SplitAlternatives(inner);
        if (parts.Count == 1)
        {
            pattern.Append(@"\{");
            Convert(inner, pattern, ranges);
            pattern.Append(@"\}");
            return end;
        }

        pattern.Append("(?:");
        for (int index = 0; index < parts.Count; index++)
        {
            pattern.Append(index == 0 ? string.Empty : "|");
            Convert(parts[index], pattern, ranges);
        }

        pattern.Append(')');
        return end;
    }

    /**
    * <summary>
    * Finds the brace that closes one, past nested braces and escapes.
    * </summary>
    * <param name="glob">The glob.</param>
    * <param name="start">Where the "{" is.</param>
    * <returns>Where the "}" is, or -1.</returns>
    */
    private static int FindClosingBrace(string glob, int start)
    {
        int depth = 0;
        for (int index = start; index < glob.Length; index++)
        {
            switch (glob[index])
            {
                case '\\':
                    index++;
                    break;
                case '{':
                    depth++;
                    break;
                case '}' when --depth == 0:
                    return index;
            }
        }

        return -1;
    }

    /**
    * <summary>
    * Splits the inside of braces at the commas outside nested braces.
    * </summary>
    * <param name="inner">The inside of the braces.</param>
    * <returns>The parts.</returns>
    */
    private static List<string> SplitAlternatives(string inner)
    {
        List<string> parts = [];
        int depth = 0;
        int partStart = 0;
        for (int index = 0; index < inner.Length; index++)
        {
            switch (inner[index])
            {
                case '\\':
                    index++;
                    break;
                case '{':
                    depth++;
                    break;
                case '}':
                    depth--;
                    break;
                case ',' when depth == 0:
                    parts.Add(inner[partStart..index]);
                    partStart = index + 1;
                    break;
            }
        }

        parts.Add(inner[partStart..]);
        return parts;
    }

    /**
    * <summary>
    * A number range inside braces, such as 1..10 or -5..5.
    * </summary>
    * <returns>The pattern.</returns>
    */
    [GeneratedRegex(@"^([+-]?\d+)\.\.([+-]?\d+)$", RegexOptions.CultureInvariant)]
    private static partial Regex NumberRange();
}

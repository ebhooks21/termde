/**
* LanguageConfigurationReader.cs
* Author: Eric Hooks, 2026
* Purpose: Reads a language-configuration.json as VS Code reads one: comments, brackets,
* auto-closing pairs (as two-string arrays or objects with notIn), the characters before which
* pairs close, surrounding pairs, indentation patterns, and rules for Enter. Patterns are
* written for JavaScript, as a string or as an object with a pattern and flags; one .NET
* cannot read is left out with a message, as is any other entry that cannot be used. What the
* file leaves out comes as VS Code gives it: the auto-closing pairs from the brackets, and the
* surrounding pairs from the auto-closing ones.
*/

using System.Text.Json;
using System.Text.RegularExpressions;
using Termde.Sdk.Syntax;

namespace Termde.Core.Languages;

/**
* <summary>
* Reads language configurations.
* </summary>
*/
public static class LanguageConfigurationReader
{
    /**
    * <summary>
    * Reads a language configuration.
    * </summary>
    * <param name="text">The file's text: JSON, which may have comments and trailing commas.</param>
    * <param name="location">The file, for messages.</param>
    * <param name="problems">Gets a message for each problem found.</param>
    * <returns>The configuration; <see cref="LanguageConfiguration.Empty"/> when the text is not a JSON object.</returns>
    */
    public static LanguageConfiguration Read(string text, string location, ICollection<string> problems)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(location);
        ArgumentNullException.ThrowIfNull(problems);
        try
        {
            using JsonDocument document = JsonDocument.Parse(text, LanguagePackageReader.Options);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                problems.Add($"{location}: the file is not a JSON object, so it is left out.");
                return LanguageConfiguration.Empty;
            }

            IReadOnlyList<CharacterPair> brackets = Pairs(root, "brackets", location, problems);
            IReadOnlyList<AutoClosingPair> autoClosing = root.TryGetProperty("autoClosingPairs", out JsonElement pairs)
                ? AutoClosingPairs(pairs, location, problems)
                : [.. brackets.Select(bracket => new AutoClosingPair(bracket.Open, bracket.Close, []))];
            return new LanguageConfiguration
            {
                LineComment = LineComment(root),
                BlockComment = BlockComment(root),
                Brackets = brackets,
                AutoClosingPairs = autoClosing,
                AutoCloseBefore = LanguagePackageReader.String(root, "autoCloseBefore"),
                SurroundingPairs = root.TryGetProperty("surroundingPairs", out _)
                    ? Pairs(root, "surroundingPairs", location, problems)
                    : [.. autoClosing.Select(pair => new CharacterPair(pair.Open, pair.Close))],
                IndentationMatters = root.TryGetProperty("folding", out JsonElement folding) && folding.ValueKind == JsonValueKind.Object
                    && folding.TryGetProperty("offSide", out JsonElement offSide) && offSide.ValueKind == JsonValueKind.True,
                IndentationRules = IndentationRules(root, location, problems),
                OnEnterRules = OnEnterRules(root, location, problems),
            };
        }
        catch (JsonException exception)
        {
            problems.Add($"{location}: the file is not valid JSON ({exception.Message}), so it is left out.");
            return LanguageConfiguration.Empty;
        }
    }

    /**
    * <summary>
    * The line comment: <c>comments.lineComment</c>, a string or, in newer files, an object
    * with the string as its <c>comment</c>.
    * </summary>
    * <param name="root">The file's object.</param>
    * <returns>The line comment, or null.</returns>
    */
    private static string? LineComment(JsonElement root)
    {
        if (!root.TryGetProperty("comments", out JsonElement comments) || comments.ValueKind != JsonValueKind.Object
            || !comments.TryGetProperty("lineComment", out JsonElement line))
        {
            return null;
        }

        string? comment = line.ValueKind == JsonValueKind.String ? line.GetString() : LanguagePackageReader.String(line, "comment");
        return string.IsNullOrEmpty(comment) ? null : comment;
    }

    /**
    * <summary>
    * The block comment: <c>comments.blockComment</c>, an array of its two strings.
    * </summary>
    * <param name="root">The file's object.</param>
    * <returns>The block comment, or null.</returns>
    */
    private static CharacterPair? BlockComment(JsonElement root)
    {
        return root.TryGetProperty("comments", out JsonElement comments) && comments.ValueKind == JsonValueKind.Object
            && comments.TryGetProperty("blockComment", out JsonElement block) && TwoStrings(block) is { } pair
            ? pair
            : null;
    }

    /**
    * <summary>
    * A list of pairs, each an array of two strings or an object with <c>open</c> and
    * <c>close</c>.
    * </summary>
    * <param name="root">The file's object.</param>
    * <param name="name">The list's property.</param>
    * <param name="location">The file, for messages.</param>
    * <param name="problems">Gets a message for each problem found.</param>
    * <returns>The pairs.</returns>
    */
    private static List<CharacterPair> Pairs(JsonElement root, string name, string location, ICollection<string> problems)
    {
        if (!root.TryGetProperty(name, out JsonElement list) || list.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        List<CharacterPair> pairs = [];
        int index = 0;
        foreach (JsonElement entry in list.EnumerateArray())
        {
            if ((TwoStrings(entry) ?? OpenClose(entry)) is { } pair)
            {
                pairs.Add(pair);
            }
            else
            {
                problems.Add($"{location}: {name}[{index}] is not two strings, so it is left out.");
            }

            index++;
        }

        return pairs;
    }

    /**
    * <summary>
    * The auto-closing pairs: each an array of two strings, or an object with <c>open</c>,
    * <c>close</c>, and the kinds of text it is not closed in.
    * </summary>
    * <param name="list">The list.</param>
    * <param name="location">The file, for messages.</param>
    * <param name="problems">Gets a message for each problem found.</param>
    * <returns>The pairs.</returns>
    */
    private static List<AutoClosingPair> AutoClosingPairs(JsonElement list, string location, ICollection<string> problems)
    {
        if (list.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        List<AutoClosingPair> pairs = [];
        int index = 0;
        foreach (JsonElement entry in list.EnumerateArray())
        {
            if ((TwoStrings(entry) ?? OpenClose(entry)) is { } pair)
            {
                pairs.Add(new AutoClosingPair(pair.Open, pair.Close, NotIn(entry)));
            }
            else
            {
                problems.Add($"{location}: autoClosingPairs[{index}] is not two strings, so it is left out.");
            }

            index++;
        }

        return pairs;
    }

    /**
    * <summary>
    * The kinds of text an auto-closing pair is not closed in: its <c>notIn</c>, of
    * "string", "comment", and "regex".
    * </summary>
    * <param name="entry">The pair's entry.</param>
    * <returns>The kinds.</returns>
    */
    private static IReadOnlyList<SyntaxKind> NotIn(JsonElement entry)
    {
        if (entry.ValueKind != JsonValueKind.Object || !entry.TryGetProperty("notIn", out JsonElement list) || list.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return [.. list.EnumerateArray()
            .Where(item => item.ValueKind == JsonValueKind.String)
            .Select(item => item.GetString() switch
            {
                "string" => SyntaxKind.StringLiteral,
                "comment" => SyntaxKind.Comment,
                "regex" => SyntaxKind.RegularExpression,
                _ => (SyntaxKind?)null,
            })
            .OfType<SyntaxKind>()
            .Distinct()];
    }

    /**
    * <summary>
    * The indentation patterns.
    * </summary>
    * <param name="root">The file's object.</param>
    * <param name="location">The file, for messages.</param>
    * <param name="problems">Gets a message for each problem found.</param>
    * <returns>The patterns; null when the file has none.</returns>
    */
    private static IndentationRules? IndentationRules(JsonElement root, string location, ICollection<string> problems)
    {
        if (!root.TryGetProperty("indentationRules", out JsonElement rules) || rules.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        Regex? Read(string name) => rules.TryGetProperty(name, out JsonElement value) ? Pattern(value, $"{location}: indentationRules.{name}", problems) : null;
        IndentationRules read = new(Read("increaseIndentPattern"), Read("decreaseIndentPattern"), Read("indentNextLinePattern"), Read("unIndentedLinePattern"));
        return read is { Increase: null, Decrease: null, IndentNextLine: null, UnIndentedLine: null } ? null : read;
    }

    /**
    * <summary>
    * The rules for Enter.
    * </summary>
    * <param name="root">The file's object.</param>
    * <param name="location">The file, for messages.</param>
    * <param name="problems">Gets a message for each problem found.</param>
    * <returns>The rules.</returns>
    */
    private static List<OnEnterRule> OnEnterRules(JsonElement root, string location, ICollection<string> problems)
    {
        if (!root.TryGetProperty("onEnterRules", out JsonElement list) || list.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        List<OnEnterRule> rules = [];
        int index = 0;
        foreach (JsonElement entry in list.EnumerateArray())
        {
            string where = $"{location}: onEnterRules[{index++}]";
            if (entry.ValueKind != JsonValueKind.Object || !entry.TryGetProperty("beforeText", out JsonElement beforeValue)
                || !entry.TryGetProperty("action", out JsonElement actionValue) || actionValue.ValueKind != JsonValueKind.Object)
            {
                problems.Add($"{where} needs a beforeText and an action, so it is left out.");
                continue;
            }

            Regex? before = Pattern(beforeValue, $"{where}.beforeText", problems);
            Regex? after = entry.TryGetProperty("afterText", out JsonElement afterValue) ? Pattern(afterValue, $"{where}.afterText", problems) : null;
            Regex? previous = entry.TryGetProperty("previousLineText", out JsonElement previousValue) ? Pattern(previousValue, $"{where}.previousLineText", problems) : null;
            bool patternsRead = before is not null
                && (after is not null || !entry.TryGetProperty("afterText", out _))
                && (previous is not null || !entry.TryGetProperty("previousLineText", out _));
            if (!patternsRead || Action(actionValue, where, problems) is not { } action)
            {
                continue;
            }

            rules.Add(new OnEnterRule(before!, after, previous, action));
        }

        return rules;
    }

    /**
    * <summary>
    * A rule's action: how the new line is indented, the text added, and the indentation
    * given up.
    * </summary>
    * <param name="action">The action's object.</param>
    * <param name="where">The rule, for messages.</param>
    * <param name="problems">Gets a message for each problem found.</param>
    * <returns>The action; null when its indent is not one of the four.</returns>
    */
    private static EnterAction? Action(JsonElement action, string where, ICollection<string> problems)
    {
        string? indent = LanguagePackageReader.String(action, "indent");
        IndentAction? kind = indent switch
        {
            "none" or null => IndentAction.None,
            "indent" => IndentAction.Indent,
            "indentOutdent" => IndentAction.IndentOutdent,
            "outdent" => IndentAction.Outdent,
            _ => null,
        };
        if (kind is null)
        {
            problems.Add($"{where}.action.indent is \"{indent}\", not none, indent, indentOutdent, or outdent, so the rule is left out.");
            return null;
        }

        int remove = action.TryGetProperty("removeText", out JsonElement removeValue) && removeValue.TryGetInt32(out int count) && count > 0 ? count : 0;
        return new EnterAction(kind.Value, LanguagePackageReader.String(action, "appendText") ?? string.Empty, remove);
    }

    /**
    * <summary>
    * A pattern: a string, or an object with a <c>pattern</c> and JavaScript <c>flags</c>,
    * of which i (ignore case), m (multiline), and s (dot matches line breaks) apply.
    * </summary>
    * <param name="value">The pattern's value.</param>
    * <param name="where">The pattern, for messages.</param>
    * <param name="problems">Gets a message for each problem found.</param>
    * <returns>The pattern; null when it is missing or .NET cannot read it.</returns>
    */
    private static Regex? Pattern(JsonElement value, string where, ICollection<string> problems)
    {
        string? pattern = value.ValueKind == JsonValueKind.String ? value.GetString() : LanguagePackageReader.String(value, "pattern");
        string flags = LanguagePackageReader.String(value, "flags") ?? string.Empty;
        if (pattern is null)
        {
            problems.Add($"{where} is not a pattern, so it is left out.");
            return null;
        }

        RegexOptions options = RegexOptions.CultureInvariant;
        options |= flags.Contains('i', StringComparison.Ordinal) ? RegexOptions.IgnoreCase : RegexOptions.None;
        options |= flags.Contains('m', StringComparison.Ordinal) ? RegexOptions.Multiline : RegexOptions.None;
        options |= flags.Contains('s', StringComparison.Ordinal) ? RegexOptions.Singleline : RegexOptions.None;
        try
        {
            return new Regex(pattern, options, LanguageConfiguration.MatchTimeout);
        }
        catch (ArgumentException exception)
        {
            problems.Add($"{where} is not a regular expression .NET can read ({exception.Message}), so it is left out.");
            return null;
        }
    }

    /**
    * <summary>
    * A pair written as an array of two strings.
    * </summary>
    * <param name="value">The value.</param>
    * <returns>The pair; null when the value is not two non-empty strings.</returns>
    */
    private static CharacterPair? TwoStrings(JsonElement value)
    {
        return value.ValueKind == JsonValueKind.Array && value.GetArrayLength() == 2
            && value[0].ValueKind == JsonValueKind.String && value[1].ValueKind == JsonValueKind.String
            && value[0].GetString() is { Length: > 0 } open && value[1].GetString() is { Length: > 0 } close
            ? new CharacterPair(open, close)
            : null;
    }

    /**
    * <summary>
    * A pair written as an object with <c>open</c> and <c>close</c>.
    * </summary>
    * <param name="value">The value.</param>
    * <returns>The pair; null when the value is not such an object.</returns>
    */
    private static CharacterPair? OpenClose(JsonElement value)
    {
        return LanguagePackageReader.String(value, "open") is { Length: > 0 } open && LanguagePackageReader.String(value, "close") is { Length: > 0 } close
            ? new CharacterPair(open, close)
            : null;
    }
}

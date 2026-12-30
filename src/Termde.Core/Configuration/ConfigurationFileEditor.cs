/**
* ConfigurationFileEditor.cs
* Author: Eric Hooks, 2026
* Purpose: Changes one setting in a configuration file's text, as a settings editor does,
* leaving every other character as it was: the key found through Tomlyn's syntax tree has its
* value replaced, or its line taken out, and a key the file lacks gets a line of its own, in
* its section's table when the file has one. The result is read back before it is given.
*/

using System.Globalization;
using System.Text;
using Tomlyn.Model;
using Tomlyn.Parsing;
using Tomlyn.Syntax;
using Termde.Sdk.Notifications;

namespace Termde.Core.Configuration;

/**
* <summary>
* How changing a setting in a configuration file went.
* </summary>
*/
public enum ConfigurationEditOutcome
{
    /** <summary>The text changed.</summary> */
    Changed,

    /** <summary>The file already says what was asked: it sets the value, or does not set the key.</summary> */
    Unchanged,

    /** <summary>The file is not valid TOML, so it was left alone: the user's text is never written over.</summary> */
    InvalidFile,

    /** <summary>The file could not be changed, or written, for the reason given.</summary> */
    Failed,
}

/**
* <summary>
* The result of changing a setting in a configuration file.
* </summary>
* <param name="Outcome">How it went.</param>
* <param name="Text">The new text when it changed; otherwise the text as it was.</param>
* <param name="Problem">Why not, as a sentence, when the file is not valid TOML or could not be changed; otherwise null.</param>
*/
public sealed record ConfigurationEdit(ConfigurationEditOutcome Outcome, string Text, string? Problem);

/**
* <summary>
* Changes settings in configuration files' text. A key is found in whatever form the file
* writes it: in a table (<c>[editor]</c> then <c>tab-size = 2</c>), as a dotted key
* (<c>editor.tab-size = 2</c>), both at once, or in an inline table. A key the file lacks goes
* after the last key of the table whose name is the longest start of the key; without one,
* among the dotted keys at the top of the file, or in a new table at its end when the file
* has tables but no keys at its top. Lines added take the file's line breaks and the
* indentation of the keys beside them.
* </summary>
*/
public static class ConfigurationFileEditor
{
    /** <summary>How messages name the file being changed; the caller names it in its own.</summary> */
    private const string Location = "the file";

    /**
    * <summary>
    * Sets a setting's value in a configuration file's text, or takes the setting out of it.
    * </summary>
    * <param name="text">The file's text; null or empty for a file that does not exist yet.</param>
    * <param name="key">The setting's key, such as "editor.tab-size".</param>
    * <param name="value">The value, a bool, long, or string; null to take the key out, so a lower layer's value applies.</param>
    * <returns>The new text, or why the file was left alone.</returns>
    */
    public static ConfigurationEdit Set(string? text, string key, object? value)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        text ??= string.Empty;
        string[] path = key.Split('.');
        if (value is not (null or bool or long or string))
        {
            throw new ArgumentException($"A setting's value is a bool, a long, or a string, not {value.GetType().Name}.", nameof(value));
        }

        List<ConfigurationProblem> problems = [];
        if (!ConfigurationReader.TryParse(text, Location, problems, out _, out _))
        {
            ConfigurationProblem? first = problems.FirstOrDefault(problem => problem.Severity == NotificationSeverity.Error);
            string where = first is not null && first.Location.StartsWith(Location + " ", StringComparison.Ordinal) ? first.Location[(Location.Length + 1)..] + ": " : string.Empty;
            string detail = first is null ? string.Empty : $" ({where}{first.Message.TrimEnd('.')})";
            return new ConfigurationEdit(ConfigurationEditOutcome.InvalidFile, text, $"It is not valid TOML{detail}.");
        }

        DocumentSyntax document = SyntaxParser.Parse(text, Location, true);
        List<Entry> entries = Entries(document);
        Entry? found = entries.FirstOrDefault(entry => entry.Path.SequenceEqual(path, StringComparer.Ordinal));
        string newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        string? edited;
        string? refusal = null;
        if (found is not null)
        {
            if (value is null && found.IsInline)
            {
                refusal = $"It sets {key} in an inline table, which termde does not take keys out of: edit the file to take it out.";
                edited = null;
            }
            else
            {
                edited = value is null ? RemoveLine(text, found.KeyValue) : Replace(text, found.KeyValue.Value!, Format(value));
            }
        }
        else if (value is null)
        {
            return new ConfigurationEdit(ConfigurationEditOutcome.Unchanged, text, null);
        }
        else if (entries.FirstOrDefault(entry => IsStartOf(entry.Path, path)) is { } taken)
        {
            // A key on the way holds a value: an inline table, which cannot be added to elsewhere, or something else
            refusal = taken.KeyValue.Value is InlineTableSyntax
                ? $"It sets {string.Join('.', taken.Path)} as an inline table, which termde does not add keys to: edit the file to add {key}."
                : $"It sets {string.Join('.', taken.Path)} to a value, so {key} cannot be added: edit the file.";
            edited = null;
        }
        else
        {
            edited = Insert(text, document, path, Format(value), newline);
        }

        if (edited is null)
        {
            return new ConfigurationEdit(ConfigurationEditOutcome.Failed, text, refusal);
        }

        if (edited == text)
        {
            return new ConfigurationEdit(ConfigurationEditOutcome.Unchanged, text, null);
        }

        // Read back as the configuration service will read it: a change that does not say what was asked is not written
        return ReadsBack(edited, path, value)
            ? new ConfigurationEdit(ConfigurationEditOutcome.Changed, edited, null)
            : new ConfigurationEdit(ConfigurationEditOutcome.Failed, text, $"termde could not change {key} without changing what the rest of the file says: edit the file.");
    }

    /**
    * <summary>
    * Writes a value as TOML: true or false, a whole number, or text in double quotes with
    * the characters TOML needs escaped.
    * </summary>
    * <param name="value">The value: a bool, long, or string.</param>
    * <returns>The TOML text.</returns>
    */
    public static string Format(object value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value switch
        {
            bool flag => flag ? "true" : "false",
            long number => number.ToString(CultureInfo.InvariantCulture),
            string text => Quote(text),
            _ => throw new ArgumentException($"A setting's value is a bool, a long, or a string, not {value.GetType().Name}.", nameof(value)),
        };
    }

    /**
    * <summary>
    * Writes text as a TOML basic string.
    * </summary>
    * <param name="text">The text.</param>
    * <returns>It in double quotes, with quotes, backslashes, and control characters escaped.</returns>
    */
    private static string Quote(string text)
    {
        StringBuilder quoted = new("\"");
        foreach (char character in text)
        {
            quoted.Append(character switch
            {
                '"' => "\\\"",
                '\\' => "\\\\",
                '\b' => "\\b",
                '\t' => "\\t",
                '\n' => "\\n",
                '\f' => "\\f",
                '\r' => "\\r",
                < ' ' or '\u007f' => $"\\u{(int)character:X4}",
                _ => character.ToString(),
            });
        }

        return quoted.Append('"').ToString();
    }

    /**
    * <summary>
    * Lists every key and value of a file with its full path: those at its top, those of its
    * tables (not of its arrays of tables, which hold no settings), and those of inline tables
    * within them.
    * </summary>
    * <param name="document">The file's syntax tree.</param>
    * <returns>The entries, in the order of the file.</returns>
    */
    private static List<Entry> Entries(DocumentSyntax document)
    {
        List<Entry> entries = [];
        foreach (KeyValueSyntax keyValue in document.KeyValues)
        {
            Add(entries, [], keyValue, isInline: false);
        }

        foreach (TableSyntax table in document.Tables.OfType<TableSyntax>())
        {
            string[] name = Parts(table.Name!);
            foreach (KeyValueSyntax keyValue in table.Items.OfType<KeyValueSyntax>())
            {
                Add(entries, name, keyValue, isInline: false);
            }
        }

        return entries;
    }

    /**
    * <summary>
    * Adds a key and value to the entries, and those of the inline table it holds, if any.
    * </summary>
    * <param name="entries">The entries.</param>
    * <param name="table">The path of the table it is in.</param>
    * <param name="keyValue">The key and value.</param>
    * <param name="isInline">True inside an inline table.</param>
    */
    private static void Add(List<Entry> entries, string[] table, KeyValueSyntax keyValue, bool isInline)
    {
        string[] path = [.. table, .. Parts(keyValue.Key!)];
        entries.Add(new Entry(path, keyValue, isInline));
        if (keyValue.Value is InlineTableSyntax inline)
        {
            foreach (InlineTableItemSyntax item in inline.Items)
            {
                if (item.KeyValue is { } inner)
                {
                    Add(entries, path, inner, isInline: true);
                }
            }
        }
    }

    /**
    * <summary>
    * The parts of a key as TOML reads them: bare parts as written, quoted ones without their
    * quotes and escapes.
    * </summary>
    * <param name="key">The key.</param>
    * <returns>The parts.</returns>
    */
    private static string[] Parts(KeySyntax key)
    {
        return [Part(key.Key!), .. key.DotKeys.Select(dotted => Part(dotted.Key!))];
    }

    /**
    * <summary>
    * One part of a key.
    * </summary>
    * <param name="part">The part.</param>
    * <returns>Its name.</returns>
    */
    private static string Part(BareKeyOrStringValueSyntax part)
    {
        return part switch
        {
            BareKeySyntax bare => bare.Key?.Text ?? string.Empty,
            StringValueSyntax quoted => quoted.Value ?? string.Empty,
            _ => part.ToString().Trim(),
        };
    }

    /**
    * <summary>
    * Whether a path is a start of another, shorter than it.
    * </summary>
    * <param name="start">The start.</param>
    * <param name="path">The path.</param>
    * <returns>True when the path begins with every part of the start, and goes on.</returns>
    */
    private static bool IsStartOf(string[] start, string[] path)
    {
        return start.Length < path.Length && path.Take(start.Length).SequenceEqual(start, StringComparer.Ordinal);
    }

    /**
    * <summary>
    * Replaces a value, and nothing around it.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="value">The value's syntax.</param>
    * <param name="replacement">The new value as TOML.</param>
    * <returns>The new text.</returns>
    */
    private static string Replace(string text, ValueSyntax value, string replacement)
    {
        int start = value.Span.Start.Offset;
        int end = value.Span.End.Offset + 1;
        return string.Concat(text.AsSpan(0, start), replacement, text.AsSpan(end));
    }

    /**
    * <summary>
    * Takes a key's line out, with its indentation, a comment after it on the line, and its
    * line break; the lines around it stay.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="keyValue">The key and value.</param>
    * <returns>The new text.</returns>
    */
    private static string RemoveLine(string text, KeyValueSyntax keyValue)
    {
        int start = LineStart(text, keyValue.Span.Start.Offset);
        int end = keyValue.EndOfLineToken is { } lineEnd ? lineEnd.Span.End.Offset + 1 : text.Length;
        return string.Concat(text.AsSpan(0, start), text.AsSpan(end));
    }

    /**
    * <summary>
    * Adds a key the file lacks, on a line of its own.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="document">Its syntax tree.</param>
    * <param name="path">The key's parts.</param>
    * <param name="value">The value as TOML.</param>
    * <param name="newline">The file's line break.</param>
    * <returns>The new text.</returns>
    */
    private static string Insert(string text, DocumentSyntax document, string[] path, string value, string newline)
    {
        // The table whose name is the longest start of the key, as [extensions.file-finder] for extensions.file-finder.enabled
        TableSyntax? table = document.Tables.OfType<TableSyntax>()
            .Select(candidate => (Table: candidate, Name: Parts(candidate.Name!)))
            .Where(candidate => IsStartOf(candidate.Name, path))
            .OrderByDescending(candidate => candidate.Name.Length)
            .Select(candidate => candidate.Table)
            .FirstOrDefault();
        if (table is not null)
        {
            string rest = string.Join('.', path.Skip(Parts(table.Name!).Length));
            KeyValueSyntax? last = table.Items.OfType<KeyValueSyntax>().LastOrDefault();
            return last is not null
                ? After(text, last.EndOfLineToken, last.Span.Start.Offset, $"{rest} = {value}", newline)
                : After(text, table.EndOfLineToken, null, $"{rest} = {value}", newline);
        }

        string key = string.Join('.', path);
        if (document.KeyValues.ChildrenCount > 0)
        {
            KeyValueSyntax last = document.KeyValues.GetChild(document.KeyValues.ChildrenCount - 1)!;
            return After(text, last.EndOfLineToken, last.Span.Start.Offset, $"{key} = {value}", newline);
        }

        if (document.Tables.ChildrenCount == 0)
        {
            // Empty, or only comments: the key goes at the end
            return Append(text, $"{key} = {value}{newline}", newline, blankLineBefore: false);
        }

        // Only tables: a new one at the end, as the file is written
        string section = string.Join('.', path[..^1]);
        return Append(text, $"[{section}]{newline}{path[^1]} = {value}{newline}", newline, blankLineBefore: true);
    }

    /**
    * <summary>
    * Puts a line after another: after a key's line, with its indentation, or after a
    * table's header.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="lineEnd">The line break of the line it goes after; null when that line ends the file without one.</param>
    * <param name="indentedFrom">Where the key whose indentation it takes starts; null for none, after a header.</param>
    * <param name="line">The line, without indentation or line break.</param>
    * <param name="newline">The file's line break.</param>
    * <returns>The new text.</returns>
    */
    private static string After(string text, SyntaxToken? lineEnd, int? indentedFrom, string line, string newline)
    {
        string indentation = indentedFrom is { } start ? text[LineStart(text, start)..start] : string.Empty;
        if (lineEnd is null)
        {
            return text + newline + indentation + line + newline;
        }

        int at = lineEnd.Span.End.Offset + 1;
        return text[..at] + indentation + line + newline + text[at..];
    }

    /**
    * <summary>
    * Puts lines at the end of the text, after a line break if its last line lacks one.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="lines">The lines, each with its line break.</param>
    * <param name="newline">The file's line break.</param>
    * <param name="blankLineBefore">True to leave a blank line before them, unless the text is empty or ends with one.</param>
    * <returns>The new text.</returns>
    */
    private static string Append(string text, string lines, string newline, bool blankLineBefore)
    {
        StringBuilder result = new(text);
        if (text.Length > 0 && !text.EndsWith('\n'))
        {
            result.Append(newline);
        }

        bool endsWithBlankLine = result.ToString().EndsWith(newline + newline, StringComparison.Ordinal);
        if (blankLineBefore && text.Length > 0 && !endsWithBlankLine)
        {
            result.Append(newline);
        }

        return result.Append(lines).ToString();
    }

    /**
    * <summary>
    * The start of the line a position is on.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="offset">The position.</param>
    * <returns>The position after the line break before it, or 0.</returns>
    */
    private static int LineStart(string text, int offset)
    {
        return offset == 0 ? 0 : text.LastIndexOf('\n', offset - 1) + 1;
    }

    /**
    * <summary>
    * Checks that the new text is valid TOML and gives the key the value asked, or none.
    * </summary>
    * <param name="text">The new text.</param>
    * <param name="path">The key's parts.</param>
    * <param name="value">The value asked; null for none.</param>
    * <returns>True when it reads back so.</returns>
    */
    private static bool ReadsBack(string text, string[] path, object? value)
    {
        if (!ConfigurationReader.TryParse(text, Location, [], out TomlTable model, out _))
        {
            return false;
        }

        object? found = model;
        foreach (string part in path)
        {
            found = found is TomlTable table && table.TryGetValue(part, out object? next) ? next : null;
        }

        return Equals(found, value);
    }

    /**
    * <summary>
    * A key and value of the file, with its full path.
    * </summary>
    * <param name="Path">The parts of its key, from the top of the file.</param>
    * <param name="KeyValue">Its syntax.</param>
    * <param name="IsInline">True inside an inline table.</param>
    */
    private sealed record Entry(string[] Path, KeyValueSyntax KeyValue, bool IsInline);
}

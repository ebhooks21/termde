/**
* KeymapReport.cs
* Author: Eric Hooks, 2026
* Purpose: Writes the key bindings in effect, with their arguments, and the problems found in
* them as a table: as styled lines for the key bindings view, and as plain text for termde
* --list-keys.
*/

using System.Globalization;
using System.Text;
using Termde.Sdk.Commands;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Notifications;
using Termde.Sdk.Views;

namespace Termde.Core.Keymaps;

/**
* <summary>
* Formats the keymap as a report.
* </summary>
*/
public static class KeymapReport
{
    /**
    * <summary>
    * Writes the report as plain text: the text of <see cref="FormatLines"/>, one line each.
    * </summary>
    * <param name="keymap">The keymap.</param>
    * <param name="commands">The commands, for their titles.</param>
    * <returns>The report, ending with a line break.</returns>
    */
    public static string Format(IKeymap keymap, ICommandRegistry commands)
    {
        StringBuilder report = new();
        foreach (StyledLine line in FormatLines(keymap, commands))
        {
            report.AppendLine(line.Text);
        }

        return report.ToString();
    }

    /**
    * <summary>
    * Writes every binding in effect, sorted by keys, with its command, the command's title
    * and the binding's arguments, written as the configuration file's <c>args</c> are, its
    * condition, and its layer; a binding that a higher one with the same keys and
    * condition replaces is marked "overridden" and muted. The problems follow the table,
    * styled by severity.
    * </summary>
    * <param name="keymap">The keymap.</param>
    * <param name="commands">The commands, for their titles.</param>
    * <returns>The lines of the report.</returns>
    */
    public static IReadOnlyList<StyledLine> FormatLines(IKeymap keymap, ICommandRegistry commands)
    {
        ArgumentNullException.ThrowIfNull(keymap);
        ArgumentNullException.ThrowIfNull(commands);
        IReadOnlyList<KeyBinding> bindings = keymap.Bindings;
        List<(string[] Cells, string Style)> rows = [(["Keys", "Command", "Title", "When", "Layer"], StyleTokens.Heading)];
        IEnumerable<int> order = Enumerable.Range(0, bindings.Count)
            .OrderBy(index => bindings[index].Keys.ToString(), StringComparer.OrdinalIgnoreCase)
            .ThenBy(index => index);
        foreach (int index in order)
        {
            KeyBinding binding = bindings[index];
            bool overridden = bindings.Take(index).Any(higher => higher.Keys == binding.Keys && higher.When == binding.When);
            string title = commands.TryGetCommand(binding.CommandId, out CommandDefinition? command) ? command.DisplayName : "(not a command)";
            if (binding.Arguments.Count > 0)
            {
                title += " " + FormatArguments(binding.Arguments);
            }

            string layer = binding.Layer.ToString().ToLowerInvariant() + (overridden ? ", overridden" : string.Empty);
            rows.Add(([binding.Keys.ToString(), binding.CommandId, title, binding.When, layer], overridden ? StyleTokens.Muted : StyleTokens.Default));
        }

        List<StyledLine> lines = [];
        if (bindings.Count == 0)
        {
            lines.Add(StyledLine.Plain("No key bindings."));
        }
        else
        {
            AddTable(lines, rows);
        }

        IReadOnlyList<KeymapDiagnostic> diagnostics = keymap.GetDiagnostics();
        lines.Add(StyledLine.Empty);
        if (diagnostics.Count == 0)
        {
            lines.Add(StyledLine.Plain("No problems found."));
        }
        else
        {
            int errors = diagnostics.Count(diagnostic => diagnostic.Severity == NotificationSeverity.Error);
            int warnings = diagnostics.Count(diagnostic => diagnostic.Severity == NotificationSeverity.Warning);
            int notes = diagnostics.Count - errors - warnings;
            lines.Add(StyledLine.Plain(string.Create(CultureInfo.InvariantCulture, $"Problems ({Count(errors, "error")}, {Count(warnings, "warning")}, {Count(notes, "note")}):"), StyleTokens.Heading));
            foreach (KeymapDiagnostic diagnostic in diagnostics)
            {
                string style = diagnostic.Severity switch
                {
                    NotificationSeverity.Error => StyleTokens.Error,
                    NotificationSeverity.Warning => StyleTokens.Warning,
                    _ => StyleTokens.Default,
                };
                lines.Add(StyledLine.Plain("  " + diagnostic, style));
            }
        }

        return lines;
    }

    /**
    * <summary>
    * Writes a count with its noun, such as "1 error" or "2 errors".
    * </summary>
    * <param name="count">The count.</param>
    * <param name="noun">The noun, singular.</param>
    * <returns>The text.</returns>
    */
    private static string Count(int count, string noun)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{count} {noun}{(count == 1 ? string.Empty : "s")}");
    }

    /**
    * <summary>
    * Writes a binding's arguments as an inline table of the configuration file, such as
    * <c>{ menu = "file" }</c>, so bindings of one command with different arguments can be
    * told apart.
    * </summary>
    * <param name="arguments">The arguments.</param>
    * <returns>The table.</returns>
    */
    private static string FormatArguments(CommandArguments arguments)
    {
        IEnumerable<string> values = arguments.Names.Select(name => $"{name} = {(arguments.TryGetValue(name, out object? value) ? FormatValue(value) : string.Empty)}");
        return $"{{ {string.Join(", ", values)} }}";
    }

    /**
    * <summary>
    * Writes an argument's value as the configuration file does: text in quotes, true or
    * false, or a number.
    * </summary>
    * <param name="value">The value.</param>
    * <returns>The value as written.</returns>
    */
    private static string FormatValue(object value)
    {
        return value switch
        {
            string text => "\"" + text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"",
            bool flag => flag ? "true" : "false",
            _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty,
        };
    }

    /**
    * <summary>
    * Adds rows as columns separated by two spaces, without trailing spaces, each row in its
    * style.
    * </summary>
    * <param name="lines">The lines being built.</param>
    * <param name="rows">The rows, the header first.</param>
    */
    private static void AddTable(List<StyledLine> lines, List<(string[] Cells, string Style)> rows)
    {
        int columns = rows[0].Cells.Length;
        int[] widths = [.. Enumerable.Range(0, columns).Select(column => rows.Max(row => row.Cells[column].Length))];
        foreach ((string[] cells, string style) in rows)
        {
            StringBuilder line = new();
            for (int column = 0; column < columns; column++)
            {
                line.Append(column == columns - 1 ? cells[column] : cells[column].PadRight(widths[column] + 2));
            }

            lines.Add(StyledLine.Plain(line.ToString().TrimEnd(), style));
        }
    }
}

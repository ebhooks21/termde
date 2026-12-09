/**
* KeymapReport.cs
* Author: Eric Hooks, 2026
* Purpose: Writes the key bindings in effect and the problems found in them as a plain text
* table, for termde --list-keys and, later, the key binding reference.
*/

using System.Text;
using Termde.Sdk.Commands;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Notifications;

namespace Termde.Core.Keymaps;

/**
* <summary>
* Formats the keymap as text.
* </summary>
*/
public static class KeymapReport
{
    /**
    * <summary>
    * Writes every binding in effect, sorted by keys, with its command, the command's title,
    * its condition, and its layer; a binding that a higher one with the same keys and
    * condition replaces is marked "overridden". The problems follow the table.
    * </summary>
    * <param name="keymap">The keymap.</param>
    * <param name="commands">The commands, for their titles.</param>
    * <returns>The report, ending with a line break.</returns>
    */
    public static string Format(IKeymap keymap, ICommandRegistry commands)
    {
        ArgumentNullException.ThrowIfNull(keymap);
        ArgumentNullException.ThrowIfNull(commands);

        IReadOnlyList<KeyBinding> bindings = keymap.Bindings;
        List<string[]> rows = [["Keys", "Command", "Title", "When", "Layer"]];
        IEnumerable<int> order = Enumerable.Range(0, bindings.Count)
            .OrderBy(index => bindings[index].Keys.ToString(), StringComparer.OrdinalIgnoreCase)
            .ThenBy(index => index);
        foreach (int index in order)
        {
            KeyBinding binding = bindings[index];
            bool overridden = bindings.Take(index).Any(higher => higher.Keys == binding.Keys && higher.When == binding.When);
            string title = commands.TryGetCommand(binding.CommandId, out CommandDefinition? command) ? command.DisplayName : "(not a command)";
            string layer = binding.Layer.ToString().ToLowerInvariant() + (overridden ? ", overridden" : string.Empty);
            rows.Add([binding.Keys.ToString(), binding.CommandId, title, binding.When, layer]);
        }

        StringBuilder report = new();
        if (bindings.Count == 0)
        {
            report.AppendLine("No key bindings.");
        }
        else
        {
            AppendTable(report, rows);
        }

        IReadOnlyList<KeymapDiagnostic> diagnostics = keymap.GetDiagnostics();
        report.AppendLine();
        if (diagnostics.Count == 0)
        {
            report.AppendLine("No problems found.");
        }
        else
        {
            int errors = diagnostics.Count(diagnostic => diagnostic.Severity == NotificationSeverity.Error);
            int warnings = diagnostics.Count(diagnostic => diagnostic.Severity == NotificationSeverity.Warning);
            int notes = diagnostics.Count - errors - warnings;
            report.AppendLine(System.Globalization.CultureInfo.InvariantCulture, $"Problems ({Count(errors, "error")}, {Count(warnings, "warning")}, {Count(notes, "note")}):");
            foreach (KeymapDiagnostic diagnostic in diagnostics)
            {
                report.Append("  ").AppendLine(diagnostic.ToString());
            }
        }

        return report.ToString();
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
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{count} {noun}{(count == 1 ? string.Empty : "s")}");
    }

    /**
    * <summary>
    * Appends rows as columns separated by two spaces, without trailing spaces.
    * </summary>
    * <param name="report">The text being built.</param>
    * <param name="rows">The rows, the header first.</param>
    */
    private static void AppendTable(StringBuilder report, List<string[]> rows)
    {
        int columns = rows[0].Length;
        int[] widths = [.. Enumerable.Range(0, columns).Select(column => rows.Max(row => row[column].Length))];
        foreach (string[] row in rows)
        {
            StringBuilder line = new();
            for (int column = 0; column < columns; column++)
            {
                line.Append(column == columns - 1 ? row[column] : row[column].PadRight(widths[column] + 2));
            }

            report.AppendLine(line.ToString().TrimEnd());
        }
    }
}

/**
* WorkspaceStateFile.cs
* Author: Eric Hooks, 2026
* Purpose: Reads and writes the files in termde's state folder that remember workspaces (which
* ones the user trusts, and which were opened lately): a TOML list of workspaces, each a
* table, written whole and atomically so another termde never reads half a file.
*/

using System.Text;
using Termde.Core.Configuration;
using Termde.Core.Files;
using Tomlyn;
using Tomlyn.Model;
using Tomlyn.Serialization;

namespace Termde.Core.Workspaces;

/**
* <summary>
* A state file: a comment saying what it is, then <c>[[workspaces]]</c> tables. termde writes
* it; a file someone broke by hand is read as empty and written anew.
* </summary>
*/
internal static class WorkspaceStateFile
{
    /** <summary>The key of the list of workspaces.</summary> */
    public const string ListKey = "workspaces";

    /** <summary>The key of a workspace's root folder, in each table.</summary> */
    public const string PathKey = "path";

    /** <summary>Text written without a byte order mark, as TOML files are.</summary> */
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    /**
    * <summary>
    * Reads a state file's tables: those with a path, in order. A file that does not exist
    * has none.
    * </summary>
    * <param name="file">The file.</param>
    * <param name="problem">Why the file could not be read, or is not a state file; null when it was read.</param>
    * <returns>The tables; none when the file could not be read.</returns>
    */
    public static IReadOnlyList<TomlTable> Read(string file, out string? problem)
    {
        problem = null;
        string text;
        try
        {
            if (!File.Exists(file))
            {
                return [];
            }

            text = File.ReadAllText(file);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            problem = exception.Message;
            return [];
        }

        List<ConfigurationProblem> problems = [];
        if (!ConfigurationReader.TryParse(text, file, problems, out TomlTable model, out TomlMetadataStore _))
        {
            problem = problems.FirstOrDefault()?.ToString() ?? "It is not valid TOML.";
            return [];
        }

        return model.TryGetValue(ListKey, out object? list) && list is TomlTableArray tables
            ? [.. tables.Where(table => table.TryGetValue(PathKey, out object? path) && path is string { Length: > 0 })]
            : [];
    }

    /**
    * <summary>
    * Writes a state file whole: in a temporary file renamed over the old one, making the
    * state folder when it does not exist yet.
    * </summary>
    * <param name="file">The file.</param>
    * <param name="comment">What the file is, written as comment lines at its top.</param>
    * <param name="tables">The workspaces' tables, in order.</param>
    * <exception cref="IOException">The file cannot be written.</exception>
    * <exception cref="UnauthorizedAccessException">The user may not write it.</exception>
    */
    public static void Write(string file, string comment, IEnumerable<TomlTable> tables)
    {
        TomlTableArray list = [];
        foreach (TomlTable table in tables)
        {
            list.Add(table);
        }

        TomlTable model = new() { [ListKey] = list };
        StringBuilder text = new();
        foreach (string line in comment.Split('\n'))
        {
            text.Append("# ").Append(line).Append('\n');
        }

        text.Append('\n').Append(TomlSerializer.Serialize(model));
        byte[] bytes = Utf8.GetBytes(text.ToString());
        SafeFileWriter.Write(file, stream => stream.Write(bytes));
    }

    /**
    * <summary>
    * The root folder a table is for.
    * </summary>
    * <param name="table">A table <see cref="Read"/> gave.</param>
    * <returns>Its path.</returns>
    */
    public static string PathOf(TomlTable table)
    {
        return (string)table[PathKey];
    }
}

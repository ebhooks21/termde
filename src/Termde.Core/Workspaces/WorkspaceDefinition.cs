/**
* WorkspaceDefinition.cs
* Author: Eric Hooks, 2026
* Purpose: Reads a workspace's file, .termde/workspace.toml: the workspace's name and the
* folders it shows, each checked so that it exists and no folder is inside another, with every
* problem described by its line, as the configuration files' problems are.
*/

using System.Globalization;
using Termde.Core.Configuration;
using Termde.Core.Files;
using Termde.Sdk.Notifications;
using Termde.Sdk.Workspaces;
using Tomlyn.Model;
using Tomlyn.Serialization;

namespace Termde.Core.Workspaces;

/**
* <summary>
* What a workspace's file says.
* </summary>
* <param name="IsValid">False when the file is not valid TOML: nothing in it applies.</param>
* <param name="Name">The name it gives the workspace, or null.</param>
* <param name="Folders">The folders it lists that can be shown; empty when it lists none.</param>
* <param name="Problems">The problems found, in the order of the file.</param>
*/
public sealed record WorkspaceDefinition(bool IsValid, string? Name, IReadOnlyList<WorkspaceFolder> Folders, IReadOnlyList<ConfigurationProblem> Problems)
{
    /** <summary>The workspace's file, relative to its root.</summary> */
    public static readonly string FileName = Path.Combine(".termde", "workspace.toml");

    /** <summary>The key of the workspace's name.</summary> */
    public const string NameKey = "name";

    /** <summary>The key of the list of folders.</summary> */
    public const string FoldersKey = "folders";

    /** <summary>The key of a folder's path.</summary> */
    public const string PathKey = "path";

    /** <summary>What a file that names nothing says: the defaults.</summary> */
    public static WorkspaceDefinition Empty { get; } = new(true, null, [], []);

    /** <summary>The keys a workspace's file may have at its top.</summary> */
    private static readonly string[] TopKeys = [NameKey, FoldersKey];

    /** <summary>The keys a folder's table may have.</summary> */
    private static readonly string[] FolderKeys = [PathKey, NameKey];

    /**
    * <summary>
    * The text <c>Initialize Workspace</c> writes: every key commented out, with what it does,
    * so the defaults apply until the user changes them.
    * </summary>
    */
    public const string Template = """
        # termde workspace: the folder this .termde folder is in is the workspace's root.
        # termde opens the workspace when it starts in the root, or is given it. The
        # workspace's settings and key bindings go in .termde/settings.toml beside this file,
        # and apply once you trust the workspace.

        # The workspace's name; the root folder's name when not set.
        # name = "My Project"

        # The folders the Explorer shows, each from the root (or from ~, or a full path);
        # the root alone when none is listed. No folder may be inside another.
        # [[folders]]
        # path = "."
        #
        # [[folders]]
        # path = "../shared"
        # name = "Shared"

        """;

    /**
    * <summary>
    * Reads a workspace's file.
    * </summary>
    * <param name="text">The file's text.</param>
    * <param name="location">The file as messages name it, such as "~/project/.termde/workspace.toml".</param>
    * <param name="root">The workspace's root, a full path, from which the folders' paths go.</param>
    * <param name="home">The home folder, for paths that start with ~.</param>
    * <param name="display">Names a folder in messages, such as with ~ for the home folder.</param>
    * <returns>The name, the folders, and the problems.</returns>
    */
    public static WorkspaceDefinition Read(string text, string location, string root, string home, Func<string, string> display)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(display);
        List<ConfigurationProblem> problems = [];
        if (!ConfigurationReader.TryParse(text, location, problems, out TomlTable model, out TomlMetadataStore positions))
        {
            return new WorkspaceDefinition(false, null, [], problems);
        }

        Reader reader = new(location, root, home, display, positions, problems);
        string? name = null;
        foreach (KeyValuePair<string, object> entry in model)
        {
            string where = reader.At(model, entry.Key);
            switch (entry.Key)
            {
                case NameKey:
                    name = reader.ReadName(entry.Value, where, "The workspace's name");
                    break;
                case FoldersKey:
                    reader.ReadFolders(entry.Value, where);
                    break;
                default:
                    string? closest = ConfigurationReader.FindClosest(entry.Key, TopKeys);
                    problems.Add(new ConfigurationProblem(NotificationSeverity.Warning, where, closest is null
                        ? $"A workspace's file has no {entry.Key}: only name and folders."
                        : $"A workspace's file has no {entry.Key}; did you mean {closest}?"));
                    break;
            }
        }

        return new WorkspaceDefinition(true, name, reader.Folders, problems);
    }

    /**
    * <summary>
    * Reads one parsed file's values, collecting the folders and the problems.
    * </summary>
    * <param name="location">The file as messages name it.</param>
    * <param name="root">The workspace's root.</param>
    * <param name="home">The home folder.</param>
    * <param name="display">Names a folder in messages.</param>
    * <param name="positions">The positions of the file's keys.</param>
    * <param name="problems">Where the problems go.</param>
    */
    private sealed class Reader(string location, string root, string home, Func<string, string> display, TomlMetadataStore positions, List<ConfigurationProblem> problems)
    {
        /** <summary>The folders accepted, in order.</summary> */
        public List<WorkspaceFolder> Folders { get; } = [];

        /**
        * <summary>
        * Names the place of a key in the file.
        * </summary>
        * <param name="table">The table the key is in.</param>
        * <param name="key">The key.</param>
        * <returns>The place, such as "workspace.toml line 3", or the file alone when its line is unknown.</returns>
        */
        public string At(TomlTable table, string key)
        {
            return ConfigurationReader.LineOf(positions, table, key) is { } line
                ? string.Create(CultureInfo.InvariantCulture, $"{location} line {line}")
                : location;
        }

        /**
        * <summary>
        * Reads a name: text that is not empty.
        * </summary>
        * <param name="value">The value written.</param>
        * <param name="where">Its place.</param>
        * <param name="what">What the name is of, for messages, such as "The workspace's name".</param>
        * <returns>The name, or null when it is not one.</returns>
        */
        public string? ReadName(object? value, string where, string what)
        {
            if (value is not string name)
            {
                Add(NotificationSeverity.Error, where, $"{what} must be text, not {ConfigurationReader.Describe(value)}.");
                return null;
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                Add(NotificationSeverity.Error, where, $"{what} is empty.");
                return null;
            }

            return name;
        }

        /**
        * <summary>
        * Reads the list of folders: tables (<c>[[folders]]</c>, or inline ones) with a path and
        * perhaps a name, or paths alone.
        * </summary>
        * <param name="value">The value written.</param>
        * <param name="where">Its place.</param>
        */
        public void ReadFolders(object? value, string where)
        {
            switch (value)
            {
                case TomlTableArray tables:
                    foreach (TomlTable table in tables)
                    {
                        ReadFolderTable(table, where);
                    }

                    break;
                case TomlArray items:
                    foreach (object? item in items)
                    {
                        if (item is TomlTable table)
                        {
                            ReadFolderTable(table, where);
                        }
                        else
                        {
                            ReadFolder(item, null, where);
                        }
                    }

                    break;
                default:
                    Add(NotificationSeverity.Error, where, $"folders must be a list of folders, not {ConfigurationReader.Describe(value)}: write [[folders]] with a path for each.");
                    break;
            }
        }

        /**
        * <summary>
        * Reads a folder's table.
        * </summary>
        * <param name="table">The table.</param>
        * <param name="listWhere">The place of the list, for a table whose own place is unknown.</param>
        */
        private void ReadFolderTable(TomlTable table, string listWhere)
        {
            // The path's line, else any of the table's, else the list's
            string where = table.Keys.Select(key => At(table, key)).Prepend(At(table, PathKey)).FirstOrDefault(place => place != location) ?? listWhere;
            foreach (string key in table.Keys.Where(key => !FolderKeys.Contains(key, StringComparer.Ordinal)))
            {
                string? closest = ConfigurationReader.FindClosest(key, FolderKeys);
                Add(NotificationSeverity.Warning, At(table, key), closest is null
                    ? $"A folder has no {key}: only path and name."
                    : $"A folder has no {key}; did you mean {closest}?");
            }

            if (!table.TryGetValue(PathKey, out object? path))
            {
                Add(NotificationSeverity.Error, where, "A folder has no path, so it is left out.");
                return;
            }

            string? name = table.TryGetValue(NameKey, out object? written) ? ReadName(written, At(table, NameKey), "A folder's name") : null;
            ReadFolder(path, name, where);
        }

        /**
        * <summary>
        * Reads a folder's path and accepts the folder when it exists and is neither inside nor
        * around one accepted before, since the Explorer would show the same files twice.
        * </summary>
        * <param name="value">The path written.</param>
        * <param name="name">The name given, or null for the folder's own.</param>
        * <param name="where">The path's place.</param>
        */
        private void ReadFolder(object? value, string? name, string where)
        {
            if (value is not string written)
            {
                Add(NotificationSeverity.Error, where, $"A folder's path must be text, not {ConfigurationReader.Describe(value)}.");
                return;
            }

            if (written.Length == 0)
            {
                Add(NotificationSeverity.Error, where, "A folder's path is empty; write \".\" for the root.");
                return;
            }

            string path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(ExpandHome(written), root));
            if (path.Length == 0)
            {
                path = Path.GetPathRoot(root) ?? root;
            }

            if (!Directory.Exists(path))
            {
                Add(NotificationSeverity.Warning, where, $"The folder {display(path)} does not exist, so it is left out.");
                return;
            }

            if (Folders.FirstOrDefault(folder => FilePaths.IsAtOrBelow(path, folder.Path) || FilePaths.IsAtOrBelow(folder.Path, path)) is { } other)
            {
                Add(NotificationSeverity.Warning, where, FilePaths.Comparer.Equals(path, other.Path)
                    ? $"The folder {display(path)} is listed twice; the second is left out."
                    : $"The folder {display(path)} and {display(other.Path)} are one inside the other, so {display(path)} is left out: the Explorer would show the same files twice.");
                return;
            }

            string own = Path.GetFileName(path);
            Folders.Add(new WorkspaceFolder(path, name ?? (own.Length > 0 ? own : path)));
        }

        /**
        * <summary>
        * Turns a path that starts with ~ into one from the home folder.
        * </summary>
        * <param name="path">The path as written.</param>
        * <returns>The path, from the home folder when it starts with ~ alone or ~/.</returns>
        */
        private string ExpandHome(string path)
        {
            if (path == "~")
            {
                return home;
            }

            return path.StartsWith("~/", StringComparison.Ordinal) || (Path.DirectorySeparatorChar != '/' && path.StartsWith("~" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                ? Path.Combine(home, path[2..])
                : path;
        }

        /**
        * <summary>
        * Adds a problem.
        * </summary>
        * <param name="severity">How bad it is.</param>
        * <param name="where">Its place.</param>
        * <param name="message">What is wrong.</param>
        */
        private void Add(NotificationSeverity severity, string where, string message)
        {
            problems.Add(new ConfigurationProblem(severity, where, message));
        }
    }
}

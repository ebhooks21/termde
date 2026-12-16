/**
* RecentWorkspaces.cs
* Author: Eric Hooks, 2026
* Purpose: Remembers the workspaces opened lately, the most recent first, in a file of
* termde's state folder, for Workspace > Open Recent Workspace.
*/

using Microsoft.Extensions.Logging;
using Termde.Core.Files;
using Tomlyn.Model;

namespace Termde.Core.Workspaces;

/**
* <summary>
* A workspace opened lately.
* </summary>
* <param name="Path">Its root folder, with its links followed.</param>
* <param name="Name">Its name when it was last opened.</param>
*/
public sealed record RecentWorkspace(string Path, string Name);

/**
* <summary>
* The workspaces opened lately, kept in <c>recent-workspaces.toml</c> in the state folder, at
* most <see cref="Limit"/> of them. Read and written when needed, so termde instances running
* at once add to one list.
* </summary>
*/
public sealed partial class RecentWorkspaces
{
    /** <summary>The file's name in the state folder.</summary> */
    public const string FileName = "recent-workspaces.toml";

    /** <summary>The most workspaces remembered; the oldest go first.</summary> */
    public const int Limit = 20;

    /** <summary>The key of the name in a workspace's table.</summary> */
    private const string NameKey = "name";

    /** <summary>What the file says at its top.</summary> */
    private const string Comment = """
        The workspaces termde opened lately, the most recent first, for Workspace > Open
        Recent Workspace. termde writes this file.
        """;

    /** <summary>Records files that cannot be read.</summary> */
    private readonly ILogger<RecentWorkspaces> _logger;

    /**
    * <summary>
    * Creates the list.
    * </summary>
    * <param name="file">The file the list is kept in.</param>
    * <param name="logger">The log.</param>
    */
    public RecentWorkspaces(string file, ILogger<RecentWorkspaces> logger)
    {
        ArgumentException.ThrowIfNullOrEmpty(file);
        File = file;
        _logger = logger;
    }

    /** <summary>The file the list is kept in.</summary> */
    public string File { get; }

    /**
    * <summary>
    * Gives the workspaces, the most recent first, whether or not they still exist.
    * </summary>
    * <returns>The workspaces; none when the file cannot be read.</returns>
    */
    public IReadOnlyList<RecentWorkspace> Get()
    {
        return [.. ReadAll().Select(table => new RecentWorkspace(
            WorkspaceStateFile.PathOf(table),
            table.TryGetValue(NameKey, out object? name) && name is string { Length: > 0 } text ? text : Path.GetFileName(WorkspaceStateFile.PathOf(table))))];
    }

    /**
    * <summary>
    * Puts a workspace first, as just opened, and forgets the oldest past <see cref="Limit"/>.
    * </summary>
    * <param name="root">The workspace's root folder.</param>
    * <param name="name">Its name.</param>
    * <exception cref="IOException">The file cannot be written.</exception>
    * <exception cref="UnauthorizedAccessException">The user may not write it.</exception>
    */
    public void Add(string root, string name)
    {
        string key = FilePaths.ResolveLinks(root);
        TomlTable added = new() { [WorkspaceStateFile.PathKey] = key, [NameKey] = name };
        WorkspaceStateFile.Write(File, Comment, Others(key).Prepend(added).Take(Limit));
    }

    /**
    * <summary>
    * Forgets a workspace, as when it no longer exists.
    * </summary>
    * <param name="root">The workspace's root folder.</param>
    * <exception cref="IOException">The file cannot be written.</exception>
    * <exception cref="UnauthorizedAccessException">The user may not write it.</exception>
    */
    public void Remove(string root)
    {
        string key = FilePaths.ResolveLinks(root);
        IReadOnlyList<TomlTable> all = ReadAll();
        List<TomlTable> others = Others(key, all);
        if (others.Count != all.Count)
        {
            WorkspaceStateFile.Write(File, Comment, others);
        }
    }

    /**
    * <summary>
    * Gives the tables of the workspaces other than one.
    * </summary>
    * <param name="key">The workspace's root, with its links followed.</param>
    * <param name="all">The tables; read from the file when null.</param>
    * <returns>The other tables, in order.</returns>
    */
    private List<TomlTable> Others(string key, IReadOnlyList<TomlTable>? all = null)
    {
        return [.. (all ?? ReadAll()).Where(table => !FilePaths.Comparer.Equals(WorkspaceStateFile.PathOf(table), key))];
    }

    /**
    * <summary>
    * Reads the list; a file that cannot be read is logged and counts as empty.
    * </summary>
    * <returns>The workspaces' tables.</returns>
    */
    private IReadOnlyList<TomlTable> ReadAll()
    {
        IReadOnlyList<TomlTable> tables = WorkspaceStateFile.Read(File, out string? problem);
        if (problem is not null)
        {
            LogCannotRead(File, problem);
        }

        return tables;
    }

    /**
    * <summary>Logs a file that cannot be read.</summary>
    * <param name="file">The file.</param>
    * <param name="problem">Why.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "{File} cannot be read, so no workspace counts as opened lately: {Problem}")]
    private partial void LogCannotRead(string file, string problem);
}

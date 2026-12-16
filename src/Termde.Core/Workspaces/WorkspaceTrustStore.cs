/**
* WorkspaceTrustStore.cs
* Author: Eric Hooks, 2026
* Purpose: Remembers the user's answer to whether to trust a workspace's files, by the
* workspace's root folder with its links followed, in a file of termde's state folder that no
* workspace can write.
*/

using Microsoft.Extensions.Logging;
using Termde.Core.Files;
using Tomlyn.Model;

namespace Termde.Core.Workspaces;

/**
* <summary>
* The answers about trusting workspaces, kept in <c>trusted-workspaces.toml</c> in the state
* folder (<c>~/.local/state/termde</c> on Linux), outside every workspace, so a workspace
* cannot say it is trusted. Each answer is read and written when it is needed, so termde
* instances running at once see each other's answers.
* </summary>
*/
public sealed partial class WorkspaceTrustStore
{
    /** <summary>The file's name in the state folder.</summary> */
    public const string FileName = "trusted-workspaces.toml";

    /** <summary>The key of the answer in a workspace's table.</summary> */
    private const string TrustedKey = "trusted";

    /** <summary>What the file says at its top.</summary> */
    private const string Comment = """
        The workspaces whose files termde trusts (trusted = true) or does not (false), as the
        user answered. termde writes this file; the Workspace menu changes the answers.
        """;

    /** <summary>Records files that cannot be read.</summary> */
    private readonly ILogger<WorkspaceTrustStore> _logger;

    /**
    * <summary>
    * Creates the store.
    * </summary>
    * <param name="file">The file the answers are kept in.</param>
    * <param name="logger">The log.</param>
    */
    public WorkspaceTrustStore(string file, ILogger<WorkspaceTrustStore> logger)
    {
        ArgumentException.ThrowIfNullOrEmpty(file);
        File = file;
        _logger = logger;
    }

    /** <summary>The file the answers are kept in.</summary> */
    public string File { get; }

    /**
    * <summary>
    * Gives the user's answer for a workspace.
    * </summary>
    * <param name="root">The workspace's root folder.</param>
    * <returns>True when they trust it, false when they do not, and null when they were never asked (or their answer cannot be read).</returns>
    */
    public bool? GetTrust(string root)
    {
        string key = FilePaths.ResolveLinks(root);
        return ReadAll().FirstOrDefault(table => FilePaths.Comparer.Equals(WorkspaceStateFile.PathOf(table), key)) is { } found
            && found.TryGetValue(TrustedKey, out object? trusted) && trusted is bool answer
            ? answer
            : null;
    }

    /**
    * <summary>
    * Remembers the user's answer for a workspace, in place of any earlier one.
    * </summary>
    * <param name="root">The workspace's root folder.</param>
    * <param name="trusted">Whether they trust it.</param>
    * <exception cref="IOException">The file cannot be written.</exception>
    * <exception cref="UnauthorizedAccessException">The user may not write it.</exception>
    */
    public void SetTrust(string root, bool trusted)
    {
        string key = FilePaths.ResolveLinks(root);
        List<TomlTable> tables = [.. ReadAll().Where(table => !FilePaths.Comparer.Equals(WorkspaceStateFile.PathOf(table), key))];
        tables.Add(new TomlTable { [WorkspaceStateFile.PathKey] = key, [TrustedKey] = trusted });
        WorkspaceStateFile.Write(File, Comment, tables);
        LogRemembered(key, trusted);
    }

    /**
    * <summary>
    * Reads every answer; a file that cannot be read is logged and counts as none.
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
    * <summary>Logs an answer remembered.</summary>
    * <param name="root">The workspace's root.</param>
    * <param name="trusted">The answer.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "Remembered for {Root}: trusted {Trusted}")]
    private partial void LogRemembered(string root, bool trusted);

    /**
    * <summary>Logs a file that cannot be read.</summary>
    * <param name="file">The file.</param>
    * <param name="problem">Why.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "{File} cannot be read, so no workspace counts as trusted until it is written again: {Problem}")]
    private partial void LogCannotRead(string file, string problem);
}

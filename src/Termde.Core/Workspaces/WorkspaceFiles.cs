/**
* WorkspaceFiles.cs
* Author: Eric Hooks, 2026
* Purpose: Lists the workspace's files: in a git repository, the files git tracks and the
* others it does not ignore, from git ls-files; elsewhere, or without git, every file found by
* walking the folders, leaving out .git folders and not following links to folders.
*/

using Microsoft.Extensions.Logging;
using Termde.Core.Platform.Processes;
using Termde.Sdk.Workspaces;

namespace Termde.Core.Workspaces;

/**
* <summary>
* Lists the files of the workspace's folders (<see cref="IWorkspaceFiles"/>). git runs without
* the repository's file system monitor, which a repository can set to a command of its own
* (as the Explorer's ignore check does, <c>findings/0039</c>).
* </summary>
* <param name="workspace">The workspace, whose folders are listed.</param>
* <param name="processes">Runs git.</param>
* <param name="logger">Records what git could not do.</param>
*/
public sealed partial class WorkspaceFiles(IWorkspace workspace, IProcessRunner processes, ILogger<WorkspaceFiles> logger) : IWorkspaceFiles
{
    /** <summary>The most files listed, so a huge folder cannot hold the whole list in memory; the rest are left out.</summary> */
    public const int Limit = 100_000;

    /** <summary>The mode git gives a submodule in its index: a folder, not a file.</summary> */
    private const string SubmoduleMode = "160000";

    /** <summary>The most time git may take for one listing.</summary> */
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    /** <summary>Set once git is found missing, so it is not looked for again.</summary> */
    private volatile bool _gitMissing;

    /** <summary>The most files listed: <see cref="Limit"/>, or fewer for tests.</summary> */
    internal int MaxFiles { get; init; } = Limit;

    /** <inheritdoc/> */
    public Task<WorkspaceFileList> ListAsync(CancellationToken cancellationToken = default)
    {
        WorkspaceFolder[] folders = [.. workspace.Folders];
        return Task.Run(() => ListAllAsync(folders, cancellationToken), cancellationToken);
    }

    /**
    * <summary>
    * Lists each folder in turn, up to <see cref="MaxFiles"/> files in all.
    * </summary>
    * <param name="folders">The workspace's folders.</param>
    * <param name="cancellationToken">Stops the listing.</param>
    * <returns>The files.</returns>
    */
    private async Task<WorkspaceFileList> ListAllAsync(WorkspaceFolder[] folders, CancellationToken cancellationToken)
    {
        List<WorkspaceFile> files = [];
        bool truncated = false;
        foreach (WorkspaceFolder folder in folders)
        {
            int room = MaxFiles - files.Count;
            List<string> paths = await ListFolderAsync(folder.Path, room + 1, cancellationToken).ConfigureAwait(false);
            paths.Sort(StringComparer.OrdinalIgnoreCase);
            if (paths.Count > room)
            {
                paths.RemoveRange(room, paths.Count - room);
                truncated = true;
            }

            files.AddRange(paths.Select(relative => new WorkspaceFile(Path.Combine(folder.Path, relative), relative, folder)));
            if (truncated)
            {
                break;
            }
        }

        return new WorkspaceFileList(files, truncated);
    }

    /**
    * <summary>
    * Lists one folder's files, from git when it is in a repository, else from the disk.
    * </summary>
    * <param name="folder">The folder.</param>
    * <param name="most">The most paths needed: listing stops once there are this many.</param>
    * <param name="cancellationToken">Stops the listing.</param>
    * <returns>The files' paths from the folder, in no order.</returns>
    */
    private async Task<List<string>> ListFolderAsync(string folder, int most, CancellationToken cancellationToken)
    {
        return await ListFromGitAsync(folder, cancellationToken).ConfigureAwait(false) ?? Walk(folder, most, cancellationToken);
    }

    /**
    * <summary>
    * Asks git for a folder's files: those in the index, less submodules and files deleted
    * since, and the others it does not ignore, less nested repositories.
    * </summary>
    * <param name="folder">The folder.</param>
    * <param name="cancellationToken">Stops the listing.</param>
    * <returns>The paths from the folder; null when the folder is not in a repository, or git cannot say.</returns>
    */
    private async Task<List<string>?> ListFromGitAsync(string folder, CancellationToken cancellationToken)
    {
        if (await RunGitAsync(folder, ["--cached", "--stage"], cancellationToken).ConfigureAwait(false) is not { } staged)
        {
            return null;
        }

        string[]? deleted = await RunGitAsync(folder, ["--deleted"], cancellationToken).ConfigureAwait(false);
        string[]? others = await RunGitAsync(folder, ["--others", "--exclude-standard"], cancellationToken).ConfigureAwait(false);
        if (deleted is null || others is null)
        {
            return null;
        }

        HashSet<string> gone = new(deleted, StringComparer.Ordinal);
        HashSet<string> paths = new(StringComparer.Ordinal);
        foreach (string entry in staged)
        {
            // "mode sha stage<TAB>path"; a file in conflict has a line for each stage
            int tab = entry.IndexOf('\t', StringComparison.Ordinal);
            if (tab < 0 || entry.StartsWith(SubmoduleMode, StringComparison.Ordinal))
            {
                continue;
            }

            string path = entry[(tab + 1)..];
            if (!gone.Contains(path))
            {
                paths.Add(path);
            }
        }

        // A repository nested in the folder, not a submodule, is listed as its folder with a slash
        paths.UnionWith(others.Where(path => !path.EndsWith('/')));
        char separator = Path.DirectorySeparatorChar;
        return [.. paths.Select(path => separator == '/' ? path : path.Replace('/', separator))];
    }

    /**
    * <summary>
    * Runs git ls-files in a folder.
    * </summary>
    * <param name="folder">The folder.</param>
    * <param name="options">What to list.</param>
    * <param name="cancellationToken">Stops git.</param>
    * <returns>The entries; null when the folder is not in a repository or git failed.</returns>
    */
    private async Task<string[]?> RunGitAsync(string folder, string[] options, CancellationToken cancellationToken)
    {
        if (_gitMissing)
        {
            return null;
        }

        ProcessRequest request = new()
        {
            FileName = "git",
            Arguments = ["-c", "core.fsmonitor=false", "-c", "safe.bareRepository=explicit", "ls-files", "-z", .. options],
            WorkingDirectory = folder,
            Timeout = Timeout,
        };
        ProcessResult result;
        try
        {
            result = await processes.RunAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (FileNotFoundException)
        {
            _gitMissing = true;
            LogGitMissing();
            return null;
        }
        catch (Exception exception) when (exception is TimeoutException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            LogFailed(folder, exception.Message);
            return null;
        }

        // 128: not in a repository, or one git refuses (owned by someone else)
        if (result.ExitCode != 0)
        {
            if (result.ExitCode != 128)
            {
                LogFailed(folder, result.StandardError.Trim());
            }

            return null;
        }

        return result.StandardOutput.Split('\0', StringSplitOptions.RemoveEmptyEntries);
    }

    /**
    * <summary>
    * Walks a folder for its files, leaving out <c>.git</c> folders and folders reached
    * through links, and those that cannot be read.
    * </summary>
    * <param name="folder">The folder.</param>
    * <param name="most">Walking stops once this many files are found.</param>
    * <param name="cancellationToken">Stops the walk.</param>
    * <returns>The files' paths from the folder.</returns>
    */
    private static List<string> Walk(string folder, int most, CancellationToken cancellationToken)
    {
        List<string> files = [];
        Stack<string> pending = new([folder]);
        EnumerationOptions options = new() { AttributesToSkip = 0, IgnoreInaccessible = true, RecurseSubdirectories = false };
        while (pending.TryPop(out string? current) && files.Count < most)
        {
            cancellationToken.ThrowIfCancellationRequested();
            IEnumerable<FileSystemInfo> entries;
            try
            {
                entries = new DirectoryInfo(current).EnumerateFileSystemInfos("*", options).ToList();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            foreach (FileSystemInfo entry in entries)
            {
                if (entry is DirectoryInfo directory)
                {
                    if (directory.Name != ".git" && directory.LinkTarget is null)
                    {
                        pending.Push(directory.FullName);
                    }
                }
                else if (files.Count < most)
                {
                    files.Add(Path.GetRelativePath(folder, entry.FullName));
                }
            }
        }

        return files;
    }

    /** <summary>Logs that git is missing.</summary> */
    [LoggerMessage(Level = LogLevel.Information, Message = "git was not found; the workspace's files are listed from the disk, git-ignored ones too")]
    private partial void LogGitMissing();

    /**
    * <summary>Logs a listing git could not make.</summary>
    * <param name="folder">The folder.</param>
    * <param name="problem">What went wrong.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "git ls-files failed in {Folder}: {Problem}")]
    private partial void LogFailed(string folder, string problem);
}

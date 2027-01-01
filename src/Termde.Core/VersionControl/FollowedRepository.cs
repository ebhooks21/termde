/**
* FollowedRepository.cs
* Author: Eric Hooks, 2026
* Purpose: How a repository stood when it was last read, with the changed files by their paths.
*/

using Termde.Core.Files;
using Termde.Sdk.VersionControl;

namespace Termde.Core.VersionControl;

/**
* <summary>
* A repository and how it stood when it was read.
* </summary>
*/
public sealed class FollowedRepository
{
    /** <summary>The changed files and the folders of untracked ones, by path.</summary> */
    private readonly Dictionary<string, FileChange> _changes = new(FilePaths.Comparer);

    /** <summary>The folders with a changed file somewhere below them.</summary> */
    private readonly HashSet<string> _changedFolders = new(FilePaths.Comparer);

    /**
    * <summary>
    * Creates it.
    * </summary>
    * <param name="provider">The version control system it is of.</param>
    * <param name="repository">The repository.</param>
    * <param name="status">How it stands.</param>
    */
    public FollowedRepository(IVersionControlProvider provider, Repository repository, RepositoryStatus status)
    {
        ArgumentNullException.ThrowIfNull(status);
        Provider = provider;
        Repository = repository;
        Status = status;
        foreach (FileChange change in status.Changes)
        {
            string path = Path.TrimEndingDirectorySeparator(change.Path);
            _changes[path] = change;
            for (string? folder = Path.GetDirectoryName(path); folder is not null && folder.Length > repository.Root.Length && _changedFolders.Add(folder);)
            {
                folder = Path.GetDirectoryName(folder);
            }
        }
    }

    /** <summary>The version control system it is of.</summary> */
    public IVersionControlProvider Provider { get; }

    /** <summary>The repository.</summary> */
    public Repository Repository { get; }

    /** <summary>How it stood.</summary> */
    public RepositoryStatus Status { get; }

    /**
    * <summary>
    * Tells what happened to a file or folder.
    * </summary>
    * <param name="path">Its full path, in the repository.</param>
    * <returns>What happened to it; for a folder, only that it is untracked; null for nothing.</returns>
    */
    public FileChangeKind? GetChange(string path)
    {
        if (_changes.TryGetValue(path, out FileChange? change))
        {
            return change.Kind;
        }

        // An untracked folder stands for everything in it
        for (string? folder = Path.GetDirectoryName(path); folder is not null && folder.Length > Repository.Root.Length; folder = Path.GetDirectoryName(folder))
        {
            if (_changes.TryGetValue(folder, out change))
            {
                return change.Unstaged == FileChangeKind.Untracked ? FileChangeKind.Untracked : null;
            }
        }

        return null;
    }

    /**
    * <summary>
    * Tells whether a file changed somewhere below a folder.
    * </summary>
    * <param name="folder">The folder's full path.</param>
    * <returns>True when one did.</returns>
    */
    public bool HasChangesBelow(string folder)
    {
        return _changedFolders.Contains(folder);
    }
}

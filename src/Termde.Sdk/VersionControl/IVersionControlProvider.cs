/**
* IVersionControlProvider.cs
* Author: Eric Hooks, 2026
* Purpose: The contract of a version control system: finding the repository a folder is in, what
* changed in it, and the text a file is compared with. termde shows the branch, the changed
* files, and the changed lines from it, and knows no system itself.
*/

namespace Termde.Sdk.VersionControl;

/**
* <summary>
* A repository.
* </summary>
* <param name="Root">The folder its files are in, as a full path.</param>
* <param name="IsTrusted">Whether the user trusts its files. Otherwise nothing that its own configuration names may be run.</param>
*/
public sealed record Repository(string Root, bool IsTrusted);

/**
* <summary>
* What is checked out.
* </summary>
* <param name="Name">The branch's name; null when none is, as after checking a commit out.</param>
* <param name="Commit">The commit's full id; null before the first.</param>
* <param name="Upstream">The branch it follows elsewhere, such as "origin/main"; null for none.</param>
* <param name="Ahead">How many commits it has that the upstream has not.</param>
* <param name="Behind">How many commits the upstream has that it has not.</param>
*/
public sealed record BranchStatus(string? Name, string? Commit, string? Upstream = null, int Ahead = 0, int Behind = 0);

/** <summary>What happened to a file.</summary> */
public enum FileChangeKind
{
    /** <summary>Its text or mode changed.</summary> */
    Modified,

    /** <summary>It is new.</summary> */
    Added,

    /** <summary>It is gone.</summary> */
    Deleted,

    /** <summary>It has another name, or is a copy.</summary> */
    Renamed,

    /** <summary>It is not known to version control.</summary> */
    Untracked,

    /** <summary>Two changes of it wait for the user to choose, as in a merge.</summary> */
    Conflicted,
}

/**
* <summary>
* A file that is not as in the commit checked out.
* </summary>
* <param name="Path">Its full path; one that ends in a separator is a folder with nothing but untracked files.</param>
* <param name="Staged">What the next commit has of it; null for nothing.</param>
* <param name="Unstaged">What the next commit does not have of it; null for nothing.</param>
* <param name="OriginalPath">Its full path before it was renamed; null when it was not.</param>
*/
public sealed record FileChange(string Path, FileChangeKind? Staged, FileChangeKind? Unstaged, string? OriginalPath = null)
{
    /** <summary>What happened to it over all, as one thing to show.</summary> */
    public FileChangeKind Kind => (Staged, Unstaged) switch
    {
        (FileChangeKind.Conflicted, _) or (_, FileChangeKind.Conflicted) => FileChangeKind.Conflicted,
        (_, FileChangeKind.Deleted) => FileChangeKind.Deleted,
        ({ } staged, _) => staged,
        (_, { } unstaged) => unstaged,
        _ => FileChangeKind.Modified,
    };
}

/**
* <summary>
* How a repository stands.
* </summary>
* <param name="Branch">What is checked out.</param>
* <param name="Changes">The files that are not as in the commit checked out, without those ignored.</param>
* <param name="WatchedFolders">The folders whose entries change when the repository does other than by its files, such as when something is committed.</param>
*/
public sealed record RepositoryStatus(BranchStatus Branch, IReadOnlyList<FileChange> Changes, IReadOnlyList<string> WatchedFolders);

/**
* <summary>
* A version control system. Its methods are called on the editor's loop and must not hold it up.
* </summary>
*/
public interface IVersionControlProvider
{
    /** <summary>The system's name, such as "git".</summary> */
    string Name { get; }

    /**
    * <summary>
    * Finds the repository a folder is in.
    * </summary>
    * <param name="folder">The folder's full path.</param>
    * <param name="isTrusted">Whether the user trusts the folder's files.</param>
    * <param name="cancellationToken">Gives up.</param>
    * <returns>The repository; null when the folder is in none, or the system is not installed.</returns>
    */
    Task<Repository?> FindAsync(string folder, bool isTrusted, CancellationToken cancellationToken);

    /**
    * <summary>
    * Reads how a repository stands.
    * </summary>
    * <param name="repository">The repository.</param>
    * <param name="cancellationToken">Gives up.</param>
    * <returns>How it stands; null when it cannot be read, as when it is gone.</returns>
    */
    Task<RepositoryStatus?> GetStatusAsync(Repository repository, CancellationToken cancellationToken);

    /**
    * <summary>
    * Reads the contents a file's lines are compared with: those the next commit would have
    * without what was changed since they were staged.
    * </summary>
    * <param name="repository">The repository.</param>
    * <param name="path">The file's full path, in the repository.</param>
    * <param name="cancellationToken">Gives up.</param>
    * <returns>The file's bytes, as they would be on disk; null when there are none to compare with.</returns>
    */
    Task<byte[]?> GetBaseAsync(Repository repository, string path, CancellationToken cancellationToken);
}

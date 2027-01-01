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

/** <summary>Which of a file's contents version control has.</summary> */
public enum FileVersion
{
    /** <summary>As staged: what the next commit would have. The same as the last commit's while nothing of the file is staged.</summary> */
    Staged,

    /** <summary>As in the last commit.</summary> */
    Committed,
}

/**
* <summary>
* How a command that changes a repository went.
* </summary>
* <param name="Succeeded">Whether it did what it was asked.</param>
* <param name="Output">What it printed, with what hooks did; why, when it failed. Lines end with a line feed.</param>
*/
public sealed record OperationResult(bool Succeeded, string Output);

/**
* <summary>
* What a commit begins with.
* </summary>
* <param name="Message">The message proposed: the last commit's to amend it, or a merge's; empty for none.</param>
* <param name="EndsMerge">Whether the commit ends a merge, which can be committed with nothing staged.</param>
*/
public sealed record CommitDraft(string Message, bool EndsMerge);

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
    * Reads a file as version control has it.
    * </summary>
    * <param name="repository">The repository.</param>
    * <param name="path">The file's full path, in the repository.</param>
    * <param name="version">Which contents.</param>
    * <param name="cancellationToken">Gives up.</param>
    * <returns>The file's bytes, as they would be on disk; null when version control does not have it.</returns>
    */
    Task<byte[]?> GetFileAsync(Repository repository, string path, FileVersion version, CancellationToken cancellationToken);

    /**
    * <summary>
    * Lists the files below a folder that version control does not know, without those ignored.
    * </summary>
    * <param name="repository">The repository.</param>
    * <param name="folder">The folder's full path, in the repository.</param>
    * <param name="cancellationToken">Gives up.</param>
    * <returns>The files' full paths; none when they cannot be read.</returns>
    */
    Task<IReadOnlyList<string>> GetUntrackedFilesAsync(Repository repository, string folder, CancellationToken cancellationToken);

    /**
    * <summary>
    * Names the programs that changing a repository would run because the repository itself says
    * so, such as its hooks, so the user can be asked first where the folder is not trusted.
    * This runs none of them.
    * </summary>
    * <param name="repository">The repository.</param>
    * <param name="cancellationToken">Gives up.</param>
    * <returns>What would run, each as it can stand in a sentence, such as "the hook pre-commit"; null when it cannot be told.</returns>
    */
    Task<IReadOnlyList<string>?> GetProgramsAsync(Repository repository, CancellationToken cancellationToken);

    /**
    * <summary>
    * Finds what a commit's message begins with.
    * </summary>
    * <param name="repository">The repository.</param>
    * <param name="amend">Whether the commit takes the place of the last one.</param>
    * <param name="cancellationToken">Gives up.</param>
    * <returns>The draft; null when there is no commit to amend.</returns>
    */
    Task<CommitDraft?> GetCommitDraftAsync(Repository repository, bool amend, CancellationToken cancellationToken);

    /**
    * <summary>
    * Stages files as they are on disk, deleted ones too. This and the methods after it run the
    * programs the repository names, so an untrusted one's are asked about first
    * (<see cref="GetProgramsAsync"/>).
    * </summary>
    * <param name="repository">The repository.</param>
    * <param name="paths">The full paths of the files, and of folders for all that is in them; at least one.</param>
    * <param name="cancellationToken">Gives up.</param>
    * <returns>How it went.</returns>
    */
    Task<OperationResult> StageAsync(Repository repository, IReadOnlyList<string> paths, CancellationToken cancellationToken);

    /**
    * <summary>
    * Takes what is staged of files back, leaving them on disk as they are.
    * </summary>
    * <param name="repository">The repository.</param>
    * <param name="paths">The files' full paths; at least one.</param>
    * <param name="cancellationToken">Gives up.</param>
    * <returns>How it went.</returns>
    */
    Task<OperationResult> UnstageAsync(Repository repository, IReadOnlyList<string> paths, CancellationToken cancellationToken);

    /**
    * <summary>
    * Puts files back on disk as they are staged. What was changed in them since is lost.
    * </summary>
    * <param name="repository">The repository.</param>
    * <param name="paths">The files' full paths; at least one. Version control knows them all.</param>
    * <param name="cancellationToken">Gives up.</param>
    * <returns>How it went.</returns>
    */
    Task<OperationResult> RestoreAsync(Repository repository, IReadOnlyList<string> paths, CancellationToken cancellationToken);

    /**
    * <summary>
    * Commits what is staged.
    * </summary>
    * <param name="repository">The repository.</param>
    * <param name="message">The message: a title, and after an empty line the rest.</param>
    * <param name="amend">Whether the commit takes the place of the last one, with what that had.</param>
    * <param name="cancellationToken">Gives up.</param>
    * <returns>How it went.</returns>
    */
    Task<OperationResult> CommitAsync(Repository repository, string message, bool amend, CancellationToken cancellationToken);
}

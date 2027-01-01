/**
* GitProvider.cs
* Author: Eric Hooks, 2026
* Purpose: Tells termde of git repositories, by running git.
*/

using System.Collections.Concurrent;
using Termde.Core.Files;
using Termde.Sdk.VersionControl;

namespace Termde.Vcs.Git;

/**
* <summary>
* Version control with git.
* </summary>
* <param name="git">Runs git.</param>
*/
public sealed class GitProvider(GitRunner git) : IVersionControlProvider
{
    /** <summary>Where git keeps each repository found: its own folder, and the one it shares with its other work trees.</summary> */
    private readonly ConcurrentDictionary<string, (string Own, string Shared)> _folders = new(FilePaths.Comparer);

    /** <inheritdoc/> */
    public string Name => "git";

    /** <inheritdoc/> */
    public async Task<Repository?> FindAsync(string folder, bool isTrusted, CancellationToken cancellationToken)
    {
        // This reads no files, so it runs nothing; a bare repository in the folder, which could name its own configuration, is refused
        string[] arguments = ["-c", "safe.bareRepository=explicit", "rev-parse", "--path-format=absolute", "--show-toplevel", "--absolute-git-dir", "--git-common-dir", "--show-cdup"];
        if (await git.ReadAsync(folder, arguments, null, cancellationToken).ConfigureAwait(false) is not { } output
            || output.Split('\n') is not [string root, string own, string shared, string up, ..])
        {
            return null;
        }

        // git follows links, and the files are known by the path the user opened the folder by
        string shown = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.Combine(folder, up)));
        root = Path.GetFullPath(root);
        if (FilePaths.Comparer.Equals(FilePaths.ResolveLinks(shown), FilePaths.ResolveLinks(root)))
        {
            root = shown;
        }

        _folders[root] = (Path.GetFullPath(own), Path.GetFullPath(shared));
        return new Repository(root, isTrusted);
    }

    /** <inheritdoc/> */
    public async Task<RepositoryStatus?> GetStatusAsync(Repository repository, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(repository);
        IReadOnlyList<KeyValuePair<string, string>>? guard = null;
        List<string> arguments = ["status", "--porcelain=v2", "--branch", "-z"];
        if (!repository.IsTrusted)
        {
            guard = await git.GetGuardAsync(repository.Root, cancellationToken).ConfigureAwait(false);
            if (guard is null)
            {
                return null;
            }

            // git would read the files of a submodule with the configuration that it has
            arguments.Add("--ignore-submodules=dirty");
        }

        if (await git.ReadAsync(repository.Root, arguments, guard, cancellationToken).ConfigureAwait(false) is not { } output)
        {
            return null;
        }

        (BranchStatus branch, IReadOnlyList<FileChange> changes) = GitStatusReader.Read(output, repository.Root);
        return new RepositoryStatus(branch, changes, WatchedFolders(repository.Root, branch));
    }

    /** <inheritdoc/> */
    public async Task<byte[]?> GetBaseAsync(Repository repository, string path, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(repository);
        IReadOnlyList<KeyValuePair<string, string>>? guard = null;
        if (!repository.IsTrusted)
        {
            guard = await git.GetGuardAsync(repository.Root, cancellationToken).ConfigureAwait(false);
            if (guard is null)
            {
                return null;
            }
        }

        // The file as it is staged, with the line endings and filters it would have on disk
        string name = Path.GetRelativePath(repository.Root, path).Replace(Path.DirectorySeparatorChar, '/');
        return await git.ReadBytesAsync(repository.Root, ["cat-file", "--filters", $":0:{name}"], guard, cancellationToken).ConfigureAwait(false);
    }

    /**
    * <summary>
    * Gives the folders git writes to as something is staged, committed, checked out, or fetched.
    * </summary>
    * <param name="root">The repository's folder.</param>
    * <param name="branch">What is checked out.</param>
    * <returns>The folders, some of which may not be there.</returns>
    */
    private List<string> WatchedFolders(string root, BranchStatus branch)
    {
        if (!_folders.TryGetValue(root, out (string Own, string Shared) folders))
        {
            return [];
        }

        List<string> watched = [folders.Own, Path.Combine(folders.Own, "logs")];
        if (branch.Name is { } name)
        {
            watched.Add(Path.GetDirectoryName(Path.Combine(folders.Shared, "refs", "heads", name))!);
        }

        if (branch.Upstream is { } upstream)
        {
            watched.Add(Path.GetDirectoryName(Path.Combine(folders.Shared, "refs", "remotes", upstream))!);
        }

        return watched;
    }
}

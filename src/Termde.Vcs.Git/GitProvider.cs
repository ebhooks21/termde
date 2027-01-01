/**
* GitProvider.cs
* Author: Eric Hooks, 2026
* Purpose: Tells termde of git repositories, and changes them, by running git.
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
* <param name="askpass">Has git ask for passwords through termde.</param>
*/
public sealed class GitProvider(GitRunner git, GitAskpass askpass) : IVersionControlProvider
{
    /** <summary>Where git keeps each repository found: its own folder, and the one it shares with its other work trees.</summary> */
    private readonly ConcurrentDictionary<string, (string Own, string Shared)> _folders = new(FilePaths.Comparer);

    /** <summary>The hooks that staging, unstaging, restoring, and committing run.</summary> */
    private static readonly string[] Hooks =
    [
        "pre-commit", "pre-merge-commit", "prepare-commit-msg", "commit-msg", "post-commit", "post-rewrite", "post-checkout", "post-index-change", "reference-transaction",
    ];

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
    public async Task<byte[]?> GetFileAsync(Repository repository, string path, FileVersion version, CancellationToken cancellationToken)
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

        // The file as it is staged, or committed, with the line endings and filters it would have on disk
        string name = NameOf(repository, path);
        return await git.ReadBytesAsync(repository.Root, ["cat-file", "--filters", version == FileVersion.Staged ? $":0:{name}" : $"HEAD:{name}"], guard, cancellationToken).ConfigureAwait(false);
    }

    /** <inheritdoc/> */
    public async Task<IReadOnlyList<string>> GetUntrackedFilesAsync(Repository repository, string folder, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(repository);
        IReadOnlyList<KeyValuePair<string, string>>? guard = null;
        if (!repository.IsTrusted)
        {
            guard = await git.GetGuardAsync(repository.Root, cancellationToken).ConfigureAwait(false);
            if (guard is null)
            {
                return [];
            }
        }

        string[] arguments = ["--literal-pathspecs", "ls-files", "--others", "--exclude-standard", "-z", "--", NameOf(repository, folder)];
        string output = await git.ReadAsync(repository.Root, arguments, guard, cancellationToken).ConfigureAwait(false) ?? string.Empty;
        return [.. output.Split('\0', StringSplitOptions.RemoveEmptyEntries).Select(name => Path.Combine(repository.Root, name))];
    }

    /** <inheritdoc/> */
    public async Task<IReadOnlyList<string>?> GetProgramsAsync(Repository repository, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(repository);

        // Neither command runs anything: they read the configuration, and say where the hooks are
        string? settings = await git.ReadAsync(repository.Root, ["config", "--list", "--name-only", "--show-scope", "--includes", "-z"], null, cancellationToken).ConfigureAwait(false);
        string? paths = await git.ReadAsync(repository.Root, ["rev-parse", "--path-format=absolute", "--git-path", "hooks", "--git-common-dir"], null, cancellationToken).ConfigureAwait(false);
        if (settings is null || paths?.Split('\n') is not [string hooks, string shared, ..])
        {
            return null;
        }

        SortedSet<string> programs = new(StringComparer.Ordinal);
        bool namesHooks = false;
        string[] fields = settings.Split('\0');
        for (int index = 0; index + 1 < fields.Length; index += 2)
        {
            if (fields[index] is not ("local" or "worktree"))
            {
                continue;
            }

            string name = fields[index + 1];
            namesHooks |= name == "core.hookspath";
            if (name.StartsWith("filter.", StringComparison.Ordinal))
            {
                programs.Add($"the filter {name["filter.".Length..name.LastIndexOf('.')]}");
            }
            else if (name == "core.fsmonitor")
            {
                programs.Add("the file monitor");
            }
            else if (name.StartsWith("gpg.", StringComparison.Ordinal) && name.EndsWith("program", StringComparison.Ordinal))
            {
                programs.Add("the signing program");
            }
        }

        // The user's own hooks, in a folder that the user's configuration names, are not the repository's
        if (namesHooks || FilePaths.IsAtOrBelow(hooks, shared) || FilePaths.IsAtOrBelow(hooks, repository.Root))
        {
            programs.UnionWith(Hooks.Where(hook => IsExecutable(Path.Combine(hooks, hook))).Select(hook => $"the hook {hook}"));
        }

        string modules = Path.Combine(shared, "modules");
        if (Directory.Exists(modules) && Directory.EnumerateFileSystemEntries(modules).Any())
        {
            programs.Add("what its submodules name");
        }

        return [.. programs];
    }

    /** <inheritdoc/> */
    public async Task<CommitDraft?> GetCommitDraftAsync(Repository repository, bool amend, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(repository);
        if (amend)
        {
            // Reading a commit runs nothing of the repository's: no signature is checked
            return await git.ReadAsync(repository.Root, ["log", "-1", "--no-show-signature", "--encoding=UTF-8", "--format=%B"], null, cancellationToken).ConfigureAwait(false) is { } last
                ? new CommitDraft(last.TrimEnd(), false)
                : null;
        }

        if (!_folders.TryGetValue(repository.Root, out (string Own, string Shared) folders))
        {
            return new CommitDraft(string.Empty, false);
        }

        // git leaves these for the commit that ends a merge, or a revert or a cherry-pick with conflicts
        string message = string.Empty;
        foreach (string name in new[] { "MERGE_MSG", "SQUASH_MSG" })
        {
            string path = Path.Combine(folders.Own, name);
            try
            {
                if (File.Exists(path))
                {
                    message = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
                    break;
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Without it the message begins empty
            }
        }

        // The lines that git would take out of it, such as the list of conflicts
        message = string.Join('\n', message.Split('\n').Select(line => line.TrimEnd('\r')).Where(line => !line.StartsWith('#'))).Trim();
        return new CommitDraft(message, File.Exists(Path.Combine(folders.Own, "MERGE_HEAD")));
    }

    /** <inheritdoc/> */
    public Task<OperationResult> StageAsync(Repository repository, IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        return ChangeAsync(repository, ["add", "-A"], paths, cancellationToken);
    }

    /** <inheritdoc/> */
    public Task<OperationResult> UnstageAsync(Repository repository, IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        return ChangeAsync(repository, ["reset", "-q"], paths, cancellationToken);
    }

    /** <inheritdoc/> */
    public Task<OperationResult> RestoreAsync(Repository repository, IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        return ChangeAsync(repository, ["restore", "--worktree"], paths, cancellationToken);
    }

    /** <inheritdoc/> */
    public Task<OperationResult> CommitAsync(Repository repository, string message, bool amend, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(repository);

        // The message is kept as written, a line that starts with # too
        string[] arguments = ["commit", "--quiet", "--cleanup=whitespace", "--file=-", .. amend ? ["--amend"] : Array.Empty<string>()];
        return git.ChangeAsync(repository.Root, arguments, message, askpass.GetEnvironment(), cancellationToken);
    }

    /**
    * <summary>
    * Runs a command that changes files of a repository, which it reads from its standard input,
    * so there can be any number of them, with any name.
    * </summary>
    * <param name="repository">The repository.</param>
    * <param name="command">The command and its options.</param>
    * <param name="paths">The files' full paths.</param>
    * <param name="cancellationToken">Gives up.</param>
    * <returns>How it went.</returns>
    */
    private Task<OperationResult> ChangeAsync(Repository repository, IReadOnlyList<string> command, IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentOutOfRangeException.ThrowIfZero(paths.Count);
        string names = string.Concat(paths.Select(path => NameOf(repository, path) + '\0'));
        return git.ChangeAsync(repository.Root, ["--literal-pathspecs", .. command, "--pathspec-from-file=-", "--pathspec-file-nul"], names, askpass.GetEnvironment(), cancellationToken);
    }

    /**
    * <summary>Gives a file's name as git writes it: its path from the repository's folder.</summary>
    * <param name="repository">The repository.</param>
    * <param name="path">The file's full path.</param>
    * <returns>The name.</returns>
    */
    private static string NameOf(Repository repository, string path)
    {
        return Path.GetRelativePath(repository.Root, path).Replace(Path.DirectorySeparatorChar, '/');
    }

    /**
    * <summary>Tells whether git would run a hook.</summary>
    * <param name="path">The hook's file.</param>
    * <returns>Whether it is there and can be run.</returns>
    */
    private static bool IsExecutable(string path)
    {
        const UnixFileMode Execute = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
        return File.Exists(path) && (OperatingSystem.IsWindows() || (File.GetUnixFileMode(path) & Execute) != 0);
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

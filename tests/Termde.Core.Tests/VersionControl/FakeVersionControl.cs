/**
* FakeVersionControl.cs
* Author: Eric Hooks, 2026
* Purpose: A version control system the tests play, and a service without any.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Termde.Core.Buffers;
using Termde.Core.Files;
using Termde.Core.VersionControl;
using Termde.Sdk.Configuration;
using Termde.Sdk.Events;
using Termde.Sdk.Threading;
using Termde.Sdk.VersionControl;
using Termde.Sdk.Workspaces;

namespace Termde.Core.Tests.VersionControl;

/**
* <summary>
* A version control system with one repository, in a folder the tests name.
* </summary>
* <param name="root">The repository's folder.</param>
*/
internal sealed class FakeVersionControl(string root) : IVersionControlProvider
{
    /** <summary>The repository's folder; null for none.</summary> */
    public string? Root { get; set; } = root;

    /** <summary>What is checked out.</summary> */
    public BranchStatus Branch { get; set; } = new("main", "0123456789abcdef");

    /** <summary>The files changed.</summary> */
    public IReadOnlyList<FileChange> Changes { get; set; } = [];

    /** <summary>The files as version control has them, by path.</summary> */
    public Dictionary<string, byte[]> Bases { get; } = new(FilePaths.Comparer);

    /** <summary>The files as the last commit has them, by path.</summary> */
    public Dictionary<string, byte[]> Committed { get; } = new(FilePaths.Comparer);

    /** <summary>The files it does not know in folders it does not know.</summary> */
    public List<string> Untracked { get; } = [];

    /** <summary>The programs the repository has run.</summary> */
    public IReadOnlyList<string>? Programs { get; set; } = [];

    /** <summary>What a commit begins with.</summary> */
    public CommitDraft Draft { get; set; } = new(string.Empty, false);

    /** <summary>What amending the last commit begins with; null without one.</summary> */
    public CommitDraft? LastCommit { get; set; }

    /** <summary>How the next change goes.</summary> */
    public OperationResult Result { get; set; } = new(true, string.Empty);

    /** <summary>The changes made, each as the verb and the files or the message.</summary> */
    public List<string> Done { get; } = [];

    /** <summary>The repositories looked for: the folder, and whether it was trusted.</summary> */
    public List<(string Folder, bool IsTrusted)> Found { get; } = [];

    /** <summary>How often the status was read.</summary> */
    public int Reads { get; private set; }

    /** <summary>Holds the next status back until it completes; null for none.</summary> */
    public Task? Waits { get; set; }

    /** <inheritdoc/> */
    public string Name => "fake";

    /**
    * <summary>
    * Makes a service without any version control system.
    * </summary>
    * <param name="workspace">The workspace.</param>
    * <param name="buffers">The buffers.</param>
    * <param name="settings">The settings.</param>
    * <param name="events">The event bus.</param>
    * <param name="loop">The loop.</param>
    * <returns>The service.</returns>
    */
    public static VersionControlService None(IWorkspace workspace, BufferManager buffers, ISettings settings, IEventBus events, IEditorLoop loop)
    {
        return new VersionControlService([], workspace, buffers, settings, events, loop, TimeProvider.System, NullLogger<VersionControlService>.Instance);
    }

    /** <inheritdoc/> */
    public Task<Repository?> FindAsync(string folder, bool isTrusted, CancellationToken cancellationToken)
    {
        Found.Add((folder, isTrusted));
        return Task.FromResult(Root is not null && FilePaths.IsAtOrBelow(folder, Root) ? new Repository(Root, isTrusted) : null);
    }

    /** <inheritdoc/> */
    public async Task<RepositoryStatus?> GetStatusAsync(Repository repository, CancellationToken cancellationToken)
    {
        Reads++;
        if (Waits is { } wait)
        {
            await wait.WaitAsync(cancellationToken);
        }

        return Root is null ? null : new RepositoryStatus(Branch, Changes, [Path.Combine(Root, ".fake")]);
    }

    /** <inheritdoc/> */
    public Task<byte[]?> GetFileAsync(Repository repository, string path, FileVersion version, CancellationToken cancellationToken)
    {
        return Task.FromResult((version == FileVersion.Staged ? Bases : Committed).GetValueOrDefault(path));
    }

    /** <inheritdoc/> */
    public Task<IReadOnlyList<string>> GetUntrackedFilesAsync(Repository repository, string folder, CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<string>>([.. Untracked.Where(path => path.StartsWith(folder, StringComparison.Ordinal))]);
    }

    /** <inheritdoc/> */
    public Task<IReadOnlyList<string>?> GetProgramsAsync(Repository repository, CancellationToken cancellationToken)
    {
        return Task.FromResult(Programs);
    }

    /** <inheritdoc/> */
    public Task<CommitDraft?> GetCommitDraftAsync(Repository repository, bool amend, CancellationToken cancellationToken)
    {
        return Task.FromResult(amend ? LastCommit : Draft);
    }

    /** <inheritdoc/> */
    public Task<OperationResult> StageAsync(Repository repository, IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        return DoAsync("stage", paths);
    }

    /** <inheritdoc/> */
    public Task<OperationResult> UnstageAsync(Repository repository, IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        return DoAsync("unstage", paths);
    }

    /** <inheritdoc/> */
    public Task<OperationResult> RestoreAsync(Repository repository, IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        return DoAsync("restore", paths);
    }

    /** <inheritdoc/> */
    public Task<OperationResult> CommitAsync(Repository repository, string message, bool amend, CancellationToken cancellationToken)
    {
        Done.Add($"{(amend ? "amend" : "commit")} {message}");
        return Task.FromResult(Result);
    }

    /**
    * <summary>Notes what was done to files.</summary>
    * <param name="what">What.</param>
    * <param name="paths">The files.</param>
    * <returns>How it went.</returns>
    */
    private Task<OperationResult> DoAsync(string what, IReadOnlyList<string> paths)
    {
        Done.Add($"{what} {string.Join(' ', paths.Select(path => Path.GetRelativePath(Root!, path)))}");
        return Task.FromResult(Result);
    }
}

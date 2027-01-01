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
    public Task<byte[]?> GetBaseAsync(Repository repository, string path, CancellationToken cancellationToken)
    {
        return Task.FromResult(Bases.GetValueOrDefault(path));
    }
}

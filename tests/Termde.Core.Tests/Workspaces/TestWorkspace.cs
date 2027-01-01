/**
* TestWorkspace.cs
* Author: Eric Hooks, 2026
* Purpose: A workspace for tests of what shows a workspace, such as the Explorer: a plain
* folder, or a workspace whose folders the test sets and changes, announcing each change as
* the workspace service does.
*/

using Termde.Sdk.Events;
using Termde.Sdk.Workspaces;

namespace Termde.Core.Tests.Workspaces;

/**
* <summary>
* A workspace whose folders a test sets.
* </summary>
*/
internal sealed class TestWorkspace : IWorkspace
{
    /** <summary>Announces changes, or nothing when null.</summary> */
    private readonly IEventBus? _events;

    /**
    * <summary>
    * Creates the workspace of a plain folder, which shows itself.
    * </summary>
    * <param name="folder">The folder opened, as a full path.</param>
    * <param name="events">Announces changes of the folders; none when null.</param>
    */
    public TestWorkspace(string folder, IEventBus? events = null)
    {
        Folder = Path.TrimEndingDirectorySeparator(folder);
        Name = Path.GetFileName(Folder);
        Folders = [new WorkspaceFolder(Folder, Name)];
        _events = events;
    }

    /** <inheritdoc/> */
    public string Folder { get; }

    /** <inheritdoc/> */
    public bool IsWorkspace { get; private set; }

    /** <inheritdoc/> */
    public string Name { get; }

    /** <inheritdoc/> */
    public IReadOnlyList<WorkspaceFolder> Folders { get; private set; }

    /** <inheritdoc/> */
    public bool IsTrusted { get; private set; }

    /**
    * <summary>
    * Makes it a trusted workspace showing these folders, and announces the change.
    * </summary>
    * <param name="folders">The folders, as full paths, named by their own names.</param>
    */
    public void ShowFolders(params string[] folders)
    {
        IsWorkspace = true;
        IsTrusted = true;
        Folders = [.. folders.Select(folder => new WorkspaceFolder(folder, Path.GetFileName(folder)))];
        _events?.Publish(new WorkspaceChanged());
    }

    /**
    * <summary>
    * Has the user trust the workspace, or no longer trust it, and announces it.
    * </summary>
    * <param name="isTrusted">Whether they do.</param>
    */
    public void Trust(bool isTrusted)
    {
        IsTrusted = isTrusted;
        _events?.Publish(new WorkspaceTrustChanged(isTrusted));
    }
}

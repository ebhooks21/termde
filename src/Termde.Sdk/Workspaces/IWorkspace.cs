/**
* IWorkspace.cs
* Author: Eric Hooks, 2026
* Purpose: The workspace's contract: the folder termde opened, whether it is a workspace (a
* root folder with .termde/workspace.toml), the workspace's name and folders, and whether the
* user trusts its files; the context keys that tell commands about it; and the events that
* announce its changes.
*/

namespace Termde.Sdk.Workspaces;

/**
* <summary>
* A folder of the workspace, as the Explorer shows it.
* </summary>
* <param name="Path">The folder's full path, without a separator at the end.</param>
* <param name="Name">What the Explorer calls it: the name given in the workspace file, or the folder's own name.</param>
*/
public sealed record WorkspaceFolder(string Path, string Name);

/**
* <summary>
* The folder termde opened and, when it is the root of a workspace, the workspace. A workspace
* is a folder with a <c>.termde/workspace.toml</c>, as a folder with a <c>.vscode</c> folder is
* one for VS Code: its file lists the folders it shows, and its <c>.termde/settings.toml</c>
* applies, once the user trusts it. Read on the editor's loop thread, where it changes.
* </summary>
*/
public interface IWorkspace
{
    /** <summary>The folder termde opened, as a full path: the workspace's root when <see cref="IsWorkspace"/>.</summary> */
    string Folder { get; }

    /** <summary>True when <see cref="Folder"/> has a <c>.termde/workspace.toml</c>; false for a plain folder.</summary> */
    bool IsWorkspace { get; }

    /** <summary>The workspace's name, as its file gives it, or else the folder's own name.</summary> */
    string Name { get; }

    /**
    * <summary>
    * The folders the workspace shows, in the order of its file; <see cref="Folder"/> alone
    * when the file lists none, and for a plain folder. No folder is inside another.
    * </summary>
    */
    IReadOnlyList<WorkspaceFolder> Folders { get; }

    /**
    * <summary>
    * True when the user trusts the workspace's files, so its settings and key bindings apply
    * (and, in later phases, its tasks may run). Always false for a plain folder, which applies
    * nothing of its own.
    * </summary>
    */
    bool IsTrusted { get; }
}

/**
* <summary>
* The context keys of the workspace, for commands' and key bindings' conditions.
* </summary>
*/
public static class WorkspaceContextKeys
{
    /** <summary>True while the folder termde opened is a workspace.</summary> */
    public const string IsWorkspace = "workspaceOpen";

    /** <summary>True while the workspace is open and the user trusts it.</summary> */
    public const string IsTrusted = "workspaceTrusted";
}

/**
* <summary>
* Published on the editor's loop thread when the folder termde opened became a workspace,
* or the workspace's name or folders changed.
* </summary>
*/
public sealed record WorkspaceChanged;

/**
* <summary>
* Published on the editor's loop thread when the user started or stopped trusting the
* workspace.
* </summary>
* <param name="IsTrusted">Whether the workspace is trusted now.</param>
*/
public sealed record WorkspaceTrustChanged(bool IsTrusted);

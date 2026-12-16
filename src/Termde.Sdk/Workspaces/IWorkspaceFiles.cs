/**
* IWorkspaceFiles.cs
* Author: Eric Hooks, 2026
* Purpose: The contract that lists the workspace's files: every file in its folders that git
* does not ignore, for features that go through all of them, such as a file finder.
*/

namespace Termde.Sdk.Workspaces;

/**
* <summary>
* A file of the workspace.
* </summary>
* <param name="Path">The file's full path.</param>
* <param name="RelativePath">Its path from the workspace folder it is in, such as "src/Program.cs", with the platform's separators.</param>
* <param name="Folder">The workspace folder it is in.</param>
*/
public sealed record WorkspaceFile(string Path, string RelativePath, WorkspaceFolder Folder);

/**
* <summary>
* The workspace's files, as <see cref="IWorkspaceFiles.ListAsync"/> found them.
* </summary>
* <param name="Files">The files: each folder's in the workspace's order, and within a folder by path, case ignored.</param>
* <param name="IsTruncated">True when the folders hold more files than are listed, and the rest were left out.</param>
*/
public sealed record WorkspaceFileList(IReadOnlyList<WorkspaceFile> Files, bool IsTruncated);

/**
* <summary>
* Lists the files of the workspace's folders (<see cref="IWorkspace.Folders"/>). Git decides
* what is left out, as in the Explorer: in a git repository, the files git tracks and those it
* does not ignore (every <c>.gitignore</c>, <c>.git/info/exclude</c>, and the user's own
* excludes file count); elsewhere, or without git, every file but those in <c>.git</c> folders.
* Links to files are listed; folders reached through links are not, so a link to a folder above
* cannot list the same files forever.
* </summary>
*/
public interface IWorkspaceFiles
{
    /**
    * <summary>
    * Lists the workspace's files as they are now. Call it on the editor's loop thread, where
    * the workspace's folders are read; the listing itself runs off it.
    * </summary>
    * <param name="cancellationToken">Stops the listing; the task is then canceled.</param>
    * <returns>The files.</returns>
    */
    Task<WorkspaceFileList> ListAsync(CancellationToken cancellationToken = default);
}

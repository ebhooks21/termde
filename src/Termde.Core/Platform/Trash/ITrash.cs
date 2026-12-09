/**
* ITrash.cs
* Author: Eric Hooks, 2026
* Purpose: Declares moving files and folders to the desktop's trash, so deleting from the
* file tree can be undone from the file manager.
*/

namespace Termde.Core.Platform.Trash;

/**
* <summary>
* The trash (recycle bin) of the platform.
* </summary>
*/
public interface ITrash
{
    /**
    * <summary>
    * Moves a file or folder to the trash, recording where it came from so it can be restored.
    * </summary>
    * <param name="path">The file or folder.</param>
    * <param name="cancellationToken">Stops waiting when a helper program has to do the move.</param>
    * <returns>A task that completes when the item is in the trash.</returns>
    * <exception cref="FileNotFoundException">Nothing exists at the path.</exception>
    * <exception cref="IOException">The item could not be moved to the trash; the caller can offer to delete it permanently instead.</exception>
    */
    Task MoveToTrashAsync(string path, CancellationToken cancellationToken);
}

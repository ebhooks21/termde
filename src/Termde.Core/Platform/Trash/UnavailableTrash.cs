/**
* UnavailableTrash.cs
* Author: Eric Hooks, 2026
* Purpose: The trash on systems termde cannot trash on yet (macOS until Phase 16, Windows
* until Phase 15): every move fails, so callers offer to delete permanently instead.
*/

namespace Termde.Core.Platform.Trash;

/**
* <summary>
* <see cref="ITrash"/> that refuses every item with an <see cref="IOException"/>, the error
* <see cref="ITrash"/> callers already handle. Better than a trash the user's file manager
* does not show, from which they could not get their files back.
* </summary>
* <param name="reason">Why the trash is unavailable, for the error message.</param>
*/
public sealed class UnavailableTrash(string reason) : ITrash
{
    /** <inheritdoc/> */
    public Task MoveToTrashAsync(string path, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return Task.FromException(new IOException($"{path} could not be moved to the trash: {reason}"));
    }
}

/**
* TextFileHold.cs
* Author: Eric Hooks, 2026
* Purpose: Holds an open file still while it is moved or deleted on disk: saves wait, and it
* is neither checked nor reloaded, until the hold ends, when it may have a new path.
*/

namespace Termde.Core.Files;

/**
* <summary>
* A hold on a <see cref="TextFile"/>, from <see cref="TextFile.HoldAsync"/>. Dispose it on the
* editor loop to let the file go on.
* </summary>
*/
public sealed class TextFileHold : IDisposable
{
    /** <summary>The file held.</summary> */
    private readonly TextFile _file;

    /** <summary>Whether the hold ended.</summary> */
    private bool _ended;

    /**
    * <summary>
    * Creates the hold of a file whose saves are stopped already.
    * </summary>
    * <param name="file">The file.</param>
    */
    internal TextFileHold(TextFile file)
    {
        _file = file;
    }

    /**
    * <summary>
    * Gives the file the path it was moved to: its saves and checks go there from now on, and
    * the new place's .editorconfig applies to its indentation and to what saving trims. Its
    * encoding and line ending stay those of the file, which the move did not change.
    * </summary>
    * <param name="path">The new full path, where the file is now.</param>
    */
    public void MoveTo(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ObjectDisposedException.ThrowIf(_ended, this);
        _file.Moved(path);
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        if (!_ended)
        {
            _ended = true;
            _file.EndHold();
        }
    }
}

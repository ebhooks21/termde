/**
* SpecialFiles.cs
* Author: Eric Hooks, 2026
* Purpose: Tells pipes, sockets, and devices from files and folders: opening a pipe waits
* until another program writes to it, and a device may never end, so termde neither opens
* nor copies them.
*/

using Termde.Core.Platform.Unix;

namespace Termde.Core.Files;

/**
* <summary>
* Finds the files that are not files with contents.
* </summary>
*/
internal static class SpecialFiles
{
    /**
    * <summary>
    * Whether a path is a pipe, a socket, or a device, or a link that leads to one. Only Linux
    * says; elsewhere nothing is.
    * </summary>
    * <param name="path">The path.</param>
    * <returns>True when it is; false for a file or folder, and when the path cannot be looked up.</returns>
    */
    public static bool IsSpecial(string path)
    {
        return OperatingSystem.IsLinux() && UnixFileSystem.TryGetFileType(path, out UnixFileType type)
            && type is not (UnixFileType.Regular or UnixFileType.Folder or UnixFileType.Link);
    }
}

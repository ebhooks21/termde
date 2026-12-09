/**
* UnixFileSystem.cs
* Author: Eric Hooks, 2026
* Purpose: File system calls .NET does not offer with the needed behavior on Linux and macOS.
*/

using System.Runtime.InteropServices;

namespace Termde.Core.Platform.Unix;

/**
* <summary>
* Direct C library calls for the file system.
* </summary>
*/
internal static partial class UnixFileSystem
{
    /** <summary>errno: the source and destination are on different file systems (same value on Linux and macOS).</summary> */
    public const int CrossDeviceError = 18;

    /**
    * <summary>
    * Renames a file or directory with rename(2). Unlike File.Move, it never falls back to
    * copying when the destination is on another file system: it fails with
    * <see cref="CrossDeviceError"/> instead, which the trash needs to know.
    * </summary>
    * <param name="source">The existing path.</param>
    * <param name="destination">The new path.</param>
    * <returns>0 on success, otherwise the errno.</returns>
    */
    public static int Rename(string source, string destination)
    {
        return RenameNative(source, destination) == 0 ? 0 : Marshal.GetLastPInvokeError();
    }

    /**
    * <summary>
    * rename(2).
    * </summary>
    * <param name="source">The existing path.</param>
    * <param name="destination">The new path.</param>
    * <returns>0 on success, -1 on failure.</returns>
    */
    [LibraryImport("libc", EntryPoint = "rename", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int RenameNative(string source, string destination);
}

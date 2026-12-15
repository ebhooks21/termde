/**
* UnixFileSystem.cs
* Author: Eric Hooks, 2026
* Purpose: File system calls .NET does not offer with the needed behavior on Linux and macOS:
* renaming without copying, and without replacing what exists, whether the user may write a
* file, a file's owner and links, and what kind of file it is.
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

    /** <summary>errno: something exists at the destination.</summary> */
    public const int ExistsError = 17;

    /** <summary>errno: an argument does not apply, such as a folder to move into itself.</summary> */
    public const int InvalidArgumentError = 22;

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
    * Renames a file or directory, but fails with <see cref="ExistsError"/> when something
    * exists at the destination, which rename(2) would replace. On Linux, renameat2(2) checks
    * and renames in one step; where the C library or the file system does not have it, the
    * destination is checked first.
    * </summary>
    * <param name="source">The existing path.</param>
    * <param name="destination">The new path.</param>
    * <returns>0 on success, otherwise the errno.</returns>
    */
    public static int RenameWithoutReplacing(string source, string destination)
    {
        const int CurrentDirectory = -100;
        const uint NoReplace = 1;
        const int NotImplementedError = 38;
        try
        {
            if (RenameAt2Native(CurrentDirectory, source, CurrentDirectory, destination, NoReplace) == 0)
            {
                return 0;
            }

            int error = Marshal.GetLastPInvokeError();
            if (error is not (InvalidArgumentError or NotImplementedError))
            {
                return error;
            }
        }
        catch (EntryPointNotFoundException)
        {
            // An older C library: checked first instead
        }

        return Path.Exists(destination) ? ExistsError : Rename(source, destination);
    }

    /**
    * <summary>
    * Whether the user may write a file, as access(2) says: the permissions as they apply to
    * the user (owner, group, or others), the root user, and read-only file systems.
    * </summary>
    * <param name="path">The file.</param>
    * <returns>True when it may be written.</returns>
    */
    public static bool CanWrite(string path)
    {
        const int WriteAccess = 2;
        return AccessNative(path, WriteAccess) == 0;
    }

    /**
    * <summary>
    * Gets a file's owner, group, and number of hard links with statx(2), on Linux.
    * </summary>
    * <param name="path">The file; symbolic links are followed.</param>
    * <param name="ownership">The owner, group, and links.</param>
    * <returns>True when they were read; false when the file cannot be read or the C library has no statx.</returns>
    */
    public static bool TryGetOwnership(string path, out FileOwnership ownership)
    {
        const int CurrentDirectory = -100;
        const uint LinksOwnerAndGroup = 0x04 | 0x08 | 0x10;
        ownership = default;
        try
        {
            if (StatXNative(CurrentDirectory, path, 0, LinksOwnerAndGroup, out StatX status) != 0 || (status.Mask & LinksOwnerAndGroup) != LinksOwnerAndGroup)
            {
                return false;
            }

            ownership = new FileOwnership(status.UserId, status.GroupId, status.Links);
            return true;
        }
        catch (EntryPointNotFoundException)
        {
            return false;
        }
    }

    /**
    * <summary>
    * Gets what kind of file a path is with statx(2), on Linux.
    * </summary>
    * <param name="path">The path; symbolic links are followed.</param>
    * <param name="type">The kind of file.</param>
    * <returns>True when it was read; false when nothing is there, or the C library has no statx.</returns>
    */
    public static bool TryGetFileType(string path, out UnixFileType type)
    {
        const int CurrentDirectory = -100;
        const uint TypeOnly = 0x01;
        const int TypeBits = 0xF000;
        type = default;
        try
        {
            if (StatXNative(CurrentDirectory, path, 0, TypeOnly, out StatX status) != 0 || (status.Mask & TypeOnly) == 0)
            {
                return false;
            }

            type = (UnixFileType)(status.Mode & TypeBits);
            return true;
        }
        catch (EntryPointNotFoundException)
        {
            return false;
        }
    }

    /**
    * <summary>
    * Changes a file's owner and group with chown(2).
    * </summary>
    * <param name="path">The file.</param>
    * <param name="userId">The owner.</param>
    * <param name="groupId">The group.</param>
    * <returns>True when it changed; false when the user may not give the file away.</returns>
    */
    public static bool ChangeOwner(string path, uint userId, uint groupId)
    {
        return ChangeOwnerNative(path, userId, groupId) == 0;
    }

    /**
    * <summary>
    * access(2).
    * </summary>
    * <param name="path">The file.</param>
    * <param name="mode">What to check: 2 for writing.</param>
    * <returns>0 when allowed, -1 otherwise.</returns>
    */
    [LibraryImport("libc", EntryPoint = "access", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int AccessNative(string path, int mode);

    /**
    * <summary>
    * statx(2).
    * </summary>
    * <param name="directory">The folder relative paths start from.</param>
    * <param name="path">The file.</param>
    * <param name="flags">How to look the file up.</param>
    * <param name="mask">What to read.</param>
    * <param name="status">What was read.</param>
    * <returns>0 on success, -1 on failure.</returns>
    */
    [LibraryImport("libc", EntryPoint = "statx", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int StatXNative(int directory, string path, int flags, uint mask, out StatX status);

    /**
    * <summary>
    * chown(2).
    * </summary>
    * <param name="path">The file.</param>
    * <param name="userId">The owner.</param>
    * <param name="groupId">The group.</param>
    * <returns>0 on success, -1 on failure.</returns>
    */
    [LibraryImport("libc", EntryPoint = "chown", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int ChangeOwnerNative(string path, uint userId, uint groupId);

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

    /**
    * <summary>
    * renameat2(2).
    * </summary>
    * <param name="sourceDirectory">The folder a relative source starts from.</param>
    * <param name="source">The existing path.</param>
    * <param name="destinationDirectory">The folder a relative destination starts from.</param>
    * <param name="destination">The new path.</param>
    * <param name="flags">How to rename: 1 to fail when the destination exists.</param>
    * <returns>0 on success, -1 on failure.</returns>
    */
    [LibraryImport("libc", EntryPoint = "renameat2", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int RenameAt2Native(int sourceDirectory, string source, int destinationDirectory, string destination, uint flags);
}

/**
* <summary>
* A file's owner, group, and number of hard links.
* </summary>
* <param name="UserId">The owner.</param>
* <param name="GroupId">The group.</param>
* <param name="Links">How many names the file has.</param>
*/
internal readonly record struct FileOwnership(uint UserId, uint GroupId, uint Links);

/**
* <summary>
* The kinds of file, as the type bits of a file's mode say (S_IFMT).
* </summary>
*/
internal enum UnixFileType
{
    /** <summary>Not known.</summary> */
    Unknown = 0,

    /** <summary>A named pipe.</summary> */
    Pipe = 0x1000,

    /** <summary>A device read by characters, such as /dev/null or a terminal.</summary> */
    CharacterDevice = 0x2000,

    /** <summary>A folder.</summary> */
    Folder = 0x4000,

    /** <summary>A device read by blocks, such as a disk.</summary> */
    BlockDevice = 0x6000,

    /** <summary>A file with contents.</summary> */
    Regular = 0x8000,

    /** <summary>A symbolic link.</summary> */
    Link = 0xA000,

    /** <summary>A socket.</summary> */
    Socket = 0xC000,
}

/**
* <summary>
* The start of struct statx, whose layout is the same on every Linux architecture; the rest
* of its 256 bytes are not read.
* </summary>
*/
[StructLayout(LayoutKind.Explicit, Size = 256)]
internal struct StatX
{
    /** <summary>Which fields were filled in.</summary> */
    [FieldOffset(0)]
    public uint Mask;

    /** <summary>The number of hard links.</summary> */
    [FieldOffset(16)]
    public uint Links;

    /** <summary>The owner.</summary> */
    [FieldOffset(20)]
    public uint UserId;

    /** <summary>The group.</summary> */
    [FieldOffset(24)]
    public uint GroupId;

    /** <summary>The type bits and the permissions.</summary> */
    [FieldOffset(28)]
    public ushort Mode;
}

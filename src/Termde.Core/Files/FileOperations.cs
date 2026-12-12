/**
* FileOperations.cs
* Author: Eric Hooks, 2026
* Purpose: Creates, moves, copies, and deletes files and folders on disk without ever
* replacing one that exists. A move to another file system, which cannot be a rename, copies
* and then deletes. A copy is made under a temporary name beside its place and takes its own
* name when it is whole, so one that fails leaves nothing behind that looks finished.
* Symbolic links are moved, copied, and deleted themselves, never what they lead to.
*/

using System.Runtime.InteropServices;
using Termde.Core.Platform.Unix;

namespace Termde.Core.Files;

/**
* <summary>
* What the Explorer's file commands do on disk. Every method blocks until it is done, so run
* them off the editor loop; each throws an <see cref="IOException"/> or an
* <see cref="UnauthorizedAccessException"/> when it fails.
* </summary>
*/
internal static class FileOperations
{
    /** <summary>Windows' error for a move to another volume (ERROR_NOT_SAME_DEVICE).</summary> */
    private const int WindowsOtherVolume = unchecked((int)0x80070011);

    /** <summary>Permissions of a folder while it is copied into: the user's alone.</summary> */
    private const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    /** <summary>Lists every entry of a folder, hidden ones too, and fails on one that cannot be read, so no copy is silently short.</summary> */
    private static readonly EnumerationOptions Listing = new() { AttributesToSkip = 0, IgnoreInaccessible = false, RecurseSubdirectories = false };

    /**
    * <summary>
    * Creates an empty file, and the folders on its way that do not exist.
    * </summary>
    * <param name="path">The file's full path, where nothing exists.</param>
    */
    public static void CreateFile(string path)
    {
        if (Path.GetDirectoryName(path) is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
        }

        if (Path.Exists(path))
        {
            throw Exists(path);
        }

        using FileStream created = new(path, FileMode.CreateNew, FileAccess.Write);
    }

    /**
    * <summary>
    * Creates a folder, and the folders on its way that do not exist.
    * </summary>
    * <param name="path">The folder's full path, where nothing exists.</param>
    */
    public static void CreateFolder(string path)
    {
        if (Path.Exists(path))
        {
            throw Exists(path);
        }

        Directory.CreateDirectory(path);
    }

    /**
    * <summary>
    * Moves a file, folder, or link, whose new name may be in another folder: by renaming it,
    * or by copying and then deleting it when that folder is on another file system. A folder
    * with a pipe, a socket, or a device in it, which cannot be copied, does not move there.
    * </summary>
    * <param name="source">Its full path.</param>
    * <param name="target">The new full path, where nothing exists, in a folder that does.</param>
    */
    public static void Move(string source, string target)
    {
        if (!FilePaths.Comparer.Equals(source, target) && FilePaths.IsAtOrBelow(target, source))
        {
            throw new IOException("A folder cannot be moved into itself.");
        }

        if (TryRename(source, target))
        {
            return;
        }

        Copy(source, target, whole: true);
        try
        {
            Delete(source);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new IOException($"It was copied there, but not all of the original could be deleted: {exception.Message}", exception);
        }
    }

    /**
    * <summary>
    * Copies a file, a link, or a folder with everything in it, with their permissions, and
    * files' times. Pipes, sockets, and devices have no contents to copy, and are left out.
    * </summary>
    * <param name="source">Its full path.</param>
    * <param name="target">The copy's full path, where nothing exists, in a folder that does.</param>
    * <returns>How many pipes, sockets, and devices were left out.</returns>
    */
    public static int Copy(string source, string target)
    {
        return Copy(source, target, whole: false);
    }

    /**
    * <summary>
    * Deletes a file, a link, or a folder with everything in it, for good. Links in it are
    * deleted, not what they lead to.
    * </summary>
    * <param name="path">Its full path.</param>
    * <exception cref="FileNotFoundException">Nothing exists there.</exception>
    */
    public static void Delete(string path)
    {
        FileSystemInfo entry = Find(path);
        if (IsFolder(entry))
        {
            Directory.Delete(path, recursive: true);
        }
        else if (entry is DirectoryInfo && OperatingSystem.IsWindows())
        {
            // A link to a folder, which Windows deletes as a folder
            Directory.Delete(path);
        }
        else
        {
            File.Delete(path);
        }
    }

    /**
    * <summary>
    * Makes a name for a copy that nothing in its folder has: "a copy.txt", then
    * "a copy 2.txt", and so on.
    * </summary>
    * <param name="path">The full path of what is copied.</param>
    * <returns>The name.</returns>
    */
    public static string CopyName(string path)
    {
        string name = Path.GetFileName(path);
        string folder = Path.GetDirectoryName(path) ?? path;

        // A folder's name, and one such as .gitignore, has no extension to keep at the end
        string extension = Directory.Exists(path) ? string.Empty : Path.GetExtension(name);
        string stem = name[..^extension.Length];
        if (stem.Length == 0)
        {
            (stem, extension) = (name, string.Empty);
        }

        string copy = $"{stem} copy{extension}";
        for (int number = 2; Path.Exists(Path.Combine(folder, copy)); number++)
        {
            copy = $"{stem} copy {number}{extension}";
        }

        return copy;
    }

    /**
    * <summary>
    * Copies what is at a path, under a temporary name first.
    * </summary>
    * <param name="source">Its full path.</param>
    * <param name="target">The copy's full path.</param>
    * <param name="whole">Whether to fail, before anything is copied, when something in it has no contents to copy.</param>
    * <returns>How many such were left out.</returns>
    */
    private static int Copy(string source, string target, bool whole)
    {
        if (Path.Exists(target))
        {
            throw Exists(target);
        }

        // Listed before the copy is made, which may be inside it when a link leads back
        (List<FileSystemInfo> entries, List<string> special) = ListTree(source);
        if (special.Count > 0 && (whole || entries.Count == 0))
        {
            throw new IOException($"{special[0]} is a pipe, a socket, or a device, which cannot be copied.");
        }

        string temporary = SafeFileWriter.TemporaryPath(target);
        try
        {
            List<(string Folder, UnixFileMode Mode)> folders = [];
            foreach (FileSystemInfo entry in entries)
            {
                string copy = string.Concat(temporary, entry.FullName.AsSpan(source.Length));
                if (entry.LinkTarget is { } link)
                {
                    _ = entry is DirectoryInfo ? Directory.CreateSymbolicLink(copy, link) : File.CreateSymbolicLink(copy, link);
                }
                else if (!IsFolder(entry))
                {
                    File.Copy(entry.FullName, copy);
                }
                else if (OperatingSystem.IsWindows())
                {
                    Directory.CreateDirectory(copy);
                }
                else
                {
                    Directory.CreateDirectory(copy, Private);
                    folders.Add((copy, File.GetUnixFileMode(entry.FullName)));
                }
            }

            // Last, and the deepest first: a folder may not let even its owner write in it
            if (!OperatingSystem.IsWindows())
            {
                foreach ((string folder, UnixFileMode mode) in Enumerable.Reverse(folders))
                {
                    File.SetUnixFileMode(folder, mode);
                }
            }

            if (!TryRename(temporary, target))
            {
                throw new IOException($"{Path.GetFileName(target)} is on another file system than its folder.");
            }
        }
        catch
        {
            TryDelete(temporary);
            throw;
        }

        return special.Count;
    }

    /**
    * <summary>
    * Lists what a copy of a path copies: the path itself, and, for a folder, everything in
    * it, each folder before what is in it.
    * </summary>
    * <param name="path">The full path.</param>
    * <returns>The entries to copy, and the paths of the pipes, sockets, and devices among them, which are not.</returns>
    */
    private static (List<FileSystemInfo> Entries, List<string> Special) ListTree(string path)
    {
        List<FileSystemInfo> entries = [];
        List<string> special = [];
        Stack<FileSystemInfo> pending = new([Find(path)]);
        while (pending.TryPop(out FileSystemInfo? entry))
        {
            if (entry.LinkTarget is null && !IsFolder(entry) && SpecialFiles.IsSpecial(entry.FullName))
            {
                special.Add(entry.FullName);
                continue;
            }

            entries.Add(entry);
            if (IsFolder(entry))
            {
                foreach (FileSystemInfo child in ((DirectoryInfo)entry).EnumerateFileSystemInfos("*", Listing))
                {
                    pending.Push(child);
                }
            }
        }

        return (entries, special);
    }

    /**
    * <summary>
    * Renames a path, never replacing what exists at the new one.
    * </summary>
    * <param name="source">The full path.</param>
    * <param name="target">The new full path.</param>
    * <returns>False when the new path is on another file system, and nothing was done.</returns>
    */
    private static bool TryRename(string source, string target)
    {
        if (OperatingSystem.IsLinux())
        {
            int error = UnixFileSystem.RenameWithoutReplacing(source, target);
            return error switch
            {
                0 => true,
                UnixFileSystem.CrossDeviceError => false,
                UnixFileSystem.ExistsError => throw Exists(target),

                // What is left when the names alone do not show it, as through a link
                UnixFileSystem.InvalidArgumentError => throw new IOException("A folder cannot be moved into itself."),
                _ => throw new IOException($"{Marshal.GetPInvokeErrorMessage(error)}."),
            };
        }

        if (!IsFolder(Find(source)))
        {
            File.Move(source, target);
            return true;
        }

        try
        {
            Directory.Move(source, target);
            return true;
        }
        catch (IOException exception) when (exception.HResult is WindowsOtherVolume or UnixFileSystem.CrossDeviceError)
        {
            return false;
        }
    }

    /**
    * <summary>
    * Looks up what is at a path, a link as itself.
    * </summary>
    * <param name="path">The full path.</param>
    * <returns>The file, link, or folder.</returns>
    * <exception cref="FileNotFoundException">Nothing exists there.</exception>
    */
    private static FileSystemInfo Find(string path)
    {
        return Directory.Exists(path) ? new DirectoryInfo(path)
            : Path.Exists(path) ? new FileInfo(path)
            : throw new FileNotFoundException($"{Path.GetFileName(path)} no longer exists.", path);
    }

    /**
    * <summary>
    * Whether an entry is a folder, and not a link to one.
    * </summary>
    * <param name="entry">The entry.</param>
    * <returns>True when it is.</returns>
    */
    private static bool IsFolder(FileSystemInfo entry)
    {
        return entry is DirectoryInfo && (entry.Attributes & FileAttributes.ReparsePoint) == 0;
    }

    /**
    * <summary>
    * The failure when something exists where something new would go.
    * </summary>
    * <param name="path">The full path.</param>
    * <returns>The exception to throw.</returns>
    */
    private static IOException Exists(string path)
    {
        return new IOException($"{Path.GetFileName(path)} already exists.");
    }

    /**
    * <summary>
    * Deletes what a copy that failed left under its temporary name, if it can.
    * </summary>
    * <param name="path">The temporary path.</param>
    */
    private static void TryDelete(string path)
    {
        try
        {
            if (Path.Exists(path))
            {
                Delete(path);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Left behind, named so it shows what it was
        }
    }
}

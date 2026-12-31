/**
* SafeFileWriter.cs
* Author: Eric Hooks, 2026
* Purpose: Saves files so a failure never leaves half a file: the new contents go to a
* temporary file beside the old one, which then replaces it in one rename. The replacement
* keeps the file's permissions, its owner, and the symbolic link that led to it; a file with
* other hard links, or one whose owner cannot be kept or whose folder cannot be written, is
* written in place instead. A read-only file is never replaced: renaming needs only the
* folder's permission, so it would get around the file's.
*/

using System.Security.Cryptography;
using Termde.Core.Platform.Unix;

namespace Termde.Core.Files;

/**
* <summary>
* Writes files safely.
* </summary>
*/
internal static class SafeFileWriter
{
    /**
    * <summary>
    * Writes a file: atomically when it can, otherwise in place.
    * </summary>
    * <param name="path">The file, or a symbolic link to it.</param>
    * <param name="write">Writes the contents.</param>
    * <param name="evenReadOnly">Whether to replace a read-only file, which stays read-only, when the user may write its folder.</param>
    * <exception cref="IOException">The file cannot be written.</exception>
    * <exception cref="UnauthorizedAccessException">The user may not write the file.</exception>
    */
    public static void Write(string path, Action<Stream> write, bool evenReadOnly = false)
    {
        string target = ResolveTarget(path);
        bool exists = File.Exists(target);

        // A file deleted with its folder while it was open is written again all the same
        if (!exists && Path.GetDirectoryName(target) is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
        }

        if (exists && !evenReadOnly && IsReadOnly(target))
        {
            throw new UnauthorizedAccessException($"{path} is read-only.");
        }

        // Writing to a pipe waits for a program to read it, and replacing one would break it
        if (exists && SpecialFiles.IsSpecial(target))
        {
            throw new IOException($"{path} is a pipe, a socket, or a device, not a file with text.");
        }

        FileOwnership ownership = default;
        bool knowsOwnership = exists && OperatingSystem.IsLinux() && UnixFileSystem.TryGetOwnership(target, out ownership);

        // Replacing a file with other hard links would part it from them
        string? temporary = knowsOwnership && ownership.Links > 1 ? null : TryCreateTemporary(target, write);
        if (temporary is null)
        {
            WriteInPlace(target, write);
            return;
        }

        try
        {
            if (exists && !KeepAttributes(target, temporary, knowsOwnership, ownership))
            {
                File.Delete(temporary);
                WriteInPlace(target, write);
                return;
            }

            File.Move(temporary, target, overwrite: true);
        }
        catch
        {
            TryDelete(temporary);
            throw;
        }
    }

    /**
    * <summary>
    * Whether the user may not write a file: on Windows, its read-only attribute; elsewhere,
    * its permissions as they apply to the user, and read-only file systems.
    * </summary>
    * <param name="path">The file, which exists.</param>
    * <returns>True when it is read-only.</returns>
    */
    public static bool IsReadOnly(string path)
    {
        return OperatingSystem.IsWindows()
            ? File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly)
            : !UnixFileSystem.CanWrite(path);
    }

    /**
    * <summary>
    * Follows symbolic links to the file they lead to, which need not exist yet.
    * </summary>
    * <param name="path">The path.</param>
    * <returns>The file's path.</returns>
    */
    public static string ResolveTarget(string path)
    {
        FileInfo file = new(path);
        return file.LinkTarget is null ? file.FullName : file.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? file.FullName;
    }

    /**
    * <summary>
    * Makes the name of a temporary file or folder beside the one it will become: hidden, and
    * named so it shows what it was if it is left behind.
    * </summary>
    * <param name="target">The full path it will have.</param>
    * <returns>The temporary full path.</returns>
    */
    public static string TemporaryPath(string target)
    {
        return Path.Combine(Path.GetDirectoryName(target)!, $".{Path.GetFileName(target)}.termde-{Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4))}.tmp");
    }

    /**
    * <summary>
    * Writes the contents to a new temporary file beside the target.
    * </summary>
    * <param name="target">The file to replace.</param>
    * <param name="write">Writes the contents.</param>
    * <returns>The temporary file's path, or null when its folder cannot be written.</returns>
    */
    private static string? TryCreateTemporary(string target, Action<Stream> write)
    {
        string temporary = TemporaryPath(target);
        FileStream stream;
        try
        {
            stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
        {
            return null;
        }

        try
        {
            using (stream)
            {
                write(stream);
                stream.Flush(flushToDisk: true);
            }

            return temporary;
        }
        catch
        {
            TryDelete(temporary);
            throw;
        }
    }

    /**
    * <summary>
    * Gives the temporary file the target's permissions and, on Linux, its owner and group.
    * </summary>
    * <param name="target">The file to replace.</param>
    * <param name="temporary">The new contents.</param>
    * <param name="knowsOwnership">Whether the target's owner is known.</param>
    * <param name="ownership">The target's owner and group.</param>
    * <returns>False when the owner cannot be kept, so the file must be written in place.</returns>
    */
    private static bool KeepAttributes(string target, string temporary, bool knowsOwnership, FileOwnership ownership)
    {
        if (OperatingSystem.IsWindows())
        {
            File.SetAttributes(temporary, File.GetAttributes(target));
            return true;
        }

        File.SetUnixFileMode(temporary, File.GetUnixFileMode(target));
        if (knowsOwnership && UnixFileSystem.TryGetOwnership(temporary, out FileOwnership created)
            && (created.UserId != ownership.UserId || created.GroupId != ownership.GroupId))
        {
            return UnixFileSystem.ChangeOwner(temporary, ownership.UserId, ownership.GroupId);
        }

        return true;
    }

    /**
    * <summary>
    * Writes over the file itself, then cuts it to the new length.
    * </summary>
    * <param name="target">The file.</param>
    * <param name="write">Writes the contents.</param>
    */
    private static void WriteInPlace(string target, Action<Stream> write)
    {
        using FileStream stream = new(target, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read);
        write(stream);
        stream.SetLength(stream.Position);
        stream.Flush(flushToDisk: true);
    }

    /**
    * <summary>
    * Deletes a temporary file, if it can.
    * </summary>
    * <param name="path">The file.</param>
    */
    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Left behind, beside the file: harmless, and named so it shows what it was
        }
    }
}

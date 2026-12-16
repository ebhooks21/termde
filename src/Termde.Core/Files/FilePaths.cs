/**
* FilePaths.cs
* Author: Eric Hooks, 2026
* Purpose: How paths compare on this system: case-insensitively on Windows and macOS, whose
* file systems usually ignore case, and exactly elsewhere; and the path of a folder with its
* symbolic links followed, so two ways to one folder are known as one.
*/

namespace Termde.Core.Files;

/**
* <summary>
* Compares paths as the system's file systems usually do, and follows their links.
* </summary>
*/
public static class FilePaths
{
    /** <summary>Compares paths: ignoring case on Windows and macOS, exactly elsewhere.</summary> */
    public static StringComparer Comparer { get; } = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    /** <summary>The same comparison as <see cref="Comparer"/>, for string methods such as StartsWith.</summary> */
    private static StringComparison Comparison { get; } = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /**
    * <summary>
    * Whether a path is a folder or anything below it, by their names alone.
    * </summary>
    * <param name="path">The full path.</param>
    * <param name="folder">The folder's full path.</param>
    * <returns>True when it is.</returns>
    */
    public static bool IsAtOrBelow(string path, string folder)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(folder);
        string below = Path.EndsInDirectorySeparator(folder) ? folder : folder + Path.DirectorySeparatorChar;
        return Comparer.Equals(path, folder) || path.StartsWith(below, Comparison);
    }

    /**
    * <summary>
    * Gives a path with every symbolic link in it followed, as the C library's realpath does,
    * so a folder reached through a link and directly are one path. Parts that do not exist
    * are kept as written, and a loop of links ends at the most links realpath follows.
    * </summary>
    * <param name="path">The path, full or from the current folder.</param>
    * <returns>The full path, without a separator at the end (except for a root).</returns>
    */
    public static string ResolveLinks(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        int links = 0;
        return Resolve(Path.GetFullPath(path), ref links);
    }

    /**
    * <summary>
    * Follows the links in a full path, part by part, counting the links followed.
    * </summary>
    * <param name="full">The full path.</param>
    * <param name="links">The links followed so far, for all the parts and the targets.</param>
    * <returns>The path with its links followed.</returns>
    */
    private static string Resolve(string full, ref int links)
    {
        // The most links Linux's path lookup follows (MAXSYMLINKS)
        const int MostLinks = 40;
        string root = Path.GetPathRoot(full) ?? string.Empty;
        string current = root;
        foreach (string part in full[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            string next = Path.Combine(current, part);
            string? target = null;
            try
            {
                target = new FileInfo(next).LinkTarget;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Not readable: kept as written
            }

            if (target is not null && links < MostLinks)
            {
                links++;
                next = Resolve(Path.GetFullPath(target, current), ref links);
            }

            current = next;
        }

        return Path.TrimEndingDirectorySeparator(current);
    }
}

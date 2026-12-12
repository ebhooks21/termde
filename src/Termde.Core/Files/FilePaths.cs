/**
* FilePaths.cs
* Author: Eric Hooks, 2026
* Purpose: How paths compare on this system: case-insensitively on Windows and macOS, whose
* file systems usually ignore case, and exactly elsewhere.
*/

namespace Termde.Core.Files;

/**
* <summary>
* Compares paths as the system's file systems usually do.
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
}

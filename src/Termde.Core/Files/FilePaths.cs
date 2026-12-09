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
}

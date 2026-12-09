/**
* PathExecutableLocator.cs
* Author: Eric Hooks, 2026
* Purpose: Finds executables in the PATH directories. On Linux and macOS a file is
* executable when it has an execute permission; on Windows the PATHEXT extensions are tried.
*/

namespace Termde.Core.Platform.Processes;

/**
* <summary>
* <see cref="IExecutableLocator"/> that searches PATH. PATH is read on every call, so a
* program installed while termde runs is found without a restart.
* </summary>
*/
public sealed class PathExecutableLocator : IExecutableLocator
{
    /** <summary>The extensions tried on Windows when PATHEXT is not set.</summary> */
    private const string DefaultPathExtensions = ".COM;.EXE;.BAT;.CMD";

    /** <summary>Any of the three execute permissions.</summary> */
    private const UnixFileMode AnyExecute = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;

    /** <summary>Reads environment variables (PATH and, on Windows, PATHEXT).</summary> */
    private readonly Func<string, string?> _getEnvironmentVariable;

    /**
    * <summary>
    * Creates the locator for the process environment.
    * </summary>
    */
    public PathExecutableLocator()
        : this(Environment.GetEnvironmentVariable)
    {
    }

    /**
    * <summary>
    * Creates the locator for the given environment, so tests can choose PATH.
    * </summary>
    * <param name="getEnvironmentVariable">Returns an environment variable's value, or null when it is not set.</param>
    */
    public PathExecutableLocator(Func<string, string?> getEnvironmentVariable)
    {
        ArgumentNullException.ThrowIfNull(getEnvironmentVariable);
        _getEnvironmentVariable = getEnvironmentVariable;
    }

    /** <inheritdoc/> */
    public string? Find(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        // A name with a directory is not searched for, as in a shell
        if (name.Contains(Path.DirectorySeparatorChar, StringComparison.Ordinal) || name.Contains(Path.AltDirectorySeparatorChar, StringComparison.Ordinal))
        {
            return FirstExecutable(Path.GetFullPath(name));
        }

        string[] directories = (_getEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        foreach (string directory in directories)
        {
            // An empty or relative entry would search the current directory, which is a
            // security risk (a project could plant a "git" there), so only absolute entries count
            if (!Path.IsPathFullyQualified(directory))
            {
                continue;
            }

            string? found = FirstExecutable(Path.Combine(directory, name));
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    /**
    * <summary>
    * Checks a candidate path, and on Windows the same path with each PATHEXT extension.
    * </summary>
    * <param name="path">The full path without an added extension.</param>
    * <returns>The first executable match, or null.</returns>
    */
    private string? FirstExecutable(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            return IsUnixExecutable(path) ? path : null;
        }

        if (Path.HasExtension(path) && File.Exists(path))
        {
            return path;
        }

        string[] extensions = (_getEnvironmentVariable("PATHEXT") ?? DefaultPathExtensions)
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        return extensions.Select(extension => path + extension).FirstOrDefault(File.Exists);
    }

    /**
    * <summary>
    * Checks that a path is a file (not a directory) with an execute permission.
    * </summary>
    * <param name="path">The path.</param>
    * <returns>True when it can be run.</returns>
    */
    private static bool IsUnixExecutable(string path)
    {
        if (OperatingSystem.IsWindows() || !File.Exists(path))
        {
            return false;
        }

        return (File.GetUnixFileMode(path) & AnyExecute) != 0;
    }
}

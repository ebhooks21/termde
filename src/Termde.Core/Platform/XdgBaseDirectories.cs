/**
* XdgBaseDirectories.cs
* Author: Eric Hooks, 2026
* Purpose: Resolves the user's base directories from the XDG Base Directory specification
* (configuration, state, and data), shared by termde's own directories and the trash.
*/

namespace Termde.Core.Platform;

/**
* <summary>
* The XDG base directories: $XDG_CONFIG_HOME (default ~/.config), $XDG_STATE_HOME (default
* ~/.local/state), and $XDG_DATA_HOME (default ~/.local/share). These are the user's
* directories, not termde's: <see cref="XdgAppDirectories"/> adds the "termde" subdirectory.
* </summary>
*/
public sealed class XdgBaseDirectories
{
    /**
    * <summary>
    * Locates the directories from the process environment.
    * </summary>
    * <exception cref="InvalidOperationException">The home directory cannot be determined.</exception>
    */
    public XdgBaseDirectories()
        : this(Environment.GetEnvironmentVariable, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))
    {
    }

    /**
    * <summary>
    * Locates the directories from the given environment, so tests do not depend on the
    * machine they run on.
    * </summary>
    * <param name="getEnvironmentVariable">Returns an environment variable's value, or null when it is not set.</param>
    * <param name="fallbackHome">The home directory to use when HOME is not set, or null if unknown.</param>
    * <exception cref="InvalidOperationException">Neither HOME nor <paramref name="fallbackHome"/> is an absolute path.</exception>
    */
    public XdgBaseDirectories(Func<string, string?> getEnvironmentVariable, string? fallbackHome)
    {
        ArgumentNullException.ThrowIfNull(getEnvironmentVariable);

        Home = AbsoluteOrNull(getEnvironmentVariable("HOME"))
            ?? AbsoluteOrNull(fallbackHome)
            ?? throw new InvalidOperationException("The home directory is unknown: set the HOME environment variable.");

        ConfigHome = AbsoluteOrNull(getEnvironmentVariable("XDG_CONFIG_HOME")) ?? Path.Combine(Home, ".config");
        StateHome = AbsoluteOrNull(getEnvironmentVariable("XDG_STATE_HOME")) ?? Path.Combine(Home, ".local", "state");
        DataHome = AbsoluteOrNull(getEnvironmentVariable("XDG_DATA_HOME")) ?? Path.Combine(Home, ".local", "share");
    }

    /** <summary>The user's home directory.</summary> */
    public string Home { get; }

    /** <summary>Where user configuration goes ($XDG_CONFIG_HOME, default ~/.config).</summary> */
    public string ConfigHome { get; }

    /** <summary>Where state that persists between runs goes ($XDG_STATE_HOME, default ~/.local/state).</summary> */
    public string StateHome { get; }

    /** <summary>Where user data goes, including the trash ($XDG_DATA_HOME, default ~/.local/share).</summary> */
    public string DataHome { get; }

    /**
    * <summary>
    * Returns the path when it is absolute. The XDG specification says a relative path in
    * one of its variables is invalid and must be ignored, and an empty value means unset.
    * </summary>
    * <param name="path">A path from the environment, or null.</param>
    * <returns>The path, or null when it is missing, empty, or relative.</returns>
    */
    private static string? AbsoluteOrNull(string? path)
    {
        return !string.IsNullOrEmpty(path) && Path.IsPathFullyQualified(path) ? path : null;
    }
}

/**
* XdgAppDirectories.cs
* Author: Eric Hooks, 2026
* Purpose: Locates termde's directories on Linux (and, until Phase 16 adds its own
* conventions, macOS) following the XDG Base Directory specification.
*/

namespace Termde.Core.Platform;

/**
* <summary>
* <see cref="IAppDirectories"/> following the XDG Base Directory specification:
* configuration under $XDG_CONFIG_HOME (default ~/.config) and state under $XDG_STATE_HOME
* (default ~/.local/state), each in a "termde" subdirectory.
* </summary>
*/
public sealed class XdgAppDirectories : IAppDirectories
{
    /**
    * <summary>
    * Locates the directories from the process environment.
    * </summary>
    * <exception cref="InvalidOperationException">The home directory cannot be determined.</exception>
    */
    public XdgAppDirectories()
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
    public XdgAppDirectories(Func<string, string?> getEnvironmentVariable, string? fallbackHome)
    {
        ArgumentNullException.ThrowIfNull(getEnvironmentVariable);

        string home = AbsoluteOrNull(getEnvironmentVariable("HOME"))
            ?? AbsoluteOrNull(fallbackHome)
            ?? throw new InvalidOperationException("The home directory is unknown: set the HOME environment variable.");

        string configHome = AbsoluteOrNull(getEnvironmentVariable("XDG_CONFIG_HOME")) ?? Path.Combine(home, ".config");
        string stateHome = AbsoluteOrNull(getEnvironmentVariable("XDG_STATE_HOME")) ?? Path.Combine(home, ".local", "state");

        ConfigDirectory = Path.Combine(configHome, ProductInfo.Name);
        StateDirectory = Path.Combine(stateHome, ProductInfo.Name);
        LogDirectory = Path.Combine(StateDirectory, "logs");
    }

    /** <inheritdoc/> */
    public string ConfigDirectory { get; }

    /** <inheritdoc/> */
    public string StateDirectory { get; }

    /** <inheritdoc/> */
    public string LogDirectory { get; }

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

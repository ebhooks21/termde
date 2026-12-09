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
        : this(new XdgBaseDirectories())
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
        : this(new XdgBaseDirectories(getEnvironmentVariable, fallbackHome))
    {
    }

    /**
    * <summary>
    * Places termde's directories under the given base directories.
    * </summary>
    * <param name="baseDirectories">The user's XDG base directories.</param>
    */
    public XdgAppDirectories(XdgBaseDirectories baseDirectories)
    {
        ArgumentNullException.ThrowIfNull(baseDirectories);

        ConfigDirectory = Path.Combine(baseDirectories.ConfigHome, ProductInfo.Name);
        StateDirectory = Path.Combine(baseDirectories.StateHome, ProductInfo.Name);
        LogDirectory = Path.Combine(StateDirectory, "logs");
    }

    /** <inheritdoc/> */
    public string ConfigDirectory { get; }

    /** <inheritdoc/> */
    public string StateDirectory { get; }

    /** <inheritdoc/> */
    public string LogDirectory { get; }
}

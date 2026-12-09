/**
* XdgAppDirectoriesTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for XdgAppDirectories: the XDG defaults, the environment variables that
* override them, and the values the specification says to ignore.
*/

using Termde.Core.Platform;

namespace Termde.Core.Tests;

/**
* <summary>
* Tests for <see cref="XdgAppDirectories"/>. Paths are built from the temporary folder so
* they are absolute on every platform the tests run on.
* </summary>
*/
public sealed class XdgAppDirectoriesTests
{
    /** <summary>An absolute home directory for the tests.</summary> */
    private static readonly string Home = Path.Combine(Path.GetTempPath(), "home");

    /**
    * <summary>
    * Without XDG variables, the directories are under ~/.config and ~/.local/state.
    * </summary>
    */
    [Fact]
    public void DefaultsAreUnderTheHomeDirectory()
    {
        XdgAppDirectories directories = Create(("HOME", Home));

        Assert.Equal(Path.Combine(Home, ".config", "termde"), directories.ConfigDirectory);
        Assert.Equal(Path.Combine(Home, ".local", "state", "termde"), directories.StateDirectory);
        Assert.Equal(Path.Combine(Home, ".local", "state", "termde", "logs"), directories.LogDirectory);
    }

    /**
    * <summary>
    * XDG_CONFIG_HOME and XDG_STATE_HOME move the directories.
    * </summary>
    */
    [Fact]
    public void XdgVariablesOverrideTheDefaults()
    {
        string config = Path.Combine(Path.GetTempPath(), "xdg-config");
        string state = Path.Combine(Path.GetTempPath(), "xdg-state");

        XdgAppDirectories directories = Create(("HOME", Home), ("XDG_CONFIG_HOME", config), ("XDG_STATE_HOME", state));

        Assert.Equal(Path.Combine(config, "termde"), directories.ConfigDirectory);
        Assert.Equal(Path.Combine(state, "termde"), directories.StateDirectory);
        Assert.Equal(Path.Combine(state, "termde", "logs"), directories.LogDirectory);
    }

    /**
    * <summary>
    * Empty and relative XDG values are ignored, as the specification requires.
    * </summary>
    * <param name="value">The value of XDG_STATE_HOME.</param>
    */
    [Theory]
    [InlineData("")]
    [InlineData("relative/state")]
    public void InvalidXdgValuesAreIgnored(string value)
    {
        XdgAppDirectories directories = Create(("HOME", Home), ("XDG_STATE_HOME", value));

        Assert.Equal(Path.Combine(Home, ".local", "state", "termde"), directories.StateDirectory);
    }

    /**
    * <summary>
    * Without HOME, the fallback home directory is used.
    * </summary>
    */
    [Fact]
    public void FallbackHomeIsUsedWithoutHome()
    {
        XdgAppDirectories directories = new(_ => null, Home);

        Assert.Equal(Path.Combine(Home, ".config", "termde"), directories.ConfigDirectory);
    }

    /**
    * <summary>
    * Without any home directory, the directories cannot be located.
    * </summary>
    */
    [Fact]
    public void NoHomeAtAllThrows()
    {
        Assert.Throws<InvalidOperationException>(() => new XdgAppDirectories(_ => null, null));
    }

    /**
    * <summary>
    * The data directory (where the trash lives) follows $XDG_DATA_HOME, with ~/.local/share
    * as the default.
    * </summary>
    */
    [Fact]
    public void DataHomeFollowsXdgDataHome()
    {
        string data = Path.Combine(Path.GetTempPath(), "xdg-data");

        Assert.Equal(Path.Combine(Home, ".local", "share"), new XdgBaseDirectories(name => name == "HOME" ? Home : null, null).DataHome);
        Assert.Equal(data, new XdgBaseDirectories(name => name == "XDG_DATA_HOME" ? data : null, Home).DataHome);
    }

    /**
    * <summary>
    * Creates the directories from a fixed set of environment variables.
    * </summary>
    * <param name="variables">The variables that are set.</param>
    * <returns>The directories.</returns>
    */
    private static XdgAppDirectories Create(params (string Name, string Value)[] variables)
    {
        Dictionary<string, string> environment = variables.ToDictionary(variable => variable.Name, variable => variable.Value);
        return new XdgAppDirectories(name => environment.GetValueOrDefault(name), fallbackHome: null);
    }
}

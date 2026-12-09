/**
* UnixShellTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for UnixShell: the user's shell from $SHELL and command lines run through
* /bin/sh.
*/

using Termde.Core.Platform.Processes;

namespace Termde.Core.Tests.Platform;

/**
* <summary>
* Tests for <see cref="UnixShell"/>.
* </summary>
*/
public sealed class UnixShellTests
{
    /**
    * <summary>
    * The user's shell comes from $SHELL.
    * </summary>
    */
    [Fact]
    public void UserShellComesFromShellVariable()
    {
        Assert.Equal("/usr/bin/fish", new UnixShell(name => name == "SHELL" ? "/usr/bin/fish" : null).UserShell);
    }

    /**
    * <summary>
    * Without a usable $SHELL (unset, empty, or relative), the user's shell is /bin/sh.
    * </summary>
    * <param name="value">The value of $SHELL.</param>
    */
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("zsh")]
    public void UserShellFallsBackToSh(string? value)
    {
        Assert.Equal(UnixShell.CommandShell, new UnixShell(_ => value).UserShell);
    }

    /**
    * <summary>
    * A command line becomes "/bin/sh -c" with the line as one argument, whatever the user's shell.
    * </summary>
    */
    [Fact]
    public void CommandLinesRunThroughSh()
    {
        ProcessRequest request = new UnixShell(_ => "/usr/bin/fish").CreateCommand("make && ./run", "/work");

        Assert.Equal("/bin/sh", request.FileName);
        Assert.Equal(["-c", "make && ./run"], request.Arguments);
        Assert.Equal("/work", request.WorkingDirectory);
    }
}

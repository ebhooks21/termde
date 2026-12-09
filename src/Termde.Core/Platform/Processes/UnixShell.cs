/**
* UnixShell.cs
* Author: Eric Hooks, 2026
* Purpose: The shells on Linux and macOS: the user's shell from $SHELL, and /bin/sh for
* command lines.
*/

namespace Termde.Core.Platform.Processes;

/**
* <summary>
* <see cref="IShell"/> for Linux and macOS.
* </summary>
*/
public sealed class UnixShell : IShell
{
    /** <summary>The POSIX shell every Unix system has.</summary> */
    public const string CommandShell = "/bin/sh";

    /**
    * <summary>
    * Reads the user's shell from the process environment.
    * </summary>
    */
    public UnixShell()
        : this(Environment.GetEnvironmentVariable)
    {
    }

    /**
    * <summary>
    * Reads the user's shell from the given environment, so tests can choose it.
    * </summary>
    * <param name="getEnvironmentVariable">Returns an environment variable's value, or null when it is not set.</param>
    */
    public UnixShell(Func<string, string?> getEnvironmentVariable)
    {
        ArgumentNullException.ThrowIfNull(getEnvironmentVariable);

        // $SHELL is set by the login program from the user's account; it is absolute when valid
        string? shell = getEnvironmentVariable("SHELL");
        UserShell = !string.IsNullOrEmpty(shell) && shell.StartsWith('/') ? shell : CommandShell;
    }

    /** <inheritdoc/> */
    public string UserShell { get; }

    /** <inheritdoc/> */
    public ProcessRequest CreateCommand(string commandLine, string? workingDirectory = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(commandLine);
        return new ProcessRequest
        {
            FileName = CommandShell,
            Arguments = ["-c", commandLine],
            WorkingDirectory = workingDirectory,
        };
    }
}

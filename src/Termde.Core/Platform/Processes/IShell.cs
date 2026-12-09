/**
* IShell.cs
* Author: Eric Hooks, 2026
* Purpose: Declares the shells termde uses: the user's own shell for the integrated terminal,
* and a command shell for running command lines (tasks and run configurations).
*/

namespace Termde.Core.Platform.Processes;

/**
* <summary>
* The shells of the platform.
* </summary>
*/
public interface IShell
{
    /**
    * <summary>
    * The user's interactive shell, which the integrated terminal starts (Phase 14).
    * </summary>
    */
    string UserShell { get; }

    /**
    * <summary>
    * Creates a request that runs a command line through the platform's command shell, for
    * commands the user wrote, such as a task's "make -j8 &amp;&amp; ./run-tests". On Linux and
    * macOS this is "/bin/sh -c", so the command line follows POSIX shell rules whatever the
    * user's interactive shell is (fish, for example, is not a POSIX shell).
    * </summary>
    * <param name="commandLine">The command line.</param>
    * <param name="workingDirectory">The directory it runs in, or null for termde's current directory.</param>
    * <returns>The request, ready for <see cref="IProcessRunner"/>; other properties can be set with "with".</returns>
    */
    ProcessRequest CreateCommand(string commandLine, string? workingDirectory = null);
}

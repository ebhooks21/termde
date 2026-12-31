/**
* IProcessStarter.cs
* Author: Eric Hooks, 2026
* Purpose: Declares how termde runs programs it keeps talking to, such as language servers,
* beside those it runs to their end (IProcessRunner).
*/

namespace Termde.Core.Platform.Processes;

/**
* <summary>
* Starts programs that run on while termde talks to them over their standard input and output,
* as detached from termde's terminal as those of <see cref="IProcessRunner"/>.
* </summary>
*/
public interface IProcessStarter
{
    /**
    * <summary>
    * Starts a program. <see cref="ProcessRequest.StandardInput"/>,
    * <see cref="ProcessRequest.Timeout"/>, and <see cref="ProcessRequest.DiscardOutput"/> have
    * no meaning here.
    * </summary>
    * <param name="request">What to run.</param>
    * <param name="onErrorLine">Takes each line of its standard error, one at a time, on a background thread.</param>
    * <returns>The running program, to dispose of when it is done with.</returns>
    * <exception cref="FileNotFoundException">The program cannot be found.</exception>
    * <exception cref="DirectoryNotFoundException">The working directory does not exist.</exception>
    * <exception cref="System.ComponentModel.Win32Exception">The program cannot be run.</exception>
    */
    IRunningProcess Start(ProcessRequest request, Action<string> onErrorLine);
}

/**
* <summary>
* A program termde talks to. Disposing of it stops it, with everything it started, if it still
* runs.
* </summary>
*/
public interface IRunningProcess : IAsyncDisposable
{
    /** <summary>Its process id, for the log.</summary> */
    int Id { get; }

    /** <summary>What termde writes goes to its standard input.</summary> */
    Stream Input { get; }

    /** <summary>What it writes to its standard output.</summary> */
    Stream Output { get; }

    /** <summary>Completes with its exit code when it has exited, by itself or stopped; never fails.</summary> */
    Task<int> Exited { get; }
}

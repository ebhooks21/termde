/**
* IProcessRunner.cs
* Author: Eric Hooks, 2026
* Purpose: Declares the one service through which termde runs external programs (git,
* dotnet, npm, make, clipboard tools, and later language servers), with output capture or
* streaming, cancellation, and timeouts.
*/

namespace Termde.Core.Platform.Processes;

/**
* <summary>
* Runs external programs. Every program runs with its standard input, output, and error
* redirected and, where the platform allows, without a controlling terminal, so it can
* never draw on termde's screen, read termde's keys, or change the terminal settings.
* Stopping a program (cancellation or timeout) stops every process it started too.
* </summary>
*/
public interface IProcessRunner
{
    /**
    * <summary>
    * Runs a program to the end and returns its exit code and output. For commands whose
    * output termde reads, such as "git status --porcelain".
    * </summary>
    * <param name="request">What to run.</param>
    * <param name="cancellationToken">Stops the program and everything it started.</param>
    * <returns>The exit code and the output, exactly as written.</returns>
    * <exception cref="FileNotFoundException">The program cannot be found.</exception>
    * <exception cref="TimeoutException">The program ran longer than <see cref="ProcessRequest.Timeout"/> and was stopped.</exception>
    * <exception cref="OperationCanceledException">The token was canceled and the program was stopped.</exception>
    */
    Task<ProcessResult> RunAsync(ProcessRequest request, CancellationToken cancellationToken);

    /**
    * <summary>
    * Runs a program to the end, reporting each line of output as it arrives. For long
    * commands whose output the user watches, such as builds and tasks. Lines are reported
    * one at a time, never concurrently, on a background thread, and never after this method
    * has completed; the order of standard output lines relative to standard error lines
    * follows arrival and may differ from the order they were written. If
    * <paramref name="onOutput"/> throws, the program is stopped and the exception is
    * rethrown from this method.
    * </summary>
    * <param name="request">What to run.</param>
    * <param name="onOutput">Called with each line of output.</param>
    * <param name="cancellationToken">Stops the program and everything it started.</param>
    * <returns>The exit code and duration; the output in the result is empty, because it was streamed.</returns>
    * <exception cref="FileNotFoundException">The program cannot be found.</exception>
    * <exception cref="TimeoutException">The program ran longer than <see cref="ProcessRequest.Timeout"/> and was stopped.</exception>
    * <exception cref="OperationCanceledException">The token was canceled and the program was stopped.</exception>
    */
    Task<ProcessResult> StreamAsync(ProcessRequest request, Action<ProcessOutputLine> onOutput, CancellationToken cancellationToken);
}

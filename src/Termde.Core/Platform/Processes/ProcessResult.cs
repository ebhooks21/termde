/**
* ProcessResult.cs
* Author: Eric Hooks, 2026
* Purpose: The outcome of running an external program: its exit code, its output, and how
* long it took; and one line of output for programs whose output is streamed.
*/

namespace Termde.Core.Platform.Processes;

/**
* <summary>
* The outcome of <see cref="IProcessRunner.RunAsync"/>.
* </summary>
* <param name="ExitCode">The program's exit code; 0 usually means success.</param>
* <param name="StandardOutput">Everything the program wrote to standard output, exactly as written (empty when output was discarded).</param>
* <param name="StandardError">Everything the program wrote to standard error.</param>
* <param name="Duration">How long the program ran.</param>
*/
public sealed record ProcessResult(int ExitCode, string StandardOutput, string StandardError, TimeSpan Duration)
{
    /**
    * <summary>
    * True when the exit code is 0.
    * </summary>
    */
    public bool Succeeded => ExitCode == 0;
}

/**
* <summary>
* Which output a line came from.
* </summary>
*/
public enum ProcessOutputSource
{
    /** <summary>Standard output.</summary> */
    StandardOutput,

    /** <summary>Standard error.</summary> */
    StandardError,
}

/**
* <summary>
* One line of output, reported by <see cref="IProcessRunner.StreamAsync"/> as it arrives.
* </summary>
* <param name="Source">Which output the line came from.</param>
* <param name="Text">The line, without its line ending (LF or CRLF).</param>
*/
public readonly record struct ProcessOutputLine(ProcessOutputSource Source, string Text);

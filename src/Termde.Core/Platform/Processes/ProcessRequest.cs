/**
* ProcessRequest.cs
* Author: Eric Hooks, 2026
* Purpose: Describes an external program to run: what, where, with which environment and
* input, and for how long at most.
*/

namespace Termde.Core.Platform.Processes;

/**
* <summary>
* What <see cref="IProcessRunner"/> should run. Arguments are passed to the program as they
* are, without a shell, so they need no quoting; use <see cref="IShell.CreateCommand"/> to
* run a command line that needs a shell.
* </summary>
*/
public sealed record ProcessRequest
{
    /**
    * <summary>
    * The program: a name searched for in PATH (such as "git") or a path.
    * </summary>
    */
    public required string FileName { get; init; }

    /**
    * <summary>
    * The arguments, one entry per argument.
    * </summary>
    */
    public IReadOnlyList<string> Arguments { get; init; } = [];

    /**
    * <summary>
    * The directory the program runs in, or null for termde's current directory.
    * </summary>
    */
    public string? WorkingDirectory { get; init; }

    /**
    * <summary>
    * Environment variables to set (or, with a null value, to remove) on top of termde's own
    * environment.
    * </summary>
    */
    public IReadOnlyDictionary<string, string?> Environment { get; init; } = new Dictionary<string, string?>();

    /**
    * <summary>
    * Text written to the program's standard input, which is then closed. When null, standard
    * input is closed at once, so a program that asks a question reads end of input instead
    * of waiting for an answer that cannot come.
    * </summary>
    */
    public string? StandardInput { get; init; }

    /**
    * <summary>
    * The longest the program may run; it is stopped (with every process it started) when the
    * time is up. Null means no limit.
    * </summary>
    */
    public TimeSpan? Timeout { get; init; }

    /**
    * <summary>
    * True to ignore the program's output instead of reading it, and to return as soon as the
    * program exits. Needed for programs that leave a background process holding their output
    * open, such as the clipboard tools (xclip, xsel, wl-copy), which keep serving the
    * clipboard after the command returns. Only for programs that print little or nothing.
    * </summary>
    */
    public bool DiscardOutput { get; init; }

    /**
    * <summary>
    * The command line, for logs and error messages (not for running: arguments are not quoted).
    * </summary>
    * <returns>The program and its arguments, separated by spaces.</returns>
    */
    public string Describe()
    {
        return Arguments.Count == 0 ? FileName : $"{FileName} {string.Join(' ', Arguments)}";
    }
}

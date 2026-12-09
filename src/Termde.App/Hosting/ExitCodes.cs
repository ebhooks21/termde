/**
* ExitCodes.cs
* Author: Eric Hooks, 2026
* Purpose: The process exit codes termde returns, and the signals that end it early.
*/

namespace Termde.App.Hosting;

/**
* <summary>
* A signal that asks termde to end. The values are the signal numbers, which are the same
* on Linux and macOS; on Windows .NET maps console close, Ctrl+C, Ctrl+Break, and
* logoff or shutdown to the same signals.
* </summary>
*/
internal enum TerminationSignal
{
    /** <summary>SIGHUP: the terminal was closed (on Windows: the console window was closed).</summary> */
    Hangup = 1,

    /** <summary>SIGINT: an interrupt sent with kill (Ctrl+C reaches termde as a key in raw mode).</summary> */
    Interrupt = 2,

    /** <summary>SIGQUIT: a quit request sent with kill (on Windows: Ctrl+Break).</summary> */
    Quit = 3,

    /** <summary>SIGTERM: a polite request to end, as sent by kill or a system shutdown.</summary> */
    Terminate = 15,
}

/**
* <summary>
* The exit codes termde returns. They follow the usual shell conventions.
* </summary>
*/
internal static class ExitCodes
{
    /** <summary>termde ran and ended normally.</summary> */
    public const int Success = 0;

    /** <summary>termde could not start or stopped because of an error.</summary> */
    public const int Failure = 1;

    /** <summary>The command line was invalid.</summary> */
    public const int Usage = 2;

    /**
    * <summary>
    * The exit code after termde ended because of a signal: 128 plus the signal number, which
    * is what shells report for a process ended by that signal (143 for SIGTERM).
    * </summary>
    * <param name="signal">The signal.</param>
    * <returns>The exit code.</returns>
    */
    public static int ForSignal(TerminationSignal signal)
    {
        return 128 + (int)signal;
    }
}

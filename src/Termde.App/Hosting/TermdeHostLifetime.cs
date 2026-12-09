/**
* TermdeHostLifetime.cs
* Author: Eric Hooks, 2026
* Purpose: Ends termde cleanly when the process is asked to stop from outside (SIGTERM,
* SIGHUP, SIGINT, SIGQUIT) and gives the terminal back if termde crashes, so the shell is
* never left in raw mode on the alternate screen (findings/0007).
*/

using System.Runtime.InteropServices;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Termde.Tui.Terminal;

namespace Termde.App.Hosting;

/**
* <summary>
* The host lifetime: it replaces the Generic Host's console lifetime, which handles only
* SIGINT, SIGQUIT, and SIGTERM and logs to the console.
* <para>
* A termination signal cancels .NET's default handling (which would end the process without
* running any cleanup), records the signal for the exit code, and asks the application to
* stop, so the event loop can finish (and, from Phase 2, save unsaved work to recovery files)
* and give the terminal back on the normal path. If termde has not exited after
* <see cref="GracePeriod"/>, or a second termination signal arrives, the terminal is restored
* directly and the process exits.
* </para>
* </summary>
*/
internal sealed partial class TermdeHostLifetime : IHostLifetime, IDisposable
{
    /**
    * <summary>
    * How long termde has to exit after a termination signal before the terminal is restored
    * directly and the process exits.
    * </summary>
    */
    public static readonly TimeSpan GracePeriod = TimeSpan.FromSeconds(3);

    /** <summary>The signals that ask termde to end.</summary> */
    private static readonly (PosixSignal Posix, TerminationSignal Signal)[] HandledSignals =
    [
        (PosixSignal.SIGTERM, TerminationSignal.Terminate),
        (PosixSignal.SIGHUP, TerminationSignal.Hangup),
        (PosixSignal.SIGINT, TerminationSignal.Interrupt),
        (PosixSignal.SIGQUIT, TerminationSignal.Quit),
    ];

    /** <summary>Asks the application to stop.</summary> */
    private readonly IHostApplicationLifetime _applicationLifetime;

    /** <summary>The terminal to give back.</summary> */
    private readonly TerminalSession _terminal;

    /** <summary>Runs the grace period timer.</summary> */
    private readonly TimeProvider _timeProvider;

    /** <summary>Writes diagnostics to the log file.</summary> */
    private readonly ILogger<TermdeHostLifetime> _logger;

    /** <summary>Ends the process with an exit code (Environment.Exit outside of tests).</summary> */
    private readonly Action<int> _exitProcess;

    /** <summary>The signal handler registrations, disposed with the lifetime.</summary> */
    private readonly List<PosixSignalRegistration> _registrations = [];

    /** <summary>How many termination signals arrived.</summary> */
    private int _signalCount;

    /** <summary>The first termination signal, stored as its number (0 for none).</summary> */
    private int _receivedSignal;

    /** <summary>Fires when the grace period after the first signal is over.</summary> */
    private ITimer? _graceTimer;

    /**
    * <summary>
    * Creates the lifetime.
    * </summary>
    * <param name="applicationLifetime">Asks the application to stop.</param>
    * <param name="terminal">The terminal to give back.</param>
    * <param name="timeProvider">Runs the grace period timer.</param>
    * <param name="logger">The log.</param>
    */
    public TermdeHostLifetime(
        IHostApplicationLifetime applicationLifetime,
        TerminalSession terminal,
        TimeProvider timeProvider,
        ILogger<TermdeHostLifetime> logger)
        : this(applicationLifetime, terminal, timeProvider, logger, Environment.Exit)
    {
    }

    /**
    * <summary>
    * Creates the lifetime with a replaceable way to end the process, for tests.
    * </summary>
    * <param name="applicationLifetime">Asks the application to stop.</param>
    * <param name="terminal">The terminal to give back.</param>
    * <param name="timeProvider">Runs the grace period timer.</param>
    * <param name="logger">The log.</param>
    * <param name="exitProcess">Ends the process with an exit code.</param>
    */
    internal TermdeHostLifetime(
        IHostApplicationLifetime applicationLifetime,
        TerminalSession terminal,
        TimeProvider timeProvider,
        ILogger<TermdeHostLifetime> logger,
        Action<int> exitProcess)
    {
        _applicationLifetime = applicationLifetime;
        _terminal = terminal;
        _timeProvider = timeProvider;
        _logger = logger;
        _exitProcess = exitProcess;
    }

    /**
    * <summary>
    * The first termination signal received, or null when none arrived.
    * </summary>
    */
    public TerminationSignal? ReceivedSignal
    {
        get
        {
            int signal = Volatile.Read(ref _receivedSignal);
            return signal == 0 ? null : (TerminationSignal)signal;
        }
    }

    /**
    * <summary>
    * Called by the host as it starts: registers the signal handlers (before the terminal
    * enters raw mode, see findings/0006) and the last-chance handler for unhandled exceptions.
    * </summary>
    * <param name="cancellationToken">Unused: registering cannot block.</param>
    * <returns>A completed task.</returns>
    */
    public Task WaitForStartAsync(CancellationToken cancellationToken)
    {
        foreach ((PosixSignal posix, TerminationSignal signal) in HandledSignals)
        {
            _registrations.Add(PosixSignalRegistration.Create(posix, context =>
            {
                // Without this, .NET ends the process at once and nothing restores the terminal
                context.Cancel = true;
                OnTerminationSignal(signal);
            }));
        }

        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        return Task.CompletedTask;
    }

    /**
    * <summary>
    * Called by the host as it stops. The handlers stay registered until the lifetime is
    * disposed, so a signal during shutdown still restores the terminal.
    * </summary>
    * <param name="cancellationToken">Unused.</param>
    * <returns>A completed task.</returns>
    */
    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    /**
    * <summary>
    * Handles a termination signal: the first one starts a graceful stop with a grace period;
    * any later one restores the terminal and exits at once (pressing Ctrl+C twice in a
    * debugger or sending kill twice means "now").
    * </summary>
    * <param name="signal">The signal.</param>
    */
    internal void OnTerminationSignal(TerminationSignal signal)
    {
        if (Interlocked.Increment(ref _signalCount) > 1)
        {
            ExitNow(signal, "a second termination signal arrived");
            return;
        }

        Volatile.Write(ref _receivedSignal, (int)signal);
        LogStopRequested(signal);
        _graceTimer = _timeProvider.CreateTimer(
            _ => ExitNow(signal, "termde did not stop within the grace period"),
            null,
            GracePeriod,
            Timeout.InfiniteTimeSpan);
        _applicationLifetime.StopApplication();
    }

    /**
    * <summary>
    * Removes the signal handlers and stops the grace period timer.
    * </summary>
    */
    public void Dispose()
    {
        AppDomain.CurrentDomain.UnhandledException -= OnUnhandledException;
        _graceTimer?.Dispose();
        foreach (PosixSignalRegistration registration in _registrations)
        {
            registration.Dispose();
        }

        _registrations.Clear();
    }

    /**
    * <summary>
    * Restores the terminal and ends the process without waiting for the normal shutdown.
    * </summary>
    * <param name="signal">The signal that started the shutdown.</param>
    * <param name="why">Why the normal shutdown is skipped, for the log.</param>
    */
    private void ExitNow(TerminationSignal signal, string why)
    {
        LogExitingNow(signal, why);
        _terminal.Restore();
        _exitProcess(ExitCodes.ForSignal(signal));
    }

    /**
    * <summary>
    * Last chance after an exception nobody caught, on any thread: the runtime ends the
    * process when this returns, so log it and give the terminal back first. The runtime
    * then prints the exception to the restored terminal.
    * </summary>
    * <param name="sender">Unused.</param>
    * <param name="args">The exception.</param>
    */
    private void OnUnhandledException(object sender, UnhandledExceptionEventArgs args)
    {
        LogUnhandledException(args.ExceptionObject as Exception);
        _terminal.Restore();
    }

    /**
    * <summary>Logs that a termination signal started a graceful stop.</summary>
    * <param name="signal">The signal.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "Received {Signal}: stopping")]
    private partial void LogStopRequested(TerminationSignal signal);

    /**
    * <summary>Logs that the process exits without the normal shutdown.</summary>
    * <param name="signal">The signal that started the shutdown.</param>
    * <param name="why">Why.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "Exiting now after {Signal}: {Why}")]
    private partial void LogExitingNow(TerminationSignal signal, string why);

    /**
    * <summary>Logs an exception nobody caught.</summary>
    * <param name="exception">The exception, when it is one.</param>
    */
    [LoggerMessage(Level = LogLevel.Critical, Message = "Unhandled exception: the process is ending")]
    private partial void LogUnhandledException(Exception? exception);
}

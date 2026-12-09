/**
* TermdeHostLifetimeTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for TermdeHostLifetime: a termination signal starts a graceful stop, the
* grace period and a second signal force an exit with the terminal restored, and a real
* signal sent to the process is handled instead of ending it.
*/

using System.Diagnostics;
using System.Globalization;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Termde.App.Hosting;
using Termde.Tui.Terminal;

namespace Termde.App.Tests;

/**
* <summary>
* Tests for <see cref="TermdeHostLifetime"/>. Time is simulated, and the exit is recorded
* instead of ending the test process.
* </summary>
*/
public sealed class TermdeHostLifetimeTests : IDisposable
{
    /** <summary>Controls the grace period timer.</summary> */
    private readonly FakeTimeProvider _time = new();

    /** <summary>Records whether the application was asked to stop.</summary> */
    private readonly FakeApplicationLifetime _application = new();

    /** <summary>The terminal under the session.</summary> */
    private readonly RecordingTerminalDevice _device = new();

    /** <summary>The terminal session the lifetime restores; entered before each test.</summary> */
    private readonly TerminalSession _session;

    /** <summary>The exit codes the lifetime asked for.</summary> */
    private readonly List<int> _exitCodes = [];

    /** <summary>The lifetime under test.</summary> */
    private readonly TermdeHostLifetime _lifetime;

    /**
    * <summary>
    * Creates the lifetime with an active terminal session.
    * </summary>
    */
    public TermdeHostLifetimeTests()
    {
        _session = new TerminalSession(_device, NullLogger<TerminalSession>.Instance);
        _session.Enter();
        _lifetime = new TermdeHostLifetime(_application, _session, _time, NullLogger<TermdeHostLifetime>.Instance, _exitCodes.Add);
    }

    /**
    * <summary>
    * Disposes the lifetime, the session, and the fake application lifetime.
    * </summary>
    */
    public void Dispose()
    {
        _lifetime.Dispose();
        _session.Dispose();
        _application.Dispose();
    }

    /**
    * <summary>
    * Without a signal, nothing is recorded.
    * </summary>
    */
    [Fact]
    public void NoSignalMeansNoReceivedSignal()
    {
        Assert.Null(_lifetime.ReceivedSignal);
        Assert.False(_application.StopRequested);
    }

    /**
    * <summary>
    * The first signal asks the application to stop and records the signal, but leaves the
    * terminal to the normal shutdown path.
    * </summary>
    */
    [Fact]
    public void FirstSignalRequestsAGracefulStop()
    {
        _lifetime.OnTerminationSignal(TerminationSignal.Terminate);

        Assert.True(_application.StopRequested);
        Assert.Equal(TerminationSignal.Terminate, _lifetime.ReceivedSignal);
        Assert.True(_session.IsActive);
        Assert.Empty(_exitCodes);
    }

    /**
    * <summary>
    * If termde has not exited when the grace period ends, the terminal is restored directly
    * and the process exits with 128 plus the signal number.
    * </summary>
    */
    [Fact]
    public void GracePeriodEndForcesTheExit()
    {
        _lifetime.OnTerminationSignal(TerminationSignal.Terminate);

        _time.Advance(TermdeHostLifetime.GracePeriod - TimeSpan.FromMilliseconds(1));
        Assert.Empty(_exitCodes);
        Assert.True(_session.IsActive);

        _time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal([143], _exitCodes);
        Assert.False(_session.IsActive);
        Assert.False(_device.RawMode);
        Assert.EndsWith(TerminalSequences.Leave, _device.Output, StringComparison.Ordinal);
    }

    /**
    * <summary>
    * A second signal exits at once with that signal's code, without waiting for the grace
    * period; the first signal stays the recorded one.
    * </summary>
    */
    [Fact]
    public void SecondSignalExitsAtOnce()
    {
        _lifetime.OnTerminationSignal(TerminationSignal.Hangup);
        _lifetime.OnTerminationSignal(TerminationSignal.Interrupt);

        Assert.Equal([130], _exitCodes);
        Assert.False(_device.RawMode);
        Assert.Equal(TerminationSignal.Hangup, _lifetime.ReceivedSignal);
    }

    /**
    * <summary>
    * Once termde has shut down normally (the lifetime is disposed), the grace period timer
    * no longer fires.
    * </summary>
    */
    [Fact]
    public void DisposeStopsTheGracePeriodTimer()
    {
        _lifetime.OnTerminationSignal(TerminationSignal.Terminate);

        _lifetime.Dispose();
        _time.Advance(TermdeHostLifetime.GracePeriod * 2);

        Assert.Empty(_exitCodes);
    }

    /**
    * <summary>
    * A real SIGHUP sent to this process is caught by the registered handler, which cancels
    * .NET's default handling (that would end the test run) and requests a graceful stop.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task RealSignalIsHandledInsteadOfEndingTheProcess()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Sending a POSIX signal to the test process needs Linux or macOS.");
        CancellationToken cancellation = TestContext.Current.CancellationToken;
        TaskCompletionSource stopRequested = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using CancellationTokenRegistration registration = _application.ApplicationStopping.Register(() => stopRequested.TrySetResult());

        await _lifetime.WaitForStartAsync(cancellation);
        using (Process kill = Process.Start("kill", ["-HUP", Environment.ProcessId.ToString(CultureInfo.InvariantCulture)]))
        {
            await kill.WaitForExitAsync(cancellation);
        }

        await stopRequested.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellation);
        Assert.Equal(TerminationSignal.Hangup, _lifetime.ReceivedSignal);
        Assert.Empty(_exitCodes);
    }

    /**
    * <summary>
    * Exit codes after a signal are 128 plus the signal number, as shells report them.
    * </summary>
    * <param name="signalNumber">The signal number (TerminationSignal is internal, so it cannot be a parameter here).</param>
    * <param name="expected">The exit code.</param>
    */
    [Theory]
    [InlineData((int)TerminationSignal.Hangup, 129)]
    [InlineData((int)TerminationSignal.Interrupt, 130)]
    [InlineData((int)TerminationSignal.Quit, 131)]
    [InlineData((int)TerminationSignal.Terminate, 143)]
    public void ExitCodeForSignalIs128PlusTheSignalNumber(int signalNumber, int expected)
    {
        Assert.Equal(expected, ExitCodes.ForSignal((TerminationSignal)signalNumber));
    }

    /**
    * <summary>
    * An <see cref="IHostApplicationLifetime"/> that only records the stop request.
    * </summary>
    */
    private sealed class FakeApplicationLifetime : IHostApplicationLifetime, IDisposable
    {
        /** <summary>Canceled by <see cref="StopApplication"/>.</summary> */
        private readonly CancellationTokenSource _stopping = new();

        /** <inheritdoc/> */
        public CancellationToken ApplicationStarted => CancellationToken.None;

        /** <inheritdoc/> */
        public CancellationToken ApplicationStopping => _stopping.Token;

        /** <inheritdoc/> */
        public CancellationToken ApplicationStopped => CancellationToken.None;

        /** <summary>True once <see cref="StopApplication"/> was called.</summary> */
        public bool StopRequested => _stopping.IsCancellationRequested;

        /** <inheritdoc/> */
        public void StopApplication()
        {
            _stopping.Cancel();
        }

        /** <summary>Releases the token source.</summary> */
        public void Dispose()
        {
            _stopping.Dispose();
        }
    }
}

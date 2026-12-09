/**
* TerminalSessionTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for TerminalSession: taking over the terminal, writing to it, and giving it
* back exactly once whichever way the session ends.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Termde.Tui.Terminal;

namespace Termde.Tui.Tests;

/**
* <summary>
* Tests for <see cref="TerminalSession"/>.
* </summary>
*/
public sealed class TerminalSessionTests : IDisposable
{
    /** <summary>The fake terminal under the session.</summary> */
    private readonly FakeTerminalDevice _device = new();

    /** <summary>The session under test.</summary> */
    private readonly TerminalSession _session;

    /**
    * <summary>
    * Creates a session over a fake terminal.
    * </summary>
    */
    public TerminalSessionTests()
    {
        _session = new TerminalSession(_device, NullLogger<TerminalSession>.Instance);
    }

    /**
    * <summary>
    * Disposes the session.
    * </summary>
    */
    public void Dispose()
    {
        _session.Dispose();
    }

    /**
    * <summary>
    * Entering turns raw mode on, then switches to the alternate screen and hides the cursor.
    * </summary>
    */
    [Fact]
    public void EnterTurnsOnRawModeAndTheAlternateScreen()
    {
        _session.Enter();

        Assert.True(_session.IsActive);
        Assert.True(_device.RawMode);
        Assert.Equal(TerminalSequences.Enter, _device.Output);
        Assert.Equal(["raw", "write"], _device.Calls);
    }

    /**
    * <summary>
    * A session can only be entered once.
    * </summary>
    */
    [Fact]
    public void EnterTwiceThrows()
    {
        _session.Enter();

        Assert.Throws<InvalidOperationException>(_session.Enter);
    }

    /**
    * <summary>
    * Restoring writes the leave sequence (attributes reset, cursor shown, alternate screen
    * left) before the original terminal settings come back.
    * </summary>
    */
    [Fact]
    public void RestoreLeavesTheScreenThenRestoresTheSettings()
    {
        _session.Enter();

        _session.Restore();

        Assert.False(_session.IsActive);
        Assert.False(_device.RawMode);
        Assert.Equal(TerminalSequences.Enter + TerminalSequences.Leave, _device.Output);
        Assert.Equal(["raw", "write", "write", "restore"], _device.Calls);
    }

    /**
    * <summary>
    * Only the first restore does anything; disposing afterwards changes nothing.
    * </summary>
    */
    [Fact]
    public void RestoreRunsOnlyOnce()
    {
        _session.Enter();

        _session.Restore();
        _session.Restore();
        _session.Dispose();

        Assert.Equal(1, _device.RestoreCount);
        Assert.Equal(TerminalSequences.Enter + TerminalSequences.Leave, _device.Output);
    }

    /**
    * <summary>
    * Restores from several threads at once (the main thread, a signal handler, the grace
    * period timer) restore the terminal exactly once.
    * </summary>
    */
    [Fact]
    public void ConcurrentRestoresRestoreOnce()
    {
        _session.Enter();

        Parallel.For(0, 16, _ => _session.Restore());

        Assert.Equal(1, _device.RestoreCount);
        Assert.Equal(1, _device.Calls.Count(call => call == "restore"));
    }

    /**
    * <summary>
    * Restoring a session that never took over the terminal touches nothing.
    * </summary>
    */
    [Fact]
    public void RestoreBeforeEnterDoesNothing()
    {
        _session.Restore();

        Assert.Empty(_device.Calls);
    }

    /**
    * <summary>
    * Writes are dropped before the session starts and after it ends, so a late frame never
    * lands on the shell's screen.
    * </summary>
    */
    [Fact]
    public void WritesOutsideTheSessionAreDropped()
    {
        _session.Write("before");
        _session.Enter();
        _session.Write("during");
        _session.Restore();
        _session.Write("after");

        Assert.Equal(TerminalSequences.Enter + "during" + TerminalSequences.Leave, _device.Output);
    }

    /**
    * <summary>
    * When the terminal is gone (writes fail), restoring does not throw and still gives back
    * the terminal settings.
    * </summary>
    */
    [Fact]
    public void RestoreSurvivesAFailedWrite()
    {
        _session.Enter();
        _device.FailWrites = true;

        _session.Restore();

        Assert.False(_device.RawMode);
        Assert.False(_session.IsActive);
    }

    /**
    * <summary>
    * When raw mode cannot be entered, the session stays inactive and writes nothing, so
    * there is nothing to restore.
    * </summary>
    */
    [Fact]
    public void FailedEnterLeavesTheSessionInactive()
    {
        _device.FailRawMode = true;

        Assert.Throws<InvalidOperationException>(_session.Enter);
        _session.Restore();

        Assert.False(_session.IsActive);
        Assert.Empty(_device.Calls);
    }

    /**
    * <summary>
    * Resuming writes the enter sequence again, in case the alternate screen was left while
    * termde was stopped.
    * </summary>
    */
    [Fact]
    public void ResumeWritesTheEnterSequenceAgain()
    {
        _session.Enter();

        _session.Resume();

        Assert.Equal(TerminalSequences.Enter + TerminalSequences.Enter, _device.Output);
    }

    /**
    * <summary>
    * Mouse reports and the keyboard protocol are written only when they change, turned back
    * on after a resume, and turned off by the restore: the protocol is popped first, while
    * the alternate screen whose stack it was pushed on is still showing.
    * </summary>
    */
    [Fact]
    public void MouseReportsAndTheKeyboardProtocolFollowTheSession()
    {
        _session.SetMouseReporting(true);
        _session.SetKeyboardProtocol(true);
        Assert.Equal(string.Empty, _device.Output);

        _session.Enter();
        _session.SetMouseReporting(true);
        _session.SetMouseReporting(true);
        _session.SetKeyboardProtocol(true);
        Assert.True(_session.IsMouseReporting);
        Assert.True(_session.IsKeyboardProtocolOn);
        _session.Resume();
        _session.Restore();

        Assert.Equal(
            TerminalSequences.Enter
            + TerminalSequences.EnableMouse
            + TerminalSequences.PushKeyboardProtocol
            + TerminalSequences.Enter + TerminalSequences.EnableMouse + TerminalSequences.SetKeyboardProtocol
            + TerminalSequences.PopKeyboardProtocol + TerminalSequences.Leave,
            _device.Output);
    }

    /**
    * <summary>
    * Turning the keyboard protocol and mouse reports off writes their off sequences, and a
    * restore then pops nothing; the leave sequence turns mouse reports off in any case.
    * </summary>
    */
    [Fact]
    public void TurningThemOffAgainLeavesNothingToUndo()
    {
        _session.Enter();
        _session.SetMouseReporting(true);
        _session.SetKeyboardProtocol(true);
        _session.SetKeyboardProtocol(false);
        _session.SetMouseReporting(false);
        _session.Restore();

        Assert.Equal(
            TerminalSequences.Enter
            + TerminalSequences.EnableMouse + TerminalSequences.PushKeyboardProtocol
            + TerminalSequences.PopKeyboardProtocol + TerminalSequences.DisableMouse
            + TerminalSequences.Leave,
            _device.Output);
        Assert.StartsWith(TerminalSequences.DisableMouse, TerminalSequences.Leave, StringComparison.Ordinal);
    }
}

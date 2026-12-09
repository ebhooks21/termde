/**
* TerminalSession.cs
* Author: Eric Hooks, 2026
* Purpose: Takes over the terminal for the length of a termde session (raw mode, alternate
* screen, hidden cursor, input reports, and optionally mouse reports and the kitty keyboard
* protocol) and gives it back exactly once, whichever way the session ends: normal exit, an
* exception, or a termination signal.
*/

using System.Text;
using Microsoft.Extensions.Logging;

namespace Termde.Tui.Terminal;

/**
* <summary>
* The full-screen lifecycle of the terminal. Every byte termde draws goes through
* <see cref="Write(ReadOnlySpan{byte})"/>, so nothing is written after the terminal has been
* given back. <see cref="Restore"/> may be called from any thread and any number of times:
* the first call after <see cref="Enter"/> restores the terminal and the rest do nothing.
* </summary>
*/
public sealed partial class TerminalSession : IDisposable
{
    /**
    * <summary>
    * How long <see cref="Restore"/> waits for a frame that is being written to finish. If the
    * writer is stuck (for example on another thread that hangs), the restore sequence is
    * written anyway, because giving the terminal back matters more than a clean frame.
    * </summary>
    */
    public static readonly TimeSpan RestoreWaitTimeout = TimeSpan.FromMilliseconds(500);

    /** <summary>State: <see cref="Enter"/> has not been called.</summary> */
    private const int NotEntered = 0;

    /** <summary>State: the session owns the terminal.</summary> */
    private const int Active = 1;

    /** <summary>State: the terminal has been given back.</summary> */
    private const int Restored = 2;

    /** <summary>The operating system terminal.</summary> */
    private readonly ITerminalDevice _device;

    /** <summary>Writes diagnostics to the log file.</summary> */
    private readonly ILogger<TerminalSession> _logger;

    /** <summary>Keeps writes whole: a frame and the restore sequence never interleave.</summary> */
    private readonly Lock _writeLock = new();

    /** <summary>One of <see cref="NotEntered"/>, <see cref="Active"/>, or <see cref="Restored"/>.</summary> */
    private int _state = NotEntered;

    /** <summary>True while mouse reports are on; changed under the write lock.</summary> */
    private volatile bool _mouseReporting;

    /** <summary>True while the kitty keyboard protocol entry is pushed; changed under the write lock.</summary> */
    private volatile bool _keyboardProtocol;

    /**
    * <summary>
    * Creates the session. The terminal is not touched until <see cref="Enter"/>.
    * </summary>
    * <param name="device">The operating system terminal.</param>
    * <param name="logger">The log.</param>
    */
    public TerminalSession(ITerminalDevice device, ILogger<TerminalSession> logger)
    {
        _device = device;
        _logger = logger;
    }

    /**
    * <summary>
    * True between <see cref="Enter"/> and <see cref="Restore"/>.
    * </summary>
    */
    public bool IsActive => Volatile.Read(ref _state) == Active;

    /**
    * <summary>
    * Takes over the terminal: raw mode, the alternate screen, and a hidden cursor.
    * </summary>
    * <exception cref="InvalidOperationException">The session was entered before, or standard input is not a terminal.</exception>
    */
    public void Enter()
    {
        if (Interlocked.CompareExchange(ref _state, Active, NotEntered) != NotEntered)
        {
            throw new InvalidOperationException("A terminal session can only be entered once.");
        }

        try
        {
            _device.EnterRawMode();
        }
        catch
        {
            // Nothing was changed, so there is nothing for Restore to undo
            Volatile.Write(ref _state, NotEntered);
            throw;
        }

        Write(TerminalSequences.Enter);
        LogEntered();
    }

    /**
    * <summary>
    * Takes the screen back after the process was suspended and resumed. Raw mode is already
    * on again (the device re-applies it); this writes the enter sequence again in case the
    * alternate screen was left while termde was stopped. The caller then redraws everything.
    * </summary>
    */
    public void Resume()
    {
        string modes = (_mouseReporting ? TerminalSequences.EnableMouse : string.Empty)
            + (_keyboardProtocol ? TerminalSequences.SetKeyboardProtocol : string.Empty);
        Write(TerminalSequences.Enter + modes);
        LogResumed();
    }

    /** <summary>True while mouse reports are on.</summary> */
    public bool IsMouseReporting => _mouseReporting;

    /** <summary>True while the kitty keyboard protocol is on.</summary> */
    public bool IsKeyboardProtocolOn => _keyboardProtocol;

    /**
    * <summary>
    * Turns mouse reports on or off. While they are on, the terminal sends clicks, drags,
    * and the wheel to termde instead of selecting text (most terminals still select with
    * Shift held). Ignored unless the session is active.
    * </summary>
    * <param name="on">True to turn them on.</param>
    */
    public void SetMouseReporting(bool on)
    {
        lock (_writeLock)
        {
            if (IsActive && on != _mouseReporting)
            {
                _device.Write(Encoding.UTF8.GetBytes(on ? TerminalSequences.EnableMouse : TerminalSequences.DisableMouse));
                _mouseReporting = on;
            }
        }
    }

    /**
    * <summary>
    * Turns the kitty keyboard protocol on (pushing its flags on the terminal's stack) or off
    * (popping them). Call it only for a terminal that answered the protocol query. Ignored
    * unless the session is active; <see cref="Restore"/> pops the flags if they are on.
    * </summary>
    * <param name="on">True to turn it on.</param>
    */
    public void SetKeyboardProtocol(bool on)
    {
        lock (_writeLock)
        {
            if (IsActive && on != _keyboardProtocol)
            {
                _device.Write(Encoding.UTF8.GetBytes(on ? TerminalSequences.PushKeyboardProtocol : TerminalSequences.PopKeyboardProtocol));
                _keyboardProtocol = on;
            }
        }
    }

    /**
    * <summary>
    * Writes text to the terminal, encoded as UTF-8. Ignored unless the session is active.
    * </summary>
    * <param name="text">Text and escape sequences.</param>
    */
    public void Write(string text)
    {
        Write(Encoding.UTF8.GetBytes(text));
    }

    /**
    * <summary>
    * Writes bytes to the terminal. Ignored unless the session is active, so a frame drawn
    * late never lands on the shell's screen.
    * </summary>
    * <param name="bytes">Encoded text and escape sequences.</param>
    * <exception cref="IOException">The terminal is gone.</exception>
    */
    public void Write(ReadOnlySpan<byte> bytes)
    {
        lock (_writeLock)
        {
            if (IsActive)
            {
                _device.Write(bytes);
            }
        }
    }

    /**
    * <summary>
    * Gives the terminal back: the keyboard protocol popped (on the alternate screen, whose
    * stack it was pushed on), mouse and input reports off, default attributes, the cursor
    * shown, the shell's screen, and the original terminal settings. Only the first call after <see cref="Enter"/> does
    * anything. It never throws: when the terminal is already gone (after a hang-up), the
    * failure is logged and the terminal settings are restored anyway.
    * </summary>
    */
    public void Restore()
    {
        if (Interlocked.CompareExchange(ref _state, Restored, Active) != Active)
        {
            return;
        }

        // Wait for a frame in progress, but not forever: see RestoreWaitTimeout
        bool locked = _writeLock.TryEnter(RestoreWaitTimeout);
        try
        {
            string pop = _keyboardProtocol ? TerminalSequences.PopKeyboardProtocol : string.Empty;
            _device.Write(Encoding.UTF8.GetBytes(pop + TerminalSequences.Leave));
        }
        catch (IOException exception)
        {
            LogRestoreWriteFailed(exception);
        }
        finally
        {
            if (locked)
            {
                _writeLock.Exit();
            }
        }

        _device.RestoreMode();
        LogRestored();
    }

    /**
    * <summary>
    * Restores the terminal if the session is still active.
    * </summary>
    */
    public void Dispose()
    {
        Restore();
    }

    /** <summary>Logs that the session took over the terminal.</summary> */
    [LoggerMessage(Level = LogLevel.Debug, Message = "Terminal session entered: raw mode, alternate screen")]
    private partial void LogEntered();

    /** <summary>Logs that the screen was taken back after a resume.</summary> */
    [LoggerMessage(Level = LogLevel.Information, Message = "Resumed after suspend: screen taken back")]
    private partial void LogResumed();

    /** <summary>Logs that the terminal was given back.</summary> */
    [LoggerMessage(Level = LogLevel.Debug, Message = "Terminal restored")]
    private partial void LogRestored();

    /**
    * <summary>Logs that the restore sequence could not be written.</summary>
    * <param name="exception">The write failure.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not write the restore sequence; the terminal is probably gone")]
    private partial void LogRestoreWriteFailed(Exception exception);
}

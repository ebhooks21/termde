/**
* UnixTerminalDevice.cs
* Author: Eric Hooks, 2026
* Purpose: The terminal device on Linux and macOS: termios raw mode that survives a suspend
* and resume, a background thread that reads raw input bytes, direct writes to standard
* output, and the SIGWINCH and SIGCONT signals.
*/

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;

namespace Termde.Tui.Terminal.Unix;

/**
* <summary>
* <see cref="ITerminalDevice"/> for Linux and macOS. Input and output bypass .NET's Console
* (see <see cref="LibC"/>); the window size is read through Console, which is safe because
* it does not change the terminal settings.
* </summary>
*/
[UnsupportedOSPlatform("windows")]
public sealed partial class UnixTerminalDevice : ITerminalDevice, IDisposable
{
    /**
    * <summary>
    * How often the input thread wakes up to check whether it should stop, in milliseconds.
    * Waking ten times a second costs nothing measurable and keeps <see cref="StopListening"/> simple.
    * </summary>
    */
    private const int InputPollTimeoutMilliseconds = 100;

    /** <summary>How many bytes one read takes at most. A large paste arrives in several reads.</summary> */
    private const int InputBufferSize = 4096;

    /** <summary>Writes diagnostics to the log file.</summary> */
    private readonly ILogger<UnixTerminalDevice> _logger;

    /** <summary>Guards the raw mode fields: they are used by the main thread and the signal handling thread.</summary> */
    private readonly Lock _modeLock = new();

    /** <summary>The terminal settings before raw mode, restored by <see cref="RestoreMode"/>.</summary> */
    private byte[]? _originalSettings;

    /** <summary>The raw mode settings, applied again after a resume.</summary> */
    private byte[]? _rawSettings;

    /** <summary>True between <see cref="EnterRawMode"/> and <see cref="RestoreMode"/>.</summary> */
    private bool _rawModeActive;

    /** <summary>Receives the events while the device is started.</summary> */
    private volatile ITerminalDeviceListener? _listener;

    /** <summary>The SIGCONT handler (resume after suspend).</summary> */
    private PosixSignalRegistration? _resumeRegistration;

    /** <summary>The SIGWINCH handler (window resized).</summary> */
    private PosixSignalRegistration? _resizeRegistration;

    /** <summary>The thread that reads input.</summary> */
    private Thread? _inputThread;

    /** <summary>Tells the input thread to finish.</summary> */
    private volatile bool _stopRequested;

    /**
    * <summary>
    * Creates the device. The terminal is not touched until <see cref="StartListening"/> and
    * <see cref="EnterRawMode"/>.
    * </summary>
    * <param name="logger">The log.</param>
    */
    public UnixTerminalDevice(ILogger<UnixTerminalDevice> logger)
    {
        _logger = logger;
    }

    /** <inheritdoc/> */
    public TerminalSize Size => new(Console.WindowWidth, Console.WindowHeight);

    /** <inheritdoc/> */
    public void StartListening(ITerminalDeviceListener listener)
    {
        ArgumentNullException.ThrowIfNull(listener);
        if (_listener != null)
        {
            throw new InvalidOperationException("The terminal device is already started.");
        }

        _listener = listener;
        _stopRequested = false;

        // Registered before raw mode is entered, so .NET's console layer saves the original
        // terminal settings, not the raw ones (findings/0006)
        _resumeRegistration = PosixSignalRegistration.Create(PosixSignal.SIGCONT, OnResumeSignal);

        // The default handling is left on: it refreshes the window size .NET caches, so
        // Size is already current when the listener asks for it
        _resizeRegistration = PosixSignalRegistration.Create(PosixSignal.SIGWINCH, _ => _listener?.OnResized());

        _inputThread = new Thread(ReadInput) { IsBackground = true, Name = "Terminal input" };
        _inputThread.Start();
    }

    /** <inheritdoc/> */
    public void StopListening()
    {
        if (_listener == null)
        {
            return;
        }

        _listener = null;
        _resumeRegistration?.Dispose();
        _resizeRegistration?.Dispose();
        _resumeRegistration = null;
        _resizeRegistration = null;

        // The input thread notices within one poll timeout
        _stopRequested = true;
        if (_inputThread != null && _inputThread != Thread.CurrentThread)
        {
            _ = _inputThread.Join(TimeSpan.FromSeconds(1));
        }

        _inputThread = null;
    }

    /** <inheritdoc/> */
    public void EnterRawMode()
    {
        lock (_modeLock)
        {
            if (_rawModeActive)
            {
                return;
            }

            byte[] original = new byte[LibC.TermiosBufferSize];
            if (LibC.GetAttributes(LibC.StdinFd, original) != 0)
            {
                throw new InvalidOperationException($"Standard input is not a terminal (errno {Marshal.GetLastPInvokeError()}).");
            }

            byte[] raw = (byte[])original.Clone();
            LibC.MakeRaw(raw);
            if (LibC.SetAttributes(LibC.StdinFd, LibC.TcsaNow, raw) != 0)
            {
                throw new InvalidOperationException($"The terminal could not be switched to raw mode (errno {Marshal.GetLastPInvokeError()}).");
            }

            _originalSettings = original;
            _rawSettings = raw;
            _rawModeActive = true;
        }

        LogRawModeEntered();
    }

    /** <inheritdoc/> */
    public void RestoreMode()
    {
        lock (_modeLock)
        {
            if (!_rawModeActive)
            {
                return;
            }

            _rawModeActive = false;
            if (LibC.SetAttributes(LibC.StdinFd, LibC.TcsaNow, _originalSettings!) != 0)
            {
                LogRestoreModeFailed(Marshal.GetLastPInvokeError());
                return;
            }
        }

        LogRawModeLeft();
    }

    /** <inheritdoc/> */
    public unsafe void Write(ReadOnlySpan<byte> bytes)
    {
        fixed (byte* start = bytes)
        {
            // Loop because a terminal may accept only part of the bytes in one call
            int offset = 0;
            while (offset < bytes.Length)
            {
                nint written = LibC.Write(LibC.StdoutFd, start + offset, (nuint)(bytes.Length - offset));
                if (written > 0)
                {
                    offset += (int)written;
                    continue;
                }

                int error = Marshal.GetLastPInvokeError();
                if (written < 0 && error == LibC.Eintr)
                {
                    continue;
                }

                throw new IOException($"Writing to the terminal failed (errno {error}).");
            }
        }
    }

    /**
    * <summary>
    * Stops the device and restores the terminal settings.
    * </summary>
    */
    public void Dispose()
    {
        StopListening();
        RestoreMode();
    }

    /**
    * <summary>
    * Called on the signal handling thread when the process continues after a suspend.
    * .NET's default handling, which runs after this handler unless it is canceled, applies
    * the terminal settings .NET saved at startup and so would turn raw mode off
    * (findings/0006). While raw mode is on, this applies it again and cancels the default.
    * </summary>
    * <param name="context">The signal context; setting Cancel skips .NET's default handling.</param>
    */
    private void OnResumeSignal(PosixSignalContext context)
    {
        lock (_modeLock)
        {
            if (!_rawModeActive)
            {
                return;
            }

            _ = LibC.SetAttributes(LibC.StdinFd, LibC.TcsaNow, _rawSettings!);
            context.Cancel = true;
        }

        LogRawModeReapplied();
        _listener?.OnResumed();
    }

    /**
    * <summary>
    * The input thread: waits for bytes on standard input and hands them to the listener
    * until <see cref="StopListening"/> is called or input ends.
    * </summary>
    */
    private void ReadInput()
    {
        byte[] buffer = new byte[InputBufferSize];
        LibC.PollFd[] fds = [new LibC.PollFd { Fd = LibC.StdinFd, Events = LibC.PollIn }];

        while (!_stopRequested)
        {
            fds[0].ReturnedEvents = 0;
            int ready = LibC.Poll(fds, 1, InputPollTimeoutMilliseconds);
            if (ready == 0)
            {
                continue;
            }

            if (ready < 0)
            {
                int pollError = Marshal.GetLastPInvokeError();
                if (pollError == LibC.Eintr)
                {
                    continue;
                }

                InputEnded(pollError);
                return;
            }

            nint count = LibC.Read(LibC.StdinFd, buffer, (nuint)buffer.Length);
            if (count > 0)
            {
                _listener?.OnInput(buffer.AsSpan(0, (int)count));
                continue;
            }

            int readError = count < 0 ? Marshal.GetLastPInvokeError() : 0;
            if (readError == LibC.Eintr)
            {
                continue;
            }

            // 0 bytes means end of input; an error such as EIO means the terminal hung up
            InputEnded(readError);
            return;
        }
    }

    /**
    * <summary>
    * Reports the end of input, unless the device is stopping anyway.
    * </summary>
    * <param name="error">The errno of the failed call, or 0 at end of input.</param>
    */
    private void InputEnded(int error)
    {
        if (_stopRequested)
        {
            return;
        }

        LogInputEnded(error);
        _listener?.OnInputClosed();
    }

    /** <summary>Logs that raw mode is on.</summary> */
    [LoggerMessage(Level = LogLevel.Debug, Message = "Raw mode entered")]
    private partial void LogRawModeEntered();

    /** <summary>Logs that the original terminal settings are back.</summary> */
    [LoggerMessage(Level = LogLevel.Debug, Message = "Raw mode left: original terminal settings restored")]
    private partial void LogRawModeLeft();

    /**
    * <summary>Logs that the original terminal settings could not be restored.</summary>
    * <param name="errno">The error number.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not restore the original terminal settings (errno {Errno})")]
    private partial void LogRestoreModeFailed(int errno);

    /** <summary>Logs that raw mode was applied again after a resume.</summary> */
    [LoggerMessage(Level = LogLevel.Debug, Message = "SIGCONT: raw mode applied again, .NET's default handling canceled")]
    private partial void LogRawModeReapplied();

    /**
    * <summary>Logs that input ended.</summary>
    * <param name="errno">The error number, or 0 at end of input.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "Terminal input ended (errno {Errno}, 0 means end of input)")]
    private partial void LogInputEnded(int errno);
}

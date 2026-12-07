/**
* RawInputReader.cs
* Author: Eric Hooks, 2026
* Purpose: Reads raw terminal input on a background thread, parses it with VtInputParser,
* and hands the events to Spectre.Tui.App in place of its Console.ReadKey-based reader.
*/

using System.Collections.Concurrent;
using System.Text;
using Spectre.Tui.App;
using SpectreTuiSpike.Terminal;

namespace SpectreTuiSpike.Input;

/**
* <summary>
* Application message carrying one parsed input event and its raw bytes.
* </summary>
* <param name="Input">The parsed input.</param>
*/
internal sealed record InputMessage(ParsedInput Input) : ApplicationMessage;

/**
* <summary>
* An input reader for Spectre.Tui.App that reads the terminal's raw bytes itself, so it
* receives mouse reports, bracketed paste, focus changes, and keys that Console.ReadKey
* cannot report. It can also be used without Spectre.Tui.App through <see cref="TryRead"/>.
* </summary>
*/
internal sealed class RawInputReader : IInputReader
{
    /** <summary>Parsed events waiting to be handed out.</summary> */
    private readonly ConcurrentQueue<ParsedInput> _queue = new();

    /** <summary>Turns bytes into events; used only by the reading thread.</summary> */
    private readonly VtInputParser _parser = new();

    /** <summary>Stops the reading thread.</summary> */
    private readonly CancellationTokenSource _stop = new();

    /** <summary>How long to wait after an Escape before deciding it was the Escape key.</summary> */
    private readonly int _escapeTimeoutMilliseconds;

    /** <summary>The background reading thread.</summary> */
    private Thread? _thread;

    /**
    * <summary>
    * Creates the reader.
    * </summary>
    * <param name="escapeTimeoutMilliseconds">The Escape key timeout.</param>
    */
    public RawInputReader(int escapeTimeoutMilliseconds)
    {
        _escapeTimeoutMilliseconds = escapeTimeoutMilliseconds;
    }

    /**
    * <summary>
    * Raised on the reading thread whenever new events are queued.
    * </summary>
    */
    public event Action? InputAvailable;

    /**
    * <summary>
    * Called by Spectre.Tui.App when the application starts; starts reading.
    * </summary>
    * <param name="application">The application context (unused: no Ctrl+C handler is installed,
    * because raw mode delivers Ctrl+C as a key).</param>
    */
    public void Initialize(ApplicationContext application)
    {
        Start();
    }

    /**
    * <summary>
    * Starts the background reading thread, if it is not running yet.
    * </summary>
    */
    public void Start()
    {
        if (_thread != null)
        {
            return;
        }

        _thread = new Thread(ReadLoop) { IsBackground = true, Name = "Terminal input" };
        _thread.Start();
    }

    /**
    * <summary>
    * Called by Spectre.Tui.App's input pump: returns the next event, or null when none is waiting.
    * </summary>
    * <param name="cancellationToken">Cancellation from the application (unused; the call never blocks).</param>
    * <returns>The next message, or null.</returns>
    */
    public ValueTask<ApplicationMessage?> Read(CancellationToken cancellationToken)
    {
        ApplicationMessage? message = _queue.TryDequeue(out ParsedInput? input) ? new InputMessage(input) : null;
        return ValueTask.FromResult(message);
    }

    /**
    * <summary>
    * Takes the next event without Spectre.Tui.App.
    * </summary>
    * <param name="input">The event, when one is waiting.</param>
    * <returns>True when an event was taken.</returns>
    */
    public bool TryRead(out ParsedInput? input)
    {
        return _queue.TryDequeue(out input);
    }

    /**
    * <summary>
    * Stops the reading thread.
    * </summary>
    */
    public void Dispose()
    {
        _stop.Cancel();
        _thread?.Join(TimeSpan.FromSeconds(1));
        _stop.Dispose();
    }

    /**
    * <summary>
    * The reading thread: waits for bytes, parses them, and resolves a pending Escape when
    * nothing follows it within the timeout.
    * </summary>
    */
    private void ReadLoop()
    {
        byte[] buffer = new byte[4096];
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                // Wait briefly when an Escape is pending; otherwise wake up now and then to check for shutdown
                int timeout = _parser.HasPending ? _escapeTimeoutMilliseconds : 100;
                int count = WaitAndRead(buffer, timeout);
                if (count < 0)
                {
                    // Input closed
                    return;
                }

                IReadOnlyList<ParsedInput> events = count > 0
                    ? _parser.Feed(buffer.AsSpan(0, count))
                    : _parser.HasPending ? _parser.FlushPending() : [];

                foreach (ParsedInput input in events)
                {
                    _queue.Enqueue(input);
                }

                if (events.Count > 0)
                {
                    InputAvailable?.Invoke();
                }
            }
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            // A failing reader must not take down the process with the terminal still in raw mode
            _queue.Enqueue(new ParsedInput(new UnknownEvent($"Input reader stopped: {exception.Message}"), []));
        }
    }

    /**
    * <summary>
    * Waits up to the timeout for input and reads what is available.
    * </summary>
    * <param name="buffer">Receives the bytes.</param>
    * <param name="timeoutMilliseconds">How long to wait.</param>
    * <returns>The number of bytes read, 0 on timeout, or -1 when input is closed.</returns>
    */
    private static int WaitAndRead(byte[] buffer, int timeoutMilliseconds)
    {
        return OperatingSystem.IsWindows()
            ? WaitAndReadWindows(buffer, timeoutMilliseconds)
            : WaitAndReadUnix(buffer, timeoutMilliseconds);
    }

    /**
    * <summary>
    * Linux and macOS: polls standard input and reads its bytes directly, bypassing .NET's
    * Console so that .NET never reconfigures the terminal.
    * </summary>
    * <param name="buffer">Receives the bytes.</param>
    * <param name="timeoutMilliseconds">How long to wait.</param>
    * <returns>The number of bytes read, 0 on timeout, or -1 when input is closed.</returns>
    */
    private static int WaitAndReadUnix(byte[] buffer, int timeoutMilliseconds)
    {
        UnixNative.PollFd[] fds = [new UnixNative.PollFd { Fd = UnixNative.StdinFd, Events = UnixNative.PollIn }];
        int ready = UnixNative.Poll(fds, 1, timeoutMilliseconds);
        if (ready <= 0)
        {
            return 0;
        }

        nint read = UnixNative.Read(UnixNative.StdinFd, buffer, (nuint)buffer.Length);
        return read > 0 ? (int)read : -1;
    }

    /**
    * <summary>
    * Windows: waits for console input records and collects the characters of key-down
    * records. With VT input on, escape sequences arrive as runs of such characters.
    * </summary>
    * <param name="buffer">Receives the bytes, encoded as UTF-8.</param>
    * <param name="timeoutMilliseconds">How long to wait.</param>
    * <returns>The number of bytes read, or 0 on timeout.</returns>
    */
    private static int WaitAndReadWindows(byte[] buffer, int timeoutMilliseconds)
    {
        nint input = WindowsNative.GetStdHandle(WindowsNative.StdInputHandle);
        if (WindowsNative.WaitForSingleObject(input, (uint)timeoutMilliseconds) != WindowsNative.WaitObject0)
        {
            return 0;
        }

        WindowsNative.InputRecord[] records = new WindowsNative.InputRecord[256];
        if (!WindowsNative.ReadConsoleInput(input, records, (uint)records.Length, out uint count))
        {
            return 0;
        }

        StringBuilder text = new();
        for (int i = 0; i < count; i++)
        {
            WindowsNative.InputRecord record = records[i];
            if (record.EventType == WindowsNative.KeyEventType && record.KeyDown != 0 && record.UnicodeChar != 0)
            {
                text.Append((char)record.UnicodeChar);
            }
        }

        return Encoding.UTF8.GetBytes(text.ToString(), buffer);
    }
}

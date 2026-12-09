/**
* FakeTerminalDevice.cs
* Author: Eric Hooks, 2026
* Purpose: A terminal device for tests: it records what the frontend does to the terminal
* (raw mode, output, listening) and lets a test send events and make calls fail.
*/

using System.Text;
using Termde.Tui.Terminal;

namespace Termde.Tui.Tests;

/**
* <summary>
* An in-memory <see cref="ITerminalDevice"/>. Every call is recorded in order in
* <see cref="Calls"/>, and the output is kept as text so tests can look for escape sequences.
* Thread-safe, because the frontend runs on its own thread in the tests.
* </summary>
*/
internal sealed class FakeTerminalDevice : ITerminalDevice
{
    /** <summary>How long <see cref="WaitForOutput"/> waits before giving up.</summary> */
    private static readonly TimeSpan WaitTimeout = TimeSpan.FromSeconds(5);

    /**
    * <summary>
    * Guards every field and is pulsed when output arrives. A plain object, because
    * Monitor.Wait does not work with System.Threading.Lock.
    * </summary>
    */
    private readonly object _lock = new();

    /** <summary>Everything written, decoded as UTF-8.</summary> */
    private readonly StringBuilder _output = new();

    /** <summary>Backs <see cref="Calls"/>.</summary> */
    private readonly List<string> _calls = [];

    /** <summary>Backs <see cref="Size"/>.</summary> */
    private TerminalSize _size = new(80, 24);

    /** <summary>Backs <see cref="Listener"/>.</summary> */
    private ITerminalDeviceListener? _listener;

    /**
    * <summary>
    * The size reported to the frontend. Reading it throws <see cref="SizeFailure"/> when set.
    * </summary>
    */
    public TerminalSize Size
    {
        get
        {
            lock (_lock)
            {
                return SizeFailure is null ? _size : throw SizeFailure;
            }
        }

        set
        {
            lock (_lock)
            {
                _size = value;
            }
        }
    }

    /** <summary>When set, reading <see cref="Size"/> throws this exception.</summary> */
    public Exception? SizeFailure { get; set; }

    /** <summary>When true, <see cref="Write"/> throws an IOException, as after a hang-up.</summary> */
    public bool FailWrites { get; set; }

    /** <summary>When true, <see cref="EnterRawMode"/> throws, as when input is not a terminal.</summary> */
    public bool FailRawMode { get; set; }

    /** <summary>True between <see cref="EnterRawMode"/> and <see cref="RestoreMode"/>.</summary> */
    public bool RawMode { get; private set; }

    /** <summary>How many times raw mode was actually turned off.</summary> */
    public int RestoreCount { get; private set; }

    /** <summary>The listener while the device is listening, otherwise null.</summary> */
    public ITerminalDeviceListener? Listener
    {
        get
        {
            lock (_lock)
            {
                return _listener;
            }
        }
    }

    /** <summary>Everything written so far.</summary> */
    public string Output
    {
        get
        {
            lock (_lock)
            {
                return _output.ToString();
            }
        }
    }

    /**
    * <summary>
    * The calls made so far, in order: "listen", "raw", "write", "restore", and "stop".
    * </summary>
    */
    public IReadOnlyList<string> Calls
    {
        get
        {
            lock (_lock)
            {
                return [.. _calls];
            }
        }
    }

    /** <inheritdoc/> */
    public void StartListening(ITerminalDeviceListener listener)
    {
        lock (_lock)
        {
            _calls.Add("listen");
            _listener = listener;
        }
    }

    /** <inheritdoc/> */
    public void StopListening()
    {
        lock (_lock)
        {
            _calls.Add("stop");
            _listener = null;
        }
    }

    /** <inheritdoc/> */
    public void EnterRawMode()
    {
        lock (_lock)
        {
            if (FailRawMode)
            {
                throw new InvalidOperationException("Standard input is not a terminal (fake).");
            }

            _calls.Add("raw");
            RawMode = true;
        }
    }

    /** <inheritdoc/> */
    public void RestoreMode()
    {
        lock (_lock)
        {
            if (!RawMode)
            {
                return;
            }

            _calls.Add("restore");
            RawMode = false;
            RestoreCount++;
        }
    }

    /** <inheritdoc/> */
    public void Write(ReadOnlySpan<byte> bytes)
    {
        string text = Encoding.UTF8.GetString(bytes);
        lock (_lock)
        {
            if (FailWrites)
            {
                throw new IOException("Writing to the terminal failed (fake errno 5).");
            }

            _calls.Add("write");
            _output.Append(text);
            Monitor.PulseAll(_lock);
        }
    }

    /**
    * <summary>
    * What the output shows on a screen of the current size.
    * </summary>
    */
    public TerminalScreen Screen
    {
        get
        {
            lock (_lock)
            {
                return TerminalScreen.Of(_output.ToString(), _size.Width, _size.Height);
            }
        }
    }

    /**
    * <summary>
    * Waits until the screen, at the current size, satisfies a condition.
    * </summary>
    * <param name="condition">The condition.</param>
    * <returns>The screen that satisfied it, or the last one seen when none did within a few seconds.</returns>
    */
    public (bool Satisfied, TerminalScreen Screen) WaitForScreen(Func<TerminalScreen, bool> condition)
    {
        DateTime deadline = DateTime.UtcNow + WaitTimeout;
        lock (_lock)
        {
            while (true)
            {
                TerminalScreen screen = TerminalScreen.Of(_output.ToString(), _size.Width, _size.Height);
                if (condition(screen))
                {
                    return (true, screen);
                }

                TimeSpan left = deadline - DateTime.UtcNow;
                if (left <= TimeSpan.Zero || !Monitor.Wait(_lock, left))
                {
                    return (false, screen);
                }
            }
        }
    }

    /**
    * <summary>
    * Waits until the output, from a position on, contains the text.
    * </summary>
    * <param name="text">The text to wait for.</param>
    * <param name="from">Where in the output to start looking.</param>
    * <returns>True when the text appeared within a few seconds.</returns>
    */
    public bool WaitForOutput(string text, int from = 0)
    {
        DateTime deadline = DateTime.UtcNow + WaitTimeout;
        lock (_lock)
        {
            while (_output.ToString(from, _output.Length - from).IndexOf(text, StringComparison.Ordinal) < 0)
            {
                TimeSpan left = deadline - DateTime.UtcNow;
                if (left <= TimeSpan.Zero || !Monitor.Wait(_lock, left))
                {
                    return false;
                }
            }

            return true;
        }
    }
}

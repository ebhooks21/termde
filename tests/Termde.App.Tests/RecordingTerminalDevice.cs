/**
* RecordingTerminalDevice.cs
* Author: Eric Hooks, 2026
* Purpose: A minimal terminal device for the host tests: it records raw mode and output so
* the tests can tell whether the terminal was given back, without touching a real terminal.
*/

using System.Text;
using Termde.Tui.Terminal;

namespace Termde.App.Tests;

/**
* <summary>
* An in-memory <see cref="ITerminalDevice"/> that never reports events.
* </summary>
*/
internal sealed class RecordingTerminalDevice : ITerminalDevice
{
    /** <summary>Guards the recorded state; the lifetime tests restore from timer threads.</summary> */
    private readonly Lock _lock = new();

    /** <summary>Everything written, decoded as UTF-8.</summary> */
    private readonly StringBuilder _output = new();

    /** <summary>Backs <see cref="RawMode"/>.</summary> */
    private bool _rawMode;

    /** <inheritdoc/> */
    public TerminalSize Size => new(80, 24);

    /** <summary>True between <see cref="EnterRawMode"/> and <see cref="RestoreMode"/>.</summary> */
    public bool RawMode
    {
        get
        {
            lock (_lock)
            {
                return _rawMode;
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

    /** <inheritdoc/> */
    public void StartListening(ITerminalDeviceListener listener)
    {
    }

    /** <inheritdoc/> */
    public void StopListening()
    {
    }

    /** <inheritdoc/> */
    public void EnterRawMode()
    {
        lock (_lock)
        {
            _rawMode = true;
        }
    }

    /** <inheritdoc/> */
    public void RestoreMode()
    {
        lock (_lock)
        {
            _rawMode = false;
        }
    }

    /** <inheritdoc/> */
    public void Write(ReadOnlySpan<byte> bytes)
    {
        string text = Encoding.UTF8.GetString(bytes);
        lock (_lock)
        {
            _output.Append(text);
        }
    }
}

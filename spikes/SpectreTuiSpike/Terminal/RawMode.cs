/**
* RawMode.cs
* Author: Eric Hooks, 2026
* Purpose: Puts the terminal into raw mode so every key (including Ctrl+C, Ctrl+S, and
* Ctrl+Z) reaches the application as bytes, and restores the original settings afterwards.
*/

using System.Runtime.InteropServices;

namespace SpectreTuiSpike.Terminal;

/**
* <summary>
* Raw terminal mode for the lifetime of the object. On Linux and macOS this uses termios;
* on Windows it switches the console to VT input and output. Dispose restores the
* original settings.
* </summary>
*/
internal sealed class RawMode : IDisposable
{
    /** <summary>The termios settings captured before entering raw mode (Unix only).</summary> */
    private readonly byte[]? _originalTermios;

    /** <summary>The raw termios settings, kept so they can be applied again (Unix only).</summary> */
    private readonly byte[]? _rawTermios;

    /** <summary>The original console input mode (Windows only).</summary> */
    private readonly uint _originalInputMode;

    /** <summary>The original console output mode (Windows only).</summary> */
    private readonly uint _originalOutputMode;

    /** <summary>True once the original settings were restored.</summary> */
    private bool _restored;

    /**
    * <summary>
    * Enters raw mode.
    * </summary>
    * <exception cref="InvalidOperationException">Standard input is not a terminal.</exception>
    */
    public RawMode()
    {
        if (OperatingSystem.IsWindows())
        {
            (_originalInputMode, _originalOutputMode) = EnterWindows();
            return;
        }

        _originalTermios = new byte[UnixNative.TermiosBufferSize];
        if (UnixNative.GetAttributes(UnixNative.StdinFd, _originalTermios) != 0)
        {
            throw new InvalidOperationException($"Standard input is not a terminal (errno {Marshal.GetLastPInvokeError()}).");
        }

        _rawTermios = (byte[])_originalTermios.Clone();
        UnixNative.MakeRaw(_rawTermios);
        Reapply();
    }

    /**
    * <summary>
    * Applies the raw settings again, for example after the process was suspended and
    * resumed (SIGCONT), when something else may have changed them.
    * </summary>
    */
    public void Reapply()
    {
        if (_rawTermios != null && !_restored)
        {
            _ = UnixNative.SetAttributes(UnixNative.StdinFd, UnixNative.TcsaNow, _rawTermios);
        }
    }

    /**
    * <summary>
    * Checks whether the terminal is currently in the raw mode this object set, by comparing
    * the live settings with the raw ones. Always true on Windows.
    * </summary>
    * <returns>True when the live settings match raw mode.</returns>
    */
    public bool IsActive()
    {
        if (_rawTermios == null)
        {
            return true;
        }

        byte[] current = new byte[UnixNative.TermiosBufferSize];
        _ = UnixNative.GetAttributes(UnixNative.StdinFd, current);

        // Compare the flag words at the start of the structure (the first 16 bytes on Linux
        // and the first 32 on macOS hold the input, output, control, and local flags)
        int flagBytes = OperatingSystem.IsMacOS() ? 32 : 16;
        return current.AsSpan(0, flagBytes).SequenceEqual(_rawTermios.AsSpan(0, flagBytes));
    }

    /**
    * <summary>
    * Restores the settings captured when raw mode was entered.
    * </summary>
    */
    public void Dispose()
    {
        if (_restored)
        {
            return;
        }

        _restored = true;
        if (OperatingSystem.IsWindows())
        {
            _ = WindowsNative.SetConsoleMode(WindowsNative.GetStdHandle(WindowsNative.StdInputHandle), _originalInputMode);
            _ = WindowsNative.SetConsoleMode(WindowsNative.GetStdHandle(WindowsNative.StdOutputHandle), _originalOutputMode);
            return;
        }

        _ = UnixNative.SetAttributes(UnixNative.StdinFd, UnixNative.TcsaNow, _originalTermios!);
    }

    /**
    * <summary>
    * Switches the Windows console to VT input (keys and mouse arrive as escape sequences)
    * and VT output, with Ctrl+C, line input, echo, and quick edit turned off.
    * </summary>
    * <returns>The original input and output modes.</returns>
    */
    private static (uint Input, uint Output) EnterWindows()
    {
        nint input = WindowsNative.GetStdHandle(WindowsNative.StdInputHandle);
        nint output = WindowsNative.GetStdHandle(WindowsNative.StdOutputHandle);
        if (!WindowsNative.GetConsoleMode(input, out uint inputMode) || !WindowsNative.GetConsoleMode(output, out uint outputMode))
        {
            throw new InvalidOperationException("Standard input and output must be a console.");
        }

        uint rawInput = (inputMode
            & ~(WindowsNative.EnableProcessedInput | WindowsNative.EnableLineInput | WindowsNative.EnableEchoInput | WindowsNative.EnableQuickEditMode))
            | WindowsNative.EnableExtendedFlags | WindowsNative.EnableVirtualTerminalInput;

        _ = WindowsNative.SetConsoleMode(input, rawInput);
        _ = WindowsNative.SetConsoleMode(output, outputMode | WindowsNative.EnableVirtualTerminalProcessing);
        _ = WindowsNative.SetConsoleCP(WindowsNative.Utf8CodePage);
        _ = WindowsNative.SetConsoleOutputCP(WindowsNative.Utf8CodePage);
        return (inputMode, outputMode);
    }
}

/**
* LibC.cs
* Author: Eric Hooks, 2026
* Purpose: The C library calls termde needs to drive a terminal on Linux and macOS: termios
* raw mode, waiting for input, and reading and writing the terminal directly.
*/

using System.Runtime.InteropServices;

namespace Termde.Tui.Terminal.Unix;

/**
* <summary>
* Calls into the C library. The terminal is read and written through these calls instead of
* .NET's Console so that .NET never reconfigures the terminal behind termde's back.
* </summary>
*/
internal static partial class LibC
{
    /** <summary>File descriptor of standard input.</summary> */
    public const int StdinFd = 0;

    /** <summary>File descriptor of standard output.</summary> */
    public const int StdoutFd = 1;

    /** <summary>tcsetattr action: apply the change immediately.</summary> */
    public const int TcsaNow = 0;

    /** <summary>poll event: data is available to read.</summary> */
    public const short PollIn = 0x0001;

    /** <summary>errno: the call was interrupted by a signal and should be retried (same value on Linux and macOS).</summary> */
    public const int Eintr = 4;

    /**
    * <summary>
    * Size of the buffer that holds a termios structure. The structure is 60 bytes on Linux
    * and 72 on macOS; a larger opaque buffer works for both, because termde only passes it
    * between tcgetattr, cfmakeraw, and tcsetattr and never reads its fields.
    * </summary>
    */
    public const int TermiosBufferSize = 256;

    /**
    * <summary>
    * One entry for <see cref="Poll"/>: which descriptor to watch and what happened.
    * </summary>
    */
    [StructLayout(LayoutKind.Sequential)]
    public struct PollFd
    {
        /** <summary>The file descriptor.</summary> */
        public int Fd;

        /** <summary>The events to wait for.</summary> */
        public short Events;

        /** <summary>The events that occurred.</summary> */
        public short ReturnedEvents;
    }

    /**
    * <summary>
    * Reads the terminal attributes of a descriptor into an opaque buffer.
    * </summary>
    * <param name="fd">The terminal descriptor.</param>
    * <param name="termios">A buffer of <see cref="TermiosBufferSize"/> bytes.</param>
    * <returns>0 on success, -1 on failure (for example when the descriptor is not a terminal).</returns>
    */
    [LibraryImport("libc", EntryPoint = "tcgetattr", SetLastError = true)]
    public static partial int GetAttributes(int fd, [Out] byte[] termios);

    /**
    * <summary>
    * Applies terminal attributes from an opaque buffer.
    * </summary>
    * <param name="fd">The terminal descriptor.</param>
    * <param name="action">When to apply them (<see cref="TcsaNow"/>).</param>
    * <param name="termios">The attributes.</param>
    * <returns>0 on success, -1 on failure.</returns>
    */
    [LibraryImport("libc", EntryPoint = "tcsetattr", SetLastError = true)]
    public static partial int SetAttributes(int fd, int action, byte[] termios);

    /**
    * <summary>
    * Changes attributes to raw mode: no echo, no line buffering, no signal keys (Ctrl+C,
    * Ctrl+Z), no flow control (Ctrl+S, Ctrl+Q), and no output post-processing.
    * </summary>
    * <param name="termios">The attributes to change in place.</param>
    */
    [LibraryImport("libc", EntryPoint = "cfmakeraw")]
    public static partial void MakeRaw([In, Out] byte[] termios);

    /**
    * <summary>
    * Waits until a descriptor has data to read, or a timeout passes.
    * </summary>
    * <param name="fds">The descriptors to watch.</param>
    * <param name="count">How many entries <paramref name="fds"/> holds.</param>
    * <param name="timeoutMilliseconds">How long to wait; -1 waits forever.</param>
    * <returns>The number of ready descriptors, 0 on timeout, -1 on failure.</returns>
    */
    [LibraryImport("libc", EntryPoint = "poll", SetLastError = true)]
    public static partial int Poll([In, Out] PollFd[] fds, nuint count, int timeoutMilliseconds);

    /**
    * <summary>
    * Reads bytes from a descriptor.
    * </summary>
    * <param name="fd">The descriptor.</param>
    * <param name="buffer">Receives the bytes.</param>
    * <param name="count">The most bytes to read.</param>
    * <returns>The number of bytes read, 0 at end of input, -1 on failure.</returns>
    */
    [LibraryImport("libc", EntryPoint = "read", SetLastError = true)]
    public static partial nint Read(int fd, [Out] byte[] buffer, nuint count);

    /**
    * <summary>
    * Writes bytes to a descriptor.
    * </summary>
    * <param name="fd">The descriptor.</param>
    * <param name="buffer">Points to the bytes.</param>
    * <param name="count">How many bytes to write.</param>
    * <returns>The number of bytes written, -1 on failure.</returns>
    */
    [LibraryImport("libc", EntryPoint = "write", SetLastError = true)]
    public static unsafe partial nint Write(int fd, byte* buffer, nuint count);
}

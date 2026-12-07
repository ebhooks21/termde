/**
* NativeMethods.cs
* Author: Eric Hooks, 2026
* Purpose: Operating system calls the spike needs to control the terminal directly: termios
* raw mode, polling, and reading on Linux and macOS, and console modes and input records on
* Windows.
*/

using System.Runtime.InteropServices;

namespace SpectreTuiSpike.Terminal;

/**
* <summary>
* Calls into the C library on Linux and macOS.
* </summary>
*/
internal static partial class UnixNative
{
    /** <summary>File descriptor of standard input.</summary> */
    public const int StdinFd = 0;

    /** <summary>File descriptor of standard output.</summary> */
    public const int StdoutFd = 1;

    /** <summary>tcsetattr action: apply the change immediately.</summary> */
    public const int TcsaNow = 0;

    /** <summary>poll event: data is available to read.</summary> */
    public const short PollIn = 0x0001;

    /**
    * <summary>
    * Size of the buffer used to hold a termios structure. The structure differs between
    * Linux (60 bytes) and macOS (72 bytes); a larger opaque buffer works for both because
    * the spike never reads its fields directly.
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
    * <returns>0 on success, -1 on failure.</returns>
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
    * <param name="buffer">The bytes.</param>
    * <param name="count">How many bytes to write.</param>
    * <returns>The number of bytes written, -1 on failure.</returns>
    */
    [LibraryImport("libc", EntryPoint = "write", SetLastError = true)]
    public static partial nint Write(int fd, byte[] buffer, nuint count);
}

/**
* <summary>
* Calls into the Windows console API.
* </summary>
*/
internal static partial class WindowsNative
{
    /** <summary>GetStdHandle id of standard input.</summary> */
    public const int StdInputHandle = -10;

    /** <summary>GetStdHandle id of standard output.</summary> */
    public const int StdOutputHandle = -11;

    /** <summary>Input mode: Ctrl+C is handled by the system.</summary> */
    public const uint EnableProcessedInput = 0x0001;

    /** <summary>Input mode: reads return only complete lines.</summary> */
    public const uint EnableLineInput = 0x0002;

    /** <summary>Input mode: typed characters are echoed.</summary> */
    public const uint EnableEchoInput = 0x0004;

    /** <summary>Input mode: mouse selection by the console (quick edit).</summary> */
    public const uint EnableQuickEditMode = 0x0040;

    /** <summary>Input mode: needed when changing quick edit mode.</summary> */
    public const uint EnableExtendedFlags = 0x0080;

    /** <summary>Input mode: keys and mouse arrive as VT escape sequences.</summary> */
    public const uint EnableVirtualTerminalInput = 0x0200;

    /** <summary>Output mode: VT escape sequences are interpreted.</summary> */
    public const uint EnableVirtualTerminalProcessing = 0x0004;

    /** <summary>Input record type of a key event.</summary> */
    public const ushort KeyEventType = 0x0001;

    /** <summary>UTF-8 code page.</summary> */
    public const uint Utf8CodePage = 65001;

    /** <summary>WaitForSingleObject result when the object is signaled.</summary> */
    public const uint WaitObject0 = 0;

    /**
    * <summary>
    * A console input record. Only the key event fields the spike reads are mapped.
    * </summary>
    */
    [StructLayout(LayoutKind.Explicit, Size = 20)]
    public struct InputRecord
    {
        /** <summary>The record type (key, mouse, focus, and so on).</summary> */
        [FieldOffset(0)]
        public ushort EventType;

        /** <summary>For key events: nonzero when the key went down.</summary> */
        [FieldOffset(4)]
        public int KeyDown;

        /** <summary>For key events: the UTF-16 character produced (as a number, to keep the struct blittable).</summary> */
        [FieldOffset(14)]
        public ushort UnicodeChar;
    }

    /**
    * <summary>
    * Gets a standard handle.
    * </summary>
    * <param name="id">The handle id.</param>
    * <returns>The handle.</returns>
    */
    [LibraryImport("kernel32.dll", SetLastError = true)]
    public static partial nint GetStdHandle(int id);

    /**
    * <summary>
    * Reads a console mode.
    * </summary>
    * <param name="handle">The console handle.</param>
    * <param name="mode">Receives the mode.</param>
    * <returns>True on success.</returns>
    */
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetConsoleMode(nint handle, out uint mode);

    /**
    * <summary>
    * Sets a console mode.
    * </summary>
    * <param name="handle">The console handle.</param>
    * <param name="mode">The new mode.</param>
    * <returns>True on success.</returns>
    */
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetConsoleMode(nint handle, uint mode);

    /**
    * <summary>
    * Sets the input code page.
    * </summary>
    * <param name="codePage">The code page.</param>
    * <returns>True on success.</returns>
    */
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetConsoleCP(uint codePage);

    /**
    * <summary>
    * Sets the output code page.
    * </summary>
    * <param name="codePage">The code page.</param>
    * <returns>True on success.</returns>
    */
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetConsoleOutputCP(uint codePage);

    /**
    * <summary>
    * Waits until a handle is signaled (for console input: records are available) or a
    * timeout passes.
    * </summary>
    * <param name="handle">The handle.</param>
    * <param name="milliseconds">How long to wait.</param>
    * <returns><see cref="WaitObject0"/> when signaled.</returns>
    */
    [LibraryImport("kernel32.dll", SetLastError = true)]
    public static partial uint WaitForSingleObject(nint handle, uint milliseconds);

    /**
    * <summary>
    * Reads console input records.
    * </summary>
    * <param name="handle">The console input handle.</param>
    * <param name="buffer">Receives the records.</param>
    * <param name="length">How many records the buffer holds.</param>
    * <param name="read">Receives how many records were read.</param>
    * <returns>True on success.</returns>
    */
    [LibraryImport("kernel32.dll", EntryPoint = "ReadConsoleInputW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool ReadConsoleInput(nint handle, [Out] InputRecord[] buffer, uint length, out uint read);
}

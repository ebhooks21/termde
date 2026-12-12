/**
* InotifyWatchBackend.cs
* Author: Eric Hooks, 2026
* Purpose: Watches folders on Linux with one inotify instance for them all, a watch per
* folder, read on a thread of its own: .NET's FileSystemWatcher takes an instance per
* watcher, and the instances a user may have are few (findings/0027), while watches are
* plentiful.
*/

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Termde.Core.Files;

namespace Termde.Core.Platform.Unix;

/**
* <summary>
* A folder watch backend on inotify(7). Each folder added gets a watch for entries created,
* deleted, moved, and written in it, and for the folder itself going; a thread waits on the
* instance and an eventfd that wakes it to stop, so it uses no time while nothing changes.
* </summary>
*/
[SupportedOSPlatform("linux")]
internal sealed partial class InotifyWatchBackend : IFolderWatchBackend
{
    /** <summary>inotify_init1: don't block reads.</summary> */
    private const int NonBlocking = 0x800;

    /** <summary>inotify_init1 and eventfd: close on exec.</summary> */
    private const int CloseOnExec = 0x80000;

    /** <summary>An entry's file was written and closed.</summary> */
    private const uint CloseWrite = 0x8;

    /** <summary>An entry was moved out of the folder.</summary> */
    private const uint MovedFrom = 0x40;

    /** <summary>An entry was moved into the folder.</summary> */
    private const uint MovedTo = 0x80;

    /** <summary>An entry was created in the folder.</summary> */
    private const uint Create = 0x100;

    /** <summary>An entry was deleted from the folder.</summary> */
    private const uint Delete = 0x200;

    /** <summary>The folder itself was deleted.</summary> */
    private const uint DeleteSelf = 0x400;

    /** <summary>The folder itself was moved.</summary> */
    private const uint MoveSelf = 0x800;

    /** <summary>Events were lost: the queue overflowed.</summary> */
    private const uint QueueOverflow = 0x4000;

    /** <summary>The watch was removed, by inotify_rm_watch or because the folder went.</summary> */
    private const uint Ignored = 0x8000;

    /** <summary>inotify_add_watch: only a folder.</summary> */
    private const uint OnlyDirectory = 0x01000000;

    /** <summary>inotify_add_watch: no events for entries after they are unlinked.</summary> */
    private const uint ExcludeUnlinked = 0x04000000;

    /** <summary>What each watch reports.</summary> */
    private const uint Mask = CloseWrite | MovedFrom | MovedTo | Create | Delete | DeleteSelf | MoveSelf | OnlyDirectory | ExcludeUnlinked;

    /** <summary>poll: data to read.</summary> */
    private const short PollIn = 1;

    /** <summary>errno: interrupted by a signal.</summary> */
    private const int Interrupted = 4;

    /** <summary>The size of an inotify_event before its name.</summary> */
    private const int EventHeaderSize = 16;

    /** <summary>Reports each change with the number its folder was added with, on the watching thread.</summary> */
    private readonly Action<FolderChange, long> _changed;

    /** <summary>The inotify instance.</summary> */
    private readonly int _instance;

    /** <summary>Wakes the watching thread to stop.</summary> */
    private readonly int _wake;

    /** <summary>Reads the instance.</summary> */
    private readonly Thread _thread;

    /** <summary>Guards the maps.</summary> */
    private readonly Lock _gate = new();

    /** <summary>Each inotify watch's folders, with the numbers they were added with: one, or more when links lead to the same folder.</summary> */
    private readonly Dictionary<int, List<(string Folder, long Number)>> _folders = [];

    /** <summary>Each folder's watch.</summary> */
    private readonly Dictionary<string, int> _watches = new(FilePaths.Comparer);

    /** <summary>Set once disposed.</summary> */
    private bool _disposed;

    /**
    * <summary>
    * Creates the inotify instance and starts the thread that reads it.
    * </summary>
    * <param name="changed">Reports each change with the number its folder was added with, on the watching thread.</param>
    * <exception cref="IOException">The instance or the eventfd could not be created, as when the user has no inotify instances left.</exception>
    */
    public InotifyWatchBackend(Action<FolderChange, long> changed)
    {
        _changed = changed;
        _instance = InotifyInit(NonBlocking | CloseOnExec);
        if (_instance < 0)
        {
            throw new IOException($"inotify_init1 failed with errno {Marshal.GetLastPInvokeError()}.");
        }

        _wake = EventFd(0, NonBlocking | CloseOnExec);
        if (_wake < 0)
        {
            int error = Marshal.GetLastPInvokeError();
            _ = Close(_instance);
            throw new IOException($"eventfd failed with errno {error}.");
        }

        _thread = new Thread(Watch) { IsBackground = true, Name = "termde folder watcher" };
        _thread.Start();
    }

    /** <inheritdoc/> */
    public string? Add(string folder, long number)
    {
        lock (_gate)
        {
            if (_disposed || _watches.ContainsKey(folder))
            {
                return null;
            }

            int watch = AddWatch(_instance, folder, Mask);
            if (watch < 0)
            {
                int error = Marshal.GetLastPInvokeError();
                return error switch
                {
                    28 => "the inotify watch limit is reached (fs.inotify.max_user_watches)",
                    2 or 20 => "it does not exist",
                    13 => "permission denied",
                    _ => $"inotify_add_watch failed with errno {error}",
                };
            }

            _watches[folder] = watch;
            if (!_folders.TryGetValue(watch, out List<(string Folder, long Number)>? folders))
            {
                _folders[watch] = folders = [];
            }

            folders.Add((folder, number));
            return null;
        }
    }

    /** <inheritdoc/> */
    public void Remove(string folder)
    {
        lock (_gate)
        {
            if (_disposed || !_watches.Remove(folder, out int watch))
            {
                return;
            }

            List<(string Folder, long Number)> folders = _folders[watch];
            folders.RemoveAll(other => FilePaths.Comparer.Equals(other.Folder, folder));
            if (folders.Count == 0)
            {
                _folders.Remove(watch);
                _ = RemoveWatch(_instance, watch);
            }
        }
    }

    /** <summary>Stops the watching thread and closes the instance, which removes its watches.</summary> */
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        Span<byte> one = stackalloc byte[8];
        BinaryPrimitives.WriteUInt64LittleEndian(one, 1);
        _ = Write(_wake, one, 8);
        _thread.Join();
        _ = Close(_instance);
        _ = Close(_wake);
    }

    /**
    * <summary>
    * The watching thread: waits for events or the wake-up, and reports the events read,
    * until woken to stop.
    * </summary>
    */
    private void Watch()
    {
        byte[] buffer = new byte[64 * 1024];
        PollFd[] waits = [new PollFd { Fd = _instance, Events = PollIn }, new PollFd { Fd = _wake, Events = PollIn }];
        while (true)
        {
            waits[0].Revents = 0;
            waits[1].Revents = 0;
            if (Poll(waits, 2, -1) < 0)
            {
                if (Marshal.GetLastPInvokeError() == Interrupted)
                {
                    continue;
                }

                return;
            }

            if ((waits[1].Revents & PollIn) != 0)
            {
                return;
            }

            // Read until the instance has nothing left
            while (true)
            {
                nint read = Read(_instance, buffer, (nuint)buffer.Length);
                if (read <= 0)
                {
                    break;
                }

                Report(buffer.AsSpan(0, (int)read));
            }
        }
    }

    /**
    * <summary>
    * Reports the events in what was read: an entry's name and whether it was only written,
    * or the folder itself going, or, when events were lost, every folder.
    * </summary>
    * <param name="events">The inotify_event records read.</param>
    */
    private void Report(ReadOnlySpan<byte> events)
    {
        List<(FolderChange Change, long Number)> changes = [];
        lock (_gate)
        {
            while (events.Length >= EventHeaderSize)
            {
                int watch = BinaryPrimitives.ReadInt32LittleEndian(events);
                uint mask = BinaryPrimitives.ReadUInt32LittleEndian(events[4..]);
                int nameLength = (int)BinaryPrimitives.ReadUInt32LittleEndian(events[12..]);
                ReadOnlySpan<byte> nameBytes = events.Slice(EventHeaderSize, Math.Min(nameLength, events.Length - EventHeaderSize));
                int end = nameBytes.IndexOf((byte)0);
                string? name = nameLength == 0 ? null : Encoding.UTF8.GetString(end < 0 ? nameBytes : nameBytes[..end]);
                events = events[Math.Min(events.Length, EventHeaderSize + nameLength)..];

                if ((mask & QueueOverflow) != 0)
                {
                    changes.AddRange(_folders.Values.SelectMany(every => every).Select(every => (new FolderChange(every.Folder, null, false), every.Number)));
                    continue;
                }

                if (!_folders.TryGetValue(watch, out List<(string Folder, long Number)>? folders))
                {
                    continue;
                }

                // A folder that went loses its watch: the kernel removed it
                bool self = (mask & (DeleteSelf | MoveSelf | Ignored)) != 0;
                foreach ((string folder, long number) in folders)
                {
                    changes.Add((self ? new FolderChange(folder, null, false) : new FolderChange(folder, name, (mask & CloseWrite) != 0), number));
                }

                if ((mask & Ignored) != 0)
                {
                    foreach ((string folder, _) in folders)
                    {
                        _watches.Remove(folder);
                    }

                    _folders.Remove(watch);
                }
            }
        }

        foreach ((FolderChange change, long number) in changes)
        {
            _changed(change, number);
        }
    }

    /**
    * <summary>
    * inotify_init1(2).
    * </summary>
    * <param name="flags">How the instance behaves.</param>
    * <returns>The instance's descriptor, or -1.</returns>
    */
    [LibraryImport("libc", EntryPoint = "inotify_init1", SetLastError = true)]
    private static partial int InotifyInit(int flags);

    /**
    * <summary>
    * inotify_add_watch(2).
    * </summary>
    * <param name="instance">The instance.</param>
    * <param name="path">The folder.</param>
    * <param name="mask">What to report.</param>
    * <returns>The watch, or -1.</returns>
    */
    [LibraryImport("libc", EntryPoint = "inotify_add_watch", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int AddWatch(int instance, string path, uint mask);

    /**
    * <summary>
    * inotify_rm_watch(2).
    * </summary>
    * <param name="instance">The instance.</param>
    * <param name="watch">The watch.</param>
    * <returns>0, or -1.</returns>
    */
    [LibraryImport("libc", EntryPoint = "inotify_rm_watch", SetLastError = true)]
    private static partial int RemoveWatch(int instance, int watch);

    /**
    * <summary>
    * eventfd(2).
    * </summary>
    * <param name="initial">The counter's first value.</param>
    * <param name="flags">How it behaves.</param>
    * <returns>Its descriptor, or -1.</returns>
    */
    [LibraryImport("libc", EntryPoint = "eventfd", SetLastError = true)]
    private static partial int EventFd(uint initial, int flags);

    /**
    * <summary>
    * poll(2).
    * </summary>
    * <param name="fds">The descriptors to wait on.</param>
    * <param name="count">How many.</param>
    * <param name="timeout">How long to wait, in milliseconds; -1 for as long as it takes.</param>
    * <returns>How many are ready, or -1.</returns>
    */
    [LibraryImport("libc", EntryPoint = "poll", SetLastError = true)]
    private static partial int Poll([In, Out] PollFd[] fds, nuint count, int timeout);

    /**
    * <summary>
    * read(2).
    * </summary>
    * <param name="fd">The descriptor.</param>
    * <param name="buffer">Where to put what is read.</param>
    * <param name="count">How much to read at most.</param>
    * <returns>How much was read, or -1.</returns>
    */
    [LibraryImport("libc", EntryPoint = "read", SetLastError = true)]
    private static partial nint Read(int fd, [Out] byte[] buffer, nuint count);

    /**
    * <summary>
    * write(2).
    * </summary>
    * <param name="fd">The descriptor.</param>
    * <param name="buffer">What to write.</param>
    * <param name="count">How much.</param>
    * <returns>How much was written, or -1.</returns>
    */
    [LibraryImport("libc", EntryPoint = "write", SetLastError = true)]
    private static partial nint Write(int fd, ReadOnlySpan<byte> buffer, nuint count);

    /**
    * <summary>
    * close(2).
    * </summary>
    * <param name="fd">The descriptor.</param>
    * <returns>0, or -1.</returns>
    */
    [LibraryImport("libc", EntryPoint = "close", SetLastError = true)]
    private static partial int Close(int fd);

    /**
    * <summary>
    * struct pollfd.
    * </summary>
    */
    [StructLayout(LayoutKind.Sequential)]
    private struct PollFd
    {
        /** <summary>The descriptor.</summary> */
        public int Fd;

        /** <summary>The events to wait for.</summary> */
        public short Events;

        /** <summary>The events that happened.</summary> */
        public short Revents;
    }
}

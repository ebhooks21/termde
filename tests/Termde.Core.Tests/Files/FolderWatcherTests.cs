/**
* FolderWatcherTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for watching folders, on inotify and on FileSystemWatcher: entries created,
* written, renamed, and deleted, and a folder itself deleted, reported in batches with
* repeats left out; a folder deleted and made again, and a late report of it going; folders
* below one unwatched with it; and a folder that cannot be watched. That every folder shares
* one inotify instance is checked by tests/pty in a process of its own, since other tests
* here have watchers too.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Termde.Core.Files;

namespace Termde.Core.Tests.Files;

/**
* <summary>
* Tests for <see cref="FolderWatcher"/>, on real folders.
* </summary>
*/
public sealed class FolderWatcherTests : IDisposable
{
    /** <summary>How long a test waits for a change to be reported.</summary> */
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    /** <summary>A folder for the test's files.</summary> */
    private readonly string _folder = Directory.CreateTempSubdirectory("termde-folders-").FullName;

    /** <summary>The batches reported, in order.</summary> */
    private readonly List<IReadOnlyList<FolderChange>> _batches = [];

    /** <summary>Released for each batch.</summary> */
    private readonly SemaphoreSlim _reported = new(0);

    /** <summary>Deletes the test's folder.</summary> */
    public void Dispose()
    {
        _reported.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    /**
    * <summary>
    * An entry created, written, renamed, and deleted is reported by its name, a write marked
    * as one, each change once per batch however often it happened; a watched folder deleted
    * is reported without a name. Folders not watched report nothing.
    * </summary>
    * <param name="useInotify">Whether the watcher uses inotify or FileSystemWatcher.</param>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ChangesAreReportedByName(bool useInotify)
    {
        string sub = Directory.CreateDirectory(Path.Combine(_folder, "sub")).FullName;
        string other = Directory.CreateDirectory(Path.Combine(_folder, "other")).FullName;
        using FolderWatcher watcher = Create(useInotify);
        Assert.True(watcher.Watch(_folder));
        Assert.True(watcher.Watch(sub));
        Assert.True(watcher.Watch(sub));

        string a = Path.Combine(_folder, "a.txt");
        File.WriteAllText(a, "one");
        FolderChange[] created = await NextBatchAsync(change => change.Name == "a.txt" && !change.IsWrite);
        Assert.Contains(new FolderChange(_folder, "a.txt", false), created);

        File.WriteAllText(a, "two");
        File.WriteAllText(a, "three");
        FolderChange[] written = await NextBatchAsync(change => change.IsWrite);
        Assert.Single(written, change => change == new FolderChange(_folder, "a.txt", true));

        File.Move(a, Path.Combine(_folder, "b.txt"));
        FolderChange[] renamed = await NextBatchAsync(change => change.Name == "b.txt");
        Assert.Contains(new FolderChange(_folder, "a.txt", false), renamed);
        Assert.Contains(new FolderChange(_folder, "b.txt", false), renamed);

        File.WriteAllText(Path.Combine(other, "unwatched.txt"), "x");
        File.Delete(Path.Combine(_folder, "b.txt"));
        FolderChange[] deleted = await NextBatchAsync(change => change.Name == "b.txt");
        Assert.DoesNotContain(deleted, change => change.Folder == other);

        Directory.Delete(sub);
        FolderChange[] gone = await NextBatchAsync(change => change.Folder == sub && change.Name is null || change.Name == "sub");
        Assert.Contains(gone, change => change == new FolderChange(_folder, "sub", false) || change == new FolderChange(sub, null, false));
    }

    /**
    * <summary>
    * Unwatching a folder unwatches those below it too, and a folder that does not exist
    * cannot be watched.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task UnwatchingTakesTheFoldersBelow()
    {
        string sub = Directory.CreateDirectory(Path.Combine(_folder, "sub")).FullName;
        string deep = Directory.CreateDirectory(Path.Combine(sub, "deep")).FullName;
        string sibling = Directory.CreateDirectory(Path.Combine(_folder, "subway")).FullName;
        using FolderWatcher watcher = Create(useInotify: true);
        foreach (string folder in new[] { _folder, sub, deep, sibling })
        {
            Assert.True(watcher.Watch(folder));
        }

        Assert.False(watcher.Watch(Path.Combine(_folder, "missing")));
        watcher.Unwatch(sub);
        Assert.Equal([_folder, sibling], watcher.Folders.Order(StringComparer.Ordinal));

        File.WriteAllText(Path.Combine(deep, "quiet.txt"), "x");
        File.WriteAllText(Path.Combine(sibling, "heard.txt"), "x");
        FolderChange[] batch = await NextBatchAsync(change => change.Name == "heard.txt");
        Assert.DoesNotContain(batch, change => change.Folder == deep);
    }

    /**
    * <summary>
    * A folder deleted is no longer watched, and one made again in its place can be, on both
    * backends: its changes are reported as before.
    * </summary>
    * <param name="useInotify">Whether the watcher uses inotify or FileSystemWatcher.</param>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AFolderMadeAgainIsWatchedAgain(bool useInotify)
    {
        string sub = Directory.CreateDirectory(Path.Combine(_folder, "sub")).FullName;
        using FolderWatcher watcher = Create(useInotify);
        Assert.True(watcher.Watch(_folder));
        Assert.True(watcher.Watch(sub));

        Directory.Delete(sub);
        await NextBatchAsync(change => change.Name == "sub");
        watcher.Unwatch(sub);
        Assert.False(watcher.Watch(sub));
        Directory.CreateDirectory(sub);
        Assert.True(watcher.Watch(sub));
        File.WriteAllText(Path.Combine(sub, "again.txt"), "x");
        await NextBatchAsync(change => change.Folder == sub && change.Name == "again.txt");
    }

    /**
    * <summary>
    * A report that a folder went, arriving after the folder was unwatched and watched again,
    * is dropped, so the new watch's changes are still reported; one from the new watch makes
    * the next watch a new one.
    * </summary>
    */
    [Fact]
    public void ALateReportDoesNotEndANewWatch()
    {
        FakeTimeProvider time = new();
        FakeBackend? backend = null;
        using FolderWatcher watcher = new(TimeSpan.FromMilliseconds(50), time, _batches.Add, NullLogger.Instance, report => backend = new FakeBackend(report));
        Assert.True(watcher.Watch(_folder));
        watcher.Unwatch(_folder);
        Assert.True(watcher.Watch(_folder));
        Assert.Equal(2, backend!.Watches.Count);

        backend.Report(new FolderChange(_folder, null, false), backend.Watches[0]);
        Assert.Equal([_folder], watcher.Folders);
        backend.Report(new FolderChange(_folder, "a.txt", false), backend.Watches[1]);
        time.Advance(TimeSpan.FromMilliseconds(50));
        Assert.Equal([new FolderChange(_folder, "a.txt", false)], Assert.Single(_batches));

        backend.Report(new FolderChange(_folder, null, false), backend.Watches[1]);
        Assert.Empty(watcher.Folders);
        Assert.True(watcher.Watch(_folder));
        Assert.Equal(3, backend.Watches.Count);
    }

    /**
    * <summary>
    * Creates a watcher that records its batches.
    * </summary>
    * <param name="useInotify">Whether it uses inotify or FileSystemWatcher.</param>
    * <returns>The watcher.</returns>
    */
    private FolderWatcher Create(bool useInotify)
    {
        return new FolderWatcher(TimeSpan.FromMilliseconds(50), TimeProvider.System, batch =>
        {
            lock (_batches)
            {
                _batches.Add(batch);
            }

            _reported.Release();
        }, NullLogger.Instance, useInotify);
    }

    /**
    * <summary>
    * Waits for a batch with a change the test is looking for, and gives every change
    * reported until then.
    * </summary>
    * <param name="wanted">The change looked for.</param>
    * <returns>The changes reported since the last call, up to the batch with the one wanted.</returns>
    */
    private async Task<FolderChange[]> NextBatchAsync(Func<FolderChange, bool> wanted)
    {
        List<FolderChange> seen = [];
        while (true)
        {
            Assert.True(await _reported.WaitAsync(Wait, TestContext.Current.CancellationToken), "no change was reported");
            IReadOnlyList<FolderChange> batch;
            lock (_batches)
            {
                batch = _batches[0];
                _batches.RemoveAt(0);
            }

            seen.AddRange(batch);
            if (batch.Any(wanted))
            {
                return [.. seen];
            }
        }
    }
    /**
    * <summary>
    * A backend that watches nothing and reports what it is told to.
    * </summary>
    * <param name="report">What it reports changes to.</param>
    */
    private sealed class FakeBackend(Action<FolderChange, long> report) : IFolderWatchBackend
    {
        /** <summary>The numbers of the watches made, in order.</summary> */
        public List<long> Watches { get; } = [];

        /** <summary>Reports a change with a watch's number.</summary> */
        public Action<FolderChange, long> Report { get; } = report;

        /** <inheritdoc/> */
        public string? Add(string folder, long watch)
        {
            Watches.Add(watch);
            return null;
        }

        /** <inheritdoc/> */
        public void Remove(string folder)
        {
        }

        /** <inheritdoc/> */
        public void Dispose()
        {
        }
    }
}

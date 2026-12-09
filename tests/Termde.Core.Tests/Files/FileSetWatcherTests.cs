/**
* FileSetWatcherTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for watching open files: one operating system watcher per folder, changes,
* safe-save renames, and deletions reported by path, other files in a folder ignored, bursts
* coalesced, and files added twice or removed.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Termde.Core.Files;

namespace Termde.Core.Tests.Files;

/**
* <summary>
* Tests for <see cref="FileSetWatcher"/>, on real files.
* </summary>
*/
public sealed class FileSetWatcherTests : IDisposable
{
    /** <summary>A folder for the test's files.</summary> */
    private readonly string _folder = Directory.CreateTempSubdirectory("termde-watch-").FullName;

    /**
    * <summary>
    * Files in one folder share its watcher; each folder has one, until its last file goes.
    * </summary>
    */
    [Fact]
    public void FoldersShareAWatcher()
    {
        Directory.CreateDirectory(Path.Combine(_folder, "sub"));
        using FileSetWatcher watcher = new(TimeSpan.FromMilliseconds(50), TimeProvider.System, _ => { }, NullLogger.Instance);

        watcher.Add(Path.Combine(_folder, "a.txt"));
        watcher.Add(Path.Combine(_folder, "b.txt"));
        Assert.Equal(1, watcher.WatcherCount);
        watcher.Add(Path.Combine(_folder, "sub", "c.txt"));
        watcher.Add(Path.Combine(_folder, "missing", "d.txt"));
        Assert.Equal(2, watcher.WatcherCount);

        watcher.Remove(Path.Combine(_folder, "a.txt"));
        Assert.Equal(2, watcher.WatcherCount);
        watcher.Remove(Path.Combine(_folder, "b.txt"));
        watcher.Remove(Path.Combine(_folder, "never-added.txt"));
        Assert.Equal(1, watcher.WatcherCount);
    }

    /**
    * <summary>
    * Writing, replacing by a rename, and deleting a watched file are reported with its path;
    * other files in its folder are not.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task ChangesAreReportedByPath()
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        string a = Path.Combine(_folder, "a.txt");
        string b = Path.Combine(_folder, "b.txt");
        File.WriteAllText(a, "one");
        File.WriteAllText(b, "one");
        List<string> reported = [];
        using SemaphoreSlim calls = new(0);
        using FileSetWatcher watcher = new(TimeSpan.FromMilliseconds(100), TimeProvider.System, paths =>
        {
            lock (reported)
            {
                reported.AddRange(paths);
            }

            calls.Release();
        }, NullLogger.Instance);
        watcher.Add(a);
        watcher.Add(b);

        File.WriteAllText(a, "two");
        Assert.True(await calls.WaitAsync(TimeSpan.FromSeconds(10), cancel), "writing the file");
        Assert.Equal([a], Take(reported));

        File.WriteAllText(Path.Combine(_folder, ".a.txt.tmp"), "three");
        File.Move(Path.Combine(_folder, ".a.txt.tmp"), a, overwrite: true);
        File.WriteAllText(Path.Combine(_folder, "other.txt"), "not watched");
        Assert.True(await calls.WaitAsync(TimeSpan.FromSeconds(10), cancel), "renaming over the file");
        Assert.Equal([a], Take(reported));

        File.Delete(b);
        Assert.True(await calls.WaitAsync(TimeSpan.FromSeconds(10), cancel), "deleting the other file");
        Assert.Equal([b], Take(reported));
    }

    /**
    * <summary>
    * A burst of changes is reported once, after the quiet period, with every file it touched.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task BurstsAreReportedOnce()
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        string a = Path.Combine(_folder, "a.txt");
        string b = Path.Combine(_folder, "b.txt");
        FakeTimeProvider time = new();
        List<IReadOnlyList<string>> calls = [];
        using FileSetWatcher watcher = new(TimeSpan.FromMilliseconds(150), time, paths =>
        {
            lock (calls)
            {
                calls.Add(paths);
            }
        }, NullLogger.Instance);
        watcher.Add(a);
        watcher.Add(b);
        watcher.Add(b);
        watcher.Remove(b);

        for (int round = 0; round < 5; round++)
        {
            File.WriteAllText(a, $"round {round}");
            File.WriteAllText(b, $"round {round}");
        }

        await Task.Delay(500, cancel);
        Assert.Empty(calls);
        time.Advance(TimeSpan.FromMilliseconds(150));

        IReadOnlyList<string> call = Assert.Single(calls);
        Assert.Equal([a, b], call.Order(StringComparer.Ordinal));
        time.Advance(TimeSpan.FromSeconds(1));
        Assert.Single(calls);
    }

    /**
    * <summary>
    * Removes the test's files.
    * </summary>
    */
    public void Dispose()
    {
        Directory.Delete(_folder, recursive: true);
    }

    /**
    * <summary>
    * Takes the paths reported so far, each once.
    * </summary>
    * <param name="reported">The paths.</param>
    * <returns>The distinct paths, sorted.</returns>
    */
    private static string[] Take(List<string> reported)
    {
        lock (reported)
        {
            string[] paths = [.. reported.Distinct().Order(StringComparer.Ordinal)];
            reported.Clear();
            return paths;
        }
    }
}

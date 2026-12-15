/**
* FreedesktopTrashTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for FreedesktopTrash: info files, name collisions, folders and links,
* errors, and the helper programs used for items on another file system.
*/

using System.Globalization;
using System.Runtime.Versioning;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Termde.Core.Platform;
using Termde.Core.Platform.Processes;
using Termde.Core.Platform.Trash;
using Termde.Core.Platform.Unix;

namespace Termde.Core.Tests.Platform;

/**
* <summary>
* Tests for <see cref="FreedesktopTrash"/>, each with a home and trash of its own in a
* temporary directory, so the user's trash is never touched.
* </summary>
*/
[UnsupportedOSPlatform("windows")]
public sealed class FreedesktopTrashTests : IDisposable
{
    /** <summary>The test's home directory.</summary> */
    private readonly string _home = Directory.CreateTempSubdirectory("termde-trash-").FullName;

    /** <summary>The deletion time every test sees: 8 December 2026, 14:05:09 local time (UTC here).</summary> */
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 8, 14, 5, 9, TimeSpan.Zero));

    /** <summary>Records helper programs.</summary> */
    private readonly RecordingProcessRunner _runner = new();

    /**
    * <summary>
    * Skips the tests on Windows, which has its own recycle bin (Phase 15), and fixes the time zone.
    * </summary>
    */
    public FreedesktopTrashTests()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The freedesktop trash is for Linux; Windows support arrives in Phase 15.");
        _time.SetLocalTimeZone(TimeZoneInfo.Utc);
    }

    /** <summary>The trash's files directory.</summary> */
    private string FilesDirectory => Path.Combine(_home, ".local", "share", "Trash", "files");

    /** <summary>The trash's info directory.</summary> */
    private string InfoDirectory => Path.Combine(_home, ".local", "share", "Trash", "info");

    /**
    * <summary>
    * Deletes the test's home directory.
    * </summary>
    */
    public void Dispose()
    {
        if (Directory.Exists(_home))
        {
            Directory.Delete(_home, recursive: true);
        }
    }

    /**
    * <summary>
    * A file moves to Trash/files, and its info file records the escaped original path and
    * the local deletion time; the trash directories are the user's alone.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task MovesFileAndWritesInfo()
    {
        string file = CreateFile("my notes #1.txt", "content");

        await CreateTrash().MoveToTrashAsync(file, TestContext.Current.CancellationToken);

        Assert.False(File.Exists(file));
        Assert.Equal("content", await File.ReadAllTextAsync(Path.Combine(FilesDirectory, "my notes #1.txt"), TestContext.Current.CancellationToken));
        Assert.Equal(
            $"[Trash Info]\nPath={_home}/my%20notes%20%231.txt\nDeletionDate=2026-12-08T14:05:09\n",
            await File.ReadAllTextAsync(Path.Combine(InfoDirectory, "my notes #1.txt.trashinfo"), TestContext.Current.CancellationToken));
        Assert.Equal(
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
            File.GetUnixFileMode(Path.Combine(_home, ".local", "share", "Trash")));
    }

    /**
    * <summary>
    * Items with a name already in the trash get "name.2", "name.3", and so on.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task CollidingNamesGetNumbers()
    {
        FreedesktopTrash trash = CreateTrash();
        string directory = Directory.CreateDirectory(Path.Combine(_home, "work")).FullName;

        await trash.MoveToTrashAsync(CreateFile("a.txt", "1"), TestContext.Current.CancellationToken);
        await trash.MoveToTrashAsync(CreateFile("a.txt", "2"), TestContext.Current.CancellationToken);
        await trash.MoveToTrashAsync(CreateFile(Path.Combine("work", "a.txt"), "3"), TestContext.Current.CancellationToken);

        Assert.Equal("3", await File.ReadAllTextAsync(Path.Combine(FilesDirectory, "a.txt.3"), TestContext.Current.CancellationToken));
        Assert.Contains($"Path={directory}/a.txt\n", await File.ReadAllTextAsync(Path.Combine(InfoDirectory, "a.txt.3.trashinfo"), TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Equal(["a.txt", "a.txt.2", "a.txt.3"], Directory.GetFiles(FilesDirectory).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    /**
    * <summary>
    * A folder moves with its contents, given with or without a trailing slash, and a
    * symbolic link moves as a link (even a dangling one), leaving its target alone.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task MovesFoldersAndLinks()
    {
        FreedesktopTrash trash = CreateTrash();
        CreateFile(Path.Combine("project", "src", "main.c"), "int main;");
        string target = CreateFile("target.txt", "kept");
        File.CreateSymbolicLink(Path.Combine(_home, "link"), target);
        File.CreateSymbolicLink(Path.Combine(_home, "dangling"), "/termde/no/such/target");

        await trash.MoveToTrashAsync(Path.Combine(_home, "project") + "/", TestContext.Current.CancellationToken);
        await trash.MoveToTrashAsync(Path.Combine(_home, "link"), TestContext.Current.CancellationToken);
        await trash.MoveToTrashAsync(Path.Combine(_home, "dangling"), TestContext.Current.CancellationToken);

        Assert.True(File.Exists(Path.Combine(FilesDirectory, "project", "src", "main.c")));
        Assert.Equal(target, new FileInfo(Path.Combine(FilesDirectory, "link")).LinkTarget);
        Assert.True(File.Exists(target));
        Assert.NotNull(new FileInfo(Path.Combine(FilesDirectory, "dangling")).LinkTarget);
    }

    /**
    * <summary>
    * A missing item, and the trash itself or a folder holding it, are refused.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task RefusesMissingItemsAndTheTrashItself()
    {
        FreedesktopTrash trash = CreateTrash();
        CancellationToken cancellation = TestContext.Current.CancellationToken;
        await trash.MoveToTrashAsync(CreateFile("first.txt", "1"), cancellation);

        await Assert.ThrowsAsync<FileNotFoundException>(() => trash.MoveToTrashAsync(Path.Combine(_home, "missing"), cancellation));
        await Assert.ThrowsAsync<IOException>(() => trash.MoveToTrashAsync(Path.Combine(FilesDirectory, "first.txt"), cancellation));
        await Assert.ThrowsAsync<IOException>(() => trash.MoveToTrashAsync(Path.Combine(_home, ".local"), cancellation));
    }

    /**
    * <summary>
    * An item on another file system is handed to gio, or to trash-put when gio is missing,
    * and no info file is left behind in the home trash.
    * </summary>
    * <param name="installed">The installed helper.</param>
    * <param name="expectedArguments">The arguments it should get, with {0} for the item.</param>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Theory]
    [InlineData("gio", "trash -- {0}")]
    [InlineData("trash-put", "-- {0}")]
    public async Task OtherFileSystemsUseAHelper(string installed, string expectedArguments)
    {
        string file = CreateFile("usb.txt", "x");

        await CreateTrash(UnixFileSystem.CrossDeviceError, installed).MoveToTrashAsync(file, TestContext.Current.CancellationToken);

        ProcessRequest request = Assert.Single(_runner.Requests);
        Assert.Equal(installed, request.FileName);
        Assert.Equal(string.Format(CultureInfo.InvariantCulture, expectedArguments, file), string.Join(' ', request.Arguments));
        Assert.Empty(Directory.GetFiles(InfoDirectory));
    }

    /**
    * <summary>
    * Without a helper, or when the helper fails or does not finish, or when the rename fails
    * for another reason, the error says why and no info file is left behind.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task FailuresLeaveNoInfoFile()
    {
        string file = CreateFile("stuck.txt", "x");
        CancellationToken cancellation = TestContext.Current.CancellationToken;
        const int PermissionDenied = 13;

        IOException noHelper = await Assert.ThrowsAsync<IOException>(() => CreateTrash(UnixFileSystem.CrossDeviceError).MoveToTrashAsync(file, cancellation));
        Assert.Contains("no trash helper", noHelper.Message, StringComparison.Ordinal);

        _runner.Result = new(1, string.Empty, "gio: Unable to find or create trash directory\n", TimeSpan.Zero);
        IOException helperFailed = await Assert.ThrowsAsync<IOException>(() => CreateTrash(UnixFileSystem.CrossDeviceError, "gio").MoveToTrashAsync(file, cancellation));
        Assert.EndsWith("Unable to find or create trash directory", helperFailed.Message, StringComparison.Ordinal);

        _runner.Failure = new TimeoutException("gio ran too long");
        IOException helperStuck = await Assert.ThrowsAsync<IOException>(() => CreateTrash(UnixFileSystem.CrossDeviceError, "gio").MoveToTrashAsync(file, cancellation));
        Assert.EndsWith("by gio: it did not finish in 2 minutes.", helperStuck.Message, StringComparison.Ordinal);

        await Assert.ThrowsAsync<IOException>(() => CreateTrash(PermissionDenied).MoveToTrashAsync(file, cancellation));

        Assert.True(File.Exists(file));
        Assert.Empty(Directory.GetFiles(InfoDirectory));
    }

    /**
    * <summary>
    * The Path key escapes every segment as a URI path and keeps the slashes.
    * </summary>
    */
    [Fact]
    public void EscapesPathsForInfoFiles()
    {
        Assert.Equal("/home/ana/r%C3%A9sum%C3%A9%20%28final%29%3F.md", FreedesktopTrash.EscapePath("/home/ana/résumé (final)?.md"));
    }

    /**
    * <summary>
    * Creates a trash in the test's home directory.
    * </summary>
    * <param name="renameError">0 to rename for real; otherwise the errno every rename fails with.</param>
    * <param name="installed">The installed helper programs.</param>
    * <returns>The trash.</returns>
    */
    private FreedesktopTrash CreateTrash(int renameError = 0, params string[] installed)
    {
        XdgBaseDirectories directories = new(name => name == "HOME" ? _home : null, null);
        Func<string, string, int> rename = renameError == 0 ? UnixFileSystem.Rename : (_, _) => renameError;
        return new FreedesktopTrash(directories, new FixedExecutableLocator(installed), _runner, _time, NullLogger<FreedesktopTrash>.Instance, rename);
    }

    /**
    * <summary>
    * Creates a file under the test's home directory.
    * </summary>
    * <param name="relativePath">Its path relative to the home directory.</param>
    * <param name="content">Its content.</param>
    * <returns>Its full path.</returns>
    */
    private string CreateFile(string relativePath, string content)
    {
        string path = Path.Combine(_home, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }
}

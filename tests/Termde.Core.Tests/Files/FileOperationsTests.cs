/**
* FileOperationsTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for creating, moving, copying, and deleting files and folders on disk:
* folders made on the way, nothing that exists ever replaced, links handled as themselves,
* permissions and times kept, pipes left out, moves to another file system, copies that fail
* leaving nothing behind, and the names of copies.
*/

using System.Diagnostics;
using System.Runtime.Versioning;
using Termde.Core.Files;

namespace Termde.Core.Tests.Files;

/**
* <summary>
* Tests for <see cref="FileOperations"/>.
* </summary>
*/
public sealed class FileOperationsTests : IDisposable
{
    /** <summary>A folder in memory on most Linux systems, so on another file system than the temporary folder.</summary> */
    private const string SharedMemory = "/dev/shm";

    /** <summary>The test's folder.</summary> */
    private readonly string _folder = Directory.CreateTempSubdirectory("termde-operations-").FullName;

    /** <summary>A folder on another file system, once a test made it.</summary> */
    private string? _elsewhere;

    /** <inheritdoc/> */
    public void Dispose()
    {
        Directory.Delete(_folder, recursive: true);
        if (_elsewhere is not null)
        {
            Directory.Delete(_elsewhere, recursive: true);
        }
    }

    /**
    * <summary>
    * A file or folder is created empty with the folders on its way, and never over one that
    * exists, a link that leads nowhere included.
    * </summary>
    */
    [Fact]
    public void CreatingMakesTheFoldersOnTheWay()
    {
        FileOperations.CreateFile(At("src/deep/a.txt"));
        Assert.Equal(0, new FileInfo(At("src/deep/a.txt")).Length);
        FileOperations.CreateFolder(At("docs/guides"));
        Assert.True(Directory.Exists(At("docs/guides")));

        File.WriteAllText(At("src/deep/a.txt"), "kept");
        Assert.Equal("a.txt already exists.", Assert.Throws<IOException>(() => FileOperations.CreateFile(At("src/deep/a.txt"))).Message);
        Assert.Equal("docs already exists.", Assert.Throws<IOException>(() => FileOperations.CreateFile(At("docs"))).Message);
        Assert.Throws<IOException>(() => FileOperations.CreateFolder(At("docs")));
        Assert.Throws<IOException>(() => FileOperations.CreateFolder(At("src/deep/a.txt")));
        Assert.Equal("kept", File.ReadAllText(At("src/deep/a.txt")));

        Link("nowhere", "missing");
        Assert.Throws<IOException>(() => FileOperations.CreateFile(At("nowhere")));
        Assert.Throws<IOException>(() => FileOperations.CreateFolder(At("nowhere")));
        Assert.Equal("missing", new FileInfo(At("nowhere")).LinkTarget);
    }

    /**
    * <summary>
    * Files, folders, and links move to their new names, links as links, and never over
    * anything that exists, an empty folder included, nor a folder into itself.
    * </summary>
    */
    [Fact]
    public void MovingNeverReplaces()
    {
        Write("a.txt", "a");
        Write("b.txt", "b");
        Write("src/c.txt", "c");
        Directory.CreateDirectory(At("empty"));
        Link("link", "a.txt");
        Link("folder", "src");

        foreach ((string source, string target) in new[] { ("a.txt", "b.txt"), ("src", "empty"), ("link", "b.txt"), ("a.txt", "empty"), ("src", "folder") })
        {
            Assert.Equal($"{target} already exists.", Assert.Throws<IOException>(() => FileOperations.Move(At(source), At(target))).Message);
        }

        Assert.Equal(("a", "b", "c"), (Read("a.txt"), Read("b.txt"), Read("src/c.txt")));
        Assert.Equal("A folder cannot be moved into itself.", Assert.Throws<IOException>(() => FileOperations.Move(At("src"), At("src/inside"))).Message);
        Assert.Equal("A folder cannot be moved into itself.", Assert.Throws<IOException>(() => FileOperations.Move(At("src"), At("folder/inside"))).Message);
        Assert.Throws<IOException>(() => FileOperations.Move(At("missing"), At("new")));

        FileOperations.Move(At("a.txt"), At("src/A.txt"));
        FileOperations.Move(At("src"), At("empty/lib"));
        FileOperations.Move(At("link"), At("renamed"));
        FileOperations.Move(At("folder"), At("folder2"));
        Assert.Equal(("a", "c"), (Read("empty/lib/A.txt"), Read("empty/lib/c.txt")));
        Assert.Equal(("a.txt", "src"), (new FileInfo(At("renamed")).LinkTarget, new DirectoryInfo(At("folder2")).LinkTarget));
        Assert.Equal(["b.txt", "empty", "folder2", "renamed"], Names());
    }

    /**
    * <summary>
    * A copy of a folder has everything in it, hidden files, links as links, permissions, and
    * files' times, and leaves out pipes, saying how many. Nothing that exists is replaced.
    * </summary>
    */
    [Fact]
    [UnsupportedOSPlatform("windows")]
    public void CopyingKeepsWhatAFolderHolds()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has no Unix permissions.");
        Write("src/run.sh", "#!/bin/sh\n");
        Write("src/.hidden", "h");
        Write("src/locked/in.txt", "in");
        Directory.CreateDirectory(At("src/empty"));
        Link("src/link", "run.sh");
        Link("src/up", "..");
        Link("src/nowhere", "missing");
        DateTime written = new(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(At("src/run.sh"), written);
        UnixFileMode executable = UnixFileMode.UserRead | UnixFileMode.UserExecute | UnixFileMode.GroupRead;
        UnixFileMode readOnly = UnixFileMode.UserRead | UnixFileMode.UserExecute;
        File.SetUnixFileMode(At("src/run.sh"), executable);
        File.SetUnixFileMode(At("src/locked"), readOnly);
        int pipes = 0;
        if (OperatingSystem.IsLinux())
        {
            Pipe("src/pipe");
            pipes = 1;
        }

        try
        {
            Assert.Equal(pipes, FileOperations.Copy(At("src"), At("copy")));

            Assert.Equal(["copy", "src"], Names());
            Assert.Equal([".hidden", "empty", "link", "locked", "nowhere", "run.sh", "up"], Names("copy"));
            Assert.Equal(("h", "in"), (Read("copy/.hidden"), Read("copy/locked/in.txt")));
            Assert.Equal(("run.sh", "..", "missing"), (new FileInfo(At("copy/link")).LinkTarget, new DirectoryInfo(At("copy/up")).LinkTarget, new FileInfo(At("copy/nowhere")).LinkTarget));
            Assert.Equal((executable, readOnly, written), (File.GetUnixFileMode(At("copy/run.sh")), File.GetUnixFileMode(At("copy/locked")), File.GetLastWriteTimeUtc(At("copy/run.sh"))));

            Assert.Equal("copy already exists.", Assert.Throws<IOException>(() => FileOperations.Copy(At("src"), At("copy"))).Message);
            FileOperations.Copy(At("src/link"), At("link"));
            Assert.Equal("run.sh", new FileInfo(At("link")).LinkTarget);
        }
        finally
        {
            // So the test's folder can be deleted
            File.SetUnixFileMode(At("src/locked"), readOnly | UnixFileMode.UserWrite);
            if (Directory.Exists(At("copy/locked")))
            {
                File.SetUnixFileMode(At("copy/locked"), readOnly | UnixFileMode.UserWrite);
            }
        }
    }

    /**
    * <summary>
    * A copy that fails partway, at a file the user may not read, leaves nothing behind, and a
    * pipe alone is refused.
    * </summary>
    */
    [Fact]
    [UnsupportedOSPlatform("windows")]
    public void ACopyThatFailsLeavesNothing()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "File types are read on Linux.");
        Pipe("pipe");
        Assert.EndsWith("is a pipe, a socket, or a device, which cannot be copied.", Assert.Throws<IOException>(() => FileOperations.Copy(At("pipe"), At("copy"))).Message, StringComparison.Ordinal);

        Write("src/a.txt", "a");
        Write("src/secret.txt", "s");
        Write("src/z.txt", "z");
        File.SetUnixFileMode(At("src/secret.txt"), UnixFileMode.None);
        Assert.SkipWhen(CanRead(At("src/secret.txt")), "The user can read any file, as root can.");
        Assert.Throws<UnauthorizedAccessException>(() => FileOperations.Copy(At("src"), At("copy")));
        Assert.Equal(["pipe", "src"], Names());
    }

    /**
    * <summary>
    * A file, a folder, and a link move to another file system, by copying and deleting, with
    * links as links; nothing there is replaced, and a folder with a pipe in it stays whole.
    * </summary>
    */
    [Fact]
    public void MovingToAnotherFileSystemCopiesAndDeletes()
    {
        string elsewhere = Elsewhere();
        Write("a.txt", "a");
        Write("src/deep/b.txt", "b");
        Link("src/link", "deep/b.txt");
        Link("link", "a.txt");
        DateTime written = new(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(At("a.txt"), written);

        FileOperations.Move(At("link"), Path.Combine(elsewhere, "link"));
        FileOperations.Move(At("a.txt"), Path.Combine(elsewhere, "a.txt"));
        FileOperations.Move(At("src"), Path.Combine(elsewhere, "lib"));
        Assert.Empty(Names());
        Assert.Equal(("a", "b", "b"), (File.ReadAllText(Path.Combine(elsewhere, "a.txt")), File.ReadAllText(Path.Combine(elsewhere, "lib", "deep", "b.txt")), File.ReadAllText(Path.Combine(elsewhere, "lib", "link"))));
        Assert.Equal(("a.txt", "deep/b.txt", written), (new FileInfo(Path.Combine(elsewhere, "link")).LinkTarget, new FileInfo(Path.Combine(elsewhere, "lib", "link")).LinkTarget, File.GetLastWriteTimeUtc(Path.Combine(elsewhere, "a.txt"))));

        Write("a.txt", "another");
        Assert.Throws<IOException>(() => FileOperations.Move(At("a.txt"), Path.Combine(elsewhere, "a.txt")));
        Write("piped/a.txt", "a");
        Pipe("piped/pipe");
        Assert.Throws<IOException>(() => FileOperations.Move(At("piped"), Path.Combine(elsewhere, "piped")));
        Assert.Equal(["a.txt", "piped"], Names());
        Assert.Equal(["a.txt", "pipe"], Names("piped"));
        Assert.Equal(["a.txt", "lib", "link"], [.. Directory.EnumerateFileSystemEntries(elsewhere).Select(Path.GetFileName).Order(StringComparer.Ordinal)!]);
    }

    /**
    * <summary>
    * Deleting a folder deletes what is in it, and a link only itself, never what it leads to.
    * </summary>
    */
    [Fact]
    public void DeletingALinkLeavesWhatItLeadsTo()
    {
        Write("kept/a.txt", "a");
        Write("src/deep/b.txt", "b");
        Link("src/link", "../kept");
        Link("folder", "kept");
        Link("file", "kept/a.txt");
        Link("nowhere", "missing");

        foreach (string path in new[] { "src", "folder", "file", "nowhere" })
        {
            FileOperations.Delete(At(path));
        }

        Assert.Equal(["kept"], Names());
        Assert.Equal("a", Read("kept/a.txt"));
        Assert.Equal("src no longer exists.", Assert.Throws<FileNotFoundException>(() => FileOperations.Delete(At("src"))).Message);
    }

    /**
    * <summary>
    * A copy's name goes before the extension of a file, after the whole name of a folder or
    * of a file that has none, and is numbered from the second.
    * </summary>
    */
    [Fact]
    public void CopiesAreNamedAfterTheOriginal()
    {
        Write("a.tar.gz", string.Empty);
        Write(".gitignore", string.Empty);
        Write("Makefile", string.Empty);
        Directory.CreateDirectory(At("v1.2"));
        Assert.Equal("a.tar copy.gz", FileOperations.CopyName(At("a.tar.gz")));
        Assert.Equal(".gitignore copy", FileOperations.CopyName(At(".gitignore")));
        Assert.Equal("Makefile copy", FileOperations.CopyName(At("Makefile")));
        Assert.Equal("v1.2 copy", FileOperations.CopyName(At("v1.2")));

        Write("Makefile copy", string.Empty);
        Assert.Equal("Makefile copy 2", FileOperations.CopyName(At("Makefile")));
        Write("Makefile copy 2", string.Empty);
        Assert.Equal("Makefile copy 3", FileOperations.CopyName(At("Makefile")));
    }

    /**
    * <summary>
    * The full path of something in the test's folder.
    * </summary>
    * <param name="path">Its path from the folder, with / between folders.</param>
    * <returns>The full path.</returns>
    */
    private string At(string path)
    {
        return Path.Combine(_folder, path.Replace('/', Path.DirectorySeparatorChar));
    }

    /**
    * <summary>
    * The names in a folder, in order, hidden ones too.
    * </summary>
    * <param name="path">The folder, from the test's; empty for that.</param>
    * <returns>The names.</returns>
    */
    private string[] Names(string path = "")
    {
        return [.. Directory.EnumerateFileSystemEntries(At(path)).Select(entry => Path.GetFileName(entry)).Order(StringComparer.Ordinal)];
    }

    /**
    * <summary>
    * Reads a file.
    * </summary>
    * <param name="path">Its path from the test's folder.</param>
    * <returns>Its text.</returns>
    */
    private string Read(string path)
    {
        return File.ReadAllText(At(path));
    }

    /**
    * <summary>
    * Writes a file, making the folders on its way.
    * </summary>
    * <param name="path">Its path from the test's folder.</param>
    * <param name="text">Its text.</param>
    */
    private void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(At(path))!);
        File.WriteAllText(At(path), text);
    }

    /**
    * <summary>
    * Makes a symbolic link, skipping the test on Windows.
    * </summary>
    * <param name="path">Its path from the test's folder.</param>
    * <param name="target">What it leads to.</param>
    */
    private void Link(string path, string target)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Creating symbolic links on Windows needs developer mode.");
        File.CreateSymbolicLink(At(path), target);
    }

    /**
    * <summary>
    * Makes a named pipe.
    * </summary>
    * <param name="path">Its path from the test's folder.</param>
    */
    private void Pipe(string path)
    {
        using Process mkfifo = Process.Start("mkfifo", [At(path)]);
        mkfifo.WaitForExit();
        Assert.Equal(0, mkfifo.ExitCode);
    }

    /**
    * <summary>
    * Makes a folder on another file system, skipping the test where there is none.
    * </summary>
    * <returns>The folder.</returns>
    */
    private string Elsewhere()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux() && Directory.Exists(SharedMemory), $"There is no {SharedMemory}.");
        _elsewhere = Path.Combine(SharedMemory, Path.GetFileName(_folder));
        Directory.CreateDirectory(_elsewhere);
        using Process stat = Process.Start(new ProcessStartInfo("stat", ["-c", "%d", _folder, _elsewhere]) { RedirectStandardOutput = true })!;
        string[] devices = stat.StandardOutput.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.SkipWhen(devices is [string here, string there] && here == there, $"{SharedMemory} is on the temporary folder's file system.");
        return _elsewhere;
    }

    /**
    * <summary>
    * Whether the user can read a file.
    * </summary>
    * <param name="path">Its full path.</param>
    * <returns>True when it opens.</returns>
    */
    private static bool CanRead(string path)
    {
        try
        {
            using FileStream stream = File.OpenRead(path);
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }
}

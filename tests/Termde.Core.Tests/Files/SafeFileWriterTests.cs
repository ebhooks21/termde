/**
* SafeFileWriterTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for safe saves: new files, replacing files while readers keep the old
* contents, keeping permissions, writing through symbolic links, writing hard-linked files
* and files in folders that cannot be written in place, refusing read-only files, and
* leaving no temporary files behind.
*/

using System.Diagnostics;
using System.Runtime.Versioning;
using Termde.Core.Files;

namespace Termde.Core.Tests.Files;

/**
* <summary>
* Tests for <see cref="SafeFileWriter"/>.
* </summary>
*/
public sealed class SafeFileWriterTests : IDisposable
{
    /** <summary>A folder for the test's files.</summary> */
    private readonly string _folder = Directory.CreateTempSubdirectory("termde-save-").FullName;

    /**
    * <summary>
    * A new file is created with the contents.
    * </summary>
    */
    [Fact]
    public void NewFilesAreCreated()
    {
        string path = Path.Combine(_folder, "new.txt");

        Write(path, "hello");

        Assert.Equal("hello", File.ReadAllText(path));
        Assert.Equal(["new.txt"], Names());
    }

    /**
    * <summary>
    * A file is replaced in one rename: a reader that opened it first still reads the old
    * contents, and a longer file becomes shorter.
    * </summary>
    */
    [Fact]
    public void FilesAreReplacedWhole()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows does not replace a file that is open.");
        string path = Path.Combine(_folder, "a.txt");
        File.WriteAllText(path, "the old contents");
        using FileStream reader = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

        Write(path, "new");

        Assert.Equal("new", File.ReadAllText(path));
        using StreamReader old = new(reader);
        Assert.Equal("the old contents", old.ReadToEnd());
        Assert.Equal(["a.txt"], Names());
    }

    /**
    * <summary>
    * The replacement keeps the file's permissions.
    * </summary>
    */
    [Fact]
    [UnsupportedOSPlatform("windows")]
    public void PermissionsAreKept()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has no Unix permissions.");
        string path = Path.Combine(_folder, "script.sh");
        File.WriteAllText(path, "echo old");
        UnixFileMode mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute;
        File.SetUnixFileMode(path, mode);

        Write(path, "echo new");

        Assert.Equal(mode, File.GetUnixFileMode(path));
        Assert.Equal("echo new", File.ReadAllText(path));
    }

    /**
    * <summary>
    * Saving through a symbolic link writes the file it leads to and keeps the link.
    * </summary>
    */
    [Fact]
    public void SymbolicLinksAreKept()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Creating symbolic links on Windows needs developer mode.");
        Directory.CreateDirectory(Path.Combine(_folder, "real"));
        string target = Path.Combine(_folder, "real", "a.txt");
        string link = Path.Combine(_folder, "link.txt");
        File.WriteAllText(target, "old");
        File.CreateSymbolicLink(link, target);

        Write(link, "new");

        Assert.Equal(target, new FileInfo(link).ResolveLinkTarget(returnFinalTarget: true)?.FullName);
        Assert.Equal("new", File.ReadAllText(target));
        Assert.Equal(["a.txt"], Names("real"));
    }

    /**
    * <summary>
    * A file with other hard links is written in place, so every name still sees the same file.
    * </summary>
    */
    [Fact]
    public void HardLinksAreKept()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Hard links are counted on Linux.");
        string path = Path.Combine(_folder, "a.txt");
        string other = Path.Combine(_folder, "b.txt");
        File.WriteAllText(path, "the old contents");
        Run("ln", path, other);

        Write(path, "new");

        Assert.Equal("new", File.ReadAllText(other));
        Assert.Equal(["a.txt", "b.txt"], Names());
    }

    /**
    * <summary>
    * A file in a folder that cannot be written is written in place.
    * </summary>
    */
    [Fact]
    [UnsupportedOSPlatform("windows")]
    public void FilesInLockedFoldersAreWrittenInPlace()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has no Unix permissions.");
        string folder = Path.Combine(_folder, "locked");
        string path = Path.Combine(folder, "a.txt");
        Directory.CreateDirectory(folder);
        File.WriteAllText(path, "the old contents");
        File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            Assert.SkipWhen(CanCreate(folder), "The user can write any folder, as root can.");

            Write(path, "new");

            Assert.Equal("new", File.ReadAllText(path));
            Assert.Equal(["a.txt"], Names("locked"));
        }
        finally
        {
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    /**
    * <summary>
    * A read-only file is refused, though its folder could be written, and keeps its contents.
    * </summary>
    */
    [Fact]
    public void ReadOnlyFilesAreRefused()
    {
        string path = Path.Combine(_folder, "a.txt");
        File.WriteAllText(path, "old");
        MakeReadOnly(path);
        Assert.SkipUnless(SafeFileWriter.IsReadOnly(path), "The user can write any file, as root can.");

        UnauthorizedAccessException exception = Assert.Throws<UnauthorizedAccessException>(() => Write(path, "new"));

        Assert.Equal($"{path} is read-only.", exception.Message);
        Assert.Equal("old", File.ReadAllText(path));
        Assert.Equal(["a.txt"], Names());
    }

    /**
    * <summary>
    * A write that fails leaves the file as it was, and no temporary file.
    * </summary>
    */
    [Fact]
    public void FailedWritesLeaveTheFile()
    {
        string path = Path.Combine(_folder, "a.txt");
        File.WriteAllText(path, "old");

        Assert.Throws<InvalidOperationException>(() => SafeFileWriter.Write(path, stream =>
        {
            stream.Write("partial"u8);
            throw new InvalidOperationException("The disk is full.");
        }));

        Assert.Equal("old", File.ReadAllText(path));
        Assert.Equal(["a.txt"], Names());
    }

    /**
    * <summary>
    * Removes the test's files.
    * </summary>
    */
    public void Dispose()
    {
        foreach (string file in Directory.EnumerateFiles(_folder, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(_folder, recursive: true);
    }

    /**
    * <summary>
    * Makes a file read-only, as the system does.
    * </summary>
    * <param name="path">The file.</param>
    */
    internal static void MakeReadOnly(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            File.SetAttributes(path, FileAttributes.ReadOnly);
        }
        else
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
        }
    }

    /**
    * <summary>
    * Writes text to a file safely.
    * </summary>
    * <param name="path">The file.</param>
    * <param name="text">The text.</param>
    */
    private static void Write(string path, string text)
    {
        SafeFileWriter.Write(path, stream => stream.Write(System.Text.Encoding.UTF8.GetBytes(text)));
    }

    /**
    * <summary>
    * Whether the user can create files in a folder.
    * </summary>
    * <param name="folder">The folder.</param>
    * <returns>True when they can.</returns>
    */
    private static bool CanCreate(string folder)
    {
        try
        {
            string probe = Path.Combine(folder, "probe");
            File.WriteAllText(probe, string.Empty);
            File.Delete(probe);
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    /**
    * <summary>
    * Runs a program and waits for it.
    * </summary>
    * <param name="program">The program.</param>
    * <param name="arguments">Its arguments.</param>
    */
    private static void Run(string program, params string[] arguments)
    {
        using Process process = Process.Start(new ProcessStartInfo(program, arguments)) ?? throw new InvalidOperationException($"{program} did not start.");
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }

    /**
    * <summary>
    * Lists the names of the files in a folder of the test's.
    * </summary>
    * <param name="folder">The folder, relative to the test's, or empty for its own.</param>
    * <returns>The names, sorted.</returns>
    */
    private string[] Names(string folder = "")
    {
        return [.. Directory.EnumerateFiles(Path.Combine(_folder, folder)).Select(Path.GetFileName).Order(StringComparer.Ordinal)!];
    }
}

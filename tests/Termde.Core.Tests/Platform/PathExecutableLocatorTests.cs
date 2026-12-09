/**
* PathExecutableLocatorTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for PathExecutableLocator: searching PATH, execute permissions, names with
* a directory, relative PATH entries, and PATHEXT on Windows.
*/

using Termde.Core.Platform.Processes;

namespace Termde.Core.Tests.Platform;

/**
* <summary>
* Tests for <see cref="PathExecutableLocator"/>, each with its own PATH pointing at a
* temporary directory of test files.
* </summary>
*/
public sealed class PathExecutableLocatorTests : IDisposable
{
    /** <summary>A temporary directory for the test files, deleted after each test.</summary> */
    private readonly string _directory = Directory.CreateTempSubdirectory("termde-locator-").FullName;

    /**
    * <summary>
    * Deletes the temporary directory.
    * </summary>
    */
    public void Dispose()
    {
        Directory.Delete(_directory, recursive: true);
    }

    /**
    * <summary>
    * An executable file in a PATH directory is found, with its full path; the first
    * directory that has it wins.
    * </summary>
    */
    [Fact]
    public void FindsAnExecutableInPath()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Uses Unix permissions.");
        string tool = CreateFile("tool", executable: true);
        string other = Directory.CreateDirectory(Path.Combine(_directory, "other")).FullName;
        File.Copy(tool, Path.Combine(other, "tool"));

        PathExecutableLocator locator = WithPath(_directory, other);

        Assert.Equal(tool, locator.Find("tool"));
    }

    /**
    * <summary>
    * Files without an execute permission, directories, and missing names are not found.
    * </summary>
    */
    [Fact]
    public void IgnoresNonExecutables()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Uses Unix permissions.");
        CreateFile("notes", executable: false);
        Directory.CreateDirectory(Path.Combine(_directory, "folder"));

        PathExecutableLocator locator = WithPath(_directory);

        Assert.Null(locator.Find("notes"));
        Assert.Null(locator.Find("folder"));
        Assert.Null(locator.Find("missing"));
    }

    /**
    * <summary>
    * A name with a directory is checked as given, not searched for.
    * </summary>
    */
    [Fact]
    public void NameWithDirectoryIsNotSearched()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Uses Unix permissions.");
        string tool = CreateFile("tool", executable: true);

        PathExecutableLocator locator = WithPath();

        Assert.Equal(tool, locator.Find(tool));
        Assert.Null(locator.Find(Path.Combine(_directory, "missing")));
    }

    /**
    * <summary>
    * Relative PATH entries (including ".") are skipped, so a project cannot plant a program
    * that termde would run instead of the real one.
    * </summary>
    */
    [Fact]
    public void RelativePathEntriesAreSkipped()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Uses Unix permissions.");
        CreateFile("tool", executable: true);
        string relative = Path.GetRelativePath(Environment.CurrentDirectory, _directory);

        Assert.Null(WithPath(relative, ".").Find("tool"));
    }

    /**
    * <summary>
    * On Windows, the PATHEXT extensions are tried.
    * </summary>
    */
    [Fact]
    public void WindowsTriesPathExtensions()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "PATHEXT is used on Windows only.");
        string script = CreateFile("tool.CMD", executable: false);

        PathExecutableLocator locator = new(name => name switch
        {
            "PATH" => _directory,
            "PATHEXT" => ".EXE;.CMD",
            _ => null,
        });

        Assert.Equal(script, locator.Find("tool"), ignoreCase: true);
    }

    /**
    * <summary>
    * Creates a test file in the temporary directory.
    * </summary>
    * <param name="name">The file name.</param>
    * <param name="executable">True to give it execute permission (Unix only).</param>
    * <returns>Its full path.</returns>
    */
    private string CreateFile(string name, bool executable)
    {
        string path = Path.Combine(_directory, name);
        File.WriteAllText(path, "#!/bin/sh\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, executable ? UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute : UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        return path;
    }

    /**
    * <summary>
    * Creates a locator whose PATH holds the given directories.
    * </summary>
    * <param name="directories">The PATH entries.</param>
    * <returns>The locator.</returns>
    */
    private static PathExecutableLocator WithPath(params string[] directories)
    {
        string path = string.Join(Path.PathSeparator, directories);
        return new PathExecutableLocator(name => name == "PATH" ? path : null);
    }
}

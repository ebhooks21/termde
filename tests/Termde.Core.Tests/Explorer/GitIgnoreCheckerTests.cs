/**
* GitIgnoreCheckerTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for finding what git ignores with the real git: patterns for files and
* folders, names with spaces, accents, and git's pattern characters, tracked files never
* ignored, the repository's own hook not run, a folder outside any repository, and git not
* installed. Skipped where git is not installed.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Termde.Core.Explorer;
using Termde.Core.Platform.Processes;

namespace Termde.Core.Tests.Explorer;

/**
* <summary>
* Tests for <see cref="GitIgnoreChecker"/>, on real repositories.
* </summary>
*/
public sealed class GitIgnoreCheckerTests : IDisposable
{
    /** <summary>A folder for the test's repository.</summary> */
    private readonly string _folder = Directory.CreateTempSubdirectory("termde-ignore-").FullName;

    /** <summary>Runs git.</summary> */
    private readonly ProcessRunner _processes = new(new PathExecutableLocator(), NullLogger<ProcessRunner>.Instance);

    /** <summary>Deletes the test's folder.</summary> */
    public void Dispose()
    {
        Directory.Delete(_folder, recursive: true);
    }

    /**
    * <summary>
    * The names git ignores come back, by file and folder patterns, in the folder and below
    * it, whatever characters they have, and everything in an ignored folder; a tracked file
    * is not ignored even when a pattern matches it or its folder, and nor is that folder.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task IgnoredNamesComeBack()
    {
        await GitAsync("init", "-q");
        Directory.CreateDirectory(Path.Combine(_folder, "bin"));
        Directory.CreateDirectory(Path.Combine(_folder, "src", "obj"));
        Directory.CreateDirectory(Path.Combine(_folder, "out"));
        File.WriteAllText(Path.Combine(_folder, ".gitignore"), "bin/\n*.log\nobj/\nout/\n");
        foreach (string name in new[] { "a.log", "b.txt", "with space.log", "é.log", "kept.log", Path.Combine("src", "c.cs") })
        {
            File.WriteAllText(Path.Combine(_folder, name), string.Empty);
        }

        File.WriteAllText(Path.Combine(_folder, "bin", "app.dll"), string.Empty);
        File.WriteAllText(Path.Combine(_folder, "out", "app.dll"), string.Empty);
        File.WriteAllText(Path.Combine(_folder, "out", "kept.txt"), string.Empty);
        await GitAsync("add", "-f", "kept.log", Path.Combine("out", "kept.txt"));
        GitIgnoreChecker checker = new(_processes, NullLogger<GitIgnoreChecker>.Instance);
        CancellationToken cancel = TestContext.Current.CancellationToken;

        IReadOnlySet<string> root = await checker.GetIgnoredAsync(_folder, [".gitignore", "a.log", "b.txt", "bin", "kept.log", "out", "src", "with space.log", "é.log"], cancel);
        Assert.Equal(["a.log", "bin", "with space.log", "é.log"], root.Order(StringComparer.Ordinal));
        IReadOnlySet<string> below = await checker.GetIgnoredAsync(Path.Combine(_folder, "src"), ["c.cs", "obj"], cancel);
        Assert.Equal(["obj"], below);
        Assert.Equal(["app.dll"], await checker.GetIgnoredAsync(Path.Combine(_folder, "bin"), ["app.dll"], cancel));
        Assert.Equal(["app.dll"], await checker.GetIgnoredAsync(Path.Combine(_folder, "out"), ["app.dll", "kept.txt"], cancel));
        Assert.Empty(await checker.GetIgnoredAsync(Path.Combine(_folder, "src"), ["c.cs"], cancel));
        Assert.Empty(await checker.GetIgnoredAsync(_folder, [], cancel));
    }

    /**
    * <summary>
    * A name git would read as a pattern with an option it does not know, which makes it fail,
    * is taken as a name, so the folder's other names are still checked.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task NamesAreNotPatterns()
    {
        await GitAsync("init", "-q");
        File.WriteAllText(Path.Combine(_folder, ".gitignore"), "*.log\n");
        GitIgnoreChecker checker = new(_processes, NullLogger<GitIgnoreChecker>.Instance);

        IReadOnlySet<string> ignored = await checker.GetIgnoredAsync(_folder, [":(x)a.log", ":!b.log", "*.log", "-c.log", "[d].txt"], TestContext.Current.CancellationToken);
        Assert.Equal(["*.log", "-c.log", ":!b.log", ":(x)a.log"], ignored.Order(StringComparer.Ordinal));
    }

    /**
    * <summary>
    * Asking git does not run the command a repository's own configuration names as its
    * fsmonitor hook, so showing a folder runs none of its code (findings/0039).
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task TheRepositorysHookIsNotRun()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("The hook is a shell script.");
            return;
        }

        await GitAsync("init", "-q");
        File.WriteAllText(Path.Combine(_folder, ".gitignore"), "*.log\n");
        await GitAsync("add", ".gitignore");
        string ran = Path.Combine(_folder, "ran");
        string hook = Path.Combine(_folder, "hook.sh");
        File.WriteAllText(hook, $"#!/bin/sh\ntouch '{ran}'\n");
        File.SetUnixFileMode(hook, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        await GitAsync("config", "core.fsmonitor", hook);
        GitIgnoreChecker checker = new(_processes, NullLogger<GitIgnoreChecker>.Instance);

        Assert.Equal(["a.log"], await checker.GetIgnoredAsync(_folder, ["a.log", "b.txt"], TestContext.Current.CancellationToken));
        Assert.False(File.Exists(ran));
    }

    /**
    * <summary>
    * Outside any repository nothing is ignored; without git, nothing is, and git is not
    * looked for again.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task NoRepositoryOrNoGitIgnoresNothing()
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        GitIgnoreChecker checker = new(_processes, NullLogger<GitIgnoreChecker>.Instance);
        string outside = Directory.CreateDirectory(Path.Combine(_folder, "outside")).FullName;
        File.WriteAllText(Path.Combine(outside, ".gitignore"), "*\n");
        if (IsInRepository(outside))
        {
            Assert.Skip("The temporary folder is inside a git repository.");
        }

        Assert.Empty(await checker.GetIgnoredAsync(outside, [".gitignore", "x"], cancel));

        CountingRunner missing = new();
        GitIgnoreChecker withoutGit = new(missing, NullLogger<GitIgnoreChecker>.Instance);
        Assert.Empty(await withoutGit.GetIgnoredAsync(_folder, ["x"], cancel));
        Assert.Empty(await withoutGit.GetIgnoredAsync(_folder, ["y"], cancel));
        Assert.Equal(1, missing.Runs);
    }

    /**
    * <summary>
    * Runs git in the test's folder, skipping the test when git is not installed.
    * </summary>
    * <param name="arguments">Its arguments.</param>
    * <returns>A task that completes when git has.</returns>
    */
    private async Task GitAsync(params string[] arguments)
    {
        if (new PathExecutableLocator().Find("git") is null)
        {
            Assert.Skip("git is not installed.");
        }

        ProcessResult result = await _processes.RunAsync(new ProcessRequest { FileName = "git", Arguments = arguments, WorkingDirectory = _folder }, TestContext.Current.CancellationToken);
        Assert.True(result.ExitCode == 0, result.StandardError);
    }

    /**
    * <summary>
    * Whether a folder is inside a repository, as when the temporary folder is.
    * </summary>
    * <param name="folder">The folder.</param>
    * <returns>True when a folder above it has a .git.</returns>
    */
    private static bool IsInRepository(string folder)
    {
        for (DirectoryInfo? current = new(folder); current is not null; current = current.Parent)
        {
            if (Path.Exists(Path.Combine(current.FullName, ".git")))
            {
                return true;
            }
        }

        return false;
    }

    /**
    * <summary>
    * A runner without git, counting how often it is asked.
    * </summary>
    */
    private sealed class CountingRunner : IProcessRunner
    {
        /** <summary>How often a program was run.</summary> */
        public int Runs { get; private set; }

        /** <inheritdoc/> */
        public Task<ProcessResult> RunAsync(ProcessRequest request, CancellationToken cancellationToken)
        {
            Runs++;
            throw new FileNotFoundException("not found", request.FileName);
        }

        /** <inheritdoc/> */
        public Task<ProcessResult> StreamAsync(ProcessRequest request, Action<ProcessOutputLine> onOutput, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }
    }
}

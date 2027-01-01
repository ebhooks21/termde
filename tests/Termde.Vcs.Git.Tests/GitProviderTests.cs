/**
* GitProviderTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests reading repositories made by the git installed on the system.
*/

using System.Runtime.Versioning;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Termde.Core.Platform.Processes;
using Termde.Sdk.VersionControl;

namespace Termde.Vcs.Git.Tests;

/**
* <summary>
* Tests for <see cref="GitProvider"/>, <see cref="GitRunner"/>, and <see cref="GitStatusReader"/>.
* </summary>
*/
public sealed class GitProviderTests : IDisposable
{
    /** <summary>A folder with the repository and what is beside it.</summary> */
    private readonly string _folder = Directory.CreateTempSubdirectory("termde-git-").FullName;

    /** <summary>Runs git for the tests and the provider.</summary> */
    private readonly ProcessRunner _processes = new(new PathExecutableLocator(), NullLogger<ProcessRunner>.Instance);

    /** <summary>Answers git's questions; no test here has any.</summary> */
    private readonly GitAskpass _askpass = new("/nowhere", null!, null!, NullLogger<GitAskpass>.Instance);

    /** <summary>The provider.</summary> */
    private readonly GitProvider _git;

    /** <summary>Creates the provider, and a folder for the repository.</summary> */
    public GitProviderTests()
    {
        Root = Directory.CreateDirectory(Path.Combine(_folder, "repository")).FullName;
        _git = new GitProvider(new GitRunner(_processes, _processes, NullLogger<GitRunner>.Instance), _askpass);
    }

    /** <summary>The repository's folder.</summary> */
    private string Root { get; }

    /** <summary>Stops what a test waits for when it is canceled.</summary> */
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /** <inheritdoc/> */
    public void Dispose()
    {
        _askpass.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    /** <summary>A folder in no repository has none; one in a repository has it, from any folder below, before the first commit too.</summary> */
    [Fact]
    public async Task ARepositoryIsFoundFromBelow()
    {
        Assert.Null(await _git.FindAsync(Root, true, Cancellation));
        await GitAsync("init", "-b", "main");
        string below = Directory.CreateDirectory(Path.Combine(Root, "a b", "c")).FullName;
        Repository repository = (await _git.FindAsync(below, true, Cancellation))!;
        Assert.Equal(new Repository(Root, true), repository);
        Assert.Null(await _git.FindAsync(Path.Combine(Root, ".git"), true, Cancellation));

        RepositoryStatus status = (await _git.GetStatusAsync(repository, Cancellation))!;
        Assert.Equal(new BranchStatus("main", null), status.Branch);
        Assert.Empty(status.Changes);
        Assert.Contains(Path.Combine(Root, ".git"), status.WatchedFolders);
    }

    /** <summary>A folder opened through a symbolic link has its files under the link.</summary> */
    [Fact]
    public async Task ALinkedFolderKeepsItsPath()
    {
        await GitAsync("init");
        Directory.CreateDirectory(Path.Combine(Root, "below"));
        string link = Path.Combine(_folder, "link");
        Directory.CreateSymbolicLink(link, Root);
        Assert.Equal(link, (await _git.FindAsync(Path.Combine(link, "below"), true, Cancellation))!.Root);

        // Through one to the inside, the way up is not the way in
        string inside = Path.Combine(_folder, "inside");
        Directory.CreateSymbolicLink(inside, Path.Combine(Root, "below"));
        Assert.Equal(Root, (await _git.FindAsync(inside, true, Cancellation))!.Root);
    }

    /** <summary>Every kind of change is read, with names of any characters.</summary> */
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ChangesAreRead(bool isTrusted)
    {
        await GitAsync("init", "-b", "main");
        foreach (string name in new[] { "same", "edited é", "staged", "both", "gone", "old name\nwith a line", "dir/deep" })
        {
            Write(name, $"{name}\nsome\nmore\nlines\n");
        }

        await CommitAsync("one");
        Write("edited é", "edited\n");
        Write("staged", "staged\n");
        Write("both", "both\n");
        Write("added", "added\n");
        await GitAsync("add", "staged", "both", "added");
        Write("both", "again\n");
        File.Delete(Path.Combine(Root, "gone"));
        await GitAsync("mv", "--", "old name\nwith a line", "-new");
        Write("unknown \"file\"", "");
        Write("folder/unknown", "");

        RepositoryStatus status = await StatusAsync(isTrusted);
        Assert.Equal(
            [
                "-new R_", "added A_", "both MM", "edited é _M", "folder/ _U", "gone _D", "staged M_", "unknown \"file\" _U",
            ],
            status.Changes.Select(change => $"{change.Path[(Root.Length + 1)..]} {Letter(change.Staged)}{Letter(change.Unstaged)}").Order(StringComparer.Ordinal));
        Assert.Equal(Path.Combine(Root, "old name\nwith a line"), status.Changes.Single(change => change.Staged == FileChangeKind.Renamed).OriginalPath);
        Assert.Equal(40, status.Branch.Commit!.Length);

        static string Letter(FileChangeKind? kind)
        {
            return kind?.ToString()[..1] ?? "_";
        }
    }

    /** <summary>A branch has what it follows and how far apart they are; a commit checked out has no name; a conflict is told.</summary> */
    [Fact]
    public async Task TheBranchIsRead()
    {
        await GitAsync("init", "-b", "main");
        Write("a", "one\n");
        await CommitAsync("one");
        string other = Path.Combine(_folder, "other");
        await GitAsync("clone", "-q", Root, other);
        Write("a", "two\n");
        await CommitAsync("two");
        string here = Root;

        await RunAsync(other, "checkout", "-q", "-b", "feature/x", "--track", "origin/main");
        await File.WriteAllTextAsync(Path.Combine(other, "a"), "three\n", Cancellation);
        await RunAsync(other, "commit", "-qam", "three");
        await RunAsync(other, "fetch", "-q");
        Repository repository = (await _git.FindAsync(other, true, Cancellation))!;
        RepositoryStatus status = (await _git.GetStatusAsync(repository, Cancellation))!;
        Assert.Equal(("feature/x", "origin/main", 1, 1), (status.Branch.Name, status.Branch.Upstream, status.Branch.Ahead, status.Branch.Behind));
        Assert.Contains(Path.Combine(other, ".git", "refs", "heads", "feature"), status.WatchedFolders);
        Assert.Contains(Path.Combine(other, ".git", "refs", "remotes", "origin"), status.WatchedFolders);

        await _processes.RunAsync(Request(other, "merge", "origin/main"), Cancellation);
        status = (await _git.GetStatusAsync(repository, Cancellation))!;
        Assert.Equal(FileChangeKind.Conflicted, Assert.Single(status.Changes).Kind);
        Assert.Null(await _git.GetFileAsync(repository, Path.Combine(other, "a"), FileVersion.Staged, Cancellation));
        await RunAsync(other, "merge", "--abort");
        await RunAsync(other, "checkout", "-q", "--detach");
        Assert.Null((await _git.GetStatusAsync(repository, Cancellation))!.Branch.Name);

        // Another work tree keeps its own index and head, and shares the branches
        string tree = Path.Combine(_folder, "tree");
        await GitAsync("worktree", "add", "-q", "-b", "second", tree);
        status = (await _git.GetStatusAsync((await _git.FindAsync(tree, true, Cancellation))!, Cancellation))!;
        Assert.Equal("second", status.Branch.Name);
        Assert.Contains(Path.Combine(here, ".git", "worktrees", "tree"), status.WatchedFolders);
        Assert.Contains(Path.Combine(here, ".git", "refs", "heads"), status.WatchedFolders);
    }

    /** <summary>A file's base is what is staged, byte for byte as it would be on disk; an unknown file has none.</summary> */
    [Fact]
    public async Task ABaseIsWhatIsStaged()
    {
        await GitAsync("init");
        byte[] latin = [0xE9, 0x0A, 0x00, 0xFF, 0x0A];
        await File.WriteAllBytesAsync(Path.Combine(Root, "latin"), latin, Cancellation);
        Write(".gitattributes", "*.win text eol=crlf\n");
        Write("dir/a.win", "one\r\ntwo\r\n");
        await GitAsync("add", ".");
        await File.WriteAllBytesAsync(Path.Combine(Root, "latin"), [1], Cancellation);
        foreach (bool isTrusted in new[] { true, false })
        {
            Repository repository = (await _git.FindAsync(Root, isTrusted, Cancellation))!;
            Assert.Equal(latin, await _git.GetFileAsync(repository, Path.Combine(Root, "latin"), FileVersion.Staged, Cancellation));
            Assert.Equal("one\r\ntwo\r\n", Encoding.UTF8.GetString((await _git.GetFileAsync(repository, Path.Combine(Root, "dir", "a.win"), FileVersion.Staged, Cancellation))!));
            Assert.Null(await _git.GetFileAsync(repository, Path.Combine(Root, "unknown"), FileVersion.Staged, Cancellation));
        }
    }

    /** <summary>A repository that is not trusted has nothing run that its configuration names, though git itself would; one that is has.</summary> */
    [Fact]
    [UnsupportedOSPlatform("windows")]
    public async Task AnUntrustedRepositoryRunsNothing()
    {
        string ran = Path.Combine(_folder, "ran");
        string script = Path.Combine(_folder, "script.sh");
        await File.WriteAllTextAsync(script, $"#!/bin/sh\necho \"$1\" >> '{ran}'\n[ \"$1\" = hook ] || cat\n", Cancellation);
        File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        string sub = Path.Combine(_folder, "sub");
        Directory.CreateDirectory(sub);
        await RunAsync(sub, "init", "-q");
        await File.WriteAllTextAsync(Path.Combine(sub, "x"), "x\n", Cancellation);
        await RunAsync(sub, "add", ".");
        await RunAsync(sub, "commit", "-qm", "x");

        await GitAsync("init", "-q");
        Write(".gitattributes", "*.a filter=plain\n*.b filter=odd=name.d\n");
        Write("one.a", "one\n");
        Write("two.b", "two\n");
        await GitAsync("-c", "protocol.file.allow=always", "submodule", "--quiet", "add", sub, "module");
        await CommitAsync("one");

        // Set by the repository itself, one through a file it includes
        await GitAsync("config", "core.fsmonitor", $"{script} monitor");
        string hooks = Directory.CreateDirectory(Path.Combine(_folder, "hooks")).FullName;
        await File.WriteAllTextAsync(Path.Combine(hooks, "post-index-change"), $"#!/bin/sh\n'{script}' hook\n", Cancellation);
        File.SetUnixFileMode(Path.Combine(hooks, "post-index-change"), UnixFileMode.UserRead | UnixFileMode.UserExecute);
        await GitAsync("config", "core.hooksPath", hooks);
        await GitAsync("config", "filter.plain.clean", $"{script} clean");
        await GitAsync("config", "filter.plain.smudge", $"{script} smudge");
        await GitAsync("config", "filter.plain.required", "true");
        await File.WriteAllTextAsync(Path.Combine(_folder, "more"), $"[filter \"odd=name.d\"]\n\tclean = {script} included\n\tsmudge = {script} included\n", Cancellation);
        await GitAsync("config", "include.path", Path.Combine(_folder, "more"));
        await File.AppendAllTextAsync(Path.Combine(Root, ".git", "modules", "module", "config"), $"[core]\n\tfsmonitor = {script} module\n", Cancellation);
        File.Delete(ran);

        // Of the same size but newer, so git reads them to tell
        Write("one.a", "eno\n");
        Write("two.b", "owt\n");
        await File.WriteAllTextAsync(Path.Combine(Root, "module", "x"), "y\n", Cancellation);

        RepositoryStatus status = await StatusAsync(isTrusted: false);
        Assert.Equal(["one.a", "two.b"], status.Changes.Select(change => Path.GetFileName(change.Path)).Order(StringComparer.Ordinal));
        Repository repository = (await _git.FindAsync(Root, false, Cancellation))!;
        Assert.Equal("one\n"u8.ToArray(), await _git.GetFileAsync(repository, Path.Combine(Root, "one.a"), FileVersion.Staged, Cancellation));
        Assert.Equal("two\n"u8.ToArray(), await _git.GetFileAsync(repository, Path.Combine(Root, "two.b"), FileVersion.Staged, Cancellation));
        Assert.False(File.Exists(ran), File.Exists(ran) ? await File.ReadAllTextAsync(ran, Cancellation) : string.Empty);

        status = await StatusAsync(isTrusted: true);
        Assert.Equal(3, status.Changes.Count);
        string[] names = [.. (await File.ReadAllLinesAsync(ran, Cancellation)).Distinct().Order(StringComparer.Ordinal)];
        Assert.Equal(["clean", "included", "module", "monitor"], names);
    }

    /** <summary>Reading a repository leaves its index as it is, so it does not look changed by being read.</summary> */
    [Fact]
    public async Task ReadingWritesNothing()
    {
        await GitAsync("init");
        Write("a", "one\n");
        await CommitAsync("one");
        string index = Path.Combine(Root, ".git", "index");
        File.SetLastWriteTimeUtc(Path.Combine(Root, "a"), DateTime.UtcNow.AddHours(-1));
        byte[] before = await File.ReadAllBytesAsync(index, Cancellation);
        Assert.Empty((await StatusAsync(isTrusted: true)).Changes);
        Assert.Equal(before, await File.ReadAllBytesAsync(index, Cancellation));
    }

    /** <summary>Files are staged, unstaged, and put back by name, whatever the name is, a deleted, a renamed, and a new one among them, before the first commit too.</summary> */
    [Fact]
    public async Task FilesAreStagedAndBack()
    {
        await GitAsync("init", "-b", "main");
        Repository repository = (await _git.FindAsync(Root, true, Cancellation))!;
        Write("*.txt", "star\n");
        Write("a.txt", "a\n");
        Write("new/b\nc", "b\n");
        Assert.Equal(["*.txt _U", "a.txt _U", "new/ _U"], await ChangesAsync());
        Assert.Equal([Path.Combine(Root, "new", "b\nc")], await _git.GetUntrackedFilesAsync(repository, Path.Combine(Root, "new") + "/", Cancellation));

        // A name is no pattern
        Assert.Equal(new OperationResult(true, ""), await _git.StageAsync(repository, [Path.Combine(Root, "*.txt")], Cancellation));
        Assert.Equal(["*.txt A_", "a.txt _U", "new/ _U"], await ChangesAsync());
        Assert.True((await _git.UnstageAsync(repository, [Path.Combine(Root, "*.txt")], Cancellation)).Succeeded);
        Assert.Equal(["*.txt _U", "a.txt _U", "new/ _U"], await ChangesAsync());
        Assert.True((await _git.StageAsync(repository, [Path.Combine(Root, "*.txt"), Path.Combine(Root, "a.txt"), Path.Combine(Root, "new") + "/"], Cancellation)).Succeeded);
        await SetUserAsync();
        Assert.Equal(new OperationResult(true, ""), await _git.CommitAsync(repository, "First\n\n# kept\nmore\n", false, Cancellation));
        Assert.Empty(await ChangesAsync());
        Assert.Equal(new CommitDraft("First\n\n# kept\nmore", false), await _git.GetCommitDraftAsync(repository, true, Cancellation));

        File.Delete(Path.Combine(Root, "a.txt"));
        Write("*.txt", "star 2\n");
        Assert.Equal(["*.txt _M", "a.txt _D"], await ChangesAsync());
        Assert.True((await _git.StageAsync(repository, [Path.Combine(Root, "*.txt")], Cancellation)).Succeeded);
        Write("*.txt", "star 3\n");
        Assert.True((await _git.RestoreAsync(repository, [Path.Combine(Root, "*.txt"), Path.Combine(Root, "a.txt")], Cancellation)).Succeeded);
        Assert.Equal(["*.txt M_"], await ChangesAsync());
        Assert.Equal("star 2\n", await File.ReadAllTextAsync(Path.Combine(Root, "*.txt"), Cancellation));
        Assert.Equal("star\n"u8.ToArray(), await _git.GetFileAsync(repository, Path.Combine(Root, "*.txt"), FileVersion.Committed, Cancellation));
        Assert.Equal("star 2\n"u8.ToArray(), await _git.GetFileAsync(repository, Path.Combine(Root, "*.txt"), FileVersion.Staged, Cancellation));

        // Amended, the last commit has what is staged too
        Assert.True((await _git.CommitAsync(repository, "Second", true, Cancellation)).Succeeded);
        Assert.Equal("Second", (await _git.GetCommitDraftAsync(repository, true, Cancellation))!.Message);
        Assert.Equal("1", (await _processes.RunAsync(Request(Root, "rev-list", "--count", "HEAD"), Cancellation)).StandardOutput.Trim());
        Assert.False((await _git.StageAsync(repository, [Path.Combine(Root, "gone")], Cancellation)).Succeeded);

        await GitAsync("mv", "a.txt", "z.txt");
        Assert.Equal(["z.txt R_"], await ChangesAsync());
        Assert.True((await _git.UnstageAsync(repository, [Path.Combine(Root, "z.txt"), Path.Combine(Root, "a.txt")], Cancellation)).Succeeded);
        Assert.Equal(["a.txt _D", "z.txt _U"], await ChangesAsync());
    }

    /** <summary>A hook runs, what it prints is given in order, and it can stop the commit; it is named first, as are the other programs a repository can have run.</summary> */
    [Fact]
    [UnsupportedOSPlatform("windows")]
    public async Task AHookCanStopACommit()
    {
        await GitAsync("init");
        await SetUserAsync();
        Repository repository = (await _git.FindAsync(Root, false, Cancellation))!;
        Assert.Empty((await _git.GetProgramsAsync(repository, Cancellation))!);
        Assert.Null(await _git.GetCommitDraftAsync(repository, true, Cancellation));
        string hook = Path.Combine(Root, ".git", "hooks", "pre-commit");
        Directory.CreateDirectory(Path.GetDirectoryName(hook)!);
        await File.WriteAllTextAsync(hook, "#!/bin/sh\necho one\necho two >&2\nexit 1\n", Cancellation);
        Assert.Empty((await _git.GetProgramsAsync(repository, Cancellation))!);
        File.SetUnixFileMode(hook, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        await GitAsync("config", "filter.a.b.clean", "cat");
        await GitAsync("config", "core.fsmonitor", "false");
        await GitAsync("config", "gpg.ssh.program", "false");
        Assert.Equal(["the file monitor", "the filter a.b", "the hook pre-commit", "the signing program"], await _git.GetProgramsAsync(repository, Cancellation));

        Write("a", "a\n");
        await GitAsync("add", "a");
        OperationResult result = await _git.CommitAsync(repository, "one", false, Cancellation);
        Assert.False(result.Succeeded);
        Assert.Equal(["one", "two"], result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal));
        Assert.Equal(["a A_"], await ChangesAsync());
    }

    /** <summary>A commit whose hook does not end can be stopped, and leaves nothing that keeps the next one from being made.</summary> */
    [Fact]
    [UnsupportedOSPlatform("windows")]
    public async Task ACommitCanBeStopped()
    {
        await GitAsync("init");
        await SetUserAsync();
        string hook = Path.Combine(Root, ".git", "hooks", "pre-commit");
        string started = Path.Combine(Root, ".git", "started");
        Directory.CreateDirectory(Path.GetDirectoryName(hook)!);
        await File.WriteAllTextAsync(hook, "#!/bin/sh\ntouch .git/started\nexec sleep 60\n", Cancellation);
        File.SetUnixFileMode(hook, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        Write("a", "a\n");
        await GitAsync("add", "a");
        Repository repository = (await _git.FindAsync(Root, true, Cancellation))!;
        using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        Task<OperationResult> commit = _git.CommitAsync(repository, "one", false, stop.Token);
        while (!File.Exists(started) && !commit.IsCompleted)
        {
            await Task.Delay(20, Cancellation);
        }

        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => commit);
        File.Delete(hook);
        OperationResult next = await _git.CommitAsync(repository, "one", false, Cancellation);
        Assert.True(next.Succeeded, next.Output);
    }

    /** <summary>A merge with conflicts gives the message of the commit that ends it, without git's own lines.</summary> */
    [Fact]
    public async Task AMergeHasItsMessage()
    {
        await GitAsync("init", "-b", "main");
        await SetUserAsync();
        Write("a", "one\n");
        await CommitAsync("one");
        await GitAsync("checkout", "-q", "-b", "other");
        Write("a", "two\n");
        await CommitAsync("two");
        await GitAsync("checkout", "-q", "main");
        Write("a", "three\n");
        await CommitAsync("three");
        Repository repository = (await _git.FindAsync(Root, true, Cancellation))!;
        Assert.Equal(new CommitDraft("", false), await _git.GetCommitDraftAsync(repository, false, Cancellation));
        await _processes.RunAsync(Request(Root, "merge", "other"), Cancellation);
        Assert.Equal(new CommitDraft("Merge branch 'other'", true), await _git.GetCommitDraftAsync(repository, false, Cancellation));
        Assert.True((await _git.StageAsync(repository, [Path.Combine(Root, "a")], Cancellation)).Succeeded);
        Assert.True((await _git.CommitAsync(repository, "Merge branch 'other'", false, Cancellation)).Succeeded);
        Assert.Equal(new CommitDraft("", false), await _git.GetCommitDraftAsync(repository, false, Cancellation));
    }

    /** <summary>A status cut short, or from a git that says more, is read as far as it is known.</summary> */
    [Fact]
    public void AnOddStatusIsRead()
    {
        (BranchStatus branch, IReadOnlyList<FileChange> changes) = GitStatusReader.Read("# branch.oid (initial)\0# branch.new thing\0# branch.ab ?\0x what\01 M.\0? a b\0! ignored\02 R. N... 1 1 1 a b R100 to", "/r");
        Assert.Equal(new BranchStatus(null, null), branch);
        Assert.Equal([new("/r/a b", null, FileChangeKind.Untracked), new("/r/to", FileChangeKind.Renamed, null)], changes);
    }

    /**
    * <summary>Reads the repository's status.</summary>
    * <param name="isTrusted">Whether it is trusted.</param>
    * <returns>The status.</returns>
    */
    private async Task<RepositoryStatus> StatusAsync(bool isTrusted)
    {
        Repository repository = (await _git.FindAsync(Root, isTrusted, Cancellation))!;
        return (await _git.GetStatusAsync(repository, Cancellation))!;
    }

    /**
    * <summary>Lists what changed.</summary>
    * <returns>The files' names, each with what happened to it staged and then on disk.</returns>
    */
    private async Task<string[]> ChangesAsync()
    {
        static string Letter(FileChangeKind? kind)
        {
            return kind?.ToString()[..1] ?? "_";
        }

        return [.. (await StatusAsync(isTrusted: true)).Changes.Select(change => $"{change.Path[(Root.Length + 1)..]} {Letter(change.Staged)}{Letter(change.Unstaged)}").Order(StringComparer.Ordinal)];
    }

    /**
    * <summary>Says in the repository's configuration who commits, as termde's own git is run with the user's.</summary>
    * <returns>A task that completes when it is done.</returns>
    */
    private async Task SetUserAsync()
    {
        await GitAsync("config", "user.name", "Test");
        await GitAsync("config", "user.email", "test@example.com");
        await GitAsync("config", "commit.gpgsign", "false");
    }

    /**
    * <summary>Writes a file of the repository.</summary>
    * <param name="name">Its path in it.</param>
    * <param name="text">Its text.</param>
    */
    private void Write(string name, string text)
    {
        string path = Path.Combine(Root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    /**
    * <summary>Commits everything.</summary>
    * <param name="message">The message.</param>
    * <returns>A task that completes when it is done.</returns>
    */
    private async Task CommitAsync(string message)
    {
        await GitAsync("add", ".");
        await GitAsync("commit", "-qm", message);
    }

    /**
    * <summary>Runs git in the repository.</summary>
    * <param name="arguments">Its arguments.</param>
    * <returns>A task that completes when it is done.</returns>
    */
    private Task GitAsync(params string[] arguments)
    {
        return RunAsync(Root, arguments);
    }

    /**
    * <summary>Runs git, which must succeed.</summary>
    * <param name="folder">Where.</param>
    * <param name="arguments">Its arguments.</param>
    * <returns>A task that completes when it is done.</returns>
    */
    private async Task RunAsync(string folder, params string[] arguments)
    {
        ProcessResult result = await _processes.RunAsync(Request(folder, arguments), Cancellation);
        Assert.True(result.Succeeded, $"git {string.Join(' ', arguments)}: {result.StandardError}");
    }

    /**
    * <summary>Makes a request to run git as nobody in particular, without the user's configuration.</summary>
    * <param name="folder">Where.</param>
    * <param name="arguments">Its arguments.</param>
    * <returns>The request.</returns>
    */
    private static ProcessRequest Request(string folder, params string[] arguments)
    {
        return new ProcessRequest
        {
            FileName = "git",
            Arguments = ["-c", "user.name=Test", "-c", "user.email=test@example.com", "-c", "commit.gpgsign=false", .. arguments],
            WorkingDirectory = folder,
            Environment = new Dictionary<string, string?> { ["GIT_CONFIG_GLOBAL"] = "/dev/null", ["GIT_CONFIG_NOSYSTEM"] = "1" },
        };
    }
}

/**
* WorkspaceFilesTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for listing the workspace's files: what git lists in a repository (tracked
* files and the others it does not ignore, less submodules, nested repositories, and files
* deleted since, without running the repository's hook), the walk of a folder without git
* (no .git folders, no folders reached through links), several folders in order, and the
* limit. Skipped where git is needed and not installed.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Termde.Core.Platform.Processes;
using Termde.Core.Workspaces;
using Termde.Sdk.Workspaces;

namespace Termde.Core.Tests.Workspaces;

/**
* <summary>
* Tests for <see cref="WorkspaceFiles"/>, on real folders and repositories.
* </summary>
*/
public sealed class WorkspaceFilesTests : IDisposable
{
    /** <summary>A folder for the test's files.</summary> */
    private readonly string _folder = Directory.CreateTempSubdirectory("termde-workspace-files-").FullName;

    /** <summary>Runs git.</summary> */
    private readonly ProcessRunner _processes = new(new PathExecutableLocator(), NullLogger<ProcessRunner>.Instance);

    /** <summary>Deletes the test's folder.</summary> */
    public void Dispose()
    {
        Directory.Delete(_folder, recursive: true);
    }

    /**
    * <summary>
    * In a repository, the files git tracks and the others it does not ignore are listed, by
    * path, hidden ones too: a tracked file is listed though a pattern matches it, and a
    * submodule, a repository nested in the folder, and a file deleted since it was added are
    * not. The repository's fsmonitor hook does not run.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task GitDecidesWhatIsListed()
    {
        await GitAsync(_folder, "init", "-q");
        Write(".gitignore", "bin/\n*.log\n");
        foreach (string name in new[] { "b.txt", ".hidden", "with space.txt", "a.log", "kept.log", "gone.txt", "src/a.cs", "bin/app.dll", "sub/x.txt" })
        {
            Write(name, string.Empty);
        }

        await GitAsync(_folder, "add", "-f", "kept.log", "gone.txt", "src/a.cs");
        await GitAsync(_folder, "update-index", "--add", "--cacheinfo", "160000,4b825dc642cb6eb9a060e54bf8d69288fbee4904,sub");
        File.Delete(Path.Combine(_folder, "gone.txt"));
        Directory.CreateDirectory(Path.Combine(_folder, "nested"));
        await GitAsync(Path.Combine(_folder, "nested"), "init", "-q");
        Write("nested/n.txt", string.Empty);
        string ran = Path.Combine(_folder, "bin", "ran");
        if (!OperatingSystem.IsWindows())
        {
            string hook = Path.Combine(_folder, "bin", "hook.sh");
            File.WriteAllText(hook, $"#!/bin/sh\ntouch '{ran}'\n");
            File.SetUnixFileMode(hook, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            await GitAsync(_folder, "config", "core.fsmonitor", hook);
        }

        WorkspaceFileList list = await ListAsync(new TestWorkspace(_folder));

        Assert.Equal([".gitignore", ".hidden", "b.txt", "kept.log", Path.Combine("src", "a.cs"), "with space.txt"], list.Files.Select(file => file.RelativePath));
        Assert.Equal(Path.Combine(_folder, "src", "a.cs"), list.Files[4].Path);
        Assert.Equal(_folder, list.Files[4].Folder.Path);
        Assert.False(list.IsTruncated);
        Assert.False(File.Exists(ran));
    }

    /**
    * <summary>
    * Without git, every file is listed but those in .git folders; a link to a file is listed,
    * and a folder reached through a link is not walked, so a link to a folder above stops.
    * git is not looked for again.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task WithoutGitTheFoldersAreWalked()
    {
        foreach (string name in new[] { "a.txt", "deep/er/b.txt", ".git/config", "deep/.git/HEAD", ".hidden" })
        {
            Write(name, string.Empty);
        }

        File.CreateSymbolicLink(Path.Combine(_folder, "link.txt"), Path.Combine(_folder, "a.txt"));
        Directory.CreateSymbolicLink(Path.Combine(_folder, "deep", "up"), _folder);
        WithoutGit runner = new();
        WorkspaceFiles files = new(new TestWorkspace(_folder), runner, NullLogger<WorkspaceFiles>.Instance);

        WorkspaceFileList list = await files.ListAsync(TestContext.Current.CancellationToken);
        await files.ListAsync(TestContext.Current.CancellationToken);

        Assert.Equal([".hidden", "a.txt", Path.Combine("deep", "er", "b.txt"), "link.txt"], list.Files.Select(file => file.RelativePath));
        Assert.Equal(1, runner.Runs);
    }

    /**
    * <summary>
    * A workspace of several folders lists each folder's files in the workspace's order, each
    * from its own folder; past the limit, the rest are left out and the list says so.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task SeveralFoldersAreListedInOrderUpToTheLimit()
    {
        Write("web/z.txt", string.Empty);
        Write("api/b.txt", string.Empty);
        Write("api/a.txt", string.Empty);
        TestWorkspace workspace = new(_folder);
        workspace.ShowFolders(Path.Combine(_folder, "web"), Path.Combine(_folder, "api"));
        WorkspaceFiles files = new(workspace, new WithoutGit(), NullLogger<WorkspaceFiles>.Instance);

        WorkspaceFileList list = await files.ListAsync(TestContext.Current.CancellationToken);
        Assert.Equal([("web", "z.txt"), ("api", "a.txt"), ("api", "b.txt")], list.Files.Select(file => (file.Folder.Name, file.RelativePath)));
        Assert.False(list.IsTruncated);

        WorkspaceFiles limited = new(workspace, new WithoutGit(), NullLogger<WorkspaceFiles>.Instance) { MaxFiles = 2 };
        WorkspaceFileList cut = await limited.ListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(["z.txt", "a.txt"], cut.Files.Select(file => file.RelativePath));
        Assert.True(cut.IsTruncated);
    }

    /**
    * <summary>
    * Lists a workspace's files with the real git.
    * </summary>
    * <param name="workspace">The workspace.</param>
    * <returns>The files.</returns>
    */
    private Task<WorkspaceFileList> ListAsync(IWorkspace workspace)
    {
        return new WorkspaceFiles(workspace, _processes, NullLogger<WorkspaceFiles>.Instance).ListAsync(TestContext.Current.CancellationToken);
    }

    /**
    * <summary>
    * Writes a file of the test's folder, making its folders.
    * </summary>
    * <param name="name">Its path from the folder, with slashes.</param>
    * <param name="text">Its text.</param>
    */
    private void Write(string name, string text)
    {
        string path = Path.Combine(_folder, name.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    /**
    * <summary>
    * Runs git in a folder, skipping the test when git is not installed.
    * </summary>
    * <param name="folder">The folder.</param>
    * <param name="arguments">Its arguments.</param>
    * <returns>A task that completes when git has.</returns>
    */
    private async Task GitAsync(string folder, params string[] arguments)
    {
        if (new PathExecutableLocator().Find("git") is null)
        {
            Assert.Skip("git is not installed.");
        }

        ProcessResult result = await _processes.RunAsync(new ProcessRequest { FileName = "git", Arguments = arguments, WorkingDirectory = folder }, TestContext.Current.CancellationToken);
        Assert.True(result.ExitCode == 0, result.StandardError);
    }

    /**
    * <summary>
    * A runner without git, counting how often it is asked.
    * </summary>
    */
    private sealed class WithoutGit : IProcessRunner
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

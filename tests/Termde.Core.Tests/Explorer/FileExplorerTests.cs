/**
* FileExplorerTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the Explorer on real folders: the listing's order, tokens, and icons,
* .git never shown; what git ignores dimmed or left out; the tree following files created,
* renamed, and deleted, and a .gitignore changed, while only the folders in sight are
* watched; opening files from the tree; and revealing the active editor's file.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Termde.Core.Buffers;
using Termde.Core.Commands;
using Termde.Core.Configuration;
using Termde.Core.Context;
using Termde.Core.Editors;
using Termde.Core.Events;
using Termde.Core.Explorer;
using Termde.Core.Files;
using Termde.Core.Keymaps;
using Termde.Core.Notifications;
using Termde.Core.Tests.VersionControl;
using Termde.Core.Tests.Workspaces;
using Termde.Core.Themes;
using Termde.Core.VersionControl;
using Termde.Core.Views;
using Termde.Sdk.Commands;
using Termde.Sdk.Configuration;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Keys;
using Termde.Sdk.VersionControl;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.Explorer;

/**
* <summary>
* Tests for <see cref="FileExplorer"/> and <see cref="ExplorerCommands"/>.
* </summary>
*/
public sealed class FileExplorerTests : IDisposable
{
    /** <summary>The workspace folder.</summary> */
    private readonly string _folder = Directory.CreateTempSubdirectory("termde-explorer-").FullName;

    /** <summary>The event bus.</summary> */
    private readonly EventBus _events = new(NullLogger<EventBus>.Instance);

    /** <summary>The settings.</summary> */
    private readonly Settings _settings = new();

    /** <summary>The loop and the synchronization context the awaits come back to.</summary> */
    private readonly TestEditorLoop _loop = new();

    /** <summary>Runs commands.</summary> */
    private readonly CommandDispatcher _dispatcher;

    /** <summary>Presses keys.</summary> */
    private readonly KeyInput _keys;

    /** <summary>The workbench, in an 80 by 24 window.</summary> */
    private readonly Workbench _workbench;

    /** <summary>The buffers.</summary> */
    private readonly BufferManager _buffers;

    /** <summary>Opens files.</summary> */
    private readonly FileActions _files;

    /** <summary>What git ignores.</summary> */
    private readonly FakeGit _git;

    /** <summary>Says which files changed, once started.</summary> */
    private readonly VersionControlService _repositories;

    /** <summary>The version control system.</summary> */
    private readonly FakeVersionControl _system;

    /** <summary>The workspace, the folder alone until a test shows others.</summary> */
    private readonly TestWorkspace _workspace;

    /** <summary>The Explorer under test.</summary> */
    private readonly FileExplorer _explorer;

    /**
    * <summary>
    * Creates the workbench with the layout, tree, and Explorer commands and their default
    * bindings, in an 80 by 24 window, and the Explorer of an empty temporary folder.
    * </summary>
    */
    public FileExplorerTests()
    {
        _git = new FakeGit(_folder);
        ContextKeys context = new(_events);
        foreach (SettingDefinition setting in new ISettingContributor[] { new FileSettings(), new BufferSettings(), new EditorSettings(), new WorkbenchSettings(), new ExplorerSettings(), new VersionControlSettings() }.SelectMany(contributor => contributor.GetSettings()))
        {
            _settings.Register(setting);
        }

        FakeTimeProvider time = new();
        NotificationService notifications = new(_events, time, NullLogger<NotificationService>.Instance);
        CommandRegistry registry = new();
        Keymap keymap = new(registry, _events, NullLogger<Keymap>.Instance);
        _dispatcher = new CommandDispatcher(registry, context, notifications, _events, NullLogger<CommandDispatcher>.Instance);
        _keys = new KeyInput(keymap, _dispatcher, context, _events, _settings, NullLogger<KeyInput>.Instance);
        ConfigurationFiles files = new("/config.toml", _folder, "/home/user");
        ThemeService themes = new([new WorkbenchThemeTokens(), new ExplorerThemeTokens()], _events);
        _workbench = new Workbench(_loop, _events, context, notifications, keymap, registry, _dispatcher, themes, _settings, files, time);
        _buffers = new BufferManager(_settings, notifications, _events, _loop, time, NullLogger<BufferManager>.Instance);
        _files = new FileActions(_buffers, _workbench, _workbench, notifications, files, _loop);
        _workspace = new TestWorkspace(_folder, _events);
        _system = new FakeVersionControl(_folder);
        _repositories = new VersionControlService([_system], _workspace, _buffers, _settings, _events, _loop, time, NullLogger<VersionControlService>.Instance);
        _explorer = new FileExplorer(_workbench, _files, _workspace, _settings, _events, _loop, _git, _repositories, TimeProvider.System, NullLogger<FileExplorer>.Instance);

        LayoutCommands layout = new(_workbench);
        TreeCommands trees = new(_workbench);
        ExplorerCommands explorer = new(_workbench, _explorer);
        foreach (CommandDefinition command in layout.GetCommands().Concat(trees.GetCommands()).Concat(explorer.GetCommands()))
        {
            registry.Register(command);
        }

        keymap.SetLayer(KeymapLayer.Default, [.. layout.GetKeyBindings(), .. trees.GetKeyBindings()]);
        _loop.Run(() =>
        {
            _workbench.SetWindowSize(80, 24);
            foreach (IconBarEntry entry in explorer.GetIconBarEntries())
            {
                _workbench.AddIconBarEntry(entry);
            }
        });
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _explorer.Dispose();
        _workbench.Dispose();
        _repositories.Dispose();
        _buffers.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    /**
    * <summary>
    * The Explorer lists the folder's entries, folders first and then files, each by name
    * ignoring case, hidden ones too but never .git; folders in their token, files in
    * theirs. Nerd Font icons go by type, with an open folder for an expanded one; the
    * Unicode style has none.
    * </summary>
    */
    [Fact]
    public void TheTreeListsTheFolder()
    {
        foreach (string file in new[] { "src/Program.cs", "docs/guide.md", ".git/HEAD", "b.txt", "A.md", ".editorconfig", "a.txt" })
        {
            Write(file);
        }

        Show();
        WaitFor("▸ docs", "▸ src", "  .editorconfig", "  A.md", "  a.txt", "  b.txt");
        TreeView tree = Tree();
        Assert.Equal(FileExplorer.ViewId, tree.Id);
        Assert.Equal("Explorer", tree.Title);
        Assert.Equal(ExplorerThemeTokens.FolderToken, Label(tree, 0).Style);
        Assert.Equal(ExplorerThemeTokens.FileToken, Label(tree, 3).Style);
        Assert.Equal(StyleTokens.Tree, tree.Rows[3].Text.Spans[0].Style);
        Assert.Equal([_folder], _git.Asked);

        SetSetting(WorkbenchSettings.IconStyleSetting.Key, WorkbenchSettings.NerdFontIcons);
        Assert.Equal("\uF460 \uF07B docs", Tree().Rows[0].Text.Text);
        Assert.Equal("  \uE652 .editorconfig", Tree().Rows[2].Text.Text);
        Assert.Equal("  \uE609 A.md", Tree().Rows[3].Text.Text);
        Assert.Equal("  \uF0F6 a.txt", Tree().Rows[4].Text.Text);
        _loop.Run(() => _workbench.Focus(WorkbenchRegion.SidePanel));
        Press("down");
        Press("right");
        WaitFor("\uF47C \uF07C docs", "    \uE609 guide.md", "\uF460 \uF07B src", "  \uE652 .editorconfig", "  \uE609 A.md", "  \uF0F6 a.txt", "  \uF0F6 b.txt");
    }

    /**
    * <summary>
    * Changed files have their color, and their letter at the row's end, in the folders in color
    * too; they follow the repository without the folder being listed again.
    * </summary>
    */
    [Fact]
    public void ChangedFilesAreInColor()
    {
        Write("a.txt");
        Write("b.txt");
        Write("src/c.cs");
        Write("new/d.cs");
        _system.Changes = [new(Path.Combine(_folder, "a.txt"), null, FileChangeKind.Modified), new(Path.Combine(_folder, "src", "c.cs"), null, FileChangeKind.Deleted), new(Path.Combine(_folder, "new") + "/", null, FileChangeKind.Untracked)];
        Show();
        WaitFor("▸ new", "▸ src", "  a.txt", "  b.txt");
        _loop.Run(_repositories.Start);
        _loop.Until(() => Label(Tree(), 2).Style == VersionControlThemeTokens.ModifiedToken);
        Assert.Equal(VersionControlThemeTokens.UntrackedToken, Label(Tree(), 0).Style);
        Assert.Equal(VersionControlThemeTokens.ModifiedToken, Label(Tree(), 1).Style);
        Assert.Equal(ExplorerThemeTokens.FileToken, Label(Tree(), 3).Style);
        string[] rows = [.. Tree().Rows.Select(row => row.Text.Text)];
        Assert.EndsWith(" U", rows[0], StringComparison.Ordinal);
        Assert.EndsWith("src", rows[1], StringComparison.Ordinal);
        Assert.EndsWith(" M", rows[2], StringComparison.Ordinal);
        Assert.Equal(rows[0].Length, rows[2].Length);

        _system.Changes = [];
        _loop.Run(_repositories.Refresh);
        _loop.Until(() => Label(Tree(), 2).Style == ExplorerThemeTokens.FileToken);
    }

    /**
    * <summary>
    * What git ignores is dimmed, and everything in an ignored folder is too, as git says; the
    * setting leaves it all out instead, at once.
    * </summary>
    */
    [Fact]
    public void IgnoredEntriesAreDimmedOrLeftOut()
    {
        Write("bin/Debug/app.dll");
        Write("debug.log");
        Write("src/a.cs");
        _git.Ignore("bin", "debug.log");

        Show();
        WaitFor("▸ bin", "▸ src", "  debug.log");
        Assert.Equal(ExplorerThemeTokens.IgnoredToken, Label(Tree(), 0).Style);
        Assert.Equal(ExplorerThemeTokens.FolderToken, Label(Tree(), 1).Style);
        Assert.Equal(ExplorerThemeTokens.IgnoredToken, Label(Tree(), 2).Style);
        _loop.Run(() => _workbench.Focus(WorkbenchRegion.SidePanel));
        Press("down");
        Press("right");
        WaitFor("▾ bin", "  ▸ Debug", "▸ src", "  debug.log");
        Press("down");
        Press("right");
        WaitFor("▾ bin", "  ▾ Debug", "      app.dll", "▸ src", "  debug.log");
        Assert.Equal(ExplorerThemeTokens.IgnoredToken, Label(Tree(), 2).Style);
        Assert.Equal([_folder, Path.Combine(_folder, "bin"), Path.Combine(_folder, "bin", "Debug")], _git.Asked);

        SetSetting(ExplorerSettings.HideGitIgnored.Key, true);
        WaitFor("▸ src");
        _loop.Until(() => _explorer.WatchedFolders.Count == 1);
        Assert.Equal([_folder], _explorer.WatchedFolders);
    }

    /**
    * <summary>
    * The tree follows the disk: files created, renamed, and deleted in a folder in sight,
    * and a folder deleted, then made again; a changed .gitignore asks git again about every
    * folder shown below it. A collapsed folder is no longer watched.
    * </summary>
    */
    [Fact]
    public void TheTreeFollowsTheDisk()
    {
        Write("src/a.cs");
        Write("src/x.log");
        Show();
        WaitFor("▸ src");
        _loop.Run(() => _workbench.Focus(WorkbenchRegion.SidePanel));
        Press("down");
        Press("right");
        WaitFor("▾ src", "    a.cs", "    x.log");
        Assert.Equal([_folder, Path.Combine(_folder, "src")], _explorer.WatchedFolders.Order(StringComparer.Ordinal));

        Write("new.txt");
        WaitFor("▾ src", "    a.cs", "    x.log", "  new.txt");
        Write("src/b.cs");
        WaitFor("▾ src", "    a.cs", "    b.cs", "    x.log", "  new.txt");
        File.Move(Path.Combine(_folder, "new.txt"), Path.Combine(_folder, "renamed.txt"));
        WaitFor("▾ src", "    a.cs", "    b.cs", "    x.log", "  renamed.txt");
        File.Delete(Path.Combine(_folder, "src", "b.cs"));
        WaitFor("▾ src", "    a.cs", "    x.log", "  renamed.txt");

        _git.Ignore("src/x.log");
        Write(".gitignore", "*.log\n");
        _loop.Until(() => Tree().LineCount == 5 && Label(Tree(), 2).Style == ExplorerThemeTokens.IgnoredToken);
        Assert.Equal(["▾ src", "    a.cs", "    x.log", "  .gitignore", "  renamed.txt"], Rows(Tree()));

        // A folder ignored and then not: what is in it is not left dimmed
        _git.Ignore("src");
        Write(".gitignore", "src\n");
        _loop.Until(() => Label(Tree(), 0).Style == ExplorerThemeTokens.IgnoredToken && Label(Tree(), 1).Style == ExplorerThemeTokens.IgnoredToken);
        _git.Clear();
        Write(".gitignore");
        _loop.Until(() => Label(Tree(), 0).Style == ExplorerThemeTokens.FolderToken && Label(Tree(), 1).Style == ExplorerThemeTokens.FileToken);

        Press("left");
        Assert.Equal([_folder], _explorer.WatchedFolders);
        Press("right");
        WaitFor("▾ src", "    a.cs", "    x.log", "  .gitignore", "  renamed.txt");
        Directory.Delete(Path.Combine(_folder, "src"), recursive: true);
        WaitFor("  .gitignore", "  renamed.txt");
        _loop.Until(() => _explorer.WatchedFolders.Count == 1);

        Write("src/again.cs");
        WaitFor("▸ src", "  .gitignore", "  renamed.txt");
        Press("home");
        Press("right");
        WaitFor("▾ src", "    again.cs", "  .gitignore", "  renamed.txt");
        Write("src/more.cs");
        WaitFor("▾ src", "    again.cs", "    more.cs", "  .gitignore", "  renamed.txt");
    }

    /**
    * <summary>
    * Enter opens a file and gives the editor the focus; Space opens it keeping the focus in
    * the tree. The active editor's file is selected as editors change, expanding the folders
    * down to it, unless the setting is off; Reveal Active File shows the Explorer with the
    * focus and selects the file whatever the setting.
    * </summary>
    */
    [Fact]
    public void FilesOpenAndTheActiveOneIsRevealed()
    {
        string deep = Write("src/deep/file.cs");
        string readme = Write("README.md");
        Show();
        WaitFor("▸ src", "  README.md");
        _loop.Run(() => _workbench.Focus(WorkbenchRegion.SidePanel));
        Press("down");
        Press("down");
        Press("space");
        Assert.Equal(readme, _workbench.ActiveEditor?.Buffer.Path);
        Assert.Equal(WorkbenchRegion.SidePanel, _workbench.Current.Focus);
        Press("enter");
        Assert.Equal(WorkbenchRegion.Editor, _workbench.Current.Focus);

        _loop.Run(() => _files.Open(deep));
        WaitFor("▾ src", "  ▾ deep", "      file.cs", "  README.md");
        Assert.Equal(deep, _workbench.GetTreeSelection(WorkbenchRegion.SidePanel, FileExplorer.ViewId));
        Assert.Equal(StyleTokens.TreeSelectedInactive, Tree().Rows[2].Highlight);
        Assert.Equal(WorkbenchRegion.Editor, _workbench.Current.Focus);

        SetSetting(ExplorerSettings.AutoReveal.Key, false);
        _loop.Run(() => _files.Open(readme));
        Assert.Equal(deep, _workbench.GetTreeSelection(WorkbenchRegion.SidePanel, FileExplorer.ViewId));
        _loop.Run(() => _ = _dispatcher.ExecuteAsync(ExplorerCommands.RevealActiveFileId, source: CommandSource.Menu));
        _loop.Until(() => _workbench.GetTreeSelection(WorkbenchRegion.SidePanel, FileExplorer.ViewId) == readme);
        Assert.Equal(WorkbenchRegion.SidePanel, _workbench.Current.Focus);

        string outside = Path.Combine(Path.GetTempPath(), "outside.txt");
        Assert.False(RunAsync(() => _explorer.RevealAsync(outside)));
        Assert.False(RunAsync(() => _explorer.RevealAsync(_folder)));
    }

    /**
    * <summary>
    * A workspace of several folders shows each as a top item, named and ordered as its file
    * lists them, and listed when expanded; files are revealed in the folder they are in, and
    * a path in none of them is not. When the workspace's folders change, the tree follows,
    * keeping the folders expanded that it still shows, and the folders in none of them are
    * no longer watched.
    * </summary>
    */
    [Fact]
    public void AWorkspaceOfSeveralFoldersShowsEachAsAnItem()
    {
        Write("app/src/a.cs");
        string b = Write("lib/b.cs");
        string notes = Write("notes.txt");
        string src = Path.Combine(_folder, "app", "src");
        string lib = Path.Combine(_folder, "lib");
        Show();
        WaitFor("▸ app", "▸ lib", "  notes.txt");
        Assert.False(_explorer.ShowsFolders);
        Assert.False(_explorer.IsWorkspaceFolder(_folder));

        _workspace.ShowFolders(src, lib);
        WaitFor("▸ src", "▸ lib");
        Assert.True(_explorer.ShowsFolders);
        Assert.Equal(src, _explorer.Root);
        Assert.Equal(ExplorerThemeTokens.FolderToken, Label(Tree(), 0).Style);
        Assert.Empty(_explorer.WatchedFolders);
        Assert.True(_explorer.IsWorkspaceFolder(lib));
        Assert.False(_explorer.IsWorkspaceFolder(b));
        Assert.Equal(lib, _explorer.FolderOf(b));
        Assert.Null(_explorer.FolderOf(notes));

        Assert.True(RunAsync(() => _explorer.RevealAsync(b)));
        WaitFor("▸ src", "▾ lib", "    b.cs");
        Assert.Equal(b, _workbench.GetTreeSelection(WorkbenchRegion.SidePanel, FileExplorer.ViewId));
        Assert.True(RunAsync(() => _explorer.RevealAsync(src)));
        Assert.Equal(src, _workbench.GetTreeSelection(WorkbenchRegion.SidePanel, FileExplorer.ViewId));
        Assert.False(RunAsync(() => _explorer.RevealAsync(notes)));
        Assert.Equal([lib], _explorer.WatchedFolders);

        Write("lib/c.cs");
        WaitFor("▸ src", "▾ lib", "    b.cs", "    c.cs");

        // lib stays expanded: the tree keeps what is expanded by path
        _workspace.ShowFolders(_folder);
        WaitFor("▸ app", "▾ lib", "    b.cs", "    c.cs", "  notes.txt");
        Assert.False(_explorer.ShowsFolders);
        Assert.False(RunAsync(() => _explorer.RevealAsync(_folder)));
    }

    /**
    * <summary>
    * Of several files revealed before the first is found, as when tabs are cycled quickly,
    * the last is the one selected, however long the others take.
    * </summary>
    */
    [Fact]
    public void TheLastFileRevealedIsSelected()
    {
        string[] files = [Write("one/a/b/c/1.txt"), Write("two/a/2.txt"), Write("three/a/b/3.txt"), Write("4.txt")];
        Show();
        WaitFor("▸ one", "▸ three", "▸ two", "  4.txt");
        Task<bool>[] reveals = [];
        _loop.Run(() => reveals = [.. files.Select(_explorer.RevealAsync)]);
        _loop.Until(() => reveals.All(reveal => reveal.IsCompleted));

        Assert.Equal([false, false, false, true], reveals.Select(reveal => reveal.Result));
        Assert.Equal(files[3], _workbench.GetTreeSelection(WorkbenchRegion.SidePanel, FileExplorer.ViewId));
    }

    /**
    * <summary>
    * Editors shown one after another in one go, as a session restores them, select only the
    * file of the one left on top: the folders down to the others' files stay collapsed, also
    * once the tree has listed them (findings/0046).
    * </summary>
    */
    [Fact]
    public void EditorsShownInOneGoRevealOnlyTheLast()
    {
        string c = Write("docs/c.md");
        string a = Write("src/a.cs");
        Show();
        WaitFor("▸ docs", "▸ src");
        _loop.Run(() =>
        {
            _files.Open(c);
            _files.Open(a);
        });

        WaitFor("▸ docs", "▾ src", "    a.cs");
        Assert.Equal(a, _workbench.GetTreeSelection(WorkbenchRegion.SidePanel, FileExplorer.ViewId));
    }

    /**
    * <summary>
    * Folders asked to expand before the tree opens are given back as they are, and
    * expanded, a folder and the one below it, once it opens and lists them; a folder that is
    * not there is still waited for.
    * </summary>
    */
    [Fact]
    public void FoldersExpandedBeforeTheTreeOpensExpandWhenItDoes()
    {
        Write("src/lib/a.cs");
        Write("src/b.cs");
        Write("docs/c.md");
        string[] folders = [Path.Combine(_folder, "src"), Path.Combine(_folder, "src", "lib"), Path.Combine(_folder, "gone")];
        _loop.Run(() => _explorer.ExpandFolders(folders));
        Assert.Equal(folders, _explorer.ExpandedFolders);

        Show();
        WaitFor("▸ docs", "▾ src", "  ▾ lib", "      a.cs", "    b.cs");
        Assert.Equal(folders, _explorer.ExpandedFolders);
    }

    /**
    * <summary>
    * File icons go by whole name first, then by extension, case ignored, then the default.
    * </summary>
    */
    [Fact]
    public void FileIconsGoByNameThenExtension()
    {
        Assert.Equal("\uE650", FileIcons.For("Dockerfile").NerdFont);
        Assert.Equal("\uE702", FileIcons.For(".gitignore").NerdFont);
        Assert.Equal("\uE648", FileIcons.For("Program.CS").NerdFont);
        Assert.Equal("\uE70C", FileIcons.For("termde.slnx").NerdFont);
        Assert.Equal("\uE60A", FileIcons.For("LICENSE").NerdFont);
        Assert.Equal(FileIcons.File, FileIcons.For("notes"));
        Assert.Equal(FileIcons.File, FileIcons.For(".hidden"));
        Assert.Equal(FileIcons.File, FileIcons.For("archive.unknown"));
        Assert.Equal(string.Empty, FileIcons.For("a.cs").Get(IconStyle.Unicode));
        Assert.Equal(string.Empty, FileIcons.Folder.Get(IconStyle.Ascii));
    }

    /**
    * <summary>
    * Opens the Explorer in the side panel.
    * </summary>
    */
    private void Show()
    {
        _loop.Run(_explorer.Show);
    }

    /**
    * <summary>
    * Waits until the Explorer shows rows, and checks them.
    * </summary>
    * <param name="rows">The rows' text.</param>
    */
    private void WaitFor(params string[] rows)
    {
        DateTime end = DateTime.UtcNow.AddSeconds(10);
        _loop.Run(() => { });
        while (!(_workbench.Current.SidePanel.ActiveView is TreeView tree && Rows(tree).SequenceEqual(rows)) && DateTime.UtcNow < end)
        {
            Thread.Sleep(10);
            _loop.Run(() => { });
        }

        Assert.Equal(rows, Rows(Tree()));
    }

    /**
    * <summary>
    * Runs a task on the loop until it completes.
    * </summary>
    * <param name="start">Starts the task.</param>
    * <returns>Its result.</returns>
    */
    private bool RunAsync(Func<Task<bool>> start)
    {
        Task<bool>? task = null;
        _loop.Run(() => task = start());
        _loop.Until(() => task!.IsCompleted);
        return task!.Result;
    }

    /**
    * <summary>
    * The tree the side panel shows.
    * </summary>
    * <returns>The tree.</returns>
    */
    private TreeView Tree()
    {
        return Assert.IsType<TreeView>(_workbench.Current.SidePanel.ActiveView);
    }

    /**
    * <summary>
    * The text of a tree's rows.
    * </summary>
    * <param name="view">The tree.</param>
    * <returns>Each row's text.</returns>
    */
    private static string[] Rows(TreeView view)
    {
        return [.. view.Rows.Select(row => row.Text.Text)];
    }

    /**
    * <summary>
    * A row's label: its last span.
    * </summary>
    * <param name="view">The tree.</param>
    * <param name="row">The row.</param>
    * <returns>The label's span.</returns>
    */
    private static StyledSpan Label(TreeView view, int row)
    {
        return view.Rows[row].Text.Spans[^1];
    }

    /**
    * <summary>
    * Presses a key, and runs what it posts.
    * </summary>
    * <param name="key">The key, such as "right".</param>
    */
    private void Press(string key)
    {
        _loop.Run(() => _keys.Press(KeyChord.Parse(key)));
    }

    /**
    * <summary>
    * Sets a setting, as a configuration file would.
    * </summary>
    * <param name="key">The setting's key.</param>
    * <param name="value">Its value.</param>
    */
    private void SetSetting(string key, object value)
    {
        _loop.Run(() =>
        {
            _settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object> { [key] = value });
            _events.Publish(new ConfigurationChanged([key]));
        });
    }

    /**
    * <summary>
    * Writes a file under the workspace folder, making its folders.
    * </summary>
    * <param name="path">The file, from the workspace folder, with / between folders.</param>
    * <param name="text">Its text.</param>
    * <returns>Its full path.</returns>
    */
    private string Write(string path, string text = "")
    {
        string full = Path.Combine(_folder, path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
        return full;
    }

    /**
    * <summary>
    * A git that ignores the paths it is told to and all that is below them, as git does, and
    * records the folders it is asked about.
    * </summary>
    * <param name="root">The workspace folder, which the paths it ignores are under.</param>
    */
    private sealed class FakeGit(string root) : IGitIgnoreChecker
    {
        /** <summary>The full paths ignored.</summary> */
        private readonly HashSet<string> _ignored = new(FilePaths.Comparer);

        /** <summary>The folders asked about, in order.</summary> */
        public List<string> Asked { get; } = [];

        /**
        * <summary>
        * Ignores paths under the test's folder.
        * </summary>
        * <param name="paths">The paths, from the workspace folder, with / between folders.</param>
        */
        public void Ignore(params string[] paths)
        {
            foreach (string path in paths)
            {
                _ignored.Add(path.Replace('/', Path.DirectorySeparatorChar));
            }
        }

        /** <summary>Ignores nothing from now on.</summary> */
        public void Clear()
        {
            _ignored.Clear();
        }

        /** <inheritdoc/> */
        public Task<IReadOnlySet<string>> GetIgnoredAsync(string folder, IReadOnlyList<string> names, CancellationToken cancellationToken)
        {
            Asked.Add(folder);
            IReadOnlySet<string> ignored = names.Where(name => _ignored.Any(path => FilePaths.IsAtOrBelow(Path.Combine(folder, name), Path.Combine(root, path)))).ToHashSet(StringComparer.Ordinal);
            return Task.FromResult(ignored);
        }
    }
}

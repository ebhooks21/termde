/**
* FileExplorer.cs
* Author: Eric Hooks, 2026
* Purpose: The Explorer: the workspace's folders as a tree in the side panel, the one folder's
* entries at its top, or each folder as a top item when the workspace has several. Each folder
* is listed when it is expanded, folders first and then files by name, with what git ignores
* dimmed or left out and .git never shown; the folders in sight are watched, so the tree
* follows files created, deleted, and renamed; the active editor's file is selected as
* editors change; and the folders expanded are kept in the session.
*/

using Microsoft.Extensions.Logging;
using Termde.Core.Editors;
using Termde.Core.Files;
using Termde.Core.Sessions;
using Termde.Core.VersionControl;
using Termde.Core.Views;
using Termde.Sdk.Configuration;
using Termde.Sdk.Events;
using Termde.Sdk.Threading;
using Termde.Sdk.VersionControl;
using Termde.Sdk.Views;
using Termde.Sdk.Workspaces;

namespace Termde.Core.Explorer;

/**
* <summary>
* Gives the side panel's Explorer its items, opens its files, keeps it in step with the
* disk, and reveals files in it. Item ids are full paths. Everything but the listing itself
* runs on the editor's loop.
* </summary>
*/
public sealed partial class FileExplorer : ITreeDataProvider, ISessionPart, IDisposable
{
    /** <summary>The view's id, which is also its icon bar entry's.</summary> */
    public const string ViewId = "explorer";

    /** <summary>The view's title.</summary> */
    public const string Title = "Explorer";

    /** <summary>What the view says when the folder has nothing to show.</summary> */
    public const string EmptyText = "The folder is empty.";

    /** <summary>The Explorer's table in the session file.</summary> */
    public const string SessionPartName = "explorer";

    /** <summary>The key of the expanded folders in the Explorer's table.</summary> */
    private const string ExpandedKey = "expanded";

    /** <summary>Git's own folder, never shown: a folder in a repository, a file in a worktree or submodule.</summary> */
    private const string GitFolder = ".git";

    /** <summary>How long after a first change on disk the tree is updated, with every change until then.</summary> */
    private static readonly TimeSpan WatchDelay = TimeSpan.FromMilliseconds(100);

    /** <summary>Lists every entry, hidden ones too, and skips what cannot be read.</summary> */
    private static readonly EnumerationOptions Listing = new() { AttributesToSkip = 0, IgnoreInaccessible = true, RecurseSubdirectories = false };

    /** <summary>The workbench whose side panel shows the tree.</summary> */
    private readonly Workbench _workbench;

    /** <summary>Opens files.</summary> */
    private readonly FileActions _files;

    /** <summary>The settings.</summary> */
    private readonly ISettings _settings;

    /** <summary>Runs work on the editor's loop.</summary> */
    private readonly IEditorLoop _loop;

    /** <summary>Finds what git ignores.</summary> */
    private readonly IGitIgnoreChecker _git;

    /** <summary>Says which files changed.</summary> */
    private readonly VersionControlService _repositories;

    /** <summary>The changed files as they were last drawn.</summary> */
    private FileChange[] _drawn = [];

    /** <summary>The log.</summary> */
    private readonly ILogger _logger;

    /** <summary>Watches the folders listed.</summary> */
    private readonly FolderWatcher _watcher;

    /** <summary>The workspace, whose folders the tree shows.</summary> */
    private readonly IWorkspace _workspace;

    /** <summary>The subscriptions to changed settings and a changed workspace.</summary> */
    private readonly IDisposable[] _subscriptions;

    /** <summary>The folders whose entries the tree shows, the workspace's among them: listed, and not collapsed since.</summary> */
    private readonly HashSet<string> _listed = new(FilePaths.Comparer);

    /** <summary>Stops the reveal under way when another starts.</summary> */
    private CancellationTokenSource? _reveal;

    /** <summary>Whether a reveal of the active editor's file is posted to the loop and has not run yet.</summary> */
    private bool _revealPosted;

    /** <summary>Whether <see cref="Dispose"/> ran, after which a reveal posted before does nothing.</summary> */
    private bool _disposed;

    /** <summary>The folders to expand when the tree opens, asked for before it was; null when there are none.</summary> */
    private string[]? _toExpand;

    /**
    * <summary>
    * Creates the Explorer of the workspace's folders, and starts following the active editor
    * and the workspace; its tree opens when the side panel first shows it.
    * </summary>
    * <param name="workbench">The workbench whose side panel shows the tree.</param>
    * <param name="files">Opens files.</param>
    * <param name="workspace">The workspace, whose folders the tree shows.</param>
    * <param name="settings">The settings.</param>
    * <param name="events">Announces settings that change.</param>
    * <param name="loop">Runs work on the editor's loop.</param>
    * <param name="git">Finds what git ignores.</param>
    * <param name="repositories">Says which files changed.</param>
    * <param name="time">Times the updates after changes on disk.</param>
    * <param name="logger">The log.</param>
    */
    public FileExplorer(Workbench workbench, FileActions files, IWorkspace workspace, ISettings settings, IEventBus events, IEditorLoop loop, IGitIgnoreChecker git, VersionControlService repositories, TimeProvider time, ILogger<FileExplorer> logger)
    {
        _workbench = workbench;
        _files = files;
        _workspace = workspace;
        _settings = settings;
        _loop = loop;
        _git = git;
        _repositories = repositories;
        _logger = logger;
        _watcher = new FolderWatcher(WatchDelay, time, changes => _loop.Post(() => OnDiskChanged(changes)), logger);
        _subscriptions =
        [
            events.Subscribe<ConfigurationChanged>(changed =>
            {
                if (changed.Keys.Contains(ExplorerSettings.HideGitIgnored.Key))
                {
                    _loop.Post(Refresh);
                }
            }),
            events.Subscribe<WorkspaceChanged>(_ => _loop.Post(OnWorkspaceChanged)),
        ];
        _workbench.ActiveEditorChanged += OnActiveEditorChanged;
        _repositories.Changed += OnRepositoriesChanged;
    }

    /** <summary>The workspace's folders, which the tree shows; the folder termde opened alone in a plain folder.</summary> */
    public IReadOnlyList<WorkspaceFolder> Folders => _workspace.Folders;

    /**
    * <summary>
    * Whether the tree's top items are the workspace's folders, which it does when there are
    * several; with one, the tree shows that folder's entries at its top.
    * </summary>
    */
    public bool ShowsFolders => Folders.Count > 1;

    /**
    * <summary>
    * The workspace's first folder: the one whose entries are at the tree's top when it is
    * the only one, and where a new file goes when nothing is selected.
    * </summary>
    */
    public string Root => Folders[0].Path;

    /** <summary>The full path of the file or folder selected in the tree; null when none is, or the tree is not open.</summary> */
    public string? SelectedPath => _workbench.GetTreeSelection(WorkbenchRegion.SidePanel, ViewId);

    /**
    * <summary>
    * The full paths of the folders expanded in the tree: those in sight, from the top, then
    * those waiting to be listed (see <see cref="ExpandFolders"/>). Before the tree opens,
    * those it will expand when it does.
    * </summary>
    */
    public IReadOnlyList<string> ExpandedFolders => _toExpand ?? _workbench.GetExpandedTreeItems(WorkbenchRegion.SidePanel, ViewId);

    /** <summary>The folders watched, for tests: those whose entries the tree shows.</summary> */
    internal IReadOnlyList<string> WatchedFolders => _watcher.Folders;

    /**
    * <summary>
    * Opens the tree in the side panel, or brings it to the top there, and selects the active
    * editor's file when the setting says to. What the icon bar's Explorer entry does when the
    * side panel does not have the view.
    * </summary>
    */
    public void Show()
    {
        _workbench.OpenTreeView(WorkbenchRegion.SidePanel, ViewId, Title, this, EmptyText);
        if (_toExpand is not null)
        {
            _workbench.ExpandTreeItems(WorkbenchRegion.SidePanel, ViewId, _toExpand);
            _toExpand = null;
        }

        if (_settings.GetValue(ExplorerSettings.AutoReveal))
        {
            RevealActiveFile();
        }
    }

    /**
    * <summary>
    * Expands folders in the tree, each once the folder it is in is listed, so a folder and
    * folders below it come back in one go: as when termde starts again in a workspace, or a
    * folder that was expanded is renamed. Before the tree opens, they are expanded when it
    * does.
    * </summary>
    * <param name="folders">The folders' full paths.</param>
    */
    public void ExpandFolders(IEnumerable<string> folders)
    {
        ArgumentNullException.ThrowIfNull(folders);
        string[] paths = [.. folders];
        if (!_workbench.ExpandTreeItems(WorkbenchRegion.SidePanel, ViewId, paths))
        {
            _toExpand = [.. (_toExpand ?? []).Concat(paths).Distinct(FilePaths.Comparer)];
        }
    }

    /**
    * <summary>
    * Lists every folder the tree shows again, as when files changed in a way the watching
    * missed, such as on a network drive, or git's own ignore rules changed.
    * </summary>
    */
    public void Refresh()
    {
        foreach (string folder in _listed.ToList())
        {
            RefreshFolder(folder);
        }
    }

    /**
    * <summary>
    * Lists a folder again, if the tree shows its entries.
    * </summary>
    * <param name="folder">The folder's full path.</param>
    */
    public void RefreshFolder(string folder)
    {
        _workbench.RefreshTree(WorkbenchRegion.SidePanel, ViewId, !ShowsFolders && FilePaths.Comparer.Equals(folder, Root) ? null : folder);
    }

    /**
    * <summary>
    * Finds the workspace folder a path is in.
    * </summary>
    * <param name="path">The full path.</param>
    * <returns>The folder's path, or null when the path is in none of them.</returns>
    */
    public string? FolderOf(string path)
    {
        return Folders.FirstOrDefault(folder => FilePaths.IsAtOrBelow(path, folder.Path))?.Path;
    }

    /**
    * <summary>
    * Whether a path is one of the workspace's folders that the tree shows as its top items,
    * which only the workspace file adds and takes away.
    * </summary>
    * <param name="path">The full path.</param>
    * <returns>True when it is.</returns>
    */
    public bool IsWorkspaceFolder(string path)
    {
        return ShowsFolders && Folders.Any(folder => FilePaths.Comparer.Equals(folder.Path, path));
    }

    /**
    * <summary>
    * Selects the active editor's file in the tree, expanding the folders down to it, when
    * the tree is open.
    * </summary>
    */
    public void RevealActiveFile()
    {
        if (_workbench.ActiveEditor?.Buffer.Path is { } path)
        {
            _ = RevealAsync(path);
        }
    }

    /**
    * <summary>
    * Selects a file or folder in the tree, expanding the folders down to it. A reveal still
    * under way is dropped.
    * </summary>
    * <param name="path">Its full path.</param>
    * <returns>False when it is not in the workspace's folders (or is the only one, which is no item), is not shown (git ignores it and the setting leaves those out), or the tree is not open.</returns>
    */
    public async Task<bool> RevealAsync(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (FolderOf(full) is not { } folder)
        {
            return false;
        }

        // A workspace folder is an item of its own only when the tree shows several
        List<string> ids = ShowsFolders ? [folder] : [];
        string current = folder;
        foreach (string part in Path.GetRelativePath(folder, full).Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries).Where(part => part != "."))
        {
            current = Path.Combine(current, part);
            ids.Add(current);
        }

        if (ids.Count == 0)
        {
            return false;
        }

        // Not awaited, so no other reveal starts between stopping the last one and taking its place
        _reveal?.Cancel();
        using CancellationTokenSource reveal = new();
        _reveal = reveal;
        try
        {
            return await _workbench.RevealTreeItemAsync(WorkbenchRegion.SidePanel, ViewId, ids, reveal.Token);
        }
        finally
        {
            if (ReferenceEquals(_reveal, reveal))
            {
                _reveal = null;
            }
        }
    }

    /** <inheritdoc/> */
    public async Task<IReadOnlyList<TreeItem>> GetChildrenAsync(string? parentId, CancellationToken cancellationToken)
    {
        if (parentId is null && ShowsFolders)
        {
            return [.. Folders.Select(workspaceFolder => new TreeItem(workspaceFolder.Path, workspaceFolder.Name)
            {
                IsExpandable = true,
                Icon = FileIcons.Folder,
                ExpandedIcon = FileIcons.OpenFolder,
                LabelToken = ExplorerThemeTokens.FolderToken,
            })];
        }

        string folder = parentId ?? Root;
        _listed.Add(folder);
        _watcher.Watch(folder);
        Entry[] entries;
        try
        {
            entries = await Task.Run(() => List(folder), cancellationToken);
        }
        catch (DirectoryNotFoundException)
        {
            // It went: its parent, listed again, drops it
            return [];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogCannotList(folder, exception.Message);
            return [];
        }

        // Asked in an ignored folder too: a file tracked there is not ignored
        IReadOnlySet<string> ignored = await _git.GetIgnoredAsync(folder, [.. entries.Select(entry => entry.Name)], cancellationToken);
        bool hide = _settings.GetValue(ExplorerSettings.HideGitIgnored);
        List<TreeItem> items = [];
        foreach (Entry entry in entries)
        {
            bool isIgnored = ignored.Contains(entry.Name);
            if (isIgnored && hide)
            {
                continue;
            }

            string path = Path.Combine(folder, entry.Name);
            string token = isIgnored ? ExplorerThemeTokens.IgnoredToken : entry.IsFolder ? ExplorerThemeTokens.FolderToken : ExplorerThemeTokens.FileToken;
            items.Add(entry.IsFolder
                ? new TreeItem(path, entry.Name) { IsExpandable = true, Icon = FileIcons.Folder, ExpandedIcon = FileIcons.OpenFolder, LabelToken = token }
                : new TreeItem(path, entry.Name) { Icon = FileIcons.For(entry.Name), LabelToken = token });
        }

        return items;
    }

    /**
    * <summary>
    * Draws a changed file in its color, with its letter, and a folder with one in it in the
    * color of changed files.
    * </summary>
    * <param name="item">The file or folder.</param>
    * <returns>How it looks; null for one that did not change, or is ignored.</returns>
    */
    public TreeItemDecoration? Decorate(TreeItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.LabelToken == ExplorerThemeTokens.IgnoredToken || _repositories.Find(item.Id) is not { } repository)
        {
            return null;
        }

        if (repository.GetChange(item.Id) is { } kind)
        {
            (string mark, string token) = VersionControlView.StyleOf(kind);
            return new TreeItemDecoration(token, mark);
        }

        return item.IsExpandable && repository.HasChangesBelow(item.Id) ? new TreeItemDecoration(VersionControlThemeTokens.ModifiedToken) : null;
    }

    /** <inheritdoc/> */
    public void Open(TreeItem item, bool keepFocus)
    {
        ArgumentNullException.ThrowIfNull(item);
        _files.Open(item.Id);
        if (keepFocus)
        {
            _workbench.Focus(WorkbenchRegion.SidePanel);
        }
    }

    /** <inheritdoc/> */
    public void Collapsed(string id)
    {
        _listed.RemoveWhere(folder => FilePaths.IsAtOrBelow(folder, id));
        _watcher.Unwatch(id);
    }

    /** <inheritdoc/> */
    string ISessionPart.Name => SessionPartName;

    /** <inheritdoc/> */
    void ISessionPart.Save(SessionTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        IReadOnlyList<string> expanded = ExpandedFolders;
        if (expanded.Count > 0)
        {
            table.SetPaths(ExpandedKey, expanded);
        }
    }

    /**
    * <summary>
    * Expands the folders that were expanded, those that still exist, so a folder deleted
    * since is forgotten with the next save.
    * </summary>
    * <param name="table">The Explorer's table.</param>
    */
    void ISessionPart.Restore(SessionTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        string[] folders = [.. table.GetPaths(ExpandedKey).Where(Directory.Exists)];
        if (folders.Length > 0)
        {
            ExpandFolders(folders);
        }
    }

    /** <summary>Stops watching and following the active editor.</summary> */
    public void Dispose()
    {
        _disposed = true;
        _workbench.ActiveEditorChanged -= OnActiveEditorChanged;
        _repositories.Changed -= OnRepositoriesChanged;
        foreach (IDisposable subscription in _subscriptions)
        {
            subscription.Dispose();
        }

        _watcher.Dispose();
        _reveal?.Cancel();
    }

    /**
    * <summary>
    * Lists a folder's entries in the order the tree shows them: folders first, then files,
    * each by name ignoring case, then exactly; .git left out. Runs on the thread pool.
    * </summary>
    * <param name="folder">The folder.</param>
    * <returns>The entries.</returns>
    */
    private static Entry[] List(string folder)
    {
        return [.. new DirectoryInfo(folder).EnumerateFileSystemInfos("*", Listing)
            .Where(info => info.Name != GitFolder)
            .Select(info => new Entry(info.Name, info is DirectoryInfo))
            .OrderBy(entry => entry.IsFolder ? 0 : 1)
            .ThenBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(entry => entry.Name, StringComparer.Ordinal)];
    }

    /**
    * <summary>
    * Updates the tree after changes on disk: the folders whose entries changed are listed
    * again, a folder that went makes its parent listed again, and a .gitignore that changed
    * makes every folder shown below it listed again. A file that was only written changes
    * nothing shown.
    * </summary>
    * <param name="changes">What changed.</param>
    */
    private void OnDiskChanged(IReadOnlyList<FolderChange> changes)
    {
        _repositories.RefreshSoon();
        HashSet<string> folders = new(FilePaths.Comparer);
        foreach (FolderChange change in changes)
        {
            if (!_listed.Contains(change.Folder))
            {
                continue;
            }

            if (change.Name == ".gitignore")
            {
                folders.UnionWith(_listed.Where(folder => FilePaths.IsAtOrBelow(folder, change.Folder)));
            }
            else if (change.Name is null)
            {
                folders.Add(change.Folder);
                if (Path.GetDirectoryName(change.Folder) is { } parent && _listed.Contains(parent))
                {
                    folders.Add(parent);
                }
            }
            else if (!change.IsWrite)
            {
                folders.Add(change.Folder);
            }
        }

        foreach (string folder in folders)
        {
            RefreshFolder(folder);
        }
    }

    /**
    * <summary>
    * Shows the workspace's folders anew after its file changed them: the folders listed
    * that are in none of them now are no longer watched, and the tree's top is listed again.
    * </summary>
    */
    private void OnWorkspaceChanged()
    {
        foreach (string folder in _listed.Where(listed => FolderOf(listed) is null).ToList())
        {
            _listed.Remove(folder);
            _watcher.Unwatch(folder);
        }

        _workbench.RefreshTree(WorkbenchRegion.SidePanel, ViewId, null);
    }

    /**
    * <summary>
    * Draws the files again once their repositories were read, if other files changed than
    * before: repositories are read often, and mostly for nothing.
    * </summary>
    * <param name="sender">The repositories.</param>
    * <param name="e">Nothing.</param>
    */
    private void OnRepositoriesChanged(object? sender, EventArgs e)
    {
        FileChange[] changes = [.. _repositories.Repositories.SelectMany(repository => repository.Status.Changes)];
        if (!changes.AsSpan().SequenceEqual(_drawn))
        {
            _drawn = changes;
            _workbench.RedrawTree(WorkbenchRegion.SidePanel, ViewId);
        }
    }

    /**
    * <summary>
    * Selects the new active editor's file, when the setting says to, once the loop gets to
    * it: editors shown one after another in one go, as a session restores them or the
    * command line opens them, make one reveal, of the one left on top. Each revealed at once
    * would expand the folders down to its file before the next took its place
    * (findings/0046).
    * </summary>
    * <param name="sender">The workbench.</param>
    * <param name="editor">The active editor; null when there is none.</param>
    */
    private void OnActiveEditorChanged(object? sender, Editor? editor)
    {
        if (editor?.Buffer.Path is null || _revealPosted || !_settings.GetValue(ExplorerSettings.AutoReveal))
        {
            return;
        }

        _revealPosted = true;
        _loop.Post(() =>
        {
            _revealPosted = false;
            if (!_disposed && _settings.GetValue(ExplorerSettings.AutoReveal))
            {
                RevealActiveFile();
            }
        });
    }

    /**
    * <summary>
    * Logs a folder that cannot be listed.
    * </summary>
    * <param name="folder">The folder.</param>
    * <param name="problem">Why.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "Cannot list {Folder}: {Problem}")]
    private partial void LogCannotList(string folder, string problem);

    /**
    * <summary>
    * An entry of a folder.
    * </summary>
    * <param name="Name">Its name.</param>
    * <param name="IsFolder">True for a folder, or a link to one.</param>
    */
    private sealed record Entry(string Name, bool IsFolder);
}

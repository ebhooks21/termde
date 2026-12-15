/**
* FileExplorer.cs
* Author: Eric Hooks, 2026
* Purpose: The Explorer: the workspace folder as a tree in the side panel. Each folder is
* listed when it is expanded, folders first and then files by name, with what git ignores
* dimmed or left out and .git never shown; the folders in sight are watched, so the tree
* follows files created, deleted, and renamed; and the active editor's file is selected as
* editors change.
*/

using Microsoft.Extensions.Logging;
using Termde.Core.Editors;
using Termde.Core.Files;
using Termde.Core.Views;
using Termde.Sdk.Configuration;
using Termde.Sdk.Events;
using Termde.Sdk.Threading;
using Termde.Sdk.Views;

namespace Termde.Core.Explorer;

/**
* <summary>
* Gives the side panel's Explorer its items, opens its files, keeps it in step with the
* disk, and reveals files in it. Item ids are full paths. Everything but the listing itself
* runs on the editor's loop.
* </summary>
*/
public sealed partial class FileExplorer : ITreeDataProvider, IDisposable
{
    /** <summary>The view's id, which is also its icon bar entry's.</summary> */
    public const string ViewId = "explorer";

    /** <summary>The view's title.</summary> */
    public const string Title = "Explorer";

    /** <summary>What the view says when the folder has nothing to show.</summary> */
    public const string EmptyText = "The folder is empty.";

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

    /** <summary>The log.</summary> */
    private readonly ILogger _logger;

    /** <summary>Watches the folders listed.</summary> */
    private readonly FolderWatcher _watcher;

    /** <summary>The configuration change subscription.</summary> */
    private readonly IDisposable _subscription;

    /** <summary>The folders whose entries the tree shows, the root among them: listed, and not collapsed since.</summary> */
    private readonly HashSet<string> _listed = new(FilePaths.Comparer);

    /** <summary>Stops the reveal under way when another starts.</summary> */
    private CancellationTokenSource? _reveal;

    /**
    * <summary>
    * Creates the Explorer of the folder termde opened, and starts following the active
    * editor; its tree opens when the side panel first shows it.
    * </summary>
    * <param name="workbench">The workbench whose side panel shows the tree.</param>
    * <param name="files">Opens files, and gives the workspace folder.</param>
    * <param name="settings">The settings.</param>
    * <param name="events">Announces settings that change.</param>
    * <param name="loop">Runs work on the editor's loop.</param>
    * <param name="git">Finds what git ignores.</param>
    * <param name="time">Times the updates after changes on disk.</param>
    * <param name="logger">The log.</param>
    */
    public FileExplorer(Workbench workbench, FileActions files, ISettings settings, IEventBus events, IEditorLoop loop, IGitIgnoreChecker git, TimeProvider time, ILogger<FileExplorer> logger)
    {
        _workbench = workbench;
        _files = files;
        _settings = settings;
        _loop = loop;
        _git = git;
        _logger = logger;
        Root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(files.WorkspaceFolder));
        _watcher = new FolderWatcher(WatchDelay, time, changes => _loop.Post(() => OnDiskChanged(changes)), logger);
        _subscription = events.Subscribe<ConfigurationChanged>(changed =>
        {
            if (changed.Keys.Contains(ExplorerSettings.HideGitIgnored.Key))
            {
                _loop.Post(Refresh);
            }
        });
        _workbench.ActiveEditorChanged += OnActiveEditorChanged;
    }

    /** <summary>The folder the tree shows: the workspace folder.</summary> */
    public string Root { get; }

    /** <summary>The full path of the file or folder selected in the tree; null when none is, or the tree is not open.</summary> */
    public string? SelectedPath => _workbench.GetTreeSelection(WorkbenchRegion.SidePanel, ViewId);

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
        if (_settings.GetValue(ExplorerSettings.AutoReveal))
        {
            RevealActiveFile();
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
        _workbench.RefreshTree(WorkbenchRegion.SidePanel, ViewId, FilePaths.Comparer.Equals(folder, Root) ? null : folder);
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
    * <returns>False when it is not in the workspace folder, is not shown (git ignores it and the setting leaves those out), or the tree is not open.</returns>
    */
    public async Task<bool> RevealAsync(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        string relative = Path.GetRelativePath(Root, Path.GetFullPath(path));
        if (relative == "." || Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            return false;
        }

        List<string> ids = [];
        string current = Root;
        foreach (string part in relative.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            ids.Add(current);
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

    /** <summary>Stops watching and following the active editor.</summary> */
    public void Dispose()
    {
        _workbench.ActiveEditorChanged -= OnActiveEditorChanged;
        _subscription.Dispose();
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
    * Selects the new active editor's file, when the setting says to.
    * </summary>
    * <param name="sender">The workbench.</param>
    * <param name="editor">The active editor; null when there is none.</param>
    */
    private void OnActiveEditorChanged(object? sender, Editor? editor)
    {
        if (editor?.Buffer.Path is { } path && _settings.GetValue(ExplorerSettings.AutoReveal))
        {
            _ = RevealAsync(path);
        }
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

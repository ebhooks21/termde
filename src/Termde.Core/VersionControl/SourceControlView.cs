/**
* SourceControlView.cs
* Author: Eric Hooks, 2026
* Purpose: The side panel's Source Control view: the changed files of the repositories, as
* those with conflicts, those staged, and the rest, and which of them the user has selected.
*/

using System.Globalization;
using Termde.Core.Editors;
using Termde.Core.Files;
using Termde.Core.Views;
using Termde.Sdk.Commands;
using Termde.Sdk.Configuration;
using Termde.Sdk.Events;
using Termde.Sdk.VersionControl;
using Termde.Sdk.Views;
using Termde.Sdk.Workspaces;

namespace Termde.Core.VersionControl;

/** <summary>The groups the changed files are listed in.</summary> */
public enum ChangeGroup
{
    /** <summary>Those with conflicts to resolve.</summary> */
    Conflicts,

    /** <summary>What the next commit has.</summary> */
    Staged,

    /** <summary>What it does not have yet.</summary> */
    Changes,
}

/**
* <summary>
* Changed files that a command is for.
* </summary>
* <param name="Repository">Their repository.</param>
* <param name="Group">Which of their changes are meant.</param>
* <param name="Files">The files.</param>
*/
public sealed record ChangeSelection(FollowedRepository Repository, ChangeGroup Group, IReadOnlyList<FileChange> Files);

/**
* <summary>
* Lists the changed files. It belongs to the editor loop.
* </summary>
*/
public sealed class SourceControlView : ITreeDataProvider, IIconBarContributor, IMenuContributor, IDisposable
{
    /** <summary>The view's id, and its icon bar entry's.</summary> */
    public const string ViewId = Menus.SourceControl;

    /** <summary>The view's title.</summary> */
    public const string Title = "Source Control";

    /**
    * <summary>
    * Source Control's icon: a branch in Nerd Font glyphs, as in the Phase 0 spike, and the
    * plus-minus sign of a change otherwise, which almost every font has (findings/0028).
    * </summary>
    */
    public static readonly Icon EntryIcon = new("\uE0A0", "±", "G");

    /** <summary>What an item's id starts with when it is a repository's.</summary> */
    private const string RepositoryItem = "Repository";

    /** <summary>Between the parts of an item's id, which are its group, its repository, and its file.</summary> */
    private const char Separator = '\0';

    /** <summary>The workbench.</summary> */
    private readonly Workbench _workbench;

    /** <summary>The repositories.</summary> */
    private readonly VersionControlService _repositories;

    /** <summary>Shows how a file changed.</summary> */
    private readonly DiffView _diff;

    /** <summary>Opens files.</summary> */
    private readonly FileActions _files;

    /** <summary>Tells whether the workspace is trusted.</summary> */
    private readonly IWorkspace _workspace;

    /** <summary>The settings.</summary> */
    private readonly ISettings _settings;

    /** <summary>What stops following the settings and the workspace.</summary> */
    private readonly IDisposable[] _subscriptions;

    /** <summary>The groups and repositories that were expanded as they came, so one the user collapsed stays so.</summary> */
    private readonly HashSet<string> _expanded = new(StringComparer.Ordinal);

    /** <summary>What was listed last, to list again only what changed.</summary> */
    private (string Root, FileChange[] Changes)[] _listed = [];

    /**
    * <summary>
    * Creates it, with the view not open yet.
    * </summary>
    * <param name="workbench">The workbench.</param>
    * <param name="repositories">The repositories.</param>
    * <param name="diff">Shows how a file changed.</param>
    * <param name="files">Opens files.</param>
    * <param name="workspace">Tells whether the workspace is trusted.</param>
    * <param name="settings">The settings.</param>
    * <param name="events">Tells of changed settings, folders, and trust.</param>
    */
    public SourceControlView(Workbench workbench, VersionControlService repositories, DiffView diff, FileActions files, IWorkspace workspace, ISettings settings, IEventBus events)
    {
        ArgumentNullException.ThrowIfNull(repositories);
        ArgumentNullException.ThrowIfNull(events);
        _workbench = workbench;
        _repositories = repositories;
        _diff = diff;
        _files = files;
        _workspace = workspace;
        _settings = settings;
        _repositories.Changed += OnRepositoriesChanged;
        _subscriptions =
        [
            events.Subscribe<WorkspaceChanged>(_ => ShowEmptyText()),
            events.Subscribe<WorkspaceTrustChanged>(_ => ShowEmptyText()),
            events.Subscribe<ConfigurationChanged>(changed =>
            {
                if (changed.Keys.Contains(VersionControlSettings.Enabled.Key))
                {
                    ShowEmptyText();
                }
            }),
        ];
    }

    /** <summary>Whether the view has the focus.</summary> */
    public bool HasFocus => _workbench.Current.Focus == WorkbenchRegion.SidePanel && _workbench.GetPanelViewId(WorkbenchRegion.SidePanel) == ViewId;

    /** <summary>Why there is nothing to list.</summary> */
    private string EmptyText =>
        !_settings.GetValue(VersionControlSettings.Enabled) ? "Version control is off"
        : _workspace is { IsWorkspace: true, IsTrusted: false } ? "The workspace is not trusted"
        : _repositories.Repositories.Count == 0 ? "No repository was found"
        : "No changes";

    /** <inheritdoc/> */
    public IEnumerable<IconBarEntry> GetIconBarEntries()
    {
        yield return new IconBarEntry { Id = ViewId, Title = Title, Icon = EntryIcon, Order = 200, Open = Show };
    }

    /** <inheritdoc/> */
    public IEnumerable<MenuItemDefinition> GetMenuItems()
    {
        // As a click on the entry: shows the view, or hides the side panel when it shows it
        yield return new MenuItemDefinition
        {
            Menu = Menus.View,
            Command = IconBarCommands.ActivateId,
            Arguments = CommandArguments.Empty.With(IconBarCommands.EntryParameter, ViewId),
            Title = Title,
            Group = 10,
            Order = 200,
        };
    }

    /** <summary>Shows the view in the side panel.</summary> */
    public void Show()
    {
        _workbench.OpenTreeView(WorkbenchRegion.SidePanel, ViewId, Title, this, EmptyText);
    }

    /**
    * <summary>
    * Finds the files a command is for: those of the item selected while the view has the focus,
    * or the one a diff shows while that has it.
    * </summary>
    * <returns>The files; null for none, as for a repository's item.</returns>
    */
    public async Task<ChangeSelection?> GetSelectionAsync()
    {
        if (_diff.Focused is var (path, isStaged))
        {
            return _repositories.Find(path) is not { } shown ? null
                : isStaged ? Pick(shown, ChangeGroup.Staged, path)
                : Pick(shown, ChangeGroup.Conflicts, path) ?? Pick(shown, ChangeGroup.Changes, path) ?? await PickUntrackedAsync(shown, path);
        }

        if (!HasFocus || _workbench.GetTreeSelection(WorkbenchRegion.SidePanel, ViewId) is not { } id || Parse(id) is not var (repository, group, file) || group is not { } selected)
        {
            return null;
        }

        return file is null
            ? new ChangeSelection(repository, selected, [.. FilesOf(repository, selected)])
            : Pick(repository, selected, file) ?? (selected == ChangeGroup.Changes ? await PickUntrackedAsync(repository, file) : null);
    }

    /**
    * <summary>
    * Finds the repository a command is for: the selected item's while the view has the focus, or
    * else the one of the file shown, or else the first.
    * </summary>
    * <returns>The repository; null when none is followed.</returns>
    */
    public FollowedRepository? GetRepository()
    {
        if (HasFocus && _workbench.GetTreeSelection(WorkbenchRegion.SidePanel, ViewId) is { } id && Parse(id) is var (repository, _, _))
        {
            return repository;
        }

        string? shown = _diff.Focused?.Path ?? _workbench.ActiveEditor?.Buffer.Path;
        return (shown is null ? null : _repositories.Find(shown)) ?? (_repositories.Repositories is [{ } first, ..] ? first : null);
    }

    /**
    * <summary>Lists the files of a group.</summary>
    * <param name="repository">The repository.</param>
    * <param name="group">The group.</param>
    * <returns>The files, in the order of their paths.</returns>
    */
    public static IEnumerable<FileChange> FilesOf(FollowedRepository repository, ChangeGroup group)
    {
        ArgumentNullException.ThrowIfNull(repository);
        return repository.Status.Changes.Where(change => change.Kind == FileChangeKind.Conflicted
            ? group == ChangeGroup.Conflicts
            : (group == ChangeGroup.Staged && change.Staged is not null) || (group == ChangeGroup.Changes && change.Unstaged is not null));
    }

    /** <inheritdoc/> */
    public async Task<IReadOnlyList<TreeItem>> GetChildrenAsync(string? parentId, CancellationToken cancellationToken)
    {
        if (parentId is null)
        {
            return ListTop();
        }

        if (Parse(parentId) is not var (repository, group, folder))
        {
            return [];
        }

        if (group is not { } selected)
        {
            return ListGroups(repository);
        }

        if (folder is null)
        {
            return [.. FilesOf(repository, selected).Select(change => ItemOf(repository, selected, change))];
        }

        // A folder that version control does not know lists the files in it, by their paths from there
        IReadOnlyList<string> files = await repository.Provider.GetUntrackedFilesAsync(repository.Repository, folder, cancellationToken);
        return [.. files.Select(file => new TreeItem(IdOf(repository, selected, file), Path.GetRelativePath(folder, file)))];
    }

    /** <inheritdoc/> */
    public TreeItemDecoration? Decorate(TreeItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (Parse(item.Id) is not (var repository, { } group, { } file))
        {
            return null;
        }

        FileChange? change = Pick(repository, group, file)?.Files[0];
        FileChangeKind kind = group switch
        {
            ChangeGroup.Conflicts => FileChangeKind.Conflicted,
            ChangeGroup.Staged => change?.Staged ?? FileChangeKind.Modified,
            _ => change?.Unstaged ?? FileChangeKind.Untracked,
        };
        (string mark, string token) = VersionControlView.StyleOf(kind);
        return new TreeItemDecoration(token, mark);
    }

    /** <inheritdoc/> */
    public void Open(TreeItem item, bool keepFocus)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (Parse(item.Id) is not (_, { } group, { } file))
        {
            return;
        }

        // A conflict is resolved in the file
        if (group == ChangeGroup.Conflicts && File.Exists(file))
        {
            if (_files.Open(file) is not null && keepFocus)
            {
                _workbench.Focus(WorkbenchRegion.SidePanel);
            }

            return;
        }

        _ = _diff.OpenAsync(file, group == ChangeGroup.Staged, keepFocus);
    }

    /** <inheritdoc/> */
    public void Collapsed(string id)
    {
        // Nothing is watched for an item
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _repositories.Changed -= OnRepositoriesChanged;
        foreach (IDisposable subscription in _subscriptions)
        {
            subscription.Dispose();
        }
    }

    /**
    * <summary>Lists the files again when what the repositories have changed.</summary>
    * <param name="sender">The repositories.</param>
    * <param name="e">Nothing.</param>
    */
    private void OnRepositoriesChanged(object? sender, EventArgs e)
    {
        ShowEmptyText();
        IReadOnlyList<string> expanded = _workbench.GetExpandedTreeItems(WorkbenchRegion.SidePanel, ViewId);
        (string Root, FileChange[] Changes)[] now = [.. _repositories.Repositories.Select(repository => (repository.Repository.Root, repository.Status.Changes.ToArray()))];
        bool isSame = now.Length == _listed.Length && now.Zip(_listed).All(pair => pair.First.Root == pair.Second.Root && pair.First.Changes.SequenceEqual(pair.Second.Changes));
        _listed = now;
        if (!isSame && !_workbench.RefreshTree(WorkbenchRegion.SidePanel, ViewId, itemId: null))
        {
            return;
        }

        // What is in a folder that version control does not know may have changed without the rest
        foreach (string id in expanded.Where(id => !isSame || Parse(id) is (_, _, not null)))
        {
            _workbench.RefreshTree(WorkbenchRegion.SidePanel, ViewId, id);
        }
    }

    /** <summary>Says why there is nothing to list, should the view be empty.</summary> */
    private void ShowEmptyText()
    {
        _workbench.SetTreeEmptyText(WorkbenchRegion.SidePanel, ViewId, EmptyText);
    }

    /**
    * <summary>Lists the repositories with changes, or the groups of the only one.</summary>
    * <returns>The items.</returns>
    */
    private List<TreeItem> ListTop()
    {
        if (_repositories.Repositories is [{ } only])
        {
            return ListGroups(only);
        }

        List<TreeItem> items = [];
        foreach (FollowedRepository repository in _repositories.Repositories)
        {
            if (repository.Status.Changes.Count == 0)
            {
                // It comes back expanded, with its groups
                _expanded.RemoveWhere(id => id.Split(Separator)[1] == repository.Repository.Root);
                continue;
            }

            items.Add(new TreeItem($"{RepositoryItem}{Separator}{repository.Repository.Root}", Path.GetFileName(repository.Repository.Root)) { IsExpandable = true });
        }

        ExpandNew(items);
        return items;
    }

    /**
    * <summary>Lists the groups of a repository that have files.</summary>
    * <param name="repository">The repository.</param>
    * <returns>The items.</returns>
    */
    private List<TreeItem> ListGroups(FollowedRepository repository)
    {
        List<TreeItem> items = [];
        foreach (ChangeGroup group in Enum.GetValues<ChangeGroup>())
        {
            int count = FilesOf(repository, group).Count();
            if (count > 0)
            {
                items.Add(new TreeItem(IdOf(repository, group), $"{group} ({count.ToString(CultureInfo.InvariantCulture)})") { IsExpandable = true });
            }
            else
            {
                // One that comes back is expanded again
                _expanded.Remove(IdOf(repository, group));
            }
        }

        ExpandNew(items);
        return items;
    }

    /**
    * <summary>Expands the items that come for the first time.</summary>
    * <param name="items">The items.</param>
    */
    private void ExpandNew(List<TreeItem> items)
    {
        List<string> added = [.. items.Select(item => item.Id).Where(_expanded.Add)];
        if (added.Count > 0)
        {
            _workbench.ExpandTreeItems(WorkbenchRegion.SidePanel, ViewId, added);
        }
    }

    /**
    * <summary>
    * Makes a file's item: its name, and after it the folder it is in, which a narrow panel cuts
    * off first.
    * </summary>
    * <param name="repository">The repository.</param>
    * <param name="group">The group it is listed in.</param>
    * <param name="change">The file.</param>
    * <returns>The item.</returns>
    */
    private static TreeItem ItemOf(FollowedRepository repository, ChangeGroup group, FileChange change)
    {
        bool isFolder = Path.EndsInDirectorySeparator(change.Path);
        string path = Path.GetRelativePath(repository.Repository.Root, Path.TrimEndingDirectorySeparator(change.Path));
        string label = Path.GetFileName(path) + (isFolder ? "/" : string.Empty);
        if (change.OriginalPath is { } original && (group == ChangeGroup.Staged ? change.Staged : change.Unstaged) == FileChangeKind.Renamed)
        {
            label += $" (was {Path.GetRelativePath(repository.Repository.Root, original)})";
        }

        if (Path.GetDirectoryName(path) is { Length: > 0 } folder)
        {
            label += $"  {folder}";
        }

        return new TreeItem(IdOf(repository, group, change.Path), label) { IsExpandable = isFolder };
    }

    /**
    * <summary>Makes an item's id.</summary>
    * <param name="repository">The repository.</param>
    * <param name="group">The group.</param>
    * <param name="file">The file's path; null for the group's own item.</param>
    * <returns>The id.</returns>
    */
    private static string IdOf(FollowedRepository repository, ChangeGroup group, string? file = null)
    {
        string id = $"{group}{Separator}{repository.Repository.Root}";
        return file is null ? id : $"{id}{Separator}{file}";
    }

    /**
    * <summary>Finds what an item is for.</summary>
    * <param name="id">Its id.</param>
    * <returns>The repository, the group (null for the repository's own item), and the file (null for the group's); null when the repository is no longer followed.</returns>
    */
    private (FollowedRepository Repository, ChangeGroup? Group, string? File)? Parse(string id)
    {
        string[] parts = id.Split(Separator);
        return parts.Length < 2 || _repositories.Repositories.FirstOrDefault(repository => repository.Repository.Root == parts[1]) is not { } repository ? null
            : (repository, Enum.TryParse(parts[0], out ChangeGroup group) ? group : null, parts.ElementAtOrDefault(2));
    }

    /**
    * <summary>Finds a file of a group.</summary>
    * <param name="repository">The repository.</param>
    * <param name="group">The group.</param>
    * <param name="file">The file's path.</param>
    * <returns>It; null when it is not in the group.</returns>
    */
    private static ChangeSelection? Pick(FollowedRepository repository, ChangeGroup group, string file)
    {
        return FilesOf(repository, group).FirstOrDefault(change => FilePaths.Comparer.Equals(change.Path, file)) is { } change ? new ChangeSelection(repository, group, [change]) : null;
    }

    /**
    * <summary>Finds a file in a folder that version control does not know, of which the changes name only the folder.</summary>
    * <param name="repository">The repository.</param>
    * <param name="file">The file's path.</param>
    * <returns>It; null when it is not in such a folder, or is ignored.</returns>
    */
    private static async Task<ChangeSelection?> PickUntrackedAsync(FollowedRepository repository, string file)
    {
        if (repository.Status.Changes.FirstOrDefault(change => Path.EndsInDirectorySeparator(change.Path) && FilePaths.IsAtOrBelow(file, Path.TrimEndingDirectorySeparator(change.Path))) is not { } folder)
        {
            return null;
        }

        IReadOnlyList<string> files = await repository.Provider.GetUntrackedFilesAsync(repository.Repository, folder.Path, CancellationToken.None);
        return files.Contains(file, FilePaths.Comparer) ? new ChangeSelection(repository, ChangeGroup.Changes, [new FileChange(file, null, FileChangeKind.Untracked)]) : null;
    }
}

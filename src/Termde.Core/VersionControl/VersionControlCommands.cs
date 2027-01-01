/**
* VersionControlCommands.cs
* Author: Eric Hooks, 2026
* Purpose: The commands that stage, discard, and commit, their keys, the VCS menu, and the
* context menu of the Source Control view.
*/

using Termde.Core.Editors;
using Termde.Core.Files;
using Termde.Core.Views;
using Termde.Sdk.Commands;
using Termde.Sdk.Keymaps;
using Termde.Sdk.VersionControl;
using Termde.Sdk.Views;

namespace Termde.Core.VersionControl;

/**
* <summary>
* Contributes the commands on changes.
* </summary>
* <param name="view">Knows what is selected.</param>
* <param name="actions">What the commands do.</param>
* <param name="diff">Shows how a file changed.</param>
* <param name="files">Opens files.</param>
* <param name="repositories">The repositories.</param>
* <param name="workbench">The workbench.</param>
*/
public sealed class VersionControlCommands(SourceControlView view, VersionControlActions actions, DiffView diff, FileActions files, VersionControlService repositories, Workbench workbench)
    : ICommandContributor, IKeyBindingContributor, IMenuContributor
{
    /** <summary>The id of the command that shows the Source Control view, with the focus.</summary> */
    public const string ShowId = "vcs.show";

    /** <summary>The id of the command that stages what is selected.</summary> */
    public const string StageId = "vcs.stage";

    /** <summary>The id of the command that takes what is selected out of what is staged.</summary> */
    public const string UnstageId = "vcs.unstage";

    /** <summary>The id of the command that discards the changes selected.</summary> */
    public const string DiscardId = "vcs.discard";

    /** <summary>The id of the command that opens the file selected.</summary> */
    public const string OpenFileId = "vcs.openFile";

    /** <summary>The id of the command that shows how the file in the editor changed.</summary> */
    public const string OpenChangesId = "vcs.openChanges";

    /** <summary>The id of the command that stages every change.</summary> */
    public const string StageAllId = "vcs.stageAll";

    /** <summary>The id of the command that takes back all that is staged.</summary> */
    public const string UnstageAllId = "vcs.unstageAll";

    /** <summary>The id of the command that commits.</summary> */
    public const string CommitId = "vcs.commit";

    /** <summary>The id of the command that commits in place of the last commit.</summary> */
    public const string AmendId = "vcs.amend";

    /** <summary>The id of the command that stops what git is doing.</summary> */
    public const string CancelId = "vcs.cancel";

    /** <summary>The commands' category.</summary> */
    private const string Category = "Git";

    /** <summary>While the view has the focus.</summary> */
    private const string ViewFocus = $"{Workbench.FocusedTreeKey} == '{SourceControlView.ViewId}'";

    /** <summary>While a diff has the focus.</summary> */
    private const string DiffFocus = $"{Workbench.FocusedTextViewKey} == '{DiffView.ViewId}'";

    /** <summary>While something that can be staged has the focus: an item of the view, or a diff.</summary> */
    private const string ChangeFocus = $"({ViewFocus} && {Workbench.TreeHasSelectionKey}) || {DiffFocus}";

    /** <summary>How long a message in the status bar stays.</summary> */
    private static readonly TimeSpan MessageDuration = TimeSpan.FromSeconds(3);

    /** <inheritdoc/> */
    public IEnumerable<CommandDefinition> GetCommands()
    {
        yield return Command(ShowId, "Show Source Control", null, _ =>
        {
            if (!workbench.OpenIconBarEntry(SourceControlView.ViewId))
            {
                view.Show();
            }

            workbench.Focus(WorkbenchRegion.SidePanel);
            return Task.CompletedTask;
        });
        yield return Command(StageId, "Stage", ChangeFocus, token => OnSelectionAsync(actions.StageAsync, token));
        yield return Command(UnstageId, "Unstage", ChangeFocus, token => OnSelectionAsync(actions.UnstageAsync, token));
        yield return Command(DiscardId, "Discard Changes...", ChangeFocus, token => OnSelectionAsync(actions.DiscardAsync, token));
        yield return Command(OpenFileId, "Open File", $"{ViewFocus} && {Workbench.TreeHasSelectionKey}", _ => OpenFileAsync());
        yield return Command(OpenChangesId, "Open Changes", Workbench.ActiveEditorKey, _ => OpenChangesAsync());
        yield return Command(StageAllId, "Stage All", null, token => OnAllAsync(ChangeGroup.Changes, actions.StageAsync, token));
        yield return Command(UnstageAllId, "Unstage All", null, token => OnAllAsync(ChangeGroup.Staged, actions.UnstageAsync, token));
        yield return Command(CommitId, "Commit...", null, token => CommitAsync(amend: false, token));
        yield return Command(AmendId, "Amend Last Commit...", null, token => CommitAsync(amend: true, token));
        yield return Command(CancelId, "Stop Running Operation", null, _ =>
        {
            actions.Cancel();
            return Task.CompletedTask;
        });
    }

    /** <inheritdoc/> */
    public IEnumerable<KeyBindingDefinition> GetKeyBindings()
    {
        yield return new KeyBindingDefinition { Keys = "ctrl+k g", Command = ShowId };
        yield return new KeyBindingDefinition { Keys = "o", Command = OpenFileId, When = ViewFocus };

        // The same in a diff, for the file it shows
        foreach (string focus in new[] { ViewFocus, DiffFocus })
        {
            yield return new KeyBindingDefinition { Keys = "s", Command = StageId, When = focus };
            yield return new KeyBindingDefinition { Keys = "u", Command = UnstageId, When = focus };
            yield return new KeyBindingDefinition { Keys = "delete", Command = DiscardId, When = focus };
            yield return new KeyBindingDefinition { Keys = "c", Command = CommitId, When = focus };
        }
    }

    /** <inheritdoc/> */
    public IEnumerable<MenuItemDefinition> GetMenuItems()
    {
        yield return new MenuItemDefinition { Menu = Menus.Vcs, Command = CommitId, Group = 10, Order = 100 };
        yield return new MenuItemDefinition { Menu = Menus.Vcs, Command = AmendId, Group = 10, Order = 200 };
        yield return new MenuItemDefinition { Menu = Menus.Vcs, Command = StageAllId, Group = 20, Order = 100 };
        yield return new MenuItemDefinition { Menu = Menus.Vcs, Command = UnstageAllId, Group = 20, Order = 200 };
        yield return new MenuItemDefinition { Menu = Menus.Vcs, Command = ShowId, Group = 30, Order = 100 };
        yield return new MenuItemDefinition { Menu = Menus.Vcs, Command = OpenChangesId, Group = 30, Order = 200 };
        yield return new MenuItemDefinition { Menu = Menus.Vcs, Command = VersionControlView.RefreshId, Group = 40, Order = 100 };
        yield return new MenuItemDefinition { Menu = Menus.Vcs, Command = CancelId, Group = 40, Order = 200 };
        yield return new MenuItemDefinition { Menu = Menus.SourceControl, Command = StageId, Group = 10, Order = 100 };
        yield return new MenuItemDefinition { Menu = Menus.SourceControl, Command = UnstageId, Group = 10, Order = 200 };
        yield return new MenuItemDefinition { Menu = Menus.SourceControl, Command = DiscardId, Group = 10, Order = 300 };
        yield return new MenuItemDefinition { Menu = Menus.SourceControl, Command = OpenFileId, Group = 20, Order = 100 };
        yield return new MenuItemDefinition { Menu = Menus.SourceControl, Command = CommitId, Group = 30, Order = 100 };
        yield return new MenuItemDefinition { Menu = Menus.SourceControl, Command = AmendId, Group = 30, Order = 200 };
        yield return new MenuItemDefinition { Menu = Menus.SourceControl, Command = VersionControlView.RefreshId, Group = 40, Order = 100 };
    }

    /**
    * <summary>Does something to the files selected.</summary>
    * <param name="change">What.</param>
    * <param name="cancellationToken">Takes questions back.</param>
    * <returns>A task that completes when it is done.</returns>
    */
    private async Task OnSelectionAsync(Func<ChangeSelection, CancellationToken, Task> change, CancellationToken cancellationToken)
    {
        if (await view.GetSelectionAsync() is { } selection)
        {
            await change(selection, cancellationToken);
        }
        else
        {
            Say("There is no change selected");
        }
    }

    /**
    * <summary>Does something to all files of a group.</summary>
    * <param name="group">The group.</param>
    * <param name="change">What.</param>
    * <param name="cancellationToken">Takes questions back.</param>
    * <returns>A task that completes when it is done.</returns>
    */
    private async Task OnAllAsync(ChangeGroup group, Func<ChangeSelection, CancellationToken, Task> change, CancellationToken cancellationToken)
    {
        if (Repository() is { } repository)
        {
            await change(new ChangeSelection(repository, group, [.. SourceControlView.FilesOf(repository, group)]), cancellationToken);
        }
    }

    /**
    * <summary>Commits.</summary>
    * <param name="amend">Whether in place of the last commit.</param>
    * <param name="cancellationToken">Takes questions back.</param>
    * <returns>A task that completes when it is done.</returns>
    */
    private async Task CommitAsync(bool amend, CancellationToken cancellationToken)
    {
        if (Repository() is { } repository)
        {
            await actions.CommitAsync(repository, amend, cancellationToken);
        }
    }

    /**
    * <summary>Opens the file selected.</summary>
    * <returns>A task that completes when it is open.</returns>
    */
    private async Task OpenFileAsync()
    {
        if (await view.GetSelectionAsync() is not { Files: [{ } file] } || !File.Exists(file.Path))
        {
            Say("There is no file selected that is on disk");
            return;
        }

        files.Open(file.Path);
    }

    /**
    * <summary>Shows how the file in the editor changed: since it was staged, or what is staged of it when nothing did.</summary>
    * <returns>A task that completes when it shows.</returns>
    */
    private async Task OpenChangesAsync()
    {
        if (workbench.ActiveEditor?.Buffer.Path is not { } path || repositories.Find(path) is not { } repository)
        {
            Say("The file is in no repository that is followed");
            return;
        }

        FileChange? change = repository.Status.Changes.FirstOrDefault(change => FilePaths.Comparer.Equals(change.Path, path));
        await diff.OpenAsync(path, change is { Staged: not null, Unstaged: null }, keepFocus: false);
    }

    /**
    * <summary>Finds the repository to change, or says that there is none.</summary>
    * <returns>It; null for none.</returns>
    */
    private FollowedRepository? Repository()
    {
        FollowedRepository? repository = view.GetRepository();
        if (repository is null)
        {
            Say("There is no repository");
        }

        return repository;
    }

    /**
    * <summary>Says something in the status bar.</summary>
    * <param name="text">What.</param>
    */
    private void Say(string text)
    {
        workbench.ShowStatusMessage(text, MessageDuration);
    }

    /**
    * <summary>Makes a command.</summary>
    * <param name="id">Its id.</param>
    * <param name="title">Its title.</param>
    * <param name="condition">When it applies; null for always.</param>
    * <param name="run">What it does.</param>
    * <returns>The command.</returns>
    */
    private static CommandDefinition Command(string id, string title, string? condition, Func<CancellationToken, Task> run)
    {
        return new CommandDefinition { Id = id, Title = title, Category = Category, Enablement = condition, Handler = (_, cancellationToken) => new ValueTask(run(cancellationToken)) };
    }
}

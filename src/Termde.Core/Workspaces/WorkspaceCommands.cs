/**
* WorkspaceCommands.cs
* Author: Eric Hooks, 2026
* Purpose: The workspace's commands and their menu items: opening a folder or a recent
* workspace, making the folder opened a workspace, opening its workspace file, trusting the
* workspace, and no longer trusting it. It asks the user, the first time a workspace opens,
* whether they trust its files, and shows Restricted in the status bar while they do not.
*/

using Termde.Core.Configuration;
using Termde.Core.Editors;
using Termde.Core.Files;
using Termde.Sdk.Commands;
using Termde.Sdk.Events;
using Termde.Sdk.Notifications;
using Termde.Sdk.Threading;
using Termde.Sdk.Views;
using Termde.Sdk.Workspaces;

namespace Termde.Core.Workspaces;

/**
* <summary>
* Contributes the workspace's commands and menu items, asks about trust, and keeps the status
* bar's Restricted up to date.
* </summary>
*/
public sealed class WorkspaceCommands : ICommandContributor, IMenuContributor, IDisposable
{
    /** <summary>The id of the command that trusts the workspace.</summary> */
    public const string TrustId = "workspace.trust";

    /** <summary>The id of the command that stops trusting the workspace.</summary> */
    public const string StopTrustingId = "workspace.stopTrusting";

    /** <summary>The id of the command that makes the folder opened a workspace.</summary> */
    public const string InitializeId = "workspace.initialize";

    /** <summary>The id of the command that opens the workspace file in an editor.</summary> */
    public const string OpenFileId = "workspace.openFile";

    /** <summary>The id of the command that opens another folder.</summary> */
    public const string OpenFolderId = "workspace.openFolder";

    /** <summary>The id of the command that opens a recent workspace.</summary> */
    public const string OpenRecentId = "workspace.openRecent";

    /** <summary>The id of the status bar's Restricted.</summary> */
    public const string RestrictedSegmentId = "workspace.restricted";

    /** <summary>What the status bar says while the workspace is not trusted.</summary> */
    public const string RestrictedText = "Restricted";

    /** <summary>The button that trusts the workspace.</summary> */
    public const string TrustButton = "trust";

    /** <summary>The button that does not.</summary> */
    public const string DontTrustButton = "dontTrust";

    /** <summary>The category of the commands.</summary> */
    private const string Category = "Workspace";

    /** <summary>Restricted's place at the left of the status bar: before the mode.</summary> */
    private const int RestrictedOrder = -300;

    /** <summary>How much Restricted matters when the bar is too narrow: more than the file's name, less than the cursor.</summary> */
    private const int RestrictedPriority = 175;

    /** <summary>How long the status bar says what an answer did.</summary> */
    private static readonly TimeSpan MessageDuration = TimeSpan.FromSeconds(5);

    /** <summary>The workspace.</summary> */
    private readonly WorkspaceService _workspace;

    /** <summary>The workbench, whose status bar shows Restricted.</summary> */
    private readonly IWorkbench _workbench;

    /** <summary>Asks the question about trust.</summary> */
    private readonly IDialogService _dialogs;

    /** <summary>Names folders in messages.</summary> */
    private readonly ConfigurationFiles _files;

    /** <summary>Opens the workspace file, and asks about unsaved changes before another folder opens.</summary> */
    private readonly FileActions _fileActions;

    /** <summary>The workspaces opened lately.</summary> */
    private readonly RecentWorkspaces _recent;

    /** <summary>Opens another folder, by ending this run.</summary> */
    private readonly WorkspaceSwitch _switch;

    /** <summary>Posts what fails.</summary> */
    private readonly INotificationService _notifications;

    /** <summary>Where the status bar is updated.</summary> */
    private readonly IEditorLoop _loop;

    /** <summary>The subscriptions to the workspace's changes.</summary> */
    private readonly IDisposable[] _subscriptions;

    /** <summary>True while the question about trust is open, so it is never asked twice at once.</summary> */
    private bool _asking;

    /** <summary>True once another folder is to open, so it is never asked for twice.</summary> */
    private bool _switching;

    /**
    * <summary>
    * Creates the commands, and follows the workspace's changes to keep Restricted up to date.
    * </summary>
    * <param name="workspace">The workspace.</param>
    * <param name="workbench">The workbench.</param>
    * <param name="dialogs">Asks the question about trust.</param>
    * <param name="files">Names folders in messages.</param>
    * <param name="fileActions">Opens the workspace file, and asks about unsaved changes.</param>
    * <param name="recent">The workspaces opened lately.</param>
    * <param name="workspaceSwitch">Opens another folder.</param>
    * <param name="notifications">Posts what fails.</param>
    * <param name="events">Announces the workspace's changes.</param>
    * <param name="loop">Where the status bar is updated.</param>
    */
    public WorkspaceCommands(
        WorkspaceService workspace,
        IWorkbench workbench,
        IDialogService dialogs,
        ConfigurationFiles files,
        FileActions fileActions,
        RecentWorkspaces recent,
        WorkspaceSwitch workspaceSwitch,
        INotificationService notifications,
        IEventBus events,
        IEditorLoop loop)
    {
        _workspace = workspace;
        _workbench = workbench;
        _dialogs = dialogs;
        _files = files;
        _fileActions = fileActions;
        _recent = recent;
        _switch = workspaceSwitch;
        _notifications = notifications;
        _loop = loop;
        _subscriptions =
        [
            events.Subscribe<WorkspaceTrustChanged>(_ => _loop.Post(ShowTrust)),
            events.Subscribe<WorkspaceChanged>(_ => _loop.Post(ShowTrust)),
        ];
    }

    /** <inheritdoc/> */
    public IEnumerable<CommandDefinition> GetCommands()
    {
        yield return new CommandDefinition
        {
            Id = OpenFolderId,
            Title = "Open Folder...",
            Category = Category,
            Handler = (_, cancellationToken) => new ValueTask(OpenFolderAsync(cancellationToken)),
        };
        yield return new CommandDefinition
        {
            Id = OpenRecentId,
            Title = "Open Recent Workspace...",
            Category = Category,
            Handler = (_, cancellationToken) => new ValueTask(OpenRecentAsync(cancellationToken)),
        };
        yield return new CommandDefinition
        {
            Id = InitializeId,
            Title = "Initialize Workspace",
            Category = Category,
            Enablement = $"!{WorkspaceContextKeys.IsWorkspace}",
            Handler = CommandDefinition.Run(_ => Initialize()),
        };
        yield return new CommandDefinition
        {
            Id = OpenFileId,
            Title = "Open Workspace File",
            Category = Category,
            Enablement = WorkspaceContextKeys.IsWorkspace,
            Handler = CommandDefinition.Run(_ => _fileActions.Open(_workspace.DefinitionFile)),
        };
        yield return new CommandDefinition
        {
            Id = TrustId,
            Title = "Trust Workspace",
            Category = Category,
            Enablement = $"{WorkspaceContextKeys.IsWorkspace} && !{WorkspaceContextKeys.IsTrusted}",
            Handler = CommandDefinition.Run(_ => Answer(trusted: true)),
        };
        yield return new CommandDefinition
        {
            Id = StopTrustingId,
            Title = "Stop Trusting Workspace",
            Category = Category,
            Enablement = WorkspaceContextKeys.IsTrusted,
            Handler = CommandDefinition.Run(_ => Answer(trusted: false)),
        };
    }

    /** <inheritdoc/> */
    public IEnumerable<MenuItemDefinition> GetMenuItems()
    {
        yield return new MenuItemDefinition { Menu = Menus.File, Command = OpenFolderId, Group = 10, Order = 300 };
        yield return new MenuItemDefinition { Menu = Menus.Workspace, Command = OpenRecentId, Group = 10, Order = 100 };
        yield return new MenuItemDefinition { Menu = Menus.Workspace, Command = InitializeId, Group = 20, Order = 100 };
        yield return new MenuItemDefinition { Menu = Menus.Workspace, Command = OpenFileId, Group = 20, Order = 200 };
        yield return new MenuItemDefinition { Menu = Menus.Workspace, Command = TrustId, Group = 30, Order = 100 };
        yield return new MenuItemDefinition { Menu = Menus.Workspace, Command = StopTrustingId, Group = 30, Order = 200 };
    }

    /**
    * <summary>
    * Shows the workspace's trust in the status bar, and asks the user whether they trust it
    * when they never said. Called once at startup; both happen on the editor's loop, once
    * the frontend runs.
    * </summary>
    */
    public void Start()
    {
        _loop.Post(() =>
        {
            ShowTrust();
            if (_workspace.NeedsTrustAnswer)
            {
                _ = AskAboutTrustAsync();
            }
        });
    }

    /**
    * <summary>
    * Asks the user whether they trust the workspace's files, and acts on the answer: Trust
    * lets its settings apply, Don't Trust keeps it restricted, and both are remembered;
    * Escape keeps it restricted and asks again the next time it opens. Don't Trust is the
    * button Enter presses, as the safe answer.
    * </summary>
    * <param name="cancellationToken">Takes the question back.</param>
    * <returns>The answer: true to trust, false not to, null when there was none.</returns>
    */
    public async Task<bool?> AskAboutTrustAsync(CancellationToken cancellationToken = default)
    {
        if (_asking || !_workspace.IsWorkspace)
        {
            return null;
        }

        _asking = true;
        try
        {
            string? answer = await _dialogs.ConfirmAsync(
                new Confirmation
                {
                    Title = "Trust Workspace?",
                    Message = $"Do you trust the files of the workspace {_workspace.Name} in {_files.Display(_workspace.Folder)}? "
                        + "Its .termde/settings.toml can change settings and bind keys, so trust only a workspace whose files you, "
                        + "or people you trust, wrote. termde remembers the answer, and the Workspace menu changes it.",
                    Buttons = [new DialogButton(TrustButton, "Trust"), new DialogButton(DontTrustButton, "Don't Trust")],
                    DefaultButton = 1,
                },
                cancellationToken);
            switch (answer)
            {
                case TrustButton:
                    Answer(trusted: true);
                    return true;
                case DontTrustButton:
                    Answer(trusted: false);
                    return false;
                default:
                    _workspace.PostponeTrust();
                    _workbench.ShowStatusMessage($"{_workspace.Name} is restricted until you trust it: its settings do not apply", MessageDuration);
                    return null;
            }
        }
        finally
        {
            _asking = false;
        }
    }

    /**
    * <summary>
    * Asks for a folder with a pick list of folders, starting at the folder opened's parent,
    * and opens the one chosen; "." chooses the folder typed itself.
    * </summary>
    * <param name="cancellationToken">Takes the list back.</param>
    * <returns>A task that completes when the folder is to open, or the list closed.</returns>
    */
    public async Task OpenFolderAsync(CancellationToken cancellationToken = default)
    {
        PathCompletion completion = new(_fileActions.Resolve, foldersOnly: true);
        PickListItem<string>? chosen = await _dialogs.PickAsync(
            new PickList<string>
            {
                Title = "Open Folder",
                Placeholder = "Type a folder; Tab completes it, Enter opens it",
                Items = [],
                Text = "../",
                ItemsFor = completion.ItemsFor,
            },
            cancellationToken);
        if (chosen is not null)
        {
            await SwitchToAsync(chosen.Value, cancellationToken);
        }
    }

    /**
    * <summary>
    * Lists the workspaces opened lately that still exist, the most recent first and the one
    * open left out, and opens the one chosen.
    * </summary>
    * <param name="cancellationToken">Takes the list back.</param>
    * <returns>A task that completes when the workspace is to open, or the list closed.</returns>
    */
    public async Task OpenRecentAsync(CancellationToken cancellationToken = default)
    {
        string current = FilePaths.ResolveLinks(_workspace.Folder);
        List<PickListItem<string>> items =
        [
            .. _recent.Get()
                .Where(recent => !FilePaths.Comparer.Equals(recent.Path, current) && File.Exists(Path.Combine(recent.Path, WorkspaceDefinition.FileName)))
                .Select(recent => new PickListItem<string>(recent.Path, recent.Name) { Description = _files.Display(recent.Path) }),
        ];
        if (items.Count == 0)
        {
            _workbench.ShowStatusMessage("No other workspace was opened lately: Open Folder opens one", MessageDuration);
            return;
        }

        PickListItem<string>? chosen = await _dialogs.PickAsync(
            new PickList<string> { Title = "Open Recent Workspace", Placeholder = "Type to filter the workspaces", Items = items },
            cancellationToken);
        if (chosen is not null)
        {
            await SwitchToAsync(chosen.Value, cancellationToken);
        }
    }

    /** <summary>Stops following the workspace's changes.</summary> */
    public void Dispose()
    {
        foreach (IDisposable subscription in _subscriptions)
        {
            subscription.Dispose();
        }
    }

    /**
    * <summary>
    * Opens another folder: asks about unsaved changes, then ends this run so the next opens
    * the folder. The folder open already is not opened again.
    * </summary>
    * <param name="folder">The folder, as a full path.</param>
    * <param name="cancellationToken">Takes the question back.</param>
    * <returns>A task that completes when the folder is to open, or the user said not to.</returns>
    */
    private async Task SwitchToAsync(string folder, CancellationToken cancellationToken)
    {
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        if (FilePaths.Comparer.Equals(FilePaths.ResolveLinks(full), FilePaths.ResolveLinks(_workspace.Folder)))
        {
            _workbench.ShowStatusMessage($"{_files.Display(full)} is open already", MessageDuration);
            return;
        }

        if (!Directory.Exists(full))
        {
            _notifications.Post(NotificationSeverity.Error, $"Cannot open {_files.Display(full)}: it does not exist.", Category);
            return;
        }

        if (_switching || !await _fileActions.ConfirmCloseAllAsync($"opening {_files.Display(full)}", cancellationToken))
        {
            return;
        }

        _switching = true;
        _switch.Open(full);
    }

    /**
    * <summary>
    * Makes the folder opened a workspace, trusted since the user made it, and opens its new
    * workspace file to edit; a file that cannot be written is reported.
    * </summary>
    */
    private void Initialize()
    {
        try
        {
            _workspace.Initialize();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _notifications.Post(NotificationSeverity.Error, $"Cannot make {_files.Display(_workspace.Folder)} a workspace: {exception.Message}", Category);
            return;
        }

        _fileActions.Open(_workspace.DefinitionFile);
        _workbench.ShowStatusMessage($"{_workspace.Name} is a workspace now: its file is open to edit", MessageDuration);
    }

    /**
    * <summary>
    * Trusts the workspace or stops trusting it, and says what that did.
    * </summary>
    * <param name="trusted">Whether the user trusts it.</param>
    */
    private void Answer(bool trusted)
    {
        _workspace.SetTrusted(trusted);
        ShowTrust();
        _workbench.ShowStatusMessage(
            trusted ? $"Trusted {_workspace.Name}: its settings apply" : $"{_workspace.Name} is restricted: its settings do not apply",
            MessageDuration);
    }

    /** <summary>Shows Restricted in the status bar while a workspace is open and not trusted, and nothing otherwise.</summary> */
    private void ShowTrust()
    {
        if (_workspace.IsWorkspace && !_workspace.IsTrusted)
        {
            _workbench.SetStatus(new StatusSegment(RestrictedSegmentId, RestrictedText, WorkspaceThemeTokens.RestrictedToken, StatusAlignment.Left)
            {
                Order = RestrictedOrder,
                Priority = RestrictedPriority,
            });
        }
        else
        {
            _workbench.RemoveStatus(RestrictedSegmentId);
        }
    }
}

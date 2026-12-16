/**
* WorkspaceCommands.cs
* Author: Eric Hooks, 2026
* Purpose: The workspace's commands and its items in the Workspace menu: trusting the
* workspace and no longer trusting it. It asks the user, the first time a workspace opens,
* whether they trust its files, and shows Restricted in the status bar while they do not.
*/

using Termde.Core.Configuration;
using Termde.Sdk.Commands;
using Termde.Sdk.Events;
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

    /** <summary>Where the status bar is updated.</summary> */
    private readonly IEditorLoop _loop;

    /** <summary>The subscriptions to the workspace's changes.</summary> */
    private readonly IDisposable[] _subscriptions;

    /** <summary>True while the question about trust is open, so it is never asked twice at once.</summary> */
    private bool _asking;

    /**
    * <summary>
    * Creates the commands, and follows the workspace's changes to keep Restricted up to date.
    * </summary>
    * <param name="workspace">The workspace.</param>
    * <param name="workbench">The workbench.</param>
    * <param name="dialogs">Asks the question about trust.</param>
    * <param name="files">Names folders in messages.</param>
    * <param name="events">Announces the workspace's changes.</param>
    * <param name="loop">Where the status bar is updated.</param>
    */
    public WorkspaceCommands(WorkspaceService workspace, IWorkbench workbench, IDialogService dialogs, ConfigurationFiles files, IEventBus events, IEditorLoop loop)
    {
        _workspace = workspace;
        _workbench = workbench;
        _dialogs = dialogs;
        _files = files;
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

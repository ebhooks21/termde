/**
* VersionControlView.cs
* Author: Eric Hooks, 2026
* Purpose: Shows the branch in the status bar, says how changed files look, and has the command
* that reads the repositories again.
*/

using System.Globalization;
using Termde.Core.Editors;
using Termde.Core.Views;
using Termde.Sdk.Commands;
using Termde.Sdk.Configuration;
using Termde.Sdk.Events;
using Termde.Sdk.VersionControl;
using Termde.Sdk.Views;

namespace Termde.Core.VersionControl;

/**
* <summary>
* The branch of the repository the file shown is in, or else the first one's, in the status bar.
* It belongs to the editor loop.
* </summary>
*/
public sealed class VersionControlView : ICommandContributor, IDisposable
{
    /** <summary>The command that reads the repositories again.</summary> */
    public const string RefreshId = "vcs.refresh";

    /** <summary>The status segment that shows the branch.</summary> */
    public const string BranchSegmentId = "vcs.branch";

    /** <summary>Before the branch's name.</summary> */
    public static readonly Icon BranchIcon = new("\uE0A0", "⎇", "git:");

    /** <summary>Before how many commits the upstream has not.</summary> */
    private static readonly Icon AheadIcon = new("↑", "↑", "+");

    /** <summary>Before how many commits the upstream has that the branch has not.</summary> */
    private static readonly Icon BehindIcon = new("↓", "↓", "-");

    /** <summary>How many digits of a commit's id are shown.</summary> */
    private const int ShortCommit = 7;

    /** <summary>The order and priority of the branch: after the mode and before the file's path, and left out before it.</summary> */
    private const int BranchOrder = -150, BranchPriority = 45;

    /** <summary>The workbench.</summary> */
    private readonly Workbench _workbench;

    /** <summary>The repositories.</summary> */
    private readonly VersionControlService _repositories;

    /** <summary>The settings, for the style of the icons.</summary> */
    private readonly ISettings _settings;

    /** <summary>What stops following the settings.</summary> */
    private readonly IDisposable _subscription;

    /**
    * <summary>
    * Creates it and shows the branch from now on.
    * </summary>
    * <param name="workbench">The workbench.</param>
    * <param name="repositories">The repositories.</param>
    * <param name="settings">The settings.</param>
    * <param name="events">Tells of changed settings.</param>
    */
    public VersionControlView(Workbench workbench, VersionControlService repositories, ISettings settings, IEventBus events)
    {
        ArgumentNullException.ThrowIfNull(workbench);
        ArgumentNullException.ThrowIfNull(repositories);
        ArgumentNullException.ThrowIfNull(events);
        _workbench = workbench;
        _repositories = repositories;
        _settings = settings;
        _workbench.ActiveEditorChanged += OnActiveEditorChanged;
        _repositories.Changed += OnRepositoriesChanged;
        _subscription = events.Subscribe<ConfigurationChanged>(changed =>
        {
            if (changed.Keys.Contains(WorkbenchSettings.IconStyleSetting.Key))
            {
                Show();
            }
        });
    }

    /** <inheritdoc/> */
    public IEnumerable<CommandDefinition> GetCommands()
    {
        yield return new CommandDefinition
        {
            Id = RefreshId,
            Title = "Refresh",
            Category = "Git",
            Handler = CommandDefinition.Run(_ => _repositories.Refresh()),
        };
    }

    /**
    * <summary>
    * Gives the letter and the color of a changed file.
    * </summary>
    * <param name="kind">What happened to it.</param>
    * <returns>The letter, as git's own, and the theme token.</returns>
    */
    public static (string Mark, string Token) StyleOf(FileChangeKind kind)
    {
        return kind switch
        {
            FileChangeKind.Added => ("A", VersionControlThemeTokens.AddedToken),
            FileChangeKind.Renamed => ("R", VersionControlThemeTokens.AddedToken),
            FileChangeKind.Untracked => ("U", VersionControlThemeTokens.UntrackedToken),
            FileChangeKind.Conflicted => ("!", VersionControlThemeTokens.ConflictedToken),
            FileChangeKind.Deleted => ("D", VersionControlThemeTokens.DeletedToken),
            _ => ("M", VersionControlThemeTokens.ModifiedToken),
        };
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _workbench.ActiveEditorChanged -= OnActiveEditorChanged;
        _repositories.Changed -= OnRepositoriesChanged;
        _subscription.Dispose();
    }

    /**
    * <summary>Shows the branch of the editor now on top.</summary>
    * <param name="sender">The workbench.</param>
    * <param name="editor">The editor.</param>
    */
    private void OnActiveEditorChanged(object? sender, Editor? editor)
    {
        Show();
    }

    /**
    * <summary>Shows the branch as it was read.</summary>
    * <param name="sender">The repositories.</param>
    * <param name="e">Nothing.</param>
    */
    private void OnRepositoriesChanged(object? sender, EventArgs e)
    {
        Show();
    }

    /** <summary>Shows the branch of the file shown's repository, or else of the first.</summary> */
    private void Show()
    {
        FollowedRepository? shown = (_workbench.ActiveEditor?.Buffer.Path is { } path ? _repositories.Find(path) : null) ?? (_repositories.Repositories is [{ } first, ..] ? first : null);
        if (shown is null)
        {
            _workbench.RemoveStatus(BranchSegmentId);
            return;
        }

        IconStyle style = WorkbenchSettings.ParseIconStyle(_settings.GetValue(WorkbenchSettings.IconStyleSetting));
        BranchStatus branch = shown.Status.Branch;
        string text = BranchIcon.Get(style) + " " + (branch.Name ?? (branch.Commit is { } commit ? commit[..Math.Min(ShortCommit, commit.Length)] : "no commit"));
        if (shown.Status.Changes.Count > 0)
        {
            text += "*";
        }

        if (branch.Ahead > 0)
        {
            text += " " + AheadIcon.Get(style) + branch.Ahead.ToString(CultureInfo.InvariantCulture);
        }

        if (branch.Behind > 0)
        {
            text += " " + BehindIcon.Get(style) + branch.Behind.ToString(CultureInfo.InvariantCulture);
        }

        _workbench.SetStatus(new StatusSegment(BranchSegmentId, text, VersionControlThemeTokens.BranchToken, StatusAlignment.Left)
        {
            Order = BranchOrder,
            Priority = BranchPriority,
            Truncation = StatusTruncation.End,
        });
    }
}

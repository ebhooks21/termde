/**
* VersionControlViewTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests the branch in the status bar.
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
using Termde.Core.Tests.Workspaces;
using Termde.Core.Themes;
using Termde.Core.VersionControl;
using Termde.Core.Views;
using Termde.Sdk.Configuration;
using Termde.Sdk.VersionControl;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.VersionControl;

/**
* <summary>
* Tests for <see cref="VersionControlView"/>.
* </summary>
*/
public sealed class VersionControlViewTests : IDisposable
{
    /** <summary>The folder termde opened.</summary> */
    private readonly string _folder = Directory.CreateTempSubdirectory("termde-vcs-").FullName;

    /** <summary>The event bus.</summary> */
    private readonly EventBus _events = new(NullLogger<EventBus>.Instance);

    /** <summary>The settings.</summary> */
    private readonly Settings _settings = new();

    /** <summary>The loop.</summary> */
    private readonly TestEditorLoop _loop = new();

    /** <summary>The workbench, whose status bar is looked at.</summary> */
    private readonly Workbench _workbench;

    /** <summary>The buffers.</summary> */
    private readonly BufferManager _buffers;

    /** <summary>The version control system.</summary> */
    private readonly FakeVersionControl _system;

    /** <summary>The repositories.</summary> */
    private readonly VersionControlService _repositories;

    /** <summary>What is tested.</summary> */
    private readonly VersionControlView _view;

    /** <summary>Creates the workbench and what shows the branch in it.</summary> */
    public VersionControlViewTests()
    {
        foreach (SettingDefinition setting in new ISettingContributor[] { new FileSettings(), new BufferSettings(), new EditorSettings(), new WorkbenchSettings(), new VersionControlSettings() }.SelectMany(contributor => contributor.GetSettings()))
        {
            _settings.Register(setting);
        }

        ContextKeys context = new(_events);
        FakeTimeProvider time = new();
        NotificationService notifications = new(_events, time, NullLogger<NotificationService>.Instance);
        CommandRegistry registry = new();
        Keymap keymap = new(registry, _events, NullLogger<Keymap>.Instance);
        CommandDispatcher dispatcher = new(registry, context, notifications, _events, NullLogger<CommandDispatcher>.Instance);
        ThemeService themes = new([new WorkbenchThemeTokens(), new ExplorerThemeTokens(), new VersionControlThemeTokens()], _events);
        _workbench = new Workbench(_loop, _events, context, notifications, keymap, registry, dispatcher, themes, _settings, new ConfigurationFiles("/config.toml", _folder, "/home/user"), time);
        _buffers = new BufferManager(_settings, notifications, _events, _loop, time, NullLogger<BufferManager>.Instance);
        _system = new FakeVersionControl(_folder);
        _repositories = new VersionControlService([_system], new TestWorkspace(_folder, _events), _buffers, _settings, _events, _loop, time, NullLogger<VersionControlService>.Instance);
        _view = new VersionControlView(_workbench, _repositories, _settings, _events);
        _loop.Run(() => _workbench.SetWindowSize(100, 24));
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _view.Dispose();
        _repositories.Dispose();
        _workbench.Dispose();
        _buffers.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    /** <summary>The branch is shown without a file too, with what it lacks and has; or the commit, or that there is none; and goes with the repository.</summary> */
    [Fact]
    public void TheBranchIsShown()
    {
        _loop.Run(_repositories.Start);
        WaitFor("⎇ main");
        Show(new BranchStatus("main", "0123456789", "origin/main", 2, 1), "⎇ main ↑2 ↓1");
        _system.Changes = [new FileChange(Path.Combine(_folder, "a"), null, FileChangeKind.Modified)];
        Show(new BranchStatus("x", "0123456789", "origin/x", 0, 3), "⎇ x* ↓3");

        _settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object> { [WorkbenchSettings.IconStyleSetting.Key] = "ascii" });
        _loop.Run(() => _events.Publish(new ConfigurationChanged([WorkbenchSettings.IconStyleSetting.Key])));
        WaitFor("git: x* -3");

        _system.Changes = [];
        Show(new BranchStatus(null, "0123456789"), "git: 0123456");
        Show(new BranchStatus(null, null), "git: no commit");
        _system.Root = null;
        _loop.Run(_repositories.Refresh);
        WaitFor(null);
    }

    /**
    * <summary>Checks out something else, reads it with the command, and waits for it.</summary>
    * <param name="branch">What is checked out.</param>
    * <param name="expected">What is shown.</param>
    */
    private void Show(BranchStatus branch, string expected)
    {
        _system.Branch = branch;
        _loop.Run(() => _ = Assert.Single(_view.GetCommands()).Handler(null!, CancellationToken.None).AsTask());
        WaitFor(expected);
    }

    /**
    * <summary>Waits until the status bar shows a branch, and checks it.</summary>
    * <param name="expected">The text; null for none.</param>
    */
    private void WaitFor(string? expected)
    {
        _loop.Until(() => Shown()?.Text == expected);
        if (Shown() is { } shown)
        {
            Assert.Equal(VersionControlThemeTokens.BranchToken, shown.Style);
        }
    }

    /**
    * <summary>Gives the branch as it is shown.</summary>
    * <returns>It; null for none.</returns>
    */
    private StatusItemView? Shown()
    {
        return _workbench.Current.StatusBar.Items.FirstOrDefault(item => item.Id == VersionControlView.BranchSegmentId);
    }
}

/**
* WorkspaceCommandsTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the workspace's commands through the workbench, its keys, and its menu:
* the question about trust the first time a workspace opens and each answer to it, the status
* bar's Restricted, and trusting and no longer trusting from the Workspace menu.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Termde.Core.Buffers;
using Termde.Core.Commands;
using Termde.Core.Configuration;
using Termde.Core.Context;
using Termde.Core.Editors;
using Termde.Core.Events;
using Termde.Core.Files;
using Termde.Core.Keymaps;
using Termde.Core.Notifications;
using Termde.Core.Themes;
using Termde.Core.Views;
using Termde.Core.Workspaces;
using Termde.Sdk.Commands;
using Termde.Sdk.Configuration;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Keys;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.Workspaces;

/**
* <summary>
* Tests for <see cref="WorkspaceCommands"/>, with the real workbench and dialogs.
* </summary>
*/
public sealed class WorkspaceCommandsTests : IDisposable
{
    /** <summary>The temporary folder, standing in for the home folder.</summary> */
    private readonly string _home = Directory.CreateTempSubdirectory("termde-workspace-commands-").FullName;

    /** <summary>The folder termde opens: ~/shop.</summary> */
    private readonly string _root;

    /** <summary>The loop and the synchronization context the awaits come back to.</summary> */
    private readonly TestEditorLoop _loop = new();

    /** <summary>What the test made, disposed with it.</summary> */
    private readonly List<IDisposable> _made = [];

    /** <summary>The settings.</summary> */
    private Settings _settings = null!;

    /** <summary>Presses keys.</summary> */
    private KeyInput _keys = null!;

    /** <summary>The workbench, in a 100 by 30 window.</summary> */
    private Workbench _workbench = null!;

    /** <summary>The workspace.</summary> */
    private WorkspaceService _workspace = null!;

    /**
    * <summary>
    * Makes the folder termde opens.
    * </summary>
    */
    public WorkspaceCommandsTests()
    {
        _root = Directory.CreateDirectory(Path.Combine(_home, "shop")).FullName;
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        foreach (IDisposable disposable in _made.AsEnumerable().Reverse())
        {
            disposable.Dispose();
        }

        Directory.Delete(_home, recursive: true);
    }

    /**
    * <summary>
    * The first time a workspace opens, it is restricted and the user is asked whether they
    * trust it, with Don't Trust selected; choosing Trust applies its settings, takes Restricted
    * away, and says so.
    * </summary>
    */
    [Fact]
    public void AsksAboutTrustTheFirstTime()
    {
        WriteWorkspace();
        Start();

        DialogView dialog = Assert.IsType<DialogView>(_workbench.Current.Dialog);
        Assert.Equal("Trust Workspace?", dialog.Title);
        Assert.StartsWith("Do you trust the files of the workspace Shop in ~/shop?", Message(), StringComparison.Ordinal);
        Assert.Equal([("trust", false), ("dontTrust", true)], dialog.Buttons.Select(button => (button.Id, button.IsSelected)));
        Assert.Equal(WorkspaceCommands.RestrictedText, Status(WorkspaceCommands.RestrictedSegmentId));
        Assert.Equal(1000L, _settings.GetValue(KeymapSettings.SequenceTimeout));

        Press("left", "enter");
        Assert.Null(_workbench.Current.Dialog);
        Assert.True(_workspace.IsTrusted);
        Assert.Equal(250L, _settings.GetValue(KeymapSettings.SequenceTimeout));
        Assert.Null(Status(WorkspaceCommands.RestrictedSegmentId));
        Assert.Equal("Trusted Shop: its settings apply", Status(Workbench.MessageSegmentId));
    }

    /**
    * <summary>
    * Enter answers Don't Trust: the workspace stays restricted, the answer is remembered, and
    * the next time it opens nothing is asked.
    * </summary>
    */
    [Fact]
    public void EnterAnswersDontTrust()
    {
        WriteWorkspace();
        Start();
        Press("enter");

        Assert.False(_workspace.IsTrusted);
        Assert.Equal(1000L, _settings.GetValue(KeymapSettings.SequenceTimeout));
        Assert.Equal(WorkspaceCommands.RestrictedText, Status(WorkspaceCommands.RestrictedSegmentId));
        Assert.Equal("Shop is restricted: its settings do not apply", Status(Workbench.MessageSegmentId));

        Restart();
        Assert.Null(_workbench.Current.Dialog);
        Assert.Equal(WorkspaceCommands.RestrictedText, Status(WorkspaceCommands.RestrictedSegmentId));
    }

    /**
    * <summary>
    * Escape answers nothing: the workspace stays restricted for now, and the next time it
    * opens the question is asked again.
    * </summary>
    */
    [Fact]
    public void EscapeAsksAgainTheNextTime()
    {
        WriteWorkspace();
        Start();
        Press("escape");

        Assert.False(_workspace.IsTrusted);
        Assert.False(_workspace.NeedsTrustAnswer);
        Assert.Equal("Shop is restricted until you trust it: its settings do not apply", Status(Workbench.MessageSegmentId));

        Restart();
        Assert.Equal("Trust Workspace?", _workbench.Current.Dialog?.Title);
    }

    /**
    * <summary>
    * A trusted workspace opens without a question or Restricted, and so does a plain folder,
    * which has nothing to trust.
    * </summary>
    */
    [Fact]
    public void ATrustedWorkspaceOrAPlainFolderIsNotAsked()
    {
        Start();
        Assert.Null(_workbench.Current.Dialog);
        Assert.Null(Status(WorkspaceCommands.RestrictedSegmentId));

        WriteWorkspace();
        Restart();
        Press("left", "enter");
        Restart();
        Assert.Null(_workbench.Current.Dialog);
        Assert.Null(Status(WorkspaceCommands.RestrictedSegmentId));
        Assert.Equal(250L, _settings.GetValue(KeymapSettings.SequenceTimeout));
    }

    /**
    * <summary>
    * The Workspace menu trusts the workspace and stops trusting it, each item enabled only
    * when it applies, and both disabled in a plain folder.
    * </summary>
    */
    [Fact]
    public void TheWorkspaceMenuChangesTheTrust()
    {
        Start();
        Assert.Equal([("Trust Workspace", false), ("Stop Trusting Workspace", false)], Menu());

        WriteWorkspace();
        Restart();
        Press("escape");
        Assert.Equal([("Trust Workspace", true), ("Stop Trusting Workspace", false)], Menu());

        RunMenuItem("Trust Workspace");
        Assert.Null(_workbench.Current.Dialog);
        Assert.True(_workspace.IsTrusted);
        Assert.Equal(250L, _settings.GetValue(KeymapSettings.SequenceTimeout));
        Assert.Null(Status(WorkspaceCommands.RestrictedSegmentId));
        Assert.Equal([("Trust Workspace", false), ("Stop Trusting Workspace", true)], Menu());

        RunMenuItem("Stop Trusting Workspace");
        Assert.False(_workspace.IsTrusted);
        Assert.Equal(1000L, _settings.GetValue(KeymapSettings.SequenceTimeout));
        Assert.Equal(WorkspaceCommands.RestrictedText, Status(WorkspaceCommands.RestrictedSegmentId));

        // Remembered: the next time it opens restricted, without a question
        Restart();
        Assert.Null(_workbench.Current.Dialog);
        Assert.False(_workspace.IsTrusted);
    }

    /**
    * <summary>
    * Makes the folder a workspace named Shop whose settings set the key sequence timeout.
    * </summary>
    */
    private void WriteWorkspace()
    {
        Directory.CreateDirectory(Path.Combine(_root, ".termde"));
        File.WriteAllText(Path.Combine(_root, ".termde", "workspace.toml"), "name = \"Shop\"\n");
        File.WriteAllText(Path.Combine(_root, ".termde", "settings.toml"), "keys.sequence-timeout = 250\n");
    }

    /**
    * <summary>
    * Starts as termde does: the workbench with the dialog, menu, and workspace commands, the
    * workspace opened, then the configuration loaded, and the workspace's commands started,
    * which may ask about trust.
    * </summary>
    */
    private void Start()
    {
        EventBus events = new(NullLogger<EventBus>.Instance);
        ContextKeys context = new(events);
        _settings = new Settings();
        foreach (SettingDefinition setting in new ISettingContributor[] { new KeymapSettings(), new FileSettings(), new BufferSettings(), new EditorSettings(), new WorkbenchSettings() }.SelectMany(contributor => contributor.GetSettings()))
        {
            _settings.Register(setting);
        }

        FakeTimeProvider time = new();
        NotificationService notifications = new(events, time, NullLogger<NotificationService>.Instance);
        CommandRegistry registry = new();
        Keymap keymap = new(registry, events, NullLogger<Keymap>.Instance);
        CommandDispatcher dispatcher = new(registry, context, notifications, events, NullLogger<CommandDispatcher>.Instance);
        _keys = new KeyInput(keymap, dispatcher, context, events, _settings, NullLogger<KeyInput>.Instance);
        ConfigurationFiles files = ConfigurationFiles.Locate(null, Path.Combine(_home, ".config", "termde"), _root, _home, _home);
        ThemeService themes = new([new WorkbenchThemeTokens(), new WorkspaceThemeTokens()], events);
        _workbench = new Workbench(_loop, events, context, notifications, keymap, registry, dispatcher, themes, _settings, files, time);
        ConfigurationService configuration = new(files, _settings, keymap, notifications, events, _loop, TimeProvider.System, NullLogger<ConfigurationService>.Instance);
        string state = Path.Combine(_home, ".local", "state", "termde");
        _workspace = new WorkspaceService(
            files,
            configuration,
            new WorkspaceTrustStore(Path.Combine(state, WorkspaceTrustStore.FileName), NullLogger<WorkspaceTrustStore>.Instance),
            new RecentWorkspaces(Path.Combine(state, RecentWorkspaces.FileName), NullLogger<RecentWorkspaces>.Instance),
            context,
            events,
            notifications,
            _loop,
            TimeProvider.System,
            NullLogger<WorkspaceService>.Instance);
        WorkspaceCommands commands = new(_workspace, _workbench, _workbench, files, events, _loop);
        _made.AddRange([configuration, _workspace, commands]);

        object[] contributors = [new DialogCommands(_workbench), new MenuCommands(_workbench), commands];
        foreach (CommandDefinition command in contributors.OfType<ICommandContributor>().SelectMany(contributor => contributor.GetCommands()))
        {
            registry.Register(command);
        }

        keymap.SetLayer(KeymapLayer.Default, contributors.OfType<IKeyBindingContributor>().SelectMany(contributor => contributor.GetKeyBindings()));
        _loop.Run(() =>
        {
            _workbench.SetWindowSize(100, 30);
            foreach (MenuItemDefinition item in contributors.OfType<IMenuContributor>().SelectMany(contributor => contributor.GetMenuItems()))
            {
                _workbench.AddMenuItem(item);
            }
        });

        _workspace.Open();
        configuration.Load();
        commands.Start();
        _loop.Run(() => { });
    }

    /**
    * <summary>
    * Ends what the last start made and starts again, as termde started anew in the folder.
    * </summary>
    */
    private void Restart()
    {
        foreach (IDisposable disposable in _made.AsEnumerable().Reverse())
        {
            disposable.Dispose();
        }

        _made.Clear();
        Start();
    }

    /**
    * <summary>
    * Presses keys, one after another, on the loop.
    * </summary>
    * <param name="keys">The keys.</param>
    */
    private void Press(params string[] keys)
    {
        foreach (string key in keys)
        {
            _loop.Run(() => _keys.Press(KeyChord.Parse(key)));
        }
    }

    /**
    * <summary>
    * The open dialog's message, its lines joined with spaces.
    * </summary>
    * <returns>The message.</returns>
    */
    private string Message()
    {
        return string.Join(" ", _workbench.Current.Dialog!.Lines.Select(line => line.Text.Text.Trim()));
    }

    /**
    * <summary>
    * The text of a status bar segment.
    * </summary>
    * <param name="id">The segment's id.</param>
    * <returns>Its text, or null when the bar does not show it.</returns>
    */
    private string? Status(string id)
    {
        return _workbench.Current.StatusBar.Items.FirstOrDefault(item => item.Id == id)?.Text;
    }

    /**
    * <summary>
    * The Workspace menu's items and whether each is enabled.
    * </summary>
    * <returns>The items.</returns>
    */
    private (string Title, bool IsEnabled)[] Menu()
    {
        (string, bool)[] rows = [];
        _loop.Run(() =>
        {
            Assert.True(_workbench.OpenMenu(Menus.Workspace));
            rows = [.. _workbench.Current.MenuBar.Menu!.Rows.Where(row => row.Kind == MenuRowKind.Item).Select(row => (row.Title, row.IsEnabled))];
            _workbench.CloseMenu();
        });
        return rows;
    }

    /**
    * <summary>
    * Runs an item of the Workspace menu.
    * </summary>
    * <param name="title">The item's title.</param>
    */
    private void RunMenuItem(string title)
    {
        _loop.Run(() =>
        {
            Assert.True(_workbench.OpenMenu(Menus.Workspace));
            while (_workbench.Current.MenuBar.Menu!.Rows.Single(row => row.IsSelected).Title != title)
            {
                Assert.True(_workbench.MoveMenuSelection(1));
            }

            Assert.True(_workbench.ActivateMenuItem());
        });
    }
}

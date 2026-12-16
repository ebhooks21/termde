/**
* WorkspaceServiceTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the workspace service on real folders: a plain folder, a workspace never
* asked about, trusted, or not, with its settings file applying only while trusted; its file
* read, reloaded, and broken; answers remembered; the recent list; and making a folder a
* workspace.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Termde.Core.Configuration;
using Termde.Core.Keymaps;
using Termde.Core.Tests.Keymaps;
using Termde.Core.Workspaces;
using Termde.Sdk.Configuration;
using Termde.Sdk.Notifications;
using Termde.Sdk.Threading;
using Termde.Sdk.Workspaces;

namespace Termde.Core.Tests.Workspaces;

/**
* <summary>
* Tests for <see cref="WorkspaceService"/>.
* </summary>
*/
public sealed class WorkspaceServiceTests : IDisposable
{
    /** <summary>The temporary folder, standing in for the home folder.</summary> */
    private readonly string _home = Directory.CreateTempSubdirectory("termde-workspace-service-").FullName;

    /** <summary>The folder termde opens: ~/shop.</summary> */
    private readonly string _root;

    /** <summary>The keymap, settings, and command services.</summary> */
    private readonly KeymapTestKit _kit = new("test.run");

    /** <summary>Runs work posted to the editor's loop when a test asks.</summary> */
    private readonly PostedWork _loop = new();

    /** <summary>The files.</summary> */
    private readonly ConfigurationFiles _files;

    /** <summary>The workspace events announced, in order.</summary> */
    private readonly List<object> _events = [];

    /** <summary>The event subscriptions.</summary> */
    private readonly IDisposable[] _subscriptions;

    /** <summary>The services made by the test, disposed with it.</summary> */
    private readonly List<IDisposable> _made = [];

    /**
    * <summary>
    * Makes the folder termde opens and registers the key binding settings.
    * </summary>
    */
    public WorkspaceServiceTests()
    {
        _root = Directory.CreateDirectory(Path.Combine(_home, "shop")).FullName;
        _files = ConfigurationFiles.Locate(null, Path.Combine(_home, ".config", "termde"), _root, _home, _home);
        foreach (SettingDefinition setting in new KeymapSettings().GetSettings())
        {
            _kit.Settings.Register(setting);
        }

        _subscriptions =
        [
            _kit.Commands.Events.Subscribe<WorkspaceChanged>(_events.Add),
            _kit.Commands.Events.Subscribe<WorkspaceTrustChanged>(_events.Add),
        ];
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        foreach (IDisposable disposable in _made.AsEnumerable().Reverse().Concat(_subscriptions))
        {
            disposable.Dispose();
        }

        _kit.Dispose();
        Directory.Delete(_home, recursive: true);
    }

    /**
    * <summary>
    * A plain folder is not a workspace: it shows itself, is not trusted, applies nothing of
    * its own, and is not remembered; a settings file of its own gets a note saying why it
    * does not apply.
    * </summary>
    */
    [Fact]
    public void APlainFolderAppliesNothingOfItsOwn()
    {
        WriteSettings("keys.sequence-timeout = 250\n");
        (WorkspaceService workspace, ConfigurationService configuration) = Open();

        Assert.False(workspace.IsWorkspace);
        Assert.False(workspace.IsTrusted);
        Assert.False(workspace.NeedsTrustAnswer);
        Assert.Equal("shop", workspace.Name);
        Assert.Equal([new WorkspaceFolder(_root, "shop")], workspace.Folders);
        Assert.False(configuration.WorkspaceFileApplies);
        Assert.Equal(1000L, _kit.Settings.GetValue(KeymapSettings.SequenceTimeout));
        Assert.Equal(false, _kit.Commands.Context.GetValue(WorkspaceContextKeys.IsWorkspace));
        Assert.Equal(false, _kit.Commands.Context.GetValue(WorkspaceContextKeys.IsTrusted));
        Notification note = Assert.Single(_kit.Commands.Notifications.Recent);
        Assert.Equal((NotificationSeverity.Information, "~/shop/.termde/settings.toml does not apply, because ~/shop is not a workspace: Workspace > Initialize Workspace makes it one."), (note.Severity, note.Message));

        workspace.Remember();
        Assert.Empty(Recent().Get());
        Assert.Throws<InvalidOperationException>(() => workspace.SetTrusted(true));
    }

    /**
    * <summary>
    * A workspace the user was never asked about is restricted until they answer: its file's
    * name and folders are read, but its settings do not apply. Trusting it applies them at
    * once and remembers the answer, so it opens trusted the next time; no longer trusting it
    * takes them away again, and is remembered too.
    * </summary>
    */
    [Fact]
    public void AWorkspaceAppliesItsSettingsOnlyWhileTrusted()
    {
        Directory.CreateDirectory(Path.Combine(_root, "src"));
        WriteDefinition("""
            name = "The Shop"
            folders = ["src"]
            """);
        WriteSettings("""
            keys.sequence-timeout = 250

            [[keys.bindings]]
            keys = "ctrl+t"
            command = "test.run"
            """);
        (WorkspaceService workspace, ConfigurationService configuration) = Open();

        Assert.True(workspace.IsWorkspace);
        Assert.False(workspace.IsTrusted);
        Assert.True(workspace.NeedsTrustAnswer);
        Assert.Equal("The Shop", workspace.Name);
        Assert.Equal([new WorkspaceFolder(Path.Combine(_root, "src"), "src")], workspace.Folders);
        Assert.Equal(1000L, _kit.Settings.GetValue(KeymapSettings.SequenceTimeout));
        Assert.Equal(true, _kit.Commands.Context.GetValue(WorkspaceContextKeys.IsWorkspace));
        Assert.Equal(false, _kit.Commands.Context.GetValue(WorkspaceContextKeys.IsTrusted));
        Assert.Empty(_kit.Commands.Notifications.Recent);

        workspace.SetTrusted(true);
        Assert.True(workspace.IsTrusted);
        Assert.False(workspace.NeedsTrustAnswer);
        Assert.True(configuration.WorkspaceFileApplies);
        Assert.Equal(250L, _kit.Settings.GetValue(KeymapSettings.SequenceTimeout));
        _kit.Press("ctrl+t");
        Assert.Equal(["run: test.run"], _kit.Log);
        Assert.Equal(true, _kit.Commands.Context.GetValue(WorkspaceContextKeys.IsTrusted));
        Assert.Equal([new WorkspaceTrustChanged(true)], _events);

        // The answer holds the next time the workspace opens
        (WorkspaceService again, _) = Open();
        Assert.True(again.IsTrusted);
        Assert.False(again.NeedsTrustAnswer);

        workspace.SetTrusted(false);
        Assert.False(workspace.IsTrusted);
        Assert.False(configuration.WorkspaceFileApplies);
        Assert.Equal(1000L, _kit.Settings.GetValue(KeymapSettings.SequenceTimeout));
        Assert.Equal([new WorkspaceTrustChanged(true), new WorkspaceTrustChanged(false)], _events);

        (WorkspaceService restricted, _) = Open();
        Assert.False(restricted.IsTrusted);
        Assert.False(restricted.NeedsTrustAnswer);

        // An answer that changes nothing is still remembered, and announces nothing
        restricted.SetTrusted(false);
        Assert.Equal(2, _events.Count);
    }

    /**
    * <summary>
    * Closing the question unanswered leaves the workspace restricted for now, and it is asked
    * again the next time the workspace opens.
    * </summary>
    */
    [Fact]
    public void AQuestionLeftUnansweredIsAskedAgain()
    {
        WriteDefinition(string.Empty);
        (WorkspaceService workspace, _) = Open();
        workspace.PostponeTrust();
        Assert.False(workspace.NeedsTrustAnswer);
        Assert.False(workspace.IsTrusted);

        (WorkspaceService again, _) = Open();
        Assert.True(again.NeedsTrustAnswer);
    }

    /**
    * <summary>
    * An answer that cannot be written holds until termde ends, and the user is told it will
    * not be remembered; a trust file that cannot be read counts as no answer.
    * </summary>
    */
    [Fact]
    public void AnAnswerThatCannotBeWrittenHoldsForNow()
    {
        WriteDefinition(string.Empty);
        WriteSettings("keys.sequence-timeout = 250\n");

        // The state folder is a file, so nothing can be written in it
        File.WriteAllText(Path.Combine(_home, "state"), "not a folder");
        (WorkspaceService workspace, _) = Open();
        workspace.SetTrusted(true);

        Assert.True(workspace.IsTrusted);
        Assert.Equal(250L, _kit.Settings.GetValue(KeymapSettings.SequenceTimeout));
        Notification warning = Assert.Single(_kit.Commands.Notifications.Recent);
        Assert.Equal(NotificationSeverity.Warning, warning.Severity);
        Assert.StartsWith("termde cannot remember whether you trust shop, so it holds only until termde ends: ", warning.Message, StringComparison.Ordinal);

        (WorkspaceService again, _) = Open();
        Assert.True(again.NeedsTrustAnswer);
    }

    /**
    * <summary>
    * The workspace file's problems are posted as notifications, and a change to it applies
    * on the editor's loop: a new name or folders are announced, a change that changes neither
    * is not, and a version that is not valid TOML keeps the last good one.
    * </summary>
    */
    [Fact]
    public void TheWorkspaceFileReloads()
    {
        Directory.CreateDirectory(Path.Combine(_root, "src"));
        WriteDefinition("nmae = \"x\"\n");
        (WorkspaceService workspace, _) = Open();
        Assert.Equal("~/shop/.termde/workspace.toml line 1: A workspace's file has no nmae; did you mean name?", Assert.Single(_kit.Commands.Notifications.Recent).Message);
        Assert.Single(workspace.Problems);

        WriteDefinition("name = \"Shop\"\nfolders = [\"src\"]\n");
        workspace.Reload();
        Assert.Equal("shop", workspace.Name);
        _loop.RunAll();
        Assert.Equal("Shop", workspace.Name);
        Assert.Equal([new WorkspaceFolder(Path.Combine(_root, "src"), "src")], workspace.Folders);
        Assert.Empty(workspace.Problems);
        Assert.Equal([new WorkspaceChanged()], _events);

        // Comments change nothing that is announced
        WriteDefinition("# The shop\nname = \"Shop\"\nfolders = [\"src\"]\n");
        workspace.Reload();
        _loop.RunAll();
        Assert.Single(_events);

        WriteDefinition("name = \"Broken\"\n[[folders]\n");
        workspace.Reload();
        _loop.RunAll();
        Assert.Equal("Shop", workspace.Name);
        Assert.Single(_events);
        Assert.Contains(_kit.Commands.Notifications.Recent, notification => notification.Severity == NotificationSeverity.Error && notification.Message.StartsWith("~/shop/.termde/workspace.toml line 2", StringComparison.Ordinal));

        // A deleted file keeps the workspace as it was
        File.Delete(workspace.DefinitionFile);
        workspace.Reload();
        _loop.RunAll();
        Assert.True(workspace.IsWorkspace);
        Assert.Equal("Shop", workspace.Name);
    }

    /**
    * <summary>
    * A workspace is remembered among the recent ones with its name, and the watcher reads its
    * file again after a change.
    * </summary>
    */
    [Fact]
    public void AWorkspaceIsRememberedAndWatched()
    {
        WriteDefinition("name = \"Shop\"\n");
        (WorkspaceService workspace, _) = Open();
        workspace.Remember();
        Assert.Equal([new RecentWorkspace(_root, "Shop")], Recent().Get());

        workspace.StartWatching();
        WriteDefinition("name = \"New Shop\"\n");
        DateTime end = DateTime.UtcNow.AddSeconds(10);
        while (workspace.Name != "New Shop" && DateTime.UtcNow < end)
        {
            _loop.Wait(TimeSpan.FromMilliseconds(100));
            _loop.RunAll();
        }

        Assert.Equal("New Shop", workspace.Name);
    }

    /**
    * <summary>
    * Initialize makes the folder a workspace: it writes the template, which sets nothing,
    * trusts the workspace, so its settings file applies at once, and remembers it; a folder
    * that is a workspace already is refused.
    * </summary>
    */
    [Fact]
    public void InitializeMakesTheFolderATrustedWorkspace()
    {
        WriteSettings("keys.sequence-timeout = 250\n");
        (WorkspaceService workspace, ConfigurationService configuration) = Open();
        int notes = _kit.Commands.Notifications.Recent.Count;

        workspace.Initialize();
        Assert.Equal(WorkspaceDefinition.Template, File.ReadAllText(workspace.DefinitionFile));
        Assert.True(workspace.IsWorkspace);
        Assert.True(workspace.IsTrusted);
        Assert.False(workspace.NeedsTrustAnswer);
        Assert.Equal([new WorkspaceFolder(_root, "shop")], workspace.Folders);
        Assert.True(configuration.WorkspaceFileApplies);
        Assert.Equal(250L, _kit.Settings.GetValue(KeymapSettings.SequenceTimeout));
        Assert.Equal(true, _kit.Commands.Context.GetValue(WorkspaceContextKeys.IsTrusted));
        Assert.Equal([new WorkspaceChanged(), new WorkspaceTrustChanged(true)], _events);
        Assert.Equal([new RecentWorkspace(_root, "shop")], Recent().Get());
        Assert.Equal(notes, _kit.Commands.Notifications.Recent.Count);
        Assert.True(Open().Workspace.IsTrusted);

        Assert.Throws<InvalidOperationException>(workspace.Initialize);
    }

    /**
    * <summary>
    * A workspace file made by someone else while termde ran is kept, not replaced, when the
    * folder is made a workspace.
    * </summary>
    */
    [Fact]
    public void InitializeKeepsAWorkspaceFileMadeMeanwhile()
    {
        (WorkspaceService workspace, _) = Open();
        WriteDefinition("name = \"Theirs\"\n");

        workspace.Initialize();
        Assert.Equal("name = \"Theirs\"\n", File.ReadAllText(workspace.DefinitionFile));
        Assert.Equal("Theirs", workspace.Name);
    }

    /**
    * <summary>
    * Opens the folder as termde does at startup: a workspace service, then the configuration
    * loaded once it knows whether the workspace's file applies.
    * </summary>
    * <returns>The workspace and the configuration.</returns>
    */
    private (WorkspaceService Workspace, ConfigurationService Configuration) Open()
    {
        ConfigurationService configuration = new(_files, _kit.Settings, _kit.Keymap, _kit.Commands.Notifications, _kit.Commands.Events, _loop, TimeProvider.System, NullLogger<ConfigurationService>.Instance);
        WorkspaceService workspace = new(_files, configuration, Trust(), Recent(), _kit.Commands.Context, _kit.Commands.Events, _kit.Commands.Notifications, _loop, TimeProvider.System, NullLogger<WorkspaceService>.Instance);
        _made.Add(configuration);
        _made.Add(workspace);
        workspace.Open();
        configuration.Load();
        return (workspace, configuration);
    }

    /**
    * <summary>
    * Makes a trust store in the test's state folder.
    * </summary>
    * <returns>The store.</returns>
    */
    private WorkspaceTrustStore Trust()
    {
        return new WorkspaceTrustStore(Path.Combine(_home, "state", "termde", WorkspaceTrustStore.FileName), NullLogger<WorkspaceTrustStore>.Instance);
    }

    /**
    * <summary>
    * Makes a recent list in the test's state folder.
    * </summary>
    * <returns>The list.</returns>
    */
    private RecentWorkspaces Recent()
    {
        return new RecentWorkspaces(Path.Combine(_home, "state", "termde", RecentWorkspaces.FileName), NullLogger<RecentWorkspaces>.Instance);
    }

    /**
    * <summary>
    * Writes the workspace file.
    * </summary>
    * <param name="text">Its text.</param>
    */
    private void WriteDefinition(string text)
    {
        Directory.CreateDirectory(Path.Combine(_root, ".termde"));
        File.WriteAllText(Path.Combine(_root, ".termde", "workspace.toml"), text);
    }

    /**
    * <summary>
    * Writes the workspace's settings file.
    * </summary>
    * <param name="text">Its text.</param>
    */
    private void WriteSettings(string text)
    {
        Directory.CreateDirectory(Path.Combine(_root, ".termde"));
        File.WriteAllText(Path.Combine(_root, ".termde", "settings.toml"), text);
    }

    /**
    * <summary>
    * An editor loop that keeps posted work until the test runs it, from any thread.
    * </summary>
    */
    private sealed class PostedWork : IEditorLoop
    {
        /** <summary>The work posted, in order.</summary> */
        private readonly Queue<Action> _posted = [];

        /** <inheritdoc/> */
        public void Post(Action work)
        {
            lock (_posted)
            {
                _posted.Enqueue(work);
                Monitor.Pulse(_posted);
            }
        }

        /** <summary>Runs the work posted, in order, and the work it posts, until none is left.</summary> */
        public void RunAll()
        {
            while (true)
            {
                Action? work;
                lock (_posted)
                {
                    if (!_posted.TryDequeue(out work))
                    {
                        return;
                    }
                }

                work();
            }
        }

        /**
        * <summary>
        * Waits until work is posted, or a time has passed.
        * </summary>
        * <param name="time">The most to wait.</param>
        */
        public void Wait(TimeSpan time)
        {
            lock (_posted)
            {
                if (_posted.Count == 0)
                {
                    Monitor.Wait(_posted, time);
                }
            }
        }
    }
}

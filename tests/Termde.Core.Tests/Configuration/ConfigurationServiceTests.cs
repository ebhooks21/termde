/**
* ConfigurationServiceTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for loading and reloading the configuration files: layers set, bindings
* added, problems notified, the last good version kept, changes announced, and file
* associations and settings for file types applied.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Termde.Core.Configuration;
using Termde.Core.Editors;
using Termde.Core.FileTypes;
using Termde.Core.Keymaps;
using Termde.Core.Tests.Keymaps;
using Termde.Sdk.Configuration;
using Termde.Sdk.FileTypes;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Notifications;
using Termde.Sdk.Threading;

namespace Termde.Core.Tests.Configuration;

/**
* <summary>
* Tests for <see cref="ConfigurationService"/> and <see cref="FileChangeWatcher"/>, on real
* files in a temporary folder.
* </summary>
*/
public sealed class ConfigurationServiceTests : IDisposable
{
    /** <summary>The temporary folder, standing in for the home folder.</summary> */
    private readonly string _home;

    /** <summary>The keymap, settings, and command services.</summary> */
    private readonly KeymapTestKit _kit = new("test.run", "test.other");

    /** <summary>Holds work posted to the editor's loop until a test runs it.</summary> */
    private readonly ManualLoop _loop = new();

    /** <summary>The files.</summary> */
    private readonly ConfigurationFiles _files;

    /** <summary>The service under test.</summary> */
    private readonly ConfigurationService _service;

    /** <summary>The settings changes announced.</summary> */
    private readonly List<string> _changes = [];

    /** <summary>The event subscription.</summary> */
    private readonly IDisposable _subscription;

    /**
    * <summary>
    * Creates the folder, registers the key binding settings, and creates the service, with
    * the workspace's file let in.
    * </summary>
    */
    public ConfigurationServiceTests()
    {
        _home = Directory.CreateTempSubdirectory("termde-config-").FullName;
        string workspace = Directory.CreateDirectory(Path.Combine(_home, "project")).FullName;
        _files = ConfigurationFiles.Locate(null, Path.Combine(_home, ".config", "termde"), workspace, _home, _home);
        foreach (SettingDefinition setting in new KeymapSettings().GetSettings())
        {
            _kit.Settings.Register(setting);
        }

        _service = new ConfigurationService(_files, _kit.Settings, _kit.Keymap, _kit.Commands.Notifications, _kit.Commands.Events, _loop, TimeProvider.System, NullLogger<ConfigurationService>.Instance);

        // As in a workspace the user trusts; TheWorkspaceFileAppliesOnlyWhenLetIn tests the rest
        _service.SetWorkspaceFileApplies(true);
        _subscription = _kit.Commands.Events.Subscribe<ConfigurationChanged>(changed => _changes.Add(string.Join(",", changed.Keys)));
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _service.Dispose();
        _subscription.Dispose();
        _kit.Dispose();
        Directory.Delete(_home, recursive: true);
    }

    /**
    * <summary>
    * Without configuration files, nothing is set, nothing is wrong, and nothing is announced.
    * </summary>
    */
    [Fact]
    public void MissingFilesSetNothing()
    {
        _service.Load();

        Assert.Equal(["~/.config/termde/config.toml", "~/project/.termde/settings.toml"], _service.Locations);
        Assert.Equal(1000L, _kit.Settings.GetValue(KeymapSettings.SequenceTimeout));
        Assert.Empty(_service.GetProblems());
        Assert.Empty(_kit.Commands.Notifications.Recent);
        Assert.Empty(_changes);
    }

    /**
    * <summary>
    * The user's and the workspace's files set their layers, the workspace's winning, and
    * their key bindings go to the keymap's user and workspace layers with their lines.
    * </summary>
    */
    [Fact]
    public void LoadsBothFiles()
    {
        WriteUser("""
            [keys]
            sequence-timeout = 500

            [[keys.bindings]]
            keys = "ctrl+t"
            command = "test.run"
            """);
        WriteWorkspace("""
            keys.sequence-timeout = 250

            [[keys.bindings]]
            keys = "ctrl+o"
            command = "test.other"
            """);

        _service.Load();

        Assert.Equal(250L, _kit.Settings.GetValue(KeymapSettings.SequenceTimeout));
        Assert.Equal(ConfigurationLayer.Workspace, _kit.Settings.GetLayer(KeymapSettings.SequenceTimeout));
        Assert.Equal(["keys.sequence-timeout"], _changes);
        KeyBinding user = Assert.Single(_kit.Keymap.Bindings, binding => binding.Layer == KeymapLayer.User);
        Assert.Equal(("ctrl+t", "test.run", "~/.config/termde/config.toml line 5"), (user.Keys.ToString(), user.CommandId, user.Origin));
        KeyBinding workspace = Assert.Single(_kit.Keymap.Bindings, binding => binding.Layer == KeymapLayer.Workspace);
        Assert.Equal("~/project/.termde/settings.toml line 4", workspace.Origin);

        _kit.Press("ctrl+t");
        Assert.Equal(["run: test.run"], _kit.Log);
    }

    /**
    * <summary>
    * The workspace's file applies only once it is let in, as in a workspace the user trusts:
    * before Load, letting it in only says whether Load reads it; afterwards, letting it in
    * reads and applies it at once, and taking it away empties the workspace's layers and
    * announces the settings that change. Its problems are listed only while it applies.
    * </summary>
    */
    [Fact]
    public void TheWorkspaceFileAppliesOnlyWhenLetIn()
    {
        WriteWorkspace("""
            keys.sequence-timeout = 250
            keys.sequence-timout = 3

            [[keys.bindings]]
            keys = "ctrl+o"
            command = "test.other"
            """);
        _service.SetWorkspaceFileApplies(false);
        _service.Load();
        Assert.False(_service.WorkspaceFileApplies);
        Assert.Equal(["~/.config/termde/config.toml"], _service.Locations);
        Assert.Equal(1000L, _kit.Settings.GetValue(KeymapSettings.SequenceTimeout));
        Assert.DoesNotContain(_kit.Keymap.Bindings, binding => binding.Layer == KeymapLayer.Workspace);
        Assert.Empty(_service.GetProblems());
        Assert.Empty(_changes);

        _service.SetWorkspaceFileApplies(true);
        Assert.Equal(250L, _kit.Settings.GetValue(KeymapSettings.SequenceTimeout));
        Assert.Single(_kit.Keymap.Bindings, binding => binding.Layer == KeymapLayer.Workspace);
        Assert.Single(_service.GetProblems());
        Assert.Single(_kit.Commands.Notifications.Recent);
        Assert.Equal(["keys.sequence-timeout"], _changes);

        // Letting it in again changes nothing
        _service.SetWorkspaceFileApplies(true);
        Assert.Single(_changes);

        _service.SetWorkspaceFileApplies(false);
        Assert.Equal(1000L, _kit.Settings.GetValue(KeymapSettings.SequenceTimeout));
        Assert.DoesNotContain(_kit.Keymap.Bindings, binding => binding.Layer == KeymapLayer.Workspace);
        Assert.Empty(_service.GetProblems());
        Assert.Equal(["keys.sequence-timeout", "keys.sequence-timeout"], _changes);

        // A reload while it is out leaves it out
        _service.Reload();
        _loop.RunAll();
        Assert.Equal(1000L, _kit.Settings.GetValue(KeymapSettings.SequenceTimeout));

        // Let in again, it applies as the first time, its problems posted again
        _service.SetWorkspaceFileApplies(true);
        Assert.Equal(250L, _kit.Settings.GetValue(KeymapSettings.SequenceTimeout));
        Assert.Equal(2, _kit.Commands.Notifications.Recent.Count);
    }

    /**
    * <summary>
    * Each file's associations go to the file types, the workspace's over the user's, and its
    * settings for file types to the settings; a change to the associations is announced as
    * files.associations, and taking the workspace's file away takes its associations too.
    * </summary>
    */
    [Fact]
    public void AssociationsAndSettingsForFileTypesApply()
    {
        _kit.Settings.Register(EditorSettings.TabSize);
        FileTypeRegistry fileTypes = FileTypeRegistry.BuiltIn;
        using ConfigurationService service = new(_files, _kit.Settings, _kit.Keymap, _kit.Commands.Notifications, _kit.Commands.Events, _loop, TimeProvider.System, NullLogger<ConfigurationService>.Instance, fileTypes);
        service.SetWorkspaceFileApplies(true);
        WriteUser("""
            [files.associations]
            "*.h" = "c"

            [file-types.makefile]
            editor.tab-size = 8
            """);
        WriteWorkspace("""
            files.associations = { "*.h" = "cpp" }
            """);
        service.Load();

        Assert.Equal("cpp", fileTypes.Detect("/p/a.h", [], []).FileType.Id);
        Assert.True(fileTypes.TryGet("makefile", out FileTypeDefinition? makefile));
        Assert.Equal(8L, _kit.Settings.GetValue(EditorSettings.TabSize, makefile));
        Assert.Equal(4L, _kit.Settings.GetValue(EditorSettings.TabSize));
        Assert.Equal(["editor.tab-size,files.associations"], _changes);

        service.SetWorkspaceFileApplies(false);
        Assert.Equal("c", fileTypes.Detect("/p/a.h", [], []).FileType.Id);
        Assert.Equal("files.associations", _changes[^1]);
        Assert.Empty(service.GetProblems());
    }

    /**
    * <summary>
    * Problems in the files, and in their key bindings, are posted as notifications and
    * listed by <see cref="ConfigurationService.GetProblems"/>.
    * </summary>
    */
    [Fact]
    public void ReportsProblems()
    {
        WriteUser("""
            [keys]
            sequence-timout = 500

            [[keys.bindings]]
            keys = "ctrl+t"
            command = "test.missing"
            """);

        _service.Load();

        string[] expected =
        [
            "warning: ~/.config/termde/config.toml line 2: There is no setting keys.sequence-timout; did you mean keys.sequence-timeout?",
            "warning: ~/.config/termde/config.toml line 5: ctrl+t runs test.missing, which is not a command, so it does nothing.",
        ];
        Assert.Equal(expected, _service.GetProblems().Select(problem => problem.ToString()));
        Assert.Equal(expected.Select(problem => problem["warning: ".Length..]), _kit.Commands.Notifications.Recent.Select(notification => notification.Message));
        Assert.All(_kit.Commands.Notifications.Recent, notification => Assert.Equal(("Configuration", NotificationSeverity.Warning), (notification.Source, notification.Severity)));
    }

    /**
    * <summary>
    * At most ten notifications are posted for a file; one more says how many were left out.
    * </summary>
    */
    [Fact]
    public void LimitsTheNotificationsPerFile()
    {
        WriteUser(string.Concat(Enumerable.Range(1, 14).Select(number => $"unknown.setting-{number} = 1\n")));

        _service.Load();

        Assert.Equal(14, _service.GetProblems().Count);
        Assert.Equal(11, _kit.Commands.Notifications.Recent.Count);
        Assert.Equal("~/.config/termde/config.toml has 4 more problems: run termde --check-config to see them all.", _kit.Commands.Notifications.Recent[^1].Message);
    }

    /**
    * <summary>
    * A reload is read on the calling thread and applied on the editor's loop; only files that
    * changed are applied, and only changed settings are announced.
    * </summary>
    */
    [Fact]
    public void ReloadsOnTheEditorLoop()
    {
        WriteUser("keys.sequence-timeout = 500\n");
        _service.Load();
        _changes.Clear();

        WriteUser("""
            keys.sequence-timeout = 700

            [[keys.bindings]]
            keys = "ctrl+t"
            command = "test.run"
            """);
        _service.Reload();
        Assert.Equal(500L, _kit.Settings.GetValue(KeymapSettings.SequenceTimeout));

        _loop.RunAll();
        Assert.Equal(700L, _kit.Settings.GetValue(KeymapSettings.SequenceTimeout));
        Assert.Equal(["keys.sequence-timeout"], _changes);
        Assert.Single(_kit.Keymap.Bindings, binding => binding.Layer == KeymapLayer.User);

        _service.Reload();
        _loop.RunAll();
        Assert.Single(_changes);
    }

    /**
    * <summary>
    * A file that becomes invalid TOML is not applied: its last good version stays in effect,
    * and a notification says so. Fixing it applies it again; deleting it clears its layers.
    * </summary>
    */
    [Fact]
    public void KeepsTheLastGoodVersion()
    {
        WriteUser("""
            keys.sequence-timeout = 500

            [[keys.bindings]]
            keys = "ctrl+t"
            command = "test.run"
            """);
        _service.Load();

        WriteUser("keys.sequence-timeout = \n");
        _service.Reload();
        _loop.RunAll();
        Assert.Equal(500L, _kit.Settings.GetValue(KeymapSettings.SequenceTimeout));
        Assert.Single(_kit.Keymap.Bindings, binding => binding.Layer == KeymapLayer.User);
        Assert.Equal(
            "~/.config/termde/config.toml: The file is not valid TOML, so none of it was applied. Its last version that could be applied stays in effect until it is fixed.",
            _kit.Commands.Notifications.Recent[^1].Message);
        Assert.Equal(2, _service.GetProblems().Count);

        WriteUser("keys.sequence-timeout = 300\n");
        _service.Reload();
        _loop.RunAll();
        Assert.Equal(300L, _kit.Settings.GetValue(KeymapSettings.SequenceTimeout));
        Assert.DoesNotContain(_kit.Keymap.Bindings, binding => binding.Layer == KeymapLayer.User);
        Assert.Empty(_service.GetProblems());

        File.Delete(_files.UserFile);
        _service.Reload();
        _loop.RunAll();
        Assert.Equal(1000L, _kit.Settings.GetValue(KeymapSettings.SequenceTimeout));
        Assert.Equal(ConfigurationLayer.Default, _kit.Settings.GetLayer(KeymapSettings.SequenceTimeout));
    }

    /**
    * <summary>
    * A file that is invalid from the start is ignored until it is fixed.
    * </summary>
    */
    [Fact]
    public void IgnoresAFileThatWasNeverValid()
    {
        WriteUser("[keys\n");

        _service.Load();

        Assert.Equal(1000L, _kit.Settings.GetValue(KeymapSettings.SequenceTimeout));
        Assert.Equal(
            "~/.config/termde/config.toml: The file is not valid TOML, so none of it was applied. It is ignored until it is fixed.",
            _kit.Commands.Notifications.Recent[^1].Message);
    }

    /**
    * <summary>
    * An older read applied after a newer one is ignored, so a slow read cannot undo a newer
    * change.
    * </summary>
    */
    [Fact]
    public void IgnoresAnOlderRead()
    {
        _service.Load();
        WriteUser("keys.sequence-timeout = 400\n");
        _service.Reload();
        WriteUser("keys.sequence-timeout = 600\n");
        _service.Reload();

        _loop.RunLast();
        _loop.RunAll();

        Assert.Equal(600L, _kit.Settings.GetValue(KeymapSettings.SequenceTimeout));
    }

    /**
    * <summary>
    * The watcher sees a configuration file created in a folder that did not exist, changed,
    * replaced by a rename (as editors save), and deleted, and calls back once per burst after
    * the quiet period.
    * </summary>
    */
    [Fact]
    public async Task TheWatcherSeesChangesToFilesThatDoNotExistYet()
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        string file = Path.Combine(_home, "new", "deeper", "config.toml");
        SemaphoreSlim calls = new(0);
        using FileChangeWatcher watcher = new([file], TimeSpan.FromMilliseconds(100), TimeProvider.System, () => calls.Release(), NullLogger.Instance);

        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllTextAsync(file, "a = 1\n", cancel);
        Assert.True(await calls.WaitAsync(TimeSpan.FromSeconds(10), cancel), "creating the file");
        await DrainAsync(calls, cancel);

        await File.WriteAllTextAsync(file, "a = 2\n", cancel);
        Assert.True(await calls.WaitAsync(TimeSpan.FromSeconds(10), cancel), "changing the file");
        await DrainAsync(calls, cancel);

        string saved = file + ".tmp";
        await File.WriteAllTextAsync(saved, "a = 3\n", cancel);
        File.Move(saved, file, overwrite: true);
        Assert.True(await calls.WaitAsync(TimeSpan.FromSeconds(10), cancel), "renaming over the file");
        await DrainAsync(calls, cancel);

        File.Delete(file);
        Assert.True(await calls.WaitAsync(TimeSpan.FromSeconds(10), cancel), "deleting the file");
    }

    /**
    * <summary>
    * The watcher watches the nearest existing folder for the next missing one.
    * </summary>
    */
    [Fact]
    public void TheWatcherWatchesTheNearestExistingFolder()
    {
        Assert.Equal((_home, "config.toml"), FileChangeWatcher.FindWatchTarget(Path.Combine(_home, "config.toml")));
        Assert.Equal((_home, ".config"), FileChangeWatcher.FindWatchTarget(Path.Combine(_home, ".config", "termde", "config.toml")));
    }

    /**
    * <summary>
    * The watcher waits for the files to be quiet: events in a burst call back once.
    * </summary>
    */
    [Fact]
    public async Task TheWatcherCoalescesABurst()
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        FakeTimeProvider time = new();
        string file = Path.Combine(_home, "config.toml");
        int calls = 0;
        using FileChangeWatcher watcher = new([file], TimeSpan.FromMilliseconds(150), time, () => Interlocked.Increment(ref calls), NullLogger.Instance);

        for (int write = 0; write < 5; write++)
        {
            await File.WriteAllTextAsync(file, $"a = {write}\n", cancel);
        }

        // The watcher's events arrive on its own thread; wait until they stop restarting the timer
        await Task.Delay(500, cancel);
        Assert.Equal(0, Volatile.Read(ref calls));
        time.Advance(TimeSpan.FromMilliseconds(150));
        Assert.Equal(1, Volatile.Read(ref calls));
        time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(1, Volatile.Read(ref calls));
    }

    /**
    * <summary>
    * Waits for straggling callbacks of the last step, so the next step's callback is its own.
    * </summary>
    * <param name="calls">The callbacks.</param>
    * <param name="cancel">Stops waiting.</param>
    * <returns>When quiet.</returns>
    */
    private static async Task DrainAsync(SemaphoreSlim calls, CancellationToken cancel)
    {
        while (await calls.WaitAsync(TimeSpan.FromMilliseconds(400), cancel))
        {
        }
    }

    /**
    * <summary>
    * Writes the user's configuration file.
    * </summary>
    * <param name="text">The text.</param>
    */
    private void WriteUser(string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_files.UserFile)!);
        File.WriteAllText(_files.UserFile, text);
    }

    /**
    * <summary>
    * Writes the workspace's configuration file.
    * </summary>
    * <param name="text">The text.</param>
    */
    private void WriteWorkspace(string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_files.WorkspaceFile)!);
        File.WriteAllText(_files.WorkspaceFile, text);
    }

    /**
    * <summary>
    * An editor loop that keeps posted work until the test runs it.
    * </summary>
    */
    private sealed class ManualLoop : IEditorLoop
    {
        /** <summary>The work posted, in order.</summary> */
        private readonly List<Action> _posted = [];

        /** <inheritdoc/> */
        public void Post(Action work)
        {
            lock (_posted)
            {
                _posted.Add(work);
            }
        }

        /**
        * <summary>
        * Runs and forgets the work posted, in order.
        * </summary>
        */
        public void RunAll()
        {
            Action[] work;
            lock (_posted)
            {
                work = [.. _posted];
                _posted.Clear();
            }

            foreach (Action item in work)
            {
                item();
            }
        }

        /**
        * <summary>
        * Runs and forgets the work posted last.
        * </summary>
        */
        public void RunLast()
        {
            Action last;
            lock (_posted)
            {
                last = _posted[^1];
                _posted.RemoveAt(_posted.Count - 1);
            }

            last();
        }
    }
}

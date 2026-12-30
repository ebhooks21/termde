/**
* ConfigurationWriterTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests that settings written into the configuration files go into the right file,
* create it and its folder, keep its byte order mark and the link to it, apply as after a
* hand edit, are made in the order asked, and never write over a file that is not valid TOML,
* not UTF-8, or read-only.
*/

using System.Runtime.Versioning;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Termde.Core.Configuration;
using Termde.Core.Keymaps;
using Termde.Core.Tests.Keymaps;
using Termde.Sdk.Configuration;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Notifications;
using Termde.Sdk.Threading;

namespace Termde.Core.Tests.Configuration;

/**
* <summary>
* Tests for <see cref="ConfigurationWriter"/>, with the settings each file sets, on real files
* in a temporary folder.
* </summary>
*/
public sealed class ConfigurationWriterTests : IDisposable
{
    /** <summary>The temporary folder, standing in for the home folder.</summary> */
    private readonly string _home;

    /** <summary>The keymap, settings, and command services.</summary> */
    private readonly KeymapTestKit _kit = new("test.run");

    /** <summary>Holds work posted to the editor's loop until a test runs it.</summary> */
    private readonly PostedWork _loop = new();

    /** <summary>The files.</summary> */
    private readonly ConfigurationFiles _files;

    /** <summary>Reads the files.</summary> */
    private readonly ConfigurationService _service;

    /** <summary>The writer under test.</summary> */
    private readonly ConfigurationWriter _writer;

    /** <summary>The settings changes announced.</summary> */
    private readonly List<string> _changes = [];

    /** <summary>The event subscription.</summary> */
    private readonly IDisposable _subscription;

    /**
    * <summary>
    * Creates the folder, registers the key binding settings, and loads the missing files.
    * </summary>
    */
    public ConfigurationWriterTests()
    {
        _home = Directory.CreateTempSubdirectory("termde-config-writer-").FullName;
        string workspace = Directory.CreateDirectory(Path.Combine(_home, "project")).FullName;
        _files = ConfigurationFiles.Locate(null, Path.Combine(_home, ".config", "termde"), workspace, _home, _home);
        foreach (SettingDefinition setting in new KeymapSettings().GetSettings())
        {
            _kit.Settings.Register(setting);
        }

        _service = new ConfigurationService(_files, _kit.Settings, _kit.Keymap, _kit.Commands.Notifications, _kit.Commands.Events, _loop, TimeProvider.System, NullLogger<ConfigurationService>.Instance);
        _service.SetWorkspaceFileApplies(true);
        _service.Load();
        _writer = new ConfigurationWriter(_service, NullLogger<ConfigurationWriter>.Instance);
        _subscription = _kit.Commands.Events.Subscribe<ConfigurationChanged>(changed => _changes.Add(string.Join(",", changed.Keys)));
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _writer.Dispose();
        _service.Dispose();
        _subscription.Dispose();
        _kit.Dispose();
        Directory.Delete(_home, recursive: true);
    }

    /**
    * <summary>
    * A setting written creates the user's file and its folder, applies once the files are
    * read again on the loop, and is announced; taken out, it leaves the file, and its default
    * applies again. Each layer's own value is known, the workspace's hiding the user's.
    * </summary>
    */
    [Fact]
    public async Task ASettingWrittenAppliesAsAfterAHandEdit()
    {
        ConfigurationEdit edit = await _writer.SetAsync(ConfigurationLayer.User, KeymapSettings.SequenceTimeout, 500L, TestContext.Current.CancellationToken);
        Assert.Equal((ConfigurationEditOutcome.Changed, "keys.sequence-timeout = 500\n"), (edit.Outcome, File.ReadAllText(_files.UserFile)));
        Assert.Equal(1000L, _kit.Settings.GetValue(KeymapSettings.SequenceTimeout));
        _loop.RunAll();
        Assert.Equal(500L, _kit.Settings.GetValue(KeymapSettings.SequenceTimeout));
        Assert.Equal(["keys.sequence-timeout"], _changes);

        await _writer.SetAsync(ConfigurationLayer.Workspace, KeymapSettings.SequenceTimeout, 700L, TestContext.Current.CancellationToken);
        _loop.RunAll();
        Assert.Equal("keys.sequence-timeout = 700\n", File.ReadAllText(_files.WorkspaceFile));
        Assert.Equal(700L, _kit.Settings.GetValue(KeymapSettings.SequenceTimeout));
        Assert.True(_kit.Settings.TryGetLayerValue(KeymapSettings.SequenceTimeout, ConfigurationLayer.User, out object? user));
        Assert.True(_kit.Settings.TryGetLayerValue(KeymapSettings.SequenceTimeout, ConfigurationLayer.Default, out object? fallback));
        Assert.Equal((500L, 1000L), (user, fallback));

        Assert.Equal(ConfigurationEditOutcome.Changed, (await _writer.SetAsync(ConfigurationLayer.Workspace, KeymapSettings.SequenceTimeout, null, TestContext.Current.CancellationToken)).Outcome);
        Assert.Equal(ConfigurationEditOutcome.Unchanged, (await _writer.SetAsync(ConfigurationLayer.User, KeymapSettings.SequenceTimeout, 500L, TestContext.Current.CancellationToken)).Outcome);
        _loop.RunAll();
        Assert.Equal((string.Empty, 500L), (File.ReadAllText(_files.WorkspaceFile), _kit.Settings.GetValue(KeymapSettings.SequenceTimeout)));
        Assert.False(_kit.Settings.TryGetLayerValue(KeymapSettings.SequenceTimeout, ConfigurationLayer.Workspace, out _));
    }

    /**
    * <summary>
    * A setting changed by <see cref="SettingChanger"/> is written where it is set: the user's
    * file, which loses a default, or the workspace's when that sets it, which keeps one. A
    * file that cannot be changed is told in a notification.
    * </summary>
    */
    [Fact]
    public async Task ASettingIsChangedWhereItIsSet()
    {
        SettingChanger changer = new(_kit.Settings, _writer, _service, _kit.Commands.Notifications);
        Assert.True(await changer.ChangeAsync(KeymapSettings.Preset, KeymapPresets.Vim, "Test", TestContext.Current.CancellationToken));
        Assert.Equal("keys.preset = \"vim\"\n", File.ReadAllText(_files.UserFile));
        _loop.RunAll();
        Assert.True(await changer.ChangeAsync(KeymapSettings.Preset, KeymapPresets.Standard, "Test", TestContext.Current.CancellationToken));
        Assert.Equal(string.Empty, File.ReadAllText(_files.UserFile));
        _loop.RunAll();

        await _writer.SetAsync(ConfigurationLayer.Workspace, KeymapSettings.Preset, KeymapPresets.Vim, TestContext.Current.CancellationToken);
        _loop.RunAll();
        Assert.True(await changer.ChangeAsync(KeymapSettings.Preset, KeymapPresets.Standard, "Test", TestContext.Current.CancellationToken));
        Assert.Equal((string.Empty, "keys.preset = \"standard\"\n"), (File.ReadAllText(_files.UserFile), File.ReadAllText(_files.WorkspaceFile)));
        _loop.RunAll();

        File.WriteAllText(_files.WorkspaceFile, "[keys\n");
        Assert.False(await changer.ChangeAsync(KeymapSettings.Preset, KeymapPresets.Vim, "Test", TestContext.Current.CancellationToken));
        Assert.Equal("[keys\n", File.ReadAllText(_files.WorkspaceFile));
        Notification told = Assert.Single(_kit.Commands.Notifications.Recent);
        Assert.StartsWith("Cannot change keys.preset in ", told.Message, StringComparison.Ordinal);
    }

    /**
    * <summary>
    * Changes are made in the order asked, each on the file as the one before left it.
    * </summary>
    */
    [Fact]
    public async Task ChangesAreMadeInTheOrderAsked()
    {
        Task<ConfigurationEdit>[] writes = [.. Enumerable.Range(0, 10).Select(index => _writer.SetAsync(ConfigurationLayer.User, KeymapSettings.SequenceTimeout, 100L + index, TestContext.Current.CancellationToken))];
        await Task.WhenAll(writes);
        Assert.All(writes, write => Assert.Equal(ConfigurationEditOutcome.Changed, write.Result.Outcome));
        Assert.Equal("keys.sequence-timeout = 109\n", File.ReadAllText(_files.UserFile));
    }

    /**
    * <summary>
    * A file with a byte order mark keeps it, with the rest of its text.
    * </summary>
    */
    [Fact]
    public async Task AByteOrderMarkIsKept()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_files.UserFile)!);
        File.WriteAllBytes(_files.UserFile, [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("# é\r\n[keys]\r\nsequence-timeout = 500\r\n")]);
        await _writer.SetAsync(ConfigurationLayer.User, KeymapSettings.SequenceTimeout, 600L, TestContext.Current.CancellationToken);
        Assert.Equal([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("# é\r\n[keys]\r\nsequence-timeout = 600\r\n")], File.ReadAllBytes(_files.UserFile));
    }

    /**
    * <summary>
    * A file that is not valid TOML, not UTF-8, or read-only is left as it was, saying why,
    * as is a value the setting does not accept; and the service says which file was not
    * valid TOML when last read.
    * </summary>
    */
    [Fact]
    [UnsupportedOSPlatform("windows")]
    public async Task FilesThatMustNotBeWrittenOverAreLeftAlone()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_files.UserFile)!);
        File.WriteAllText(_files.UserFile, "[keys\n");
        _service.Reload();
        _loop.RunAll();
        Assert.False(_service.IsValidToml(ConfigurationLayer.User));
        Assert.True(_service.IsValidToml(ConfigurationLayer.Workspace));
        ConfigurationEdit invalid = await _writer.SetAsync(ConfigurationLayer.User, KeymapSettings.SequenceTimeout, 600L, TestContext.Current.CancellationToken);
        Assert.Equal((ConfigurationEditOutcome.InvalidFile, "[keys\n"), (invalid.Outcome, File.ReadAllText(_files.UserFile)));
        Assert.StartsWith("It is not valid TOML (line 1, column ", invalid.Problem, StringComparison.Ordinal);

        File.WriteAllBytes(_files.UserFile, [0xFF, 0xFE, 0x61, 0x00]);
        ConfigurationEdit encoding = await _writer.SetAsync(ConfigurationLayer.User, KeymapSettings.SequenceTimeout, 600L, TestContext.Current.CancellationToken);
        Assert.Equal((ConfigurationEditOutcome.Failed, "It is not UTF-8 text, which TOML files are: edit the file."), (encoding.Outcome, encoding.Problem));
        Assert.Equal([0xFF, 0xFE, 0x61, 0x00], File.ReadAllBytes(_files.UserFile));

        File.WriteAllText(_files.UserFile, "[keys]\n");
        File.SetUnixFileMode(_files.UserFile, UnixFileMode.UserRead);
        ConfigurationEdit readOnly = await _writer.SetAsync(ConfigurationLayer.User, KeymapSettings.SequenceTimeout, 600L, TestContext.Current.CancellationToken);
        Assert.Equal((ConfigurationEditOutcome.Failed, $"{_files.UserFile} is read-only."), (readOnly.Outcome, readOnly.Problem));
        File.SetUnixFileMode(_files.UserFile, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        Assert.Equal("[keys]\n", File.ReadAllText(_files.UserFile));

        ConfigurationEdit refused = await _writer.SetAsync(ConfigurationLayer.User, KeymapSettings.SequenceTimeout, 20_000L, TestContext.Current.CancellationToken);
        Assert.Equal((ConfigurationEditOutcome.Failed, "keys.sequence-timeout must be between 0 and 10000 milliseconds."), (refused.Outcome, refused.Problem));
        Assert.Throws<ArgumentException>(() => _service.GetFile(ConfigurationLayer.Default));
    }

    /**
    * <summary>
    * A file reached through a symbolic link is changed where it is, and the link stays.
    * </summary>
    */
    [Fact]
    [UnsupportedOSPlatform("windows")]
    public async Task ALinkToTheFileStays()
    {
        string dotfiles = Directory.CreateDirectory(Path.Combine(_home, "dotfiles")).FullName;
        string real = Path.Combine(dotfiles, "config.toml");
        File.WriteAllText(real, "[keys]\n");
        Directory.CreateDirectory(Path.GetDirectoryName(_files.UserFile)!);
        File.CreateSymbolicLink(_files.UserFile, real);

        await _writer.SetAsync(ConfigurationLayer.User, KeymapSettings.SequenceTimeout, 600L, TestContext.Current.CancellationToken);
        Assert.Equal(real, new FileInfo(_files.UserFile).LinkTarget);
        Assert.Equal("[keys]\nsequence-timeout = 600\n", File.ReadAllText(real));
    }

    /**
    * <summary>
    * An editor loop that keeps posted work until the test runs it.
    * </summary>
    */
    private sealed class PostedWork : IEditorLoop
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
    }
}

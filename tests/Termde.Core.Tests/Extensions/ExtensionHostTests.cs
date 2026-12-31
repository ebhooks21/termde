/**
* ExtensionHostTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the extension host: an extension on brings its commands, its default and
* preset key bindings (winning over built-in ones for the same keys), its menu items, and its
* settings; turning it off with its setting takes its commands and bindings away at once, and
* turning it on brings them back; an extension whose command cannot be registered stays off;
* and the ids must be unique and able to name a setting.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Termde.Core.Extensions;
using Termde.Core.Keymaps;
using Termde.Core.Tests.Commands;
using Termde.Core.Tests.Keymaps;
using Termde.Sdk.Commands;
using Termde.Sdk.Configuration;
using Termde.Sdk.Extensions;
using Termde.Sdk.Keymaps;
using Termde.Sdk.LanguageServers;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.Extensions;

/**
* <summary>
* Tests for <see cref="ExtensionHost"/>, with the <see cref="DefaultLayer"/> and
* <see cref="PresetLayer"/> that follow it.
* </summary>
*/
public sealed class ExtensionHostTests : IDisposable
{
    /** <summary>The keymap, the commands, the settings, and the events, with a built-in find command.</summary> */
    private readonly KeymapTestKit _kit = new("builtin.find");

    /** <summary>The extensions turned on and off, as announced.</summary> */
    private readonly List<string> _announced = [];

    /** <summary>The layers' keepers made by <see cref="Fill"/>, disposed after the test.</summary> */
    private readonly List<IDisposable> _layers = [];

    /** <summary>The values set in the user's configuration layer.</summary> */
    private readonly Dictionary<string, object> _user = [];

    /** <summary>The subscription that fills <see cref="_announced"/>.</summary> */
    private readonly IDisposable _subscription;

    /**
    * <summary>
    * Records the extensions announced as on.
    * </summary>
    */
    public ExtensionHostTests()
    {
        _subscription = _kit.Commands.Events.Subscribe<ExtensionsChanged>(changed => _announced.Add(string.Join(',', changed.Enabled)));
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _subscription.Dispose();
        foreach (IDisposable layer in _layers)
        {
            layer.Dispose();
        }

        _kit.Dispose();
    }

    /**
    * <summary>
    * Once started, an extension on has its commands registered, its default and preset
    * bindings in the keymap (its Ctrl+F winning over the built-in one in the same layer),
    * its menu items, and its settings: the one that turns it on, true by default, and its
    * own. Starting does not announce anything: the layers are filled after it.
    * </summary>
    */
    [Fact]
    public void AnExtensionOnBringsWhatItContributes()
    {
        using ExtensionHost host = Host(Extension("sample", "sample.open"));
        Assert.False(host.IsEnabled("sample"));
        Assert.Empty(host.GetKeyBindings());
        Assert.Empty(host.GetLanguageServers());

        host.Start();
        Fill(host);

        Assert.True(host.IsEnabled("sample"));
        Assert.True(_kit.Commands.Registry.TryGetCommand("sample.open", out _));
        Assert.Contains("ctrl+t sample.open", Bindings(KeymapLayer.Default));
        Assert.Equal(["ctrl+f builtin.find", "ctrl+f sample.open"], Bindings(KeymapLayer.Preset));
        _kit.Press("ctrl+f");
        Assert.Equal(["run: sample.open"], _kit.Log);
        Assert.Equal(["sample.open"], host.GetMenuItems().Select(item => item.Command));
        Assert.Equal(["extensions.sample.enabled", "extensions.sample.own"], host.GetSettings().Select(setting => setting.Key));
        Assert.Equal(true, host.GetSettings().First().DefaultValue);
        Assert.Empty(_announced);
    }

    /**
    * <summary>
    * Turning an extension off with its setting takes its commands and bindings away at once,
    * so the built-in Ctrl+F applies again, and announces the extensions still on; its menu
    * items and settings stay. Turning it on again brings them back.
    * </summary>
    */
    [Fact]
    public void TheSettingTurnsAnExtensionOffAndOnAtOnce()
    {
        using ExtensionHost host = Host(Extension("sample", "sample.open"), Extension("other", "other.run"));
        host.Start();
        Fill(host);
        string key = ExtensionHost.EnabledSetting(Extension("sample")).Key;

        SetEnabled(key, false);
        Assert.False(host.IsEnabled("sample"));
        Assert.True(host.IsEnabled("other"));
        Assert.False(_kit.Commands.Registry.TryGetCommand("sample.open", out _));
        Assert.True(_kit.Commands.Registry.TryGetCommand("other.run", out _));
        Assert.DoesNotContain("ctrl+t sample.open", Bindings(KeymapLayer.Default));
        Assert.Equal(["ctrl+f builtin.find", "ctrl+f other.run"], Bindings(KeymapLayer.Preset));
        Assert.Equal(["sample.open", "other.run"], host.GetMenuItems().Select(item => item.Command));
        Assert.Contains(key, host.GetSettings().Select(setting => setting.Key));
        Assert.Equal(["other"], host.GetLanguageServers().Select(server => server.Id));
        Assert.Equal(["other"], _announced);

        SetEnabled(ExtensionHost.EnabledSetting(Extension("other")).Key, false);
        _kit.Press("ctrl+f");
        Assert.Equal(["run: builtin.find"], _kit.Log);

        SetEnabled(key, true);
        Assert.True(_kit.Commands.Registry.TryGetCommand("sample.open", out _));
        Assert.Contains("ctrl+t sample.open", Bindings(KeymapLayer.Default));
        Assert.Equal(["other", string.Empty, "sample"], _announced);

        // A change of another setting leaves the extensions alone
        _kit.Commands.Events.Publish(new ConfigurationChanged([KeymapSettings.SequenceTimeout.Key]));
        Assert.Equal(3, _announced.Count);
    }

    /**
    * <summary>
    * An extension turned off before it starts never registers its commands, and a change of
    * the setting before then does nothing.
    * </summary>
    */
    [Fact]
    public void AnExtensionOffFromTheStartBringsNoCommands()
    {
        using ExtensionHost host = Host(Extension("sample", "sample.open"));
        SetEnabled("extensions.sample.enabled", false);
        Assert.Empty(_announced);

        host.Start();
        Assert.False(host.IsEnabled("sample"));
        Assert.False(_kit.Commands.Registry.TryGetCommand("sample.open", out _));
    }

    /**
    * <summary>
    * An extension with a command that cannot be registered, as when another has its id,
    * stays off, with the commands it did register taken back; the others are on.
    * </summary>
    */
    [Fact]
    public void AnExtensionWhoseCommandIsRefusedStaysOff()
    {
        using ExtensionHost host = Host(Extension("clash", "clash.first", "builtin.find"), Extension("sample", "sample.open"));
        host.Start();

        Assert.False(host.IsEnabled("clash"));
        Assert.False(_kit.Commands.Registry.TryGetCommand("clash.first", out _));
        Assert.True(host.IsEnabled("sample"));
    }

    /**
    * <summary>
    * Two extensions with one id, or an id that cannot name a setting, are refused.
    * </summary>
    */
    [Fact]
    public void IdsMustBeUniqueAndNameASetting()
    {
        Assert.Throws<ArgumentException>(() => Host(Extension("sample"), Extension("sample")));
        Assert.Throws<ArgumentException>(() => Host(Extension("Not_An_Id")));
    }

    /**
    * <summary>
    * Makes a sample extension whose commands record their runs in the kit's log.
    * </summary>
    * <param name="id">Its id.</param>
    * <param name="commands">Its commands' ids.</param>
    * <returns>The extension.</returns>
    */
    private Sample Extension(string id, params string[] commands)
    {
        return new Sample(id, commands) { Log = _kit.Log };
    }

    /**
    * <summary>
    * Creates the host over extensions, and registers their settings.
    * </summary>
    * <param name="extensions">The extensions.</param>
    * <returns>The host, not started.</returns>
    */
    private ExtensionHost Host(params IExtension[] extensions)
    {
        ExtensionHost host = new(extensions, _kit.Commands.Registry, _kit.Settings, _kit.Commands.Events, NullLogger<ExtensionHost>.Instance);
        foreach (SettingDefinition setting in host.GetSettings())
        {
            _kit.Settings.Register(setting);
        }

        return host;
    }

    /**
    * <summary>
    * Fills the default and preset layers from a built-in contributor that binds Ctrl+F to
    * find, then the host, as termde does; they follow the extensions turned on and off until
    * the test ends.
    * </summary>
    * <param name="host">The host.</param>
    */
    private void Fill(ExtensionHost host)
    {
        Builtin builtin = new();
        DefaultLayer defaults = new([builtin, host], _kit.Keymap, _kit.Commands.Events, NullLogger<DefaultLayer>.Instance);
        PresetLayer preset = new([builtin, host], _kit.Keymap, _kit.Settings, _kit.Commands.Events, NullLogger<PresetLayer>.Instance);
        _layers.Add(defaults);
        _layers.Add(preset);
        defaults.Apply();
        preset.Apply();
    }

    /**
    * <summary>
    * Sets a setting in the user's layer, as a configuration file does, and announces it.
    * </summary>
    * <param name="key">The setting's key.</param>
    * <param name="enabled">Its value.</param>
    */
    private void SetEnabled(string key, bool enabled)
    {
        _user[key] = enabled;
        _kit.Settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object>(_user));
        _kit.Commands.Events.Publish(new ConfigurationChanged([key]));
    }

    /**
    * <summary>
    * A layer's bindings, as keys and command, in order of the keys, then from the lowest
    * priority.
    * </summary>
    * <param name="layer">The layer.</param>
    * <returns>The bindings.</returns>
    */
    private string[] Bindings(KeymapLayer layer)
    {
        return [.. _kit.Keymap.Bindings.Where(binding => binding.Layer == layer).Reverse().Select(binding => $"{binding.Keys} {binding.CommandId}").OrderBy(text => text.Split(' ')[0], StringComparer.Ordinal)];
    }

    /**
    * <summary>
    * A built-in feature that binds Ctrl+F to its find command in every preset.
    * </summary>
    */
    private sealed class Builtin : IKeyBindingContributor, IPresetKeyBindingContributor
    {
        /** <inheritdoc/> */
        public IEnumerable<KeyBindingDefinition> GetKeyBindings()
        {
            return [];
        }

        /** <inheritdoc/> */
        public IEnumerable<KeyBindingDefinition> GetKeyBindings(string preset)
        {
            return [new KeyBindingDefinition { Keys = "ctrl+f", Command = "builtin.find" }];
        }
    }

    /**
    * <summary>
    * An extension with commands that record their runs: its first is bound to Ctrl+T by
    * default and to Ctrl+F in every preset, and is on the File menu; it has a setting of its
    * own.
    * </summary>
    * <param name="id">Its id.</param>
    * <param name="commands">Its commands' ids.</param>
    */
    private sealed class Sample(string id, params string[] commands)
        : IExtension, ICommandContributor, IKeyBindingContributor, IPresetKeyBindingContributor, IMenuContributor, ISettingContributor, ILanguageServerContributor
    {
        /** <summary>The log the commands' runs go in; set by the test.</summary> */
        public List<string>? Log { get; init; }

        /** <inheritdoc/> */
        public string Id => id;

        /** <inheritdoc/> */
        public string Name => "Sample";

        /** <inheritdoc/> */
        public string Description => "A sample.";

        /** <inheritdoc/> */
        public IEnumerable<CommandDefinition> GetCommands()
        {
            return commands.Select(command => CommandTestKit.Command(command, CommandDefinition.Run(_ => Log?.Add($"run: {command}"))));
        }

        /** <inheritdoc/> */
        public IEnumerable<KeyBindingDefinition> GetKeyBindings()
        {
            return commands.Take(1).Select(command => new KeyBindingDefinition { Keys = "ctrl+t", Command = command });
        }

        /** <inheritdoc/> */
        public IEnumerable<KeyBindingDefinition> GetKeyBindings(string preset)
        {
            return commands.Take(1).Select(command => new KeyBindingDefinition { Keys = "ctrl+f", Command = command });
        }

        /** <inheritdoc/> */
        public IEnumerable<MenuItemDefinition> GetMenuItems()
        {
            return commands.Take(1).Select(command => new MenuItemDefinition { Menu = "file", Command = command });
        }

        /** <inheritdoc/> */
        public IEnumerable<SettingDefinition> GetSettings()
        {
            yield return new Setting<bool>($"extensions.{id}.own", false, "A setting of its own.");
        }

        /** <inheritdoc/> */
        public IEnumerable<LanguageServerDefinition> GetLanguageServers()
        {
            yield return new LanguageServerDefinition { Id = id, Name = "Sample", Command = id, Languages = ["c"] };
        }
    }
}

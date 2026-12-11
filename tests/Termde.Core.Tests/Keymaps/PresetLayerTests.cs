/**
* PresetLayerTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the preset layer: it fills the keymap's preset layer with the bindings
* of the preset chosen, fills it again when the setting changes (and only then), stops after
* being disposed, and the setting takes only the presets there are.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Termde.Core.Keymaps;
using Termde.Sdk.Configuration;
using Termde.Sdk.Keymaps;

namespace Termde.Core.Tests.Keymaps;

/**
* <summary>
* Tests for <see cref="PresetLayer"/> and <see cref="KeymapSettings.Preset"/>.
* </summary>
*/
public sealed class PresetLayerTests : IDisposable
{
    /** <summary>A preset name only these tests have; the settings layers are not checked.</summary> */
    private const string Other = "other";

    /** <summary>The keymap, its commands, settings, and events.</summary> */
    private readonly KeymapTestKit _kit = new("test.standard", "test.other", "test.both");

    /**
    * <summary>
    * Applying fills the preset layer with every contributor's bindings for the preset set,
    * the standard preset by default, and applying again changes nothing.
    * </summary>
    */
    [Fact]
    public void ApplyingFillsThePresetLayer()
    {
        using PresetLayer layer = Create();
        Assert.Null(layer.Preset);

        layer.Apply();

        Assert.Equal(KeymapPresets.Standard, layer.Preset);
        Assert.Equal(["ctrl+a test.standard", "ctrl+b test.both"], PresetBindings());
        Assert.Equal([KeymapLayer.Preset], _kit.LayersChanged);
        layer.Apply();
        Assert.Single(_kit.LayersChanged);
    }

    /**
    * <summary>
    * A change of the setting fills the layer again with the new preset's bindings; changes
    * of other settings, and changes after the layer is disposed, do not.
    * </summary>
    */
    [Fact]
    public void ChangingThePresetFillsTheLayerAgain()
    {
        PresetLayer layer = Create();
        layer.Apply();

        _kit.Settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object> { [KeymapSettings.Preset.Key] = Other });
        _kit.Commands.Events.Publish(new ConfigurationChanged([KeymapSettings.SequenceTimeout.Key]));
        Assert.Equal(KeymapPresets.Standard, layer.Preset);
        _kit.Commands.Events.Publish(new ConfigurationChanged([KeymapSettings.SequenceTimeout.Key, KeymapSettings.Preset.Key]));

        Assert.Equal(Other, layer.Preset);
        Assert.Equal(["ctrl+b test.both", "ctrl+o test.other"], PresetBindings());
        _kit.Press("ctrl+o");
        Assert.Equal(["run: test.other"], _kit.Log);

        layer.Dispose();
        _kit.Settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object>());
        _kit.Commands.Events.Publish(new ConfigurationChanged([KeymapSettings.Preset.Key]));
        Assert.Equal(Other, layer.Preset);
    }

    /**
    * <summary>
    * The setting takes the presets there are, and refuses any other name.
    * </summary>
    */
    [Fact]
    public void TheSettingTakesOnlyThePresetsThereAre()
    {
        Assert.Equal(KeymapPresets.Standard, KeymapSettings.Preset.Default);
        Assert.True(KeymapSettings.Preset.TryConvert(KeymapPresets.Standard, out object converted, out _));
        Assert.Equal(KeymapPresets.Standard, converted);
        Assert.False(KeymapSettings.Preset.TryConvert("emacs", out _, out string problem));
        Assert.Contains("standard", problem, StringComparison.Ordinal);
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _kit.Dispose();
    }

    /**
    * <summary>
    * Creates the preset layer over two contributors.
    * </summary>
    * <returns>The layer, not yet applied.</returns>
    */
    private PresetLayer Create()
    {
        IPresetKeyBindingContributor[] contributors =
        [
            new Contributor(KeymapPresets.Standard, ("ctrl+a", "test.standard")),
            new Contributor(Other, ("ctrl+o", "test.other")),
            new Contributor(null, ("ctrl+b", "test.both")),
        ];
        return new PresetLayer(contributors, _kit.Keymap, _kit.Settings, _kit.Commands.Events, NullLogger<PresetLayer>.Instance);
    }

    /**
    * <summary>
    * The bindings in the preset layer, as keys and command, in order of the keys.
    * </summary>
    * <returns>The bindings.</returns>
    */
    private string[] PresetBindings()
    {
        return [.. _kit.Keymap.Bindings.Where(binding => binding.Layer == KeymapLayer.Preset).Select(binding => $"{binding.Keys} {binding.CommandId}").Order(StringComparer.Ordinal)];
    }

    /**
    * <summary>
    * Binds keys in one preset, or in every preset.
    * </summary>
    * <param name="only">The preset; null for every one.</param>
    * <param name="bindings">The keys and commands.</param>
    */
    private sealed class Contributor(string? only, params (string Keys, string Command)[] bindings) : IPresetKeyBindingContributor
    {
        /** <inheritdoc/> */
        public IEnumerable<KeyBindingDefinition> GetKeyBindings(string preset)
        {
            return only is null || only == preset
                ? bindings.Select(binding => new KeyBindingDefinition { Keys = binding.Keys, Command = binding.Command })
                : [];
        }
    }
}

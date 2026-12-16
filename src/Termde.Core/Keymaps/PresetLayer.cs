/**
* PresetLayer.cs
* Author: Eric Hooks, 2026
* Purpose: Fills the keymap's preset layer with every feature's bindings for the preset the
* setting keys.preset chooses, and fills it again when the setting changes, or when
* extensions are turned on or off, so theirs come and go with them.
*/

using Microsoft.Extensions.Logging;
using Termde.Core.Extensions;
using Termde.Sdk.Configuration;
using Termde.Sdk.Events;
using Termde.Sdk.Keymaps;

namespace Termde.Core.Keymaps;

/**
* <summary>
* Keeps the <see cref="KeymapLayer.Preset"/> layer to the preset chosen. The host applies it
* once its commands are registered; afterwards it follows <see cref="ConfigurationChanged"/>
* and <see cref="ExtensionsChanged"/>, which are published on the editor's loop, or at
* startup before the loop runs, where the keymap is also changed.
* </summary>
*/
public sealed partial class PresetLayer : IDisposable
{
    /** <summary>The features' preset bindings.</summary> */
    private readonly IPresetKeyBindingContributor[] _contributors;

    /** <summary>The keymap whose preset layer this fills.</summary> */
    private readonly IKeymap _keymap;

    /** <summary>Holds the preset chosen.</summary> */
    private readonly ISettings _settings;

    /** <summary>Records the preset applied.</summary> */
    private readonly ILogger<PresetLayer> _logger;

    /** <summary>The subscription to configuration changes.</summary> */
    private readonly IDisposable _subscription;

    /** <summary>The subscription to extensions turned on and off.</summary> */
    private readonly IDisposable _extensionsSubscription;

    /**
    * <summary>
    * Creates the layer's keeper, which follows changes of the setting, and extensions turned
    * on and off, from now on.
    * </summary>
    * <param name="contributors">The features' preset bindings.</param>
    * <param name="keymap">The keymap.</param>
    * <param name="settings">Holds the preset chosen.</param>
    * <param name="events">Where configuration changes, and extensions turned on and off, are published.</param>
    * <param name="logger">Records the preset applied.</param>
    */
    public PresetLayer(IEnumerable<IPresetKeyBindingContributor> contributors, IKeymap keymap, ISettings settings, IEventBus events, ILogger<PresetLayer> logger)
    {
        ArgumentNullException.ThrowIfNull(contributors);
        ArgumentNullException.ThrowIfNull(events);
        _contributors = [.. contributors];
        _keymap = keymap;
        _settings = settings;
        _logger = logger;
        _subscription = events.Subscribe<ConfigurationChanged>(changed =>
        {
            if (changed.Keys.Contains(KeymapSettings.Preset.Key))
            {
                Apply();
            }
        });

        // An extension's preset bindings come and go with it
        _extensionsSubscription = events.Subscribe<ExtensionsChanged>(_ => Fill(_settings.GetValue(KeymapSettings.Preset)));
    }

    /** <summary>The preset in the layer; null until <see cref="Apply"/> first runs.</summary> */
    public string? Preset { get; private set; }

    /**
    * <summary>
    * Fills the preset layer with the bindings of the preset chosen, unless they are in it
    * already.
    * </summary>
    */
    public void Apply()
    {
        string preset = _settings.GetValue(KeymapSettings.Preset);
        if (preset != Preset)
        {
            Fill(preset);
        }
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _subscription.Dispose();
        _extensionsSubscription.Dispose();
    }

    /**
    * <summary>
    * Fills the preset layer with a preset's bindings.
    * </summary>
    * <param name="preset">The preset.</param>
    */
    private void Fill(string preset)
    {
        KeyBindingDefinition[] bindings = [.. _contributors.SelectMany(contributor => contributor.GetKeyBindings(preset))];
        _keymap.SetLayer(KeymapLayer.Preset, bindings);
        Preset = preset;
        LogApplied(preset, bindings.Length);
    }

    /**
    * <summary>Logs the preset applied.</summary>
    * <param name="preset">The preset.</param>
    * <param name="count">The number of its bindings.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "Set the {Preset} key binding preset: {Count} bindings")]
    private partial void LogApplied(string preset, int count);
}

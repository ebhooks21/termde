/**
* DefaultLayer.cs
* Author: Eric Hooks, 2026
* Purpose: Fills the keymap's default layer with every feature's default bindings, and fills
* it again when extensions are turned on or off, so theirs come and go with them.
*/

using Microsoft.Extensions.Logging;
using Termde.Core.Extensions;
using Termde.Sdk.Events;
using Termde.Sdk.Keymaps;

namespace Termde.Core.Keymaps;

/**
* <summary>
* Keeps the <see cref="KeymapLayer.Default"/> layer to the features' default bindings. The
* host applies it once its commands are registered; afterwards it follows
* <see cref="ExtensionsChanged"/>, published on the editor's loop, or at startup before the
* loop runs, where the keymap is also changed.
* </summary>
*/
public sealed partial class DefaultLayer : IDisposable
{
    /** <summary>The features' default bindings, the extensions' among them.</summary> */
    private readonly IKeyBindingContributor[] _contributors;

    /** <summary>The keymap whose default layer this fills.</summary> */
    private readonly IKeymap _keymap;

    /** <summary>Records the bindings applied.</summary> */
    private readonly ILogger<DefaultLayer> _logger;

    /** <summary>The subscription to extensions turned on and off.</summary> */
    private readonly IDisposable _subscription;

    /**
    * <summary>
    * Creates the layer's keeper, which follows extensions turned on and off from now on.
    * </summary>
    * <param name="contributors">The features' default bindings.</param>
    * <param name="keymap">The keymap.</param>
    * <param name="events">Where extensions turned on and off are published.</param>
    * <param name="logger">Records the bindings applied.</param>
    */
    public DefaultLayer(IEnumerable<IKeyBindingContributor> contributors, IKeymap keymap, IEventBus events, ILogger<DefaultLayer> logger)
    {
        ArgumentNullException.ThrowIfNull(contributors);
        ArgumentNullException.ThrowIfNull(events);
        _contributors = [.. contributors];
        _keymap = keymap;
        _logger = logger;
        _subscription = events.Subscribe<ExtensionsChanged>(_ => Apply());
    }

    /**
    * <summary>
    * Fills the default layer with every contributor's bindings.
    * </summary>
    */
    public void Apply()
    {
        KeyBindingDefinition[] bindings = [.. _contributors.SelectMany(contributor => contributor.GetKeyBindings())];
        _keymap.SetLayer(KeymapLayer.Default, bindings);
        LogApplied(bindings.Length);
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _subscription.Dispose();
    }

    /**
    * <summary>Logs the bindings applied.</summary>
    * <param name="count">Their number.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "Set {Count} default key bindings")]
    private partial void LogApplied(int count);
}

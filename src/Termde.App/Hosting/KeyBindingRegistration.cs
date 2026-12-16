/**
* KeyBindingRegistration.cs
* Author: Eric Hooks, 2026
* Purpose: Puts the default key bindings of every built-in feature and extension on in the
* keymap's default layer when the host starts, after the commands are registered, fills the
* preset layer with the bindings of the preset chosen, and logs any problem found in them.
*/

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Termde.Core.Keymaps;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Notifications;

namespace Termde.App.Hosting;

/**
* <summary>
* Has the <see cref="DefaultLayer"/> collect the bindings of every
* <see cref="IKeyBindingContributor"/> service into the <see cref="KeymapLayer.Default"/>
* layer when the host starts, then the <see cref="PresetLayer"/> fill the
* <see cref="KeymapLayer.Preset"/> layer. Registered after <see cref="CommandRegistration"/>
* and <see cref="ExtensionLoading"/>, so the bindings are checked against the commands, and
* before the configuration loads, whose preset, when it is not the default, fills the preset
* layer again, as an extension turned off fills both again.
* </summary>
*/
internal sealed partial class KeyBindingRegistration : IHostedService
{
    /** <summary>Fills the default layer.</summary> */
    private readonly DefaultLayer _defaults;

    /** <summary>Where the bindings go.</summary> */
    private readonly IKeymap _keymap;

    /** <summary>Fills the preset layer.</summary> */
    private readonly PresetLayer _preset;

    /** <summary>Records the bindings and their problems.</summary> */
    private readonly ILogger<KeyBindingRegistration> _logger;

    /**
    * <summary>
    * Creates the service.
    * </summary>
    * <param name="defaults">Fills the default layer.</param>
    * <param name="keymap">Where the bindings go.</param>
    * <param name="preset">Fills the preset layer.</param>
    * <param name="logger">The log.</param>
    */
    public KeyBindingRegistration(DefaultLayer defaults, IKeymap keymap, PresetLayer preset, ILogger<KeyBindingRegistration> logger)
    {
        _defaults = defaults;
        _keymap = keymap;
        _preset = preset;
        _logger = logger;
    }

    /**
    * <summary>
    * Sets the default layer and logs the problems found in the keymap. A problem in a
    * default binding is a bug in termde, but not one worth refusing to start for: the
    * binding is skipped and the log says why.
    * </summary>
    * <param name="cancellationToken">Not used: setting the layer is immediate.</param>
    * <returns>A completed task.</returns>
    */
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _defaults.Apply();
        _preset.Apply();

        foreach (KeymapDiagnostic diagnostic in _keymap.GetDiagnostics())
        {
            LogLevel level = diagnostic.Severity == NotificationSeverity.Information ? LogLevel.Debug : LogLevel.Warning;
            if (_logger.IsEnabled(level))
            {
                string problem = diagnostic.ToString();
                LogProblem(level, problem);
            }
        }

        return Task.CompletedTask;
    }

    /**
    * <summary>
    * Does nothing: the bindings stay until termde exits.
    * </summary>
    * <param name="cancellationToken">Not used.</param>
    * <returns>A completed task.</returns>
    */
    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    /**
    * <summary>Logs a problem with a key binding.</summary>
    * <param name="level">Warning for errors and warnings, debug for notes.</param>
    * <param name="problem">The problem.</param>
    */
    [LoggerMessage(Message = "Key binding problem: {Problem}")]
    private partial void LogProblem(LogLevel level, string problem);
}

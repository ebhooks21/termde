/**
* ExtensionHost.cs
* Author: Eric Hooks, 2026
* Purpose: Runs the extensions: a setting for each to turn it off, its commands registered
* while it is on and taken away while it is off, at once as the setting changes, and its key
* bindings, menu items, and settings handed on to the keymap's layers, the menus, and the
* configuration as termde's built-in features hand on theirs.
*/

using Microsoft.Extensions.Logging;
using Termde.Sdk.Commands;
using Termde.Sdk.Configuration;
using Termde.Sdk.Events;
using Termde.Sdk.Extensions;
using Termde.Sdk.Keymaps;
using Termde.Sdk.LanguageServers;
using Termde.Sdk.Views;

namespace Termde.Core.Extensions;

/**
* <summary>
* Published on the event bus when extensions are turned on or off, after their commands are
* registered or taken away, so the keymap's layers are filled again from the extensions on.
* </summary>
* <param name="Enabled">The ids of the extensions on now, in the order they were registered.</param>
*/
public sealed record ExtensionsChanged(IReadOnlyList<string> Enabled);

/**
* <summary>
* Turns the <see cref="IExtension"/> services on and off by their settings,
* <c>extensions.&lt;id&gt;.enabled</c>. It is the contributor of what they bring: their settings
* and those settings, their default and preset key bindings while they are on (registered
* after the built-in features' contributors, so an extension's binding wins over a built-in
* one for the same keys in the same layer), their language servers while they are on, and
* their menu items, which show while their commands are registered. <see cref="Start"/> registers the commands of the extensions on;
* afterwards it follows <see cref="ConfigurationChanged"/>, published on the editor's loop or
* at startup before the loop runs.
* </summary>
*/
public sealed partial class ExtensionHost : ISettingContributor, IKeyBindingContributor, IPresetKeyBindingContributor, IMenuContributor, ILanguageServerContributor, IDisposable
{
    /** <summary>The extensions, in the order they were registered.</summary> */
    private readonly IExtension[] _extensions;

    /** <summary>Each extension's setting that turns it on, by its id.</summary> */
    private readonly Dictionary<string, Setting<bool>> _enabledSettings = new(StringComparer.Ordinal);

    /** <summary>The registrations of the commands of each extension on, by its id.</summary> */
    private readonly Dictionary<string, List<IDisposable>> _registrations = new(StringComparer.Ordinal);

    /** <summary>Where the extensions' commands are registered.</summary> */
    private readonly ICommandRegistry _commands;

    /** <summary>Holds the settings that turn the extensions on.</summary> */
    private readonly ISettings _settings;

    /** <summary>Where changes are published.</summary> */
    private readonly IEventBus _events;

    /** <summary>Records extensions turned on and off, and failures.</summary> */
    private readonly ILogger<ExtensionHost> _logger;

    /** <summary>The subscription to configuration changes.</summary> */
    private readonly IDisposable _subscription;

    /** <summary>Whether <see cref="Start"/> has run, before which no extension is on.</summary> */
    private bool _started;

    /**
    * <summary>
    * Creates the host, with a setting for each extension.
    * </summary>
    * <param name="extensions">The extensions.</param>
    * <param name="commands">Where their commands are registered.</param>
    * <param name="settings">Holds the settings that turn them on.</param>
    * <param name="events">Where configuration changes are published, and extensions turned on and off.</param>
    * <param name="logger">Records extensions turned on and off, and failures.</param>
    * <exception cref="ArgumentException">Two extensions have the same id, or an id cannot name a setting.</exception>
    */
    public ExtensionHost(IEnumerable<IExtension> extensions, ICommandRegistry commands, ISettings settings, IEventBus events, ILogger<ExtensionHost> logger)
    {
        ArgumentNullException.ThrowIfNull(extensions);
        ArgumentNullException.ThrowIfNull(events);
        _extensions = [.. extensions];
        _commands = commands;
        _settings = settings;
        _events = events;
        _logger = logger;
        foreach (IExtension extension in _extensions)
        {
            if (_enabledSettings.ContainsKey(extension.Id))
            {
                throw new ArgumentException($"Two extensions have the id '{extension.Id}'.", nameof(extensions));
            }

            _enabledSettings.Add(extension.Id, EnabledSetting(extension));
        }

        _subscription = events.Subscribe<ConfigurationChanged>(changed =>
        {
            if (_started && changed.Keys.Any(key => _enabledSettings.Values.Any(setting => setting.Key == key)))
            {
                Update(announce: true);
            }
        });
    }

    /** <summary>The extensions, in the order they were registered.</summary> */
    public IReadOnlyList<IExtension> Extensions => _extensions;

    /**
    * <summary>
    * Makes the setting that turns an extension on: <c>extensions.&lt;id&gt;.enabled</c>, true by
    * default.
    * </summary>
    * <param name="extension">The extension.</param>
    * <returns>The setting.</returns>
    * <exception cref="ArgumentException">The extension's id cannot name a setting.</exception>
    */
    public static Setting<bool> EnabledSetting(IExtension extension)
    {
        ArgumentNullException.ThrowIfNull(extension);
        return new Setting<bool>(
            $"extensions.{extension.Id}.enabled",
            true,
            $"Whether the {extension.Name} extension is on: {extension.Description} Turned off, its commands and key bindings are taken away.");
    }

    /**
    * <summary>
    * Whether an extension is on: its commands are registered and its key bindings handed on.
    * </summary>
    * <param name="id">The extension's id.</param>
    * <returns>True while it is on.</returns>
    */
    public bool IsEnabled(string id)
    {
        return _registrations.ContainsKey(id);
    }

    /**
    * <summary>
    * Turns on the extensions whose settings say so, registering their commands, and follows
    * the settings from now on. The host calls it once the built-in commands are registered,
    * and before the key bindings are put in the keymap, so this first time
    * <see cref="ExtensionsChanged"/> is not published.
    * </summary>
    */
    public void Start()
    {
        _started = true;
        Update(announce: false);
    }

    /** <inheritdoc/> */
    public IEnumerable<SettingDefinition> GetSettings()
    {
        foreach (IExtension extension in _extensions)
        {
            yield return _enabledSettings[extension.Id];
            if (extension is ISettingContributor contributor)
            {
                foreach (SettingDefinition setting in contributor.GetSettings())
                {
                    yield return setting;
                }
            }
        }
    }

    /** <inheritdoc/> */
    public IEnumerable<KeyBindingDefinition> GetKeyBindings()
    {
        return Enabled().OfType<IKeyBindingContributor>().SelectMany(contributor => contributor.GetKeyBindings());
    }

    /** <inheritdoc/> */
    public IEnumerable<KeyBindingDefinition> GetKeyBindings(string preset)
    {
        return Enabled().OfType<IPresetKeyBindingContributor>().SelectMany(contributor => contributor.GetKeyBindings(preset));
    }

    /** <inheritdoc/> */
    public IEnumerable<MenuItemDefinition> GetMenuItems()
    {
        // Every extension's: the menus show an item only while its command is registered
        return _extensions.OfType<IMenuContributor>().SelectMany(contributor => contributor.GetMenuItems());
    }

    /** <inheritdoc/> */
    public IEnumerable<LanguageServerDefinition> GetLanguageServers()
    {
        return Enabled().OfType<ILanguageServerContributor>().SelectMany(contributor => contributor.GetLanguageServers());
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _subscription.Dispose();
    }

    /**
    * <summary>
    * The extensions on, in the order they were registered.
    * </summary>
    * <returns>The extensions.</returns>
    */
    private IEnumerable<IExtension> Enabled()
    {
        return _extensions.Where(extension => _registrations.ContainsKey(extension.Id));
    }

    /**
    * <summary>
    * Turns each extension on or off as its setting says, and publishes
    * <see cref="ExtensionsChanged"/> when any was, if asked to.
    * </summary>
    * <param name="announce">Whether to publish <see cref="ExtensionsChanged"/> when any extension was turned on or off.</param>
    */
    private void Update(bool announce)
    {
        bool changed = false;
        foreach (IExtension extension in _extensions)
        {
            bool wanted = _settings.GetValue(_enabledSettings[extension.Id]);
            if (wanted && !IsEnabled(extension.Id))
            {
                changed |= TurnOn(extension);
            }
            else if (!wanted && _registrations.Remove(extension.Id, out List<IDisposable>? registrations))
            {
                foreach (IDisposable registration in registrations)
                {
                    registration.Dispose();
                }

                LogTurnedOff(extension.Id);
                changed = true;
            }
        }

        if (changed && announce)
        {
            _events.Publish(new ExtensionsChanged([.. Enabled().Select(extension => extension.Id)]));
        }
    }

    /**
    * <summary>
    * Turns an extension on by registering its commands; when one cannot be registered, as
    * when another has its id, those registered are taken away again and it stays off.
    * </summary>
    * <param name="extension">The extension.</param>
    * <returns>True when it is on.</returns>
    */
    private bool TurnOn(IExtension extension)
    {
        List<IDisposable> registrations = [];
        try
        {
            if (extension is ICommandContributor contributor)
            {
                foreach (CommandDefinition command in contributor.GetCommands())
                {
                    registrations.Add(_commands.Register(command));
                }
            }
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            foreach (IDisposable registration in registrations)
            {
                registration.Dispose();
            }

            LogFailed(exception, extension.Id);
            return false;
        }

        _registrations.Add(extension.Id, registrations);
        LogTurnedOn(extension.Id, registrations.Count);
        return true;
    }

    /**
    * <summary>Logs an extension turned on.</summary>
    * <param name="id">Its id.</param>
    * <param name="count">The number of its commands.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "Turned on the extension {Id}: {Count} commands")]
    private partial void LogTurnedOn(string id, int count);

    /**
    * <summary>Logs an extension turned off.</summary>
    * <param name="id">Its id.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "Turned off the extension {Id}")]
    private partial void LogTurnedOff(string id);

    /**
    * <summary>Logs an extension that could not be turned on.</summary>
    * <param name="exception">Why.</param>
    * <param name="id">Its id.</param>
    */
    [LoggerMessage(Level = LogLevel.Error, Message = "Could not turn on the extension {Id}; it stays off")]
    private partial void LogFailed(Exception exception, string id);
}

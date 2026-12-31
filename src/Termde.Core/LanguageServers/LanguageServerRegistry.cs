/**
* LanguageServerRegistry.cs
* Author: Eric Hooks, 2026
* Purpose: The language servers termde knows, in layers like the keymap: those contributed by
* features and extensions, then the user's configuration, then the workspace's.
*/

using System.Text.Json.Nodes;
using Termde.Core.Extensions;
using Termde.Sdk.Configuration;
using Termde.Sdk.Events;
using Termde.Sdk.LanguageServers;

namespace Termde.Core.LanguageServers;

/**
* <summary>
* A language server termde knows.
* </summary>
* <param name="Definition">Its definition, with what the configuration changes.</param>
* <param name="IsEnabled">Whether it may run: false when the configuration turns it off.</param>
*/
public sealed record LanguageServerEntry(LanguageServerDefinition Definition, bool IsEnabled);

/**
* <summary>
* The language servers termde knows. Used on the editor's loop, or at startup before it runs.
* </summary>
*/
public sealed class LanguageServerRegistry : IDisposable
{
    /** <summary>The layers the configuration sets, the lowest first.</summary> */
    private static readonly ConfigurationLayer[] Layers = [ConfigurationLayer.User, ConfigurationLayer.Workspace];

    /** <summary>Finds who contributes servers.</summary> */
    private readonly Func<IEnumerable<ILanguageServerContributor>> _contributors;

    /** <summary>The configuration's tables, by layer.</summary> */
    private readonly Dictionary<ConfigurationLayer, IReadOnlyList<LanguageServerConfiguration>> _layers = [];

    /** <summary>The subscription to extensions turned on and off.</summary> */
    private readonly IDisposable _subscription;

    /** <summary>The servers, by name; null until they are asked for after a change.</summary> */
    private IReadOnlyList<LanguageServerEntry>? _servers;

    /**
    * <summary>
    * Creates the registry.
    * </summary>
    * <param name="contributors">Finds who contributes servers, asked when the servers are first needed: extensions, which contribute, may need the configuration, which needs this. Of two servers with the same id, the later one's counts.</param>
    * <param name="events">Where extensions turned on and off are published.</param>
    */
    public LanguageServerRegistry(Func<IEnumerable<ILanguageServerContributor>> contributors, IEventBus events)
    {
        ArgumentNullException.ThrowIfNull(contributors);
        ArgumentNullException.ThrowIfNull(events);
        _contributors = contributors;
        _subscription = events.Subscribe<ExtensionsChanged>(_ => Refresh());
    }

    /** <summary>Raised after the servers may have changed.</summary> */
    public event EventHandler? Changed;

    /** <summary>The servers, by name, those turned off included.</summary> */
    public IReadOnlyList<LanguageServerEntry> Servers => _servers ??= Resolve();

    /**
    * <summary>
    * Sets what a configuration file says of the servers, replacing what it said before.
    * </summary>
    * <param name="layer">The user's or the workspace's layer.</param>
    * <param name="servers">The file's tables.</param>
    * <returns>True when they differ from those the layer had.</returns>
    */
    public bool SetLayer(ConfigurationLayer layer, IReadOnlyList<LanguageServerConfiguration> servers)
    {
        ArgumentNullException.ThrowIfNull(servers);
        if (!Layers.Contains(layer))
        {
            throw new ArgumentException("Only the user and workspace layers have language servers.", nameof(layer));
        }

        IReadOnlyList<LanguageServerConfiguration> before = _layers.GetValueOrDefault(layer) ?? [];
        bool same = before.Count == servers.Count && before.Zip(servers).All(pair => pair.First.Matches(pair.Second));

        // Kept even when they are the same, for the lines they are on now
        _layers[layer] = [.. servers];
        if (!same)
        {
            Refresh();
        }

        return !same;
    }

    /**
    * <summary>
    * Finds the tables of a layer that change a server termde does not know, and do not say
    * enough to add one.
    * </summary>
    * <param name="layer">The layer.</param>
    * <returns>The tables.</returns>
    */
    public IReadOnlyList<LanguageServerConfiguration> GetIncomplete(ConfigurationLayer layer)
    {
        return [.. (_layers.GetValueOrDefault(layer) ?? []).Where(table => !Servers.Any(server => server.Definition.Id == table.Id))];
    }

    /**
    * <summary>
    * Whether a running server must be started again for a changed definition. New settings
    * alone are told to it while it runs.
    * </summary>
    * <param name="running">The definition it runs with.</param>
    * <param name="changed">The definition now.</param>
    * <returns>True when it must.</returns>
    */
    public static bool NeedsRestart(LanguageServerDefinition running, LanguageServerDefinition changed)
    {
        ArgumentNullException.ThrowIfNull(running);
        ArgumentNullException.ThrowIfNull(changed);
        return running.Command != changed.Command
            || !running.Arguments.SequenceEqual(changed.Arguments, StringComparer.Ordinal)
            || !LanguageServerConfiguration.SameVariables(running.Environment, changed.Environment)
            || !running.Handlers.Keys.Order(StringComparer.Ordinal).SequenceEqual(changed.Handlers.Keys.Order(StringComparer.Ordinal), StringComparer.Ordinal)
            || !JsonNode.DeepEquals(running.InitializationOptions, changed.InitializationOptions);
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _subscription.Dispose();
    }

    /** <summary>Forgets the servers found, and tells that they may have changed.</summary> */
    private void Refresh()
    {
        _servers = null;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /**
    * <summary>
    * Puts the layers together.
    * </summary>
    * <returns>The servers, by name.</returns>
    */
    private LanguageServerEntry[] Resolve()
    {
        Dictionary<string, LanguageServerEntry> servers = new(StringComparer.Ordinal);
        foreach (LanguageServerDefinition definition in _contributors().SelectMany(contributor => contributor.GetLanguageServers()))
        {
            servers[definition.Id] = new LanguageServerEntry(definition, true);
        }

        foreach (LanguageServerConfiguration table in Layers.SelectMany(layer => _layers.GetValueOrDefault(layer) ?? []))
        {
            LanguageServerEntry? below = servers.GetValueOrDefault(table.Id);
            if (table.ApplyTo(below?.Definition) is { } definition)
            {
                servers[table.Id] = new LanguageServerEntry(definition, table.IsEnabled ?? below?.IsEnabled ?? true);
            }
        }

        return [.. servers.Values.OrderBy(server => server.Definition.Name, StringComparer.OrdinalIgnoreCase).ThenBy(server => server.Definition.Id, StringComparer.Ordinal)];
    }
}

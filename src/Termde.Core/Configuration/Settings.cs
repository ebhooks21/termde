/**
* Settings.cs
* Author: Eric Hooks, 2026
* Purpose: Holds the registered settings and the values each configuration layer sets, for
* every file and for file types, and gives every setting's value in effect: the workspace's,
* else the user's, else the default, with the values for a file type over those; and each
* layer's own value, for a settings editor.
*/

using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using Termde.Sdk.Configuration;
using Termde.Sdk.FileTypes;

namespace Termde.Core.Configuration;

/**
* <summary>
* The settings. Thread-safe: readers see an immutable snapshot of the layers, replaced
* whenever a layer changes.
* </summary>
*/
public sealed class Settings : ISettings
{
    /** <summary>Serializes registrations and layer changes.</summary> */
    private readonly Lock _gate = new();

    /** <summary>The registered settings by key, guarded by the gate.</summary> */
    private readonly Dictionary<string, SettingDefinition> _definitions = new(StringComparer.Ordinal);

    /** <summary>The registered settings, sorted, rebuilt on registration.</summary> */
    private volatile SettingDefinition[] _sorted = [];

    /** <summary>The values of the user and workspace layers.</summary> */
    private volatile Layers _layers = new(FrozenDictionary<string, object>.Empty, FrozenDictionary<string, object>.Empty, NoFileTypes, NoFileTypes);

    /** <summary>A layer without values for file types.</summary> */
    private static FrozenDictionary<string, FrozenDictionary<string, object>> NoFileTypes => FrozenDictionary<string, FrozenDictionary<string, object>>.Empty;

    /** <inheritdoc/> */
    public IReadOnlyList<SettingDefinition> Definitions => _sorted;

    /**
    * <summary>
    * Registers a setting, so configuration files can set it.
    * </summary>
    * <param name="setting">The setting.</param>
    * <returns>Removes the setting when disposed.</returns>
    * <exception cref="InvalidOperationException">A setting with the same key is registered.</exception>
    */
    public IDisposable Register(SettingDefinition setting)
    {
        ArgumentNullException.ThrowIfNull(setting);
        lock (_gate)
        {
            if (!_definitions.TryAdd(setting.Key, setting))
            {
                throw new InvalidOperationException($"A setting with the key '{setting.Key}' is already registered.");
            }

            _sorted = [.. _definitions.Values.OrderBy(definition => definition.Key, StringComparer.Ordinal)];
        }

        return new Registration(this, setting);
    }

    /** <inheritdoc/> */
    public T GetValue<T>(Setting<T> setting)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(setting);
        Layers layers = _layers;
        if (layers.Workspace.TryGetValue(setting.Key, out object? workspace) && workspace is T fromWorkspace)
        {
            return fromWorkspace;
        }

        return layers.User.TryGetValue(setting.Key, out object? user) && user is T fromUser ? fromUser : setting.Default;
    }

    /** <inheritdoc/> */
    public ConfigurationLayer GetLayer(SettingDefinition setting)
    {
        ArgumentNullException.ThrowIfNull(setting);
        Layers layers = _layers;
        if (layers.Workspace.ContainsKey(setting.Key))
        {
            return ConfigurationLayer.Workspace;
        }

        return layers.User.ContainsKey(setting.Key) ? ConfigurationLayer.User : ConfigurationLayer.Default;
    }

    /**
    * <summary>
    * Gets the value one layer gives a setting: its default, or the value the user's or the
    * workspace's file sets, as last applied, whether or not a higher layer hides it, so a
    * settings editor can show each file's value.
    * </summary>
    * <param name="setting">The setting.</param>
    * <param name="layer">The layer.</param>
    * <param name="value">The value, converted to the setting's type; null when the layer does not set it.</param>
    * <returns>True when the layer sets it; always for the default layer.</returns>
    */
    public bool TryGetLayerValue(SettingDefinition setting, ConfigurationLayer layer, [NotNullWhen(true)] out object? value)
    {
        ArgumentNullException.ThrowIfNull(setting);
        Layers layers = _layers;
        value = layer switch
        {
            ConfigurationLayer.Default => setting.DefaultValue,
            ConfigurationLayer.User => layers.User.GetValueOrDefault(setting.Key),
            _ => layers.Workspace.GetValueOrDefault(setting.Key),
        };
        return value is not null;
    }

    /** <inheritdoc/> */
    public bool TryGetDefinition(string key, [NotNullWhen(true)] out SettingDefinition? setting)
    {
        lock (_gate)
        {
            return _definitions.TryGetValue(key, out setting);
        }
    }

    /**
    * <summary>
    * Replaces the values a configuration layer sets. The values must already be converted to
    * their settings' types (<see cref="SettingDefinition.TryConvert"/>).
    * </summary>
    * <param name="layer">The user or workspace layer.</param>
    * <param name="values">The values by setting key.</param>
    * <returns>The keys whose value in effect changed, sorted.</returns>
    * <exception cref="ArgumentException">The layer is the default layer, which the definitions set.</exception>
    */
    public IReadOnlyList<string> SetLayer(ConfigurationLayer layer, IReadOnlyDictionary<string, object> values)
    {
        return SetLayer(layer, values, new Dictionary<string, IReadOnlyDictionary<string, object>>());
    }

    /**
    * <summary>
    * Replaces the values a configuration layer sets, for every file and for file types. The
    * values must already be converted to their settings' types
    * (<see cref="SettingDefinition.TryConvert"/>).
    * </summary>
    * <param name="layer">The user or workspace layer.</param>
    * <param name="values">The values for every file, by setting key.</param>
    * <param name="fileTypeValues">The values for each file type, by its id, then by setting key.</param>
    * <returns>
    * The keys whose value in effect changed, sorted: for every file, or for a file type,
    * since files of the type follow both.
    * </returns>
    * <exception cref="ArgumentException">The layer is the default layer, which the definitions set.</exception>
    */
    public IReadOnlyList<string> SetLayer(ConfigurationLayer layer, IReadOnlyDictionary<string, object> values, IReadOnlyDictionary<string, IReadOnlyDictionary<string, object>> fileTypeValues)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(fileTypeValues);
        if (layer is not (ConfigurationLayer.User or ConfigurationLayer.Workspace))
        {
            throw new ArgumentException("Only the user and workspace layers can be set.", nameof(layer));
        }

        FrozenDictionary<string, object> frozen = values.ToFrozenDictionary(StringComparer.Ordinal);
        FrozenDictionary<string, FrozenDictionary<string, object>> frozenTypes = fileTypeValues
            .Where(type => type.Value.Count > 0)
            .ToFrozenDictionary(type => type.Key, type => type.Value.ToFrozenDictionary(StringComparer.Ordinal), StringComparer.Ordinal);
        lock (_gate)
        {
            Layers before = _layers;
            Layers after = layer == ConfigurationLayer.User
                ? before with { User = frozen, UserTypes = frozenTypes }
                : before with { Workspace = frozen, WorkspaceTypes = frozenTypes };
            _layers = after;

            FrozenDictionary<string, object> replaced = layer == ConfigurationLayer.User ? before.User : before.Workspace;
            FrozenDictionary<string, FrozenDictionary<string, object>> replacedTypes = layer == ConfigurationLayer.User ? before.UserTypes : before.WorkspaceTypes;
            IEnumerable<string> changed = replaced.Keys.Union(frozen.Keys).Where(key => !Equals(before.Find(key), after.Find(key)));
            IEnumerable<string> changedForTypes = Pairs(replacedTypes).Union(Pairs(frozenTypes))
                .Where(pair => !Equals(before.Find(pair.FileType, pair.Key), after.Find(pair.FileType, pair.Key)))
                .Select(pair => pair.Key);
            return [.. changed.Union(changedForTypes).Order(StringComparer.Ordinal)];
        }
    }

    /** <inheritdoc/> */
    public T GetValue<T>(Setting<T> setting, FileTypeDefinition? fileType)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(setting);
        if (fileType is not null && setting.PerFileType)
        {
            if (_layers.Find(fileType.Id, setting.Key) is T configured)
            {
                return configured;
            }

            // The type's own values are a feature's, checked as a file's would be
            if (fileType.Settings.TryGetValue(setting.Key, out object? own) && own is T fromType && setting.TryConvert(fromType, out _, out _))
            {
                return fromType;
            }
        }

        return GetValue(setting);
    }

    /**
    * <summary>
    * Lists the file types and keys a layer sets values for.
    * </summary>
    * <param name="fileTypes">The layer's values for file types.</param>
    * <returns>Each file type's id with each key it sets.</returns>
    */
    private static IEnumerable<(string FileType, string Key)> Pairs(FrozenDictionary<string, FrozenDictionary<string, object>> fileTypes)
    {
        return fileTypes.SelectMany(type => type.Value.Keys.Select(key => (type.Key, key)));
    }

    /**
    * <summary>
    * Removes a registered setting, if it is still the one registered under its key.
    * </summary>
    * <param name="setting">The setting.</param>
    */
    private void Unregister(SettingDefinition setting)
    {
        lock (_gate)
        {
            if (_definitions.TryGetValue(setting.Key, out SettingDefinition? registered) && ReferenceEquals(registered, setting))
            {
                _definitions.Remove(setting.Key);
                _sorted = [.. _definitions.Values.OrderBy(definition => definition.Key, StringComparer.Ordinal)];
            }
        }
    }

    /**
    * <summary>
    * The values set by the user and workspace layers.
    * </summary>
    * <param name="User">The user layer's values.</param>
    * <param name="Workspace">The workspace layer's values.</param>
    * <param name="UserTypes">The user layer's values for file types, by the type's id.</param>
    * <param name="WorkspaceTypes">The workspace layer's values for file types, by the type's id.</param>
    */
    private sealed record Layers(
        FrozenDictionary<string, object> User,
        FrozenDictionary<string, object> Workspace,
        FrozenDictionary<string, FrozenDictionary<string, object>> UserTypes,
        FrozenDictionary<string, FrozenDictionary<string, object>> WorkspaceTypes)
    {
        /**
        * <summary>
        * The value a key has for a file type in the highest layer that sets it for the type.
        * </summary>
        * <param name="fileType">The file type's id.</param>
        * <param name="key">The key.</param>
        * <returns>The value, or null when neither layer sets it for the type.</returns>
        */
        public object? Find(string fileType, string key)
        {
            return WorkspaceTypes.GetValueOrDefault(fileType)?.GetValueOrDefault(key) ?? UserTypes.GetValueOrDefault(fileType)?.GetValueOrDefault(key);
        }

        /**
        * <summary>
        * The value a key has in the highest layer that sets it.
        * </summary>
        * <param name="key">The key.</param>
        * <returns>The value, or null when neither layer sets it.</returns>
        */
        public object? Find(string key)
        {
            return Workspace.TryGetValue(key, out object? workspace) ? workspace : User.GetValueOrDefault(key);
        }
    }

    /**
    * <summary>
    * Removes a setting when disposed.
    * </summary>
    * <param name="owner">The settings.</param>
    * <param name="setting">The setting.</param>
    */
    private sealed class Registration(Settings owner, SettingDefinition setting) : IDisposable
    {
        /** <summary>Set once disposed.</summary> */
        private int _disposed;

        /** <inheritdoc/> */
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                owner.Unregister(setting);
            }
        }
    }
}

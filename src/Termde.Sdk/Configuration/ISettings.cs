/**
* ISettings.cs
* Author: Eric Hooks, 2026
* Purpose: Declares the settings: their values in effect after the configuration layers, for
* every file or for files of a type, where each value comes from, the features' setting
* definitions, and the event announcing changed values.
*/

using System.Diagnostics.CodeAnalysis;
using Termde.Sdk.FileTypes;

namespace Termde.Sdk.Configuration;

/**
* <summary>
* Where a setting's value comes from, from lowest to highest priority.
* </summary>
*/
public enum ConfigurationLayer
{
    /** <summary>The setting's default value.</summary> */
    Default,

    /** <summary>The user's configuration file (on Linux, ~/.config/termde/config.toml, or the file given with --config).</summary> */
    User,

    /** <summary>The workspace's configuration file, .termde/settings.toml in the workspace.</summary> */
    Workspace,
}

/**
* <summary>
* Provides a built-in feature's settings, so the configuration files can set them and are
* checked against them.
* </summary>
*/
public interface ISettingContributor
{
    /**
    * <summary>
    * Returns the feature's settings.
    * </summary>
    * <returns>The settings.</returns>
    */
    IEnumerable<SettingDefinition> GetSettings();
}

/**
* <summary>
* The settings in effect: for each setting, the workspace's value, else the user's, else the
* default. Safe to use from any thread; values change only on the editor's loop thread,
* followed by <see cref="ConfigurationChanged"/>.
* </summary>
*/
public interface ISettings
{
    /**
    * <summary>
    * The registered settings, sorted by key.
    * </summary>
    */
    IReadOnlyList<SettingDefinition> Definitions { get; }

    /**
    * <summary>
    * Gets a setting's value in effect. A setting does not need to be registered to be read;
    * its default applies until a configuration file sets it.
    * </summary>
    * <typeparam name="T">The setting's type.</typeparam>
    * <param name="setting">The setting.</param>
    * <returns>The value.</returns>
    */
    T GetValue<T>(Setting<T> setting)
        where T : notnull;

    /**
    * <summary>
    * Gets a setting's value in effect for files of a type. For a setting that can differ by
    * file type, the workspace's value for the type wins, then the user's, then the type's
    * own; then, as for every file, the workspace's value, the user's, and the default.
    * </summary>
    * <typeparam name="T">The setting's type.</typeparam>
    * <param name="setting">The setting.</param>
    * <param name="fileType">The file type; null for the value for every file.</param>
    * <returns>The value.</returns>
    */
    T GetValue<T>(Setting<T> setting, FileTypeDefinition? fileType)
        where T : notnull;

    /**
    * <summary>
    * Tells which layer a setting's value in effect comes from.
    * </summary>
    * <param name="setting">The setting.</param>
    * <returns>The layer.</returns>
    */
    ConfigurationLayer GetLayer(SettingDefinition setting);

    /**
    * <summary>
    * Finds a registered setting by its key.
    * </summary>
    * <param name="key">The key, such as "keys.sequence-timeout".</param>
    * <param name="setting">The setting, when registered.</param>
    * <returns>True when a setting has this key.</returns>
    */
    bool TryGetDefinition(string key, [NotNullWhen(true)] out SettingDefinition? setting);
}

/**
* <summary>
* Published on the editor's loop thread after a configuration file changed the values in
* effect of some settings.
* </summary>
* <param name="Keys">The keys of the settings whose values changed, sorted.</param>
*/
public sealed record ConfigurationChanged(IReadOnlyList<string> Keys);

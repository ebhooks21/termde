/**
* Setting.cs
* Author: Eric Hooks, 2026
* Purpose: Defines a setting: its key in the configuration files, its type and default value,
* a description, and the values it accepts.
*/

using System.Text.RegularExpressions;

namespace Termde.Sdk.Configuration;

/**
* <summary>
* A setting, without its value type; see <see cref="Setting{T}"/>.
* </summary>
*/
public abstract partial class SettingDefinition
{
    /**
    * <summary>
    * Creates a definition.
    * </summary>
    * <param name="key">The key.</param>
    * <param name="description">What the setting does.</param>
    * <exception cref="ArgumentException">The key does not have the form of a setting key, or the description is blank.</exception>
    */
    private protected SettingDefinition(string key, string description)
    {
        if (!IsValidKey(key))
        {
            throw new ArgumentException($"'{key}' is not a setting key: use lowercase words joined by '-', in a section and separated by '.', such as 'keys.sequence-timeout'.", nameof(key));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        Key = key;
        Description = description;
    }

    /**
    * <summary>
    * The key in the configuration files: a section and a name, such as
    * "keys.sequence-timeout", written in TOML as <c>sequence-timeout</c> under <c>[keys]</c>.
    * </summary>
    */
    public string Key { get; }

    /** <summary>What the setting does, for the configuration reference.</summary> */
    public string Description { get; }

    /** <summary>The default value.</summary> */
    public abstract object DefaultValue { get; }

    /** <summary>The kind of value, for messages, such as "a whole number".</summary> */
    public abstract string ValueDescription { get; }

    /**
    * <summary>
    * Checks whether a key has the form of a setting key: two or more parts separated by
    * dots, each made of lowercase words of letters and digits joined by hyphens.
    * </summary>
    * <param name="key">The key.</param>
    * <returns>True when it has that form.</returns>
    */
    public static bool IsValidKey(string? key)
    {
        return key is not null && KeyPattern().IsMatch(key);
    }

    /**
    * <summary>
    * Converts a value read from a configuration file and checks it.
    * </summary>
    * <param name="value">The value: a string, long, double, or bool, or another object for TOML tables, arrays, and dates.</param>
    * <param name="converted">The value as the setting's type, when it is accepted.</param>
    * <param name="problem">Why it is not accepted, completing "keys.sequence-timeout ...", such as "must be a whole number".</param>
    * <returns>True when the value is accepted.</returns>
    */
    public abstract bool TryConvert(object value, out object converted, out string problem);

    /**
    * <summary>
    * The form of a setting key.
    * </summary>
    * <returns>The pattern.</returns>
    */
    [GeneratedRegex(@"^[a-z][a-z0-9]*(-[a-z0-9]+)*(\.[a-z][a-z0-9]*(-[a-z0-9]+)*)+$", RegexOptions.CultureInvariant)]
    private static partial Regex KeyPattern();
}

/**
* <summary>
* A setting of type <typeparamref name="T"/>: bool (true or false), long (a whole number), or
* string (text). Features define their settings as static fields and read them with
* <see cref="ISettings.GetValue{T}"/>.
* </summary>
* <typeparam name="T">bool, long, or string.</typeparam>
*/
public sealed class Setting<T> : SettingDefinition
    where T : notnull
{
    /** <summary>Checks a value of the right type; null when it is accepted, otherwise why not.</summary> */
    private readonly Func<T, string?>? _validate;

    /**
    * <summary>
    * Defines a setting.
    * </summary>
    * <param name="key">The key, such as "keys.sequence-timeout".</param>
    * <param name="defaultValue">The value when no configuration file sets it.</param>
    * <param name="description">What the setting does.</param>
    * <param name="validate">Checks a value; returns null when it is accepted, otherwise why not, completing "the setting ...", such as "must be between 0 and 10000".</param>
    * <exception cref="ArgumentException">The key is not valid, the description is blank, the type is not supported, or the default value is not accepted.</exception>
    */
    public Setting(string key, T defaultValue, string description, Func<T, string?>? validate = null)
        : base(key, description)
    {
        if (typeof(T) != typeof(bool) && typeof(T) != typeof(long) && typeof(T) != typeof(string))
        {
            throw new ArgumentException($"The setting '{key}' has the type {typeof(T).Name}; settings are bool, long, or string.", nameof(defaultValue));
        }

        ArgumentNullException.ThrowIfNull(defaultValue);
        _validate = validate;
        if (validate?.Invoke(defaultValue) is { } problem)
        {
            throw new ArgumentException($"The default value of the setting '{key}' is not accepted: it {problem}.", nameof(defaultValue));
        }

        Default = defaultValue;
    }

    /** <summary>The default value.</summary> */
    public T Default { get; }

    /** <inheritdoc/> */
    public override object DefaultValue => Default;

    /** <inheritdoc/> */
    public override string ValueDescription => Default switch
    {
        bool => "true or false",
        long => "a whole number",
        _ => "text in quotes",
    };

    /** <inheritdoc/> */
    public override bool TryConvert(object value, out object converted, out string problem)
    {
        ArgumentNullException.ThrowIfNull(value);
        converted = Default;
        if (value is not T typed)
        {
            problem = $"must be {ValueDescription}";
            return false;
        }

        if (_validate?.Invoke(typed) is { } rejected)
        {
            problem = rejected;
            return false;
        }

        converted = typed;
        problem = string.Empty;
        return true;
    }
}

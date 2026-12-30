/**
* Setting.cs
* Author: Eric Hooks, 2026
* Purpose: Defines a setting: its key in the configuration files, its type and default value,
* a description, the values it accepts, which may be a fixed set of them, and whether it can
* differ by file type.
*/

using System.Globalization;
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

    /**
    * <summary>
    * Whether the setting can differ by file type: set for a file type in
    * <c>[file-types.&lt;id&gt;]</c> of a configuration file, or in the file type's own
    * settings, it applies to that type's files over the value for every file. Settings of
    * how a file is edited and saved can; settings of the window cannot.
    * </summary>
    */
    public bool PerFileType { get; init; }

    /** <summary>The default value.</summary> */
    public abstract object DefaultValue { get; }

    /** <summary>The kind of value, for messages, such as "a whole number".</summary> */
    public abstract string ValueDescription { get; }

    /**
    * <summary>
    * The values a setting with a fixed set of them allows, in order, such as "absolute",
    * "relative", and "off" for editor.line-numbers, as a settings editor offers them; empty
    * when its check decides instead, as for a whole number, text, or true or false.
    * </summary>
    */
    public abstract IReadOnlyList<object> AllowedValues { get; }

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
* <see cref="ISettings.GetValue{T}(Setting{T})"/>.
* </summary>
* <typeparam name="T">bool, long, or string.</typeparam>
*/
public sealed class Setting<T> : SettingDefinition
    where T : notnull
{
    /** <summary>Checks a value of the right type; null when it is accepted, otherwise why not.</summary> */
    private readonly Func<T, string?>? _validate;

    /** <summary>The fixed set of values allowed, boxed, for <see cref="AllowedValues"/>; empty when the check decides.</summary> */
    private readonly object[] _allowed = [];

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

    /**
    * <summary>
    * Defines a setting with a fixed set of values, such as the ways to number lines: any
    * other value is refused, saying which are allowed.
    * </summary>
    * <param name="key">The key, such as "editor.line-numbers".</param>
    * <param name="defaultValue">The value when no configuration file sets it; one of the values.</param>
    * <param name="description">What the setting does.</param>
    * <param name="values">The values allowed, in the order to offer them; at least one, each once.</param>
    * <exception cref="ArgumentException">The key is not valid, the description is blank, the type is not supported, the values are empty or repeat one, or the default value is not among them.</exception>
    */
    public Setting(string key, T defaultValue, string description, IReadOnlyList<T> values)
        : this(key, defaultValue, description, Check(key, values))
    {
        Values = [.. values];
        _allowed = [.. values.Select(value => (object)value)];
    }

    /** <summary>The default value.</summary> */
    public T Default { get; }

    /** <summary>The fixed set of values allowed, in order; empty when the setting's check decides.</summary> */
    public IReadOnlyList<T> Values { get; } = [];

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
    public override IReadOnlyList<object> AllowedValues => _allowed;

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

    /**
    * <summary>
    * Makes the check of a setting with a fixed set of values, after checking the set.
    * </summary>
    * <param name="key">The setting's key, for messages.</param>
    * <param name="values">The values allowed.</param>
    * <returns>The check: null for one of the values, otherwise which are allowed, such as "must be absolute, relative, or off".</returns>
    * <exception cref="ArgumentException">The values are empty or repeat one.</exception>
    */
    private static Func<T, string?> Check(string key, IReadOnlyList<T> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (values.Count == 0 || values.Distinct().Count() != values.Count || values.Any(value => value is null))
        {
            throw new ArgumentException($"The setting '{key}' must allow at least one value, each once.", nameof(values));
        }

        T[] allowed = [.. values];
        string problem = "must be " + Join([.. allowed.Select(Format)]);
        return value => allowed.Contains(value) ? null : problem;
    }

    /**
    * <summary>
    * Writes an allowed value for a message, as the configuration files write it but for text,
    * which is left without quotes, as the settings' descriptions name such values.
    * </summary>
    * <param name="value">The value.</param>
    * <returns>The text.</returns>
    */
    private static string Format(T value)
    {
        return value switch
        {
            bool flag => flag ? "true" : "false",
            long number => number.ToString(CultureInfo.InvariantCulture),
            _ => value.ToString() ?? string.Empty,
        };
    }

    /**
    * <summary>
    * Joins words as a sentence lists them: "a", "a or b", "a, b, or c".
    * </summary>
    * <param name="words">The words.</param>
    * <returns>The list.</returns>
    */
    private static string Join(string[] words)
    {
        return words.Length switch
        {
            1 => words[0],
            2 => $"{words[0]} or {words[1]}",
            _ => string.Join(", ", words[..^1]) + ", or " + words[^1],
        };
    }
}

/**
* CommandArguments.cs
* Author: Eric Hooks, 2026
* Purpose: The named arguments passed to a command, with typed access for the handler.
*/

using System.Diagnostics.CodeAnalysis;

namespace Termde.Sdk.Commands;

/**
* <summary>
* Named argument values for a command. Callers pass values as text, whole numbers, or true
* and false; before the handler runs they are checked against the command's parameters and
* converted, so a handler reads a text parameter with <see cref="GetText"/>, a whole number
* parameter with <see cref="GetWholeNumber"/>, and a boolean parameter with <see cref="GetBoolean"/>.
* Names are case-sensitive. Instances are immutable.
* </summary>
*/
public sealed class CommandArguments
{
    /** <summary>The values by name.</summary> */
    private readonly Dictionary<string, object> _values;

    /**
    * <summary>
    * Creates arguments from name and value pairs.
    * </summary>
    * <param name="values">The arguments; values must not be null.</param>
    * <exception cref="ArgumentException">A name is empty or repeated, or a value is null.</exception>
    */
    public CommandArguments(IEnumerable<KeyValuePair<string, object>> values)
    {
        ArgumentNullException.ThrowIfNull(values);

        _values = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach ((string name, object value) in values)
        {
            ArgumentException.ThrowIfNullOrEmpty(name, nameof(values));
            if (value is null)
            {
                throw new ArgumentException($"The argument '{name}' has no value.", nameof(values));
            }

            if (!_values.TryAdd(name, value))
            {
                throw new ArgumentException($"The argument '{name}' is given more than once.", nameof(values));
            }
        }
    }

    /** <summary>No arguments.</summary> */
    public static CommandArguments Empty { get; } = new([]);

    /** <summary>The number of arguments.</summary> */
    public int Count => _values.Count;

    /** <summary>The argument names.</summary> */
    public IEnumerable<string> Names => _values.Keys;

    /**
    * <summary>
    * Returns these arguments with one more, or with one value replaced.
    * </summary>
    * <param name="name">The argument's name.</param>
    * <param name="value">Its value.</param>
    * <returns>The new arguments.</returns>
    */
    public CommandArguments With(string name, object value)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(value);

        Dictionary<string, object> values = new(_values, StringComparer.Ordinal) { [name] = value };
        return new CommandArguments(values);
    }

    /**
    * <summary>
    * Checks whether an argument was given.
    * </summary>
    * <param name="name">The argument's name.</param>
    * <returns>True when it was given.</returns>
    */
    public bool Contains(string name)
    {
        return _values.ContainsKey(name);
    }

    /**
    * <summary>
    * Gets an argument's value as it was given.
    * </summary>
    * <param name="name">The argument's name.</param>
    * <param name="value">The value, or null when the argument was not given.</param>
    * <returns>True when the argument was given.</returns>
    */
    public bool TryGetValue(string name, [NotNullWhen(true)] out object? value)
    {
        return _values.TryGetValue(name, out value);
    }

    /**
    * <summary>
    * Gets a text argument.
    * </summary>
    * <param name="name">The argument's name.</param>
    * <returns>The text, or null when the argument was not given.</returns>
    * <exception cref="InvalidOperationException">The value is not text.</exception>
    */
    public string? GetText(string name)
    {
        return Get<string>(name, "text");
    }

    /**
    * <summary>
    * Gets a whole number argument.
    * </summary>
    * <param name="name">The argument's name.</param>
    * <returns>The number, or null when the argument was not given.</returns>
    * <exception cref="InvalidOperationException">The value is not a whole number.</exception>
    */
    public long? GetWholeNumber(string name)
    {
        return _values.TryGetValue(name, out object? value) ? Cast<long>(name, value, "a whole number") : null;
    }

    /**
    * <summary>
    * Gets a boolean argument.
    * </summary>
    * <param name="name">The argument's name.</param>
    * <returns>The value, or null when the argument was not given.</returns>
    * <exception cref="InvalidOperationException">The value is not true or false.</exception>
    */
    public bool? GetBoolean(string name)
    {
        return _values.TryGetValue(name, out object? value) ? Cast<bool>(name, value, "true or false") : null;
    }

    /**
    * <summary>
    * Gets a reference-type argument.
    * </summary>
    * <typeparam name="T">The expected type.</typeparam>
    * <param name="name">The argument's name.</param>
    * <param name="description">The expected type, for the error message.</param>
    * <returns>The value, or null when the argument was not given.</returns>
    */
    private T? Get<T>(string name, string description)
        where T : class
    {
        return _values.TryGetValue(name, out object? value) ? Cast<T>(name, value, description) : null;
    }

    /**
    * <summary>
    * Casts a value to the expected type, explaining a mismatch, which means the handler
    * reads an argument with a type its parameter does not declare.
    * </summary>
    * <typeparam name="T">The expected type.</typeparam>
    * <param name="name">The argument's name.</param>
    * <param name="value">The value.</param>
    * <param name="description">The expected type, for the error message.</param>
    * <returns>The value.</returns>
    */
    private static T Cast<T>(string name, object value, string description)
    {
        return value is T typed
            ? typed
            : throw new InvalidOperationException($"The argument '{name}' is {value.GetType().Name}, not {description}.");
    }
}

/**
* ContextKeys.cs
* Author: Eric Hooks, 2026
* Purpose: Holds the context keys that describe termde's current state and announces their
* changes on the event bus.
*/

using System.Collections.Concurrent;
using Termde.Core.Conditions;
using Termde.Sdk.Context;
using Termde.Sdk.Events;

namespace Termde.Core.Context;

/**
* <summary>
* <see cref="IContextKeys"/> implementation. Reads never block; changes are serialized, and
* each real change is published as <see cref="ContextKeyChanged"/> after it is made.
* </summary>
*/
public sealed class ContextKeys : IContextKeys
{
    /** <summary>The keys and their values (booleans, strings, and 64-bit integers).</summary> */
    private readonly ConcurrentDictionary<string, object> _values = new(StringComparer.Ordinal);

    /** <summary>Serializes changes, so the "did it change" check and the change are one step.</summary> */
    private readonly Lock _lock = new();

    /** <summary>Announces changes.</summary> */
    private readonly IEventBus _events;

    /**
    * <summary>
    * Creates an empty set of keys.
    * </summary>
    * <param name="events">Announces changes.</param>
    */
    public ContextKeys(IEventBus events)
    {
        _events = events;
    }

    /** <inheritdoc/> */
    public void SetValue(string key, object? value)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (!ConditionParser.IsValidKey(key))
        {
            throw new ArgumentException($"'{key}' is not a valid context key: use a letter or '_' followed by letters, digits, '_', and '.'.", nameof(key));
        }

        object? normalized = value switch
        {
            null => null,
            bool or string or long => value,
            int number => (long)number,
            _ => throw new ArgumentException($"Context key '{key}' cannot hold a {value.GetType().Name}: use a boolean, a string, or a whole number.", nameof(value)),
        };

        lock (_lock)
        {
            object? current = _values.GetValueOrDefault(key);
            if (Equals(current, normalized))
            {
                return;
            }

            if (normalized is null)
            {
                _values.TryRemove(key, out _);
            }
            else
            {
                _values[key] = normalized;
            }
        }

        _events.Publish(new ContextKeyChanged(key, normalized));
    }

    /** <inheritdoc/> */
    public object? GetValue(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return _values.GetValueOrDefault(key);
    }
}

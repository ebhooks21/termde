/**
* EventBus.cs
* Author: Eric Hooks, 2026
* Purpose: Delivers termde's events to their subscribers, synchronously and in subscription
* order, keeping a failing subscriber from affecting the publisher or the other subscribers.
*/

using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Termde.Sdk.Events;

namespace Termde.Core.Events;

/**
* <summary>
* <see cref="IEventBus"/> implementation. Subscribing and publishing are safe from any
* thread. The subscribers for each event type are worked out once and cached until the
* subscriptions change, so publishing a frequent event (a buffer change on every keystroke)
* costs one dictionary lookup.
* </summary>
*/
public sealed partial class EventBus : IEventBus
{
    /** <summary>Serializes changes to the subscriptions.</summary> */
    private readonly Lock _lock = new();

    /** <summary>Writes subscriber failures to the log file.</summary> */
    private readonly ILogger<EventBus> _logger;

    /** <summary>The current subscriptions; replaced as a whole on every change.</summary> */
    private volatile Snapshot _snapshot = new([]);

    /**
    * <summary>
    * Creates the bus.
    * </summary>
    * <param name="logger">The log, which records subscribers that throw.</param>
    */
    public EventBus(ILogger<EventBus> logger)
    {
        _logger = logger;
    }

    /** <inheritdoc/> */
    public void Publish<TEvent>(TEvent payload)
        where TEvent : class
    {
        ArgumentNullException.ThrowIfNull(payload);

        foreach (Subscription subscription in _snapshot.For(payload.GetType()))
        {
            try
            {
                subscription.Deliver(payload);
            }
            catch (Exception exception)
            {
                LogSubscriberFailed(payload.GetType().Name, exception);
            }
        }
    }

    /** <inheritdoc/> */
    public IDisposable Subscribe<TEvent>(Action<TEvent> handler)
        where TEvent : class
    {
        ArgumentNullException.ThrowIfNull(handler);

        Subscription subscription = new(this, typeof(TEvent), payload => handler((TEvent)payload));
        lock (_lock)
        {
            _snapshot = new Snapshot([.. _snapshot.All, subscription]);
        }

        return subscription;
    }

    /**
    * <summary>
    * Removes a subscription.
    * </summary>
    * <param name="subscription">The subscription.</param>
    */
    private void Unsubscribe(Subscription subscription)
    {
        lock (_lock)
        {
            _snapshot = new Snapshot([.. _snapshot.All.Where(existing => existing != subscription)]);
        }
    }

    /**
    * <summary>Logs a subscriber that threw.</summary>
    * <param name="eventType">The event's type name.</param>
    * <param name="exception">What it threw.</param>
    */
    [LoggerMessage(Level = LogLevel.Error, Message = "A subscriber to {EventType} failed; the other subscribers still received the event")]
    private partial void LogSubscriberFailed(string eventType, Exception exception);

    /**
    * <summary>
    * The subscriptions at one moment, with the subscribers per event type worked out on
    * first use. A change creates a new snapshot, so a publish that is computing an entry
    * for an old snapshot can never store a stale list in the current one.
    * </summary>
    * <param name="all">Every subscription, in subscription order.</param>
    */
    private sealed class Snapshot(Subscription[] all)
    {
        /** <summary>The subscribers of each event type seen so far.</summary> */
        private readonly ConcurrentDictionary<Type, Subscription[]> _byEventType = new();

        /** <summary>Every subscription, in subscription order.</summary> */
        public Subscription[] All { get; } = all;

        /**
        * <summary>
        * Returns the subscriptions that receive an event of a type.
        * </summary>
        * <param name="eventType">The event's runtime type.</param>
        * <returns>The subscriptions, in subscription order.</returns>
        */
        public Subscription[] For(Type eventType)
        {
            return _byEventType.GetOrAdd(eventType, type => [.. All.Where(subscription => subscription.EventType.IsAssignableFrom(type))]);
        }
    }

    /**
    * <summary>
    * One subscription; disposing it unsubscribes.
    * </summary>
    * <param name="bus">The bus it belongs to.</param>
    * <param name="eventType">The type of event it receives.</param>
    * <param name="deliver">Calls the handler.</param>
    */
    private sealed class Subscription(EventBus bus, Type eventType, Action<object> deliver) : IDisposable
    {
        /** <summary>1 once disposed.</summary> */
        private int _disposed;

        /** <summary>The type of event it receives, including derived types.</summary> */
        public Type EventType { get; } = eventType;

        /**
        * <summary>
        * Calls the handler, unless the subscription has ended (possibly during this very
        * publish, by an earlier subscriber).
        * </summary>
        * <param name="payload">The event.</param>
        */
        public void Deliver(object payload)
        {
            if (Volatile.Read(ref _disposed) == 0)
            {
                deliver(payload);
            }
        }

        /** <inheritdoc/> */
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                bus.Unsubscribe(this);
            }
        }
    }
}

/**
* EventBusTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the event bus, the context keys, and the notification service, which
* publishes through it: delivery by type, order, unsubscribing, failing subscribers, change
* events, and notification history.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Termde.Core.Context;
using Termde.Core.Events;
using Termde.Core.Notifications;
using Termde.Sdk.Context;
using Termde.Sdk.Notifications;

namespace Termde.Core.Tests.Events;

/**
* <summary>
* Tests for <see cref="EventBus"/>, <see cref="ContextKeys"/>, and <see cref="NotificationService"/>.
* </summary>
*/
public sealed class EventBusTests
{
    /** <summary>The bus under test.</summary> */
    private readonly EventBus _bus = new(NullLogger<EventBus>.Instance);

    /** <summary>A base event type for the tests.</summary> */
    private record Animal(string Name);

    /** <summary>An event type derived from <see cref="Animal"/>.</summary> */
    private sealed record Dog(string Name) : Animal(Name);

    /** <summary>An unrelated event type.</summary> */
    private sealed record Weather(string Forecast);

    /**
    * <summary>
    * Subscribers receive events of their type and of derived types, in subscription order;
    * a subscriber of object receives everything.
    * </summary>
    */
    [Fact]
    public void DeliversByTypeInSubscriptionOrder()
    {
        List<string> received = [];
        using IDisposable animals = _bus.Subscribe<Animal>(animal => received.Add($"animal:{animal.Name}"));
        using IDisposable dogs = _bus.Subscribe<Dog>(dog => received.Add($"dog:{dog.Name}"));
        using IDisposable everything = _bus.Subscribe<object>(payload => received.Add($"object:{payload.GetType().Name}"));

        _bus.Publish(new Dog("Rex"));
        _bus.Publish(new Animal("Generic"));
        _bus.Publish(new Weather("rain"));

        Assert.Equal(["animal:Rex", "dog:Rex", "object:Dog", "animal:Generic", "object:Animal", "object:Weather"], received);
    }

    /**
    * <summary>
    * The runtime type decides delivery, so an event published through a base-typed
    * variable still reaches the subscribers of its real type.
    * </summary>
    */
    [Fact]
    public void RuntimeTypeDecidesDelivery()
    {
        int dogs = 0;
        using IDisposable subscription = _bus.Subscribe<Dog>(_ => dogs++);
        Animal animal = new Dog("Rex");

        _bus.Publish(animal);

        Assert.Equal(1, dogs);
    }

    /**
    * <summary>
    * A disposed subscription receives nothing more, even when it is disposed by an earlier
    * subscriber during the same publish; disposing twice is harmless.
    * </summary>
    */
    [Fact]
    public void UnsubscribedHandlersAreNotCalled()
    {
        int late = 0;
        IDisposable? lateSubscription = null;
        using IDisposable early = _bus.Subscribe<Weather>(_ => lateSubscription!.Dispose());
        lateSubscription = _bus.Subscribe<Weather>(_ => late++);

        _bus.Publish(new Weather("sun"));
        _bus.Publish(new Weather("sun"));
        lateSubscription.Dispose();

        Assert.Equal(0, late);
    }

    /**
    * <summary>
    * A subscriber that throws does not stop the others, and the publisher never sees the exception.
    * </summary>
    */
    [Fact]
    public void FailingSubscriberIsIsolated()
    {
        int delivered = 0;
        using IDisposable failing = _bus.Subscribe<Weather>(_ => throw new InvalidOperationException("broken subscriber"));
        using IDisposable working = _bus.Subscribe<Weather>(_ => delivered++);

        _bus.Publish(new Weather("storm"));

        Assert.Equal(1, delivered);
    }

    /**
    * <summary>
    * Subscribing during a publish takes effect from the next publish.
    * </summary>
    */
    [Fact]
    public void SubscribingDuringPublishAppliesToTheNextEvent()
    {
        int added = 0;
        List<IDisposable> subscriptions = [];
        subscriptions.Add(_bus.Subscribe<Weather>(_ => subscriptions.Add(_bus.Subscribe<Weather>(_ => added++))));

        _bus.Publish(new Weather("fog"));
        Assert.Equal(0, added);
        _bus.Publish(new Weather("fog"));
        Assert.Equal(1, added);

        subscriptions.ForEach(subscription => subscription.Dispose());
    }

    /**
    * <summary>
    * Subscribing and publishing from many threads at once loses no delivery to a
    * subscription made before the publishing started.
    * </summary>
    */
    [Fact]
    public void ConcurrentSubscribersAndPublishersAreSafe()
    {
        int counted = 0;
        using IDisposable counter = _bus.Subscribe<Weather>(_ => Interlocked.Increment(ref counted));

        Parallel.For(0, 1000, index =>
        {
            using IDisposable temporary = _bus.Subscribe<Dog>(_ => { });
            _bus.Publish(new Weather($"{index}"));
        });

        Assert.Equal(1000, counted);
    }

    /**
    * <summary>
    * Context keys store booleans, strings, and whole numbers (int becomes long), publish
    * only real changes, and remove a key set to null.
    * </summary>
    */
    [Fact]
    public void ContextKeysPublishRealChanges()
    {
        ContextKeys keys = new(_bus);
        List<ContextKeyChanged> changes = [];
        using IDisposable subscription = _bus.Subscribe<ContextKeyChanged>(changes.Add);

        keys.SetValue("tabCount", 2);
        keys.SetValue("tabCount", 2L);
        keys.SetValue("vimMode", true);
        keys.SetValue("vimMode", null);
        keys.SetValue("missing", null);

        Assert.Equal(2L, keys.GetValue("tabCount"));
        Assert.Null(keys.GetValue("vimMode"));
        Assert.Equal([new ContextKeyChanged("tabCount", 2L), new ContextKeyChanged("vimMode", true), new ContextKeyChanged("vimMode", null)], changes);
    }

    /**
    * <summary>
    * Context keys reject invalid names and values of other types.
    * </summary>
    */
    [Fact]
    public void ContextKeysRejectInvalidInput()
    {
        ContextKeys keys = new(_bus);

        Assert.Throws<ArgumentException>(() => keys.SetValue("has space", true));
        Assert.Throws<ArgumentException>(() => keys.SetValue("1st", true));
        Assert.Throws<ArgumentException>(() => keys.SetValue("ratio", 0.5));
    }

    /**
    * <summary>
    * A notification is published with its time and kept in the history, which holds the
    * most recent <see cref="NotificationService.RecentLimit"/>.
    * </summary>
    */
    [Fact]
    public void NotificationsArePublishedAndKept()
    {
        FakeTimeProvider time = new(new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero));
        NotificationService notifications = new(_bus, time, NullLogger<NotificationService>.Instance);
        List<Notification> posted = [];
        using IDisposable subscription = _bus.Subscribe<NotificationPosted>(published => posted.Add(published.Notification));

        Notification first = notifications.Post(NotificationSeverity.Warning, "Nothing to save.", "File: Save");
        for (int index = 0; index < NotificationService.RecentLimit; index++)
        {
            notifications.Post(NotificationSeverity.Information, $"Message {index}.");
        }

        Assert.Equal(new Notification(NotificationSeverity.Warning, "Nothing to save.", "File: Save", time.GetUtcNow()), first);
        Assert.Equal(NotificationService.RecentLimit + 1, posted.Count);
        Assert.Equal(NotificationService.RecentLimit, notifications.Recent.Count);
        Assert.Equal("Message 0.", notifications.Recent[0].Message);
        Assert.Throws<ArgumentException>(() => notifications.Post(NotificationSeverity.Error, " "));
    }
}

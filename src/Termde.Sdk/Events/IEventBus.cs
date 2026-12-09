/**
* IEventBus.cs
* Author: Eric Hooks, 2026
* Purpose: Declares the event bus through which termde's parts announce what happened
* (a buffer was saved, the mode changed, the configuration changed) without knowing who
* listens.
*/

namespace Termde.Sdk.Events;

/**
* <summary>
* Publishes events to subscribers. An event is any object, usually a record named for what
* happened, such as <see cref="QuitRequested"/>. Each feature defines its own events next
* to the state they describe.
* <para>
* Delivery is synchronous: <see cref="Publish"/> calls every subscriber, in the order they
* subscribed, on the publishing thread, before it returns. A subscriber should therefore be
* quick; a frontend that must react on its own thread queues the work there. A subscriber
* that throws is logged and skipped; the others still receive the event and the publisher
* never sees the exception.
* </para>
* </summary>
*/
public interface IEventBus
{
    /**
    * <summary>
    * Delivers an event to every subscriber of its type, of a base type, or of an interface
    * it implements (a subscriber of <see cref="object"/> receives every event).
    * </summary>
    * <typeparam name="TEvent">The event's type.</typeparam>
    * <param name="payload">The event.</param>
    */
    void Publish<TEvent>(TEvent payload)
        where TEvent : class;

    /**
    * <summary>
    * Subscribes to events of a type and of the types derived from it.
    * </summary>
    * <typeparam name="TEvent">The events to receive.</typeparam>
    * <param name="handler">Called with each event.</param>
    * <returns>Ends the subscription when disposed; from then on the handler is not called,
    * even for an event being delivered at that moment.</returns>
    */
    IDisposable Subscribe<TEvent>(Action<TEvent> handler)
        where TEvent : class;
}

/**
* <summary>
* Published when the user asks to quit termde. The frontend ends its loop; later, the
* check for unsaved changes (Phase 4) runs before this is published.
* </summary>
*/
public sealed record QuitRequested;

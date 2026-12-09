/**
* CommandTestKit.cs
* Author: Eric Hooks, 2026
* Purpose: Wires the real command services together for tests: event bus, context keys,
* notifications, registry, and dispatcher, recording the events they publish.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Termde.Core.Commands;
using Termde.Core.Context;
using Termde.Core.Events;
using Termde.Core.Notifications;
using Termde.Sdk.Commands;
using Termde.Sdk.Notifications;

namespace Termde.Core.Tests.Commands;

/**
* <summary>
* The command services, ready for a test.
* </summary>
*/
internal sealed class CommandTestKit : IDisposable
{
    /** <summary>Records published events.</summary> */
    private readonly IDisposable _recording;

    /**
    * <summary>
    * Creates the services and starts recording events.
    * </summary>
    */
    public CommandTestKit()
    {
        Events = new EventBus(NullLogger<EventBus>.Instance);
        Context = new ContextKeys(Events);
        Notifications = new NotificationService(Events, TimeProvider.System, NullLogger<NotificationService>.Instance);
        Registry = new CommandRegistry();
        Dispatcher = new CommandDispatcher(Registry, Context, Notifications, Events, NullLogger<CommandDispatcher>.Instance);
        _recording = Events.Subscribe<CommandExecuted>(Executed.Add);
    }

    /** <summary>The event bus.</summary> */
    public EventBus Events { get; }

    /** <summary>The context keys.</summary> */
    public ContextKeys Context { get; }

    /** <summary>The notifications.</summary> */
    public NotificationService Notifications { get; }

    /** <summary>The registry.</summary> */
    public CommandRegistry Registry { get; }

    /** <summary>The dispatcher.</summary> */
    public CommandDispatcher Dispatcher { get; }

    /** <summary>Every <see cref="CommandExecuted"/> event, in order.</summary> */
    public List<CommandExecuted> Executed { get; } = [];

    /** <summary>The single notification posted so far.</summary> */
    public Notification OnlyNotification => Assert.Single(Notifications.Recent);

    /**
    * <summary>
    * Creates a command definition with defaults for the parts a test does not care about.
    * </summary>
    * <param name="id">The id.</param>
    * <param name="handler">The handler; by default one that does nothing.</param>
    * <param name="enablement">The enablement condition, or null.</param>
    * <param name="parameters">The parameters.</param>
    * <returns>The definition.</returns>
    */
    public static CommandDefinition Command(string id, CommandHandler? handler = null, string? enablement = null, params CommandParameter[] parameters)
    {
        return new CommandDefinition
        {
            Id = id,
            Title = $"Title of {id}",
            Category = "Test",
            Handler = handler ?? CommandDefinition.Run(_ => { }),
            Enablement = enablement,
            Parameters = parameters,
        };
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _recording.Dispose();
    }
}

/**
* NotificationService.cs
* Author: Eric Hooks, 2026
* Purpose: Posts notifications to the user: logs them, keeps the most recent ones, and
* publishes them for the frontend to show.
*/

using Microsoft.Extensions.Logging;
using Termde.Sdk.Events;
using Termde.Sdk.Notifications;

namespace Termde.Core.Notifications;

/**
* <summary>
* <see cref="INotificationService"/> implementation. Until the frontend shows notifications
* (Phase 1, frontend-boundary), the log file is where they can be read.
* </summary>
*/
public sealed partial class NotificationService : INotificationService
{
    /** <summary>How many notifications <see cref="Recent"/> keeps.</summary> */
    public const int RecentLimit = 100;

    /** <summary>Guards the recent notifications.</summary> */
    private readonly Lock _lock = new();

    /** <summary>The most recent notifications, oldest first.</summary> */
    private readonly Queue<Notification> _recent = new();

    /** <summary>Publishes each notification.</summary> */
    private readonly IEventBus _events;

    /** <summary>Gives the time of each notification.</summary> */
    private readonly TimeProvider _time;

    /** <summary>Records each notification.</summary> */
    private readonly ILogger<NotificationService> _logger;

    /**
    * <summary>
    * Creates the service.
    * </summary>
    * <param name="events">Publishes each notification.</param>
    * <param name="time">Gives the time of each notification.</param>
    * <param name="logger">Records each notification.</param>
    */
    public NotificationService(IEventBus events, TimeProvider time, ILogger<NotificationService> logger)
    {
        _events = events;
        _time = time;
        _logger = logger;
    }

    /** <inheritdoc/> */
    public IReadOnlyList<Notification> Recent
    {
        get
        {
            lock (_lock)
            {
                return [.. _recent];
            }
        }
    }

    /** <inheritdoc/> */
    public Notification Post(NotificationSeverity severity, string message, string? source = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);

        Notification notification = new(severity, message, source, _time.GetUtcNow());
        lock (_lock)
        {
            _recent.Enqueue(notification);
            if (_recent.Count > RecentLimit)
            {
                _recent.Dequeue();
            }
        }

        LogLevel level = ToLogLevel(severity);
        if (_logger.IsEnabled(level))
        {
            string from = source ?? "termde";
            LogNotification(level, from, message);
        }

        _events.Publish(new NotificationPosted(notification));
        return notification;
    }

    /**
    * <summary>
    * The log level for a severity.
    * </summary>
    * <param name="severity">The severity.</param>
    * <returns>Information, Warning, or Error.</returns>
    */
    private static LogLevel ToLogLevel(NotificationSeverity severity)
    {
        return severity switch
        {
            NotificationSeverity.Error => LogLevel.Error,
            NotificationSeverity.Warning => LogLevel.Warning,
            _ => LogLevel.Information,
        };
    }

    /**
    * <summary>Logs a notification.</summary>
    * <param name="level">Its level.</param>
    * <param name="source">What it is about.</param>
    * <param name="message">The message.</param>
    */
    [LoggerMessage(Message = "Notification from {Source}: {Message}")]
    private partial void LogNotification(LogLevel level, string source, string message);
}

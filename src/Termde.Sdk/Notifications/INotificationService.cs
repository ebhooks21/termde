/**
* INotificationService.cs
* Author: Eric Hooks, 2026
* Purpose: Declares notifications: short messages to the user, such as a failed command,
* a saved file, or an invalid setting, which the frontend shows and the log records.
*/

namespace Termde.Sdk.Notifications;

/**
* <summary>
* How important a notification is.
* </summary>
*/
public enum NotificationSeverity
{
    /** <summary>Something the user may want to know, such as "Saved 3 files".</summary> */
    Information,

    /** <summary>Something did not go as asked, but nothing is broken, such as "Nothing to save".</summary> */
    Warning,

    /** <summary>Something failed, such as a command that threw an exception.</summary> */
    Error,
}

/**
* <summary>
* A message to the user.
* </summary>
* <param name="Severity">How important it is.</param>
* <param name="Message">The message, as one or more complete sentences.</param>
* <param name="Source">What it is about, such as a command's display name or a plugin's name; null when it speaks for itself.</param>
* <param name="Time">When it was posted.</param>
*/
public sealed record Notification(NotificationSeverity Severity, string Message, string? Source, DateTimeOffset Time);

/**
* <summary>
* Published on the event bus for every notification, so the frontend can show it.
* </summary>
* <param name="Notification">The notification.</param>
*/
public sealed record NotificationPosted(Notification Notification);

/**
* <summary>
* Posts notifications. Safe to use from any thread.
* </summary>
*/
public interface INotificationService
{
    /**
    * <summary>
    * The most recent notifications, oldest first, so a frontend that starts late (or a
    * notification history view) can show what it missed.
    * </summary>
    */
    IReadOnlyList<Notification> Recent { get; }

    /**
    * <summary>
    * Posts a notification: it is logged, kept in <see cref="Recent"/>, and published as
    * <see cref="NotificationPosted"/>.
    * </summary>
    * <param name="severity">How important it is.</param>
    * <param name="message">The message.</param>
    * <param name="source">What it is about, or null.</param>
    * <returns>The notification.</returns>
    */
    Notification Post(NotificationSeverity severity, string message, string? source = null);
}

/**
* CommandDispatcher.cs
* Author: Eric Hooks, 2026
* Purpose: Runs commands by id: checks that they exist and apply (while a dialog is open,
* only the dialogs' own commands apply for the user), binds their arguments, runs their
* handlers, and turns every failure into a notification instead of a crash.
*/

using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Termde.Sdk.Commands;
using Termde.Sdk.Context;
using Termde.Sdk.Events;
using Termde.Sdk.Notifications;

namespace Termde.Core.Commands;

/**
* <summary>
* <see cref="ICommandDispatcher"/> implementation.
* <para>
* A handler runs on the calling thread until its first await. The dispatcher does not leave
* the caller's synchronization context, so on the frontend's loop thread, where the loop
* installs one, the rest of an asynchronous command runs on the loop thread too, and the
* editor's state is only ever touched from that thread.
* </para>
* </summary>
*/
public sealed partial class CommandDispatcher : ICommandDispatcher
{
    /**
    * <summary>
    * Context key: true while a dialog is open. The workbench sets it; while it holds, the
    * user can run only the commands available in dialogs.
    * </summary>
    */
    public const string DialogOpenKey = "dialogOpen";

    /** <summary>Finds commands and their enablement conditions.</summary> */
    private readonly CommandRegistry _registry;

    /** <summary>The context the conditions are evaluated against.</summary> */
    private readonly IContextKeys _context;

    /** <summary>Tells the user about failures.</summary> */
    private readonly INotificationService _notifications;

    /** <summary>Announces every command run.</summary> */
    private readonly IEventBus _events;

    /** <summary>Records command runs and failures.</summary> */
    private readonly ILogger<CommandDispatcher> _logger;

    /**
    * <summary>
    * Creates the dispatcher.
    * </summary>
    * <param name="registry">Finds commands.</param>
    * <param name="context">The context conditions are evaluated against.</param>
    * <param name="notifications">Tells the user about failures.</param>
    * <param name="events">Announces every command run.</param>
    * <param name="logger">Records command runs and failures.</param>
    */
    public CommandDispatcher(CommandRegistry registry, IContextKeys context, INotificationService notifications, IEventBus events, ILogger<CommandDispatcher> logger)
    {
        _registry = registry;
        _context = context;
        _notifications = notifications;
        _events = events;
        _logger = logger;
    }

    /** <inheritdoc/> */
    public bool IsEnabled(string commandId)
    {
        return !string.IsNullOrEmpty(commandId)
            && _registry.TryGetRegistered(commandId, out RegisteredCommand? command)
            && command.Enablement.Evaluate(_context)
            && !WaitsForDialog(command.Definition);
    }

    /** <inheritdoc/> */
    public async Task<CommandResult> ExecuteAsync(
        string commandId,
        CommandArguments? arguments = null,
        CommandSource source = CommandSource.Program,
        CancellationToken cancellationToken = default)
    {
        CommandResult result = await RunAsync(commandId ?? string.Empty, arguments ?? CommandArguments.Empty, source, cancellationToken);
        _events.Publish(new CommandExecuted(commandId ?? string.Empty, source, result.Outcome));
        return result;
    }

    /**
    * <summary>
    * Whether a command must wait for the open dialog to close before the user can run it.
    * </summary>
    * <param name="definition">The command.</param>
    * <returns>True while a dialog is open and the command is not available in dialogs.</returns>
    */
    private bool WaitsForDialog(CommandDefinition definition)
    {
        return !definition.AvailableInDialogs && _context.GetValue(DialogOpenKey) is true;
    }

    /**
    * <summary>
    * Finds, checks, and runs a command.
    * </summary>
    * <param name="commandId">The command's id.</param>
    * <param name="arguments">Its arguments.</param>
    * <param name="source">Where it was invoked from.</param>
    * <param name="cancellationToken">Cancels it.</param>
    * <returns>How the run ended.</returns>
    */
    private async Task<CommandResult> RunAsync(string commandId, CommandArguments arguments, CommandSource source, CancellationToken cancellationToken)
    {
        if (!_registry.TryGetRegistered(commandId, out RegisteredCommand? command))
        {
            return Refuse(CommandOutcome.NotFound, NotificationSeverity.Error, $"There is no command '{commandId}'.", source: null);
        }

        CommandDefinition definition = command.Definition;
        if (!command.Enablement.Evaluate(_context) || (source != CommandSource.Program && WaitsForDialog(definition)))
        {
            return Refuse(CommandOutcome.Disabled, NotificationSeverity.Information, $"{definition.DisplayName} is not available here.", definition.DisplayName);
        }

        if (!ArgumentBinder.TryBind(definition, arguments, out CommandArguments bound, out string error))
        {
            return Refuse(CommandOutcome.InvalidArguments, NotificationSeverity.Error, error, definition.DisplayName);
        }

        LogRunning(commandId, source);
        long started = Stopwatch.GetTimestamp();
        try
        {
            // No ConfigureAwait(false): the rest of the command stays on the caller's context
            await definition.Handler(new CommandInvocation(definition, bound, source), cancellationToken);
            long milliseconds = (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            LogFinished(commandId, milliseconds);
            return CommandResult.Success;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            LogCanceled(commandId);
            return new CommandResult(CommandOutcome.Canceled);
        }
        catch (CommandException exception)
        {
            // An expected failure: the message is for the user, and the stack trace is noise
            LogDeclined(commandId, exception.Message);
            _notifications.Post(NotificationSeverity.Warning, exception.Message, definition.DisplayName);
            return new CommandResult(CommandOutcome.Failed, exception.Message, exception);
        }
        catch (Exception exception)
        {
            string message = $"{definition.DisplayName} failed: {exception.Message} (details are in the log).";
            LogFailed(commandId, exception);
            _notifications.Post(NotificationSeverity.Error, message, definition.DisplayName);
            return new CommandResult(CommandOutcome.Failed, message, exception);
        }
    }

    /**
    * <summary>
    * Reports a command that did not run.
    * </summary>
    * <param name="outcome">Why.</param>
    * <param name="severity">How the user is told.</param>
    * <param name="message">What the user is told.</param>
    * <param name="source">What the notification is about.</param>
    * <returns>The result.</returns>
    */
    private CommandResult Refuse(CommandOutcome outcome, NotificationSeverity severity, string message, string? source)
    {
        _notifications.Post(severity, message, source);
        return new CommandResult(outcome, message);
    }

    /**
    * <summary>Logs a command starting.</summary>
    * <param name="commandId">The command.</param>
    * <param name="source">Where it was invoked from.</param>
    */
    [LoggerMessage(Level = LogLevel.Debug, Message = "Running {CommandId} from {Source}")]
    private partial void LogRunning(string commandId, CommandSource source);

    /**
    * <summary>Logs a command that finished.</summary>
    * <param name="commandId">The command.</param>
    * <param name="milliseconds">How long it took.</param>
    */
    [LoggerMessage(Level = LogLevel.Debug, Message = "{CommandId} finished after {Milliseconds} ms")]
    private partial void LogFinished(string commandId, long milliseconds);

    /**
    * <summary>Logs a canceled command.</summary>
    * <param name="commandId">The command.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "{CommandId} was canceled")]
    private partial void LogCanceled(string commandId);

    /**
    * <summary>Logs a command that reported an expected failure.</summary>
    * <param name="commandId">The command.</param>
    * <param name="reason">Its message.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "{CommandId} did not complete: {Reason}")]
    private partial void LogDeclined(string commandId, string reason);

    /**
    * <summary>Logs a command that threw.</summary>
    * <param name="commandId">The command.</param>
    * <param name="exception">What it threw.</param>
    */
    [LoggerMessage(Level = LogLevel.Error, Message = "{CommandId} failed")]
    private partial void LogFailed(string commandId, Exception exception);
}

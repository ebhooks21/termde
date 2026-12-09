/**
* CommandResult.cs
* Author: Eric Hooks, 2026
* Purpose: How a command run ended, returned to the caller and announced on the event bus.
*/

namespace Termde.Sdk.Commands;

/**
* <summary>
* How a command run ended.
* </summary>
*/
public enum CommandOutcome
{
    /** <summary>The command ran and finished.</summary> */
    Succeeded,

    /** <summary>No command has the id.</summary> */
    NotFound,

    /** <summary>The command does not apply in the current context (its enablement condition is false).</summary> */
    Disabled,

    /** <summary>An argument is missing, unknown, or of the wrong type; the command did not run.</summary> */
    InvalidArguments,

    /** <summary>The command ran and failed.</summary> */
    Failed,

    /** <summary>The command was canceled before it finished.</summary> */
    Canceled,
}

/**
* <summary>
* The result of <see cref="ICommandDispatcher.ExecuteAsync"/>. Running a command never
* throws: every failure is a result, and the user has already been told about it.
* </summary>
* <param name="Outcome">How the run ended.</param>
* <param name="Message">What went wrong, as told to the user; null on success and cancellation.</param>
* <param name="Exception">The exception the command threw, if it failed with one.</param>
*/
public sealed record CommandResult(CommandOutcome Outcome, string? Message = null, Exception? Exception = null)
{
    /** <summary>The result of a command that ran and finished.</summary> */
    public static CommandResult Success { get; } = new(CommandOutcome.Succeeded);

    /** <summary>True when the command ran and finished.</summary> */
    public bool Succeeded => Outcome == CommandOutcome.Succeeded;
}

/**
* <summary>
* Published on the event bus after every command run, whatever its outcome.
* </summary>
* <param name="CommandId">The id that was invoked.</param>
* <param name="Source">Where it was invoked from.</param>
* <param name="Outcome">How the run ended.</param>
*/
public sealed record CommandExecuted(string CommandId, CommandSource Source, CommandOutcome Outcome);

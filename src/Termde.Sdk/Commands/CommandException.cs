/**
* CommandException.cs
* Author: Eric Hooks, 2026
* Purpose: The exception a command throws when it cannot do what was asked for a reason the
* user should simply be told, such as "The file is read-only".
*/

namespace Termde.Sdk.Commands;

/**
* <summary>
* Thrown by a command handler to report an expected failure. The user sees the message as
* a warning, without the "failed" wording and log reference that an unexpected exception
* gets, and the log records it without a stack trace.
* </summary>
*/
public class CommandException : Exception
{
    /**
    * <summary>
    * Creates the exception without a message.
    * </summary>
    */
    public CommandException()
    {
    }

    /**
    * <summary>
    * Creates the exception.
    * </summary>
    * <param name="message">What the user is told, as a complete sentence.</param>
    */
    public CommandException(string message)
        : base(message)
    {
    }

    /**
    * <summary>
    * Creates the exception with the error that caused it.
    * </summary>
    * <param name="message">What the user is told, as a complete sentence.</param>
    * <param name="innerException">The underlying error, kept for the log.</param>
    */
    public CommandException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

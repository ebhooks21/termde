/**
* TextTooLongException.cs
* Author: Eric Hooks, 2026
* Purpose: The error for text longer than a buffer can hold, so opening a file can tell the
* user why it cannot be opened.
*/

namespace Termde.Core.Text;

/**
* <summary>
* Thrown when text is longer than <see cref="int.MaxValue"/> characters, the most a buffer holds.
* </summary>
*/
public sealed class TextTooLongException : InvalidOperationException
{
    /**
    * <summary>
    * Creates the error.
    * </summary>
    */
    public TextTooLongException()
        : base($"The text is longer than {int.MaxValue:N0} characters, the most a buffer holds.")
    {
    }

    /**
    * <summary>
    * Creates the error with a message.
    * </summary>
    * <param name="message">The message.</param>
    */
    public TextTooLongException(string message)
        : base(message)
    {
    }

    /**
    * <summary>
    * Creates the error with a message and its cause.
    * </summary>
    * <param name="message">The message.</param>
    * <param name="innerException">The cause.</param>
    */
    public TextTooLongException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

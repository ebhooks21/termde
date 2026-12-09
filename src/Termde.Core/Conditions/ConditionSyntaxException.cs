/**
* ConditionSyntaxException.cs
* Author: Eric Hooks, 2026
* Purpose: The error for a condition that cannot be parsed, with the position of the problem
* so configuration errors can point at it.
*/

namespace Termde.Core.Conditions;

/**
* <summary>
* A condition is not valid.
* </summary>
*/
public sealed class ConditionSyntaxException : FormatException
{
    /**
    * <summary>
    * Creates the exception without details.
    * </summary>
    */
    public ConditionSyntaxException()
        : this("The condition is not valid.")
    {
    }

    /**
    * <summary>
    * Creates the exception with a message.
    * </summary>
    * <param name="message">What is wrong.</param>
    */
    public ConditionSyntaxException(string message)
        : base(message)
    {
        Condition = string.Empty;
    }

    /**
    * <summary>
    * Creates the exception with a message and the error that caused it.
    * </summary>
    * <param name="message">What is wrong.</param>
    * <param name="innerException">The cause.</param>
    */
    public ConditionSyntaxException(string message, Exception innerException)
        : base(message, innerException)
    {
        Condition = string.Empty;
    }

    /**
    * <summary>
    * Creates the exception for a problem at a position in a condition.
    * </summary>
    * <param name="problem">What is wrong, such as "Expected a context key".</param>
    * <param name="condition">The whole condition.</param>
    * <param name="position">Where the problem is, counted from 0.</param>
    */
    public ConditionSyntaxException(string problem, string condition, int position)
        : base($"{problem} at column {position + 1} of \"{condition}\".")
    {
        Condition = condition;
        Position = position;
    }

    /** <summary>The condition that could not be parsed.</summary> */
    public string Condition { get; }

    /** <summary>Where the problem is, counted from 0.</summary> */
    public int Position { get; }
}

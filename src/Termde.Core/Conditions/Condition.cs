/**
* Condition.cs
* Author: Eric Hooks, 2026
* Purpose: Conditions on context keys, such as "editor has focus and Vim mode is off" or
* "projectType == dotnet", which decide when commands, key bindings, and menu items apply.
*/

using System.Globalization;
using Termde.Sdk.Context;

namespace Termde.Core.Conditions;

/**
* <summary>
* A parsed condition. The language:
* <list type="bullet">
* <item><c>key</c>: true when the key is true, a non-empty string, or a non-zero number; a missing key is false.</item>
* <item><c>key == value</c> and <c>key != value</c>: compares the key's value, as text, with a value written
* bare (<c>projectType == dotnet</c>) or quoted (<c>language == 'c#'</c>); true and false
* compare as "true" and "false". A missing key equals nothing.</item>
* <item><c>!</c>, <c>&amp;&amp;</c>, <c>||</c> (in that order of precedence), parentheses, and the constants <c>true</c> and <c>false</c>.</item>
* </list>
* An empty condition is always true. Conditions are parsed once, when the command or
* binding is registered, and evaluated whenever it is needed.
* </summary>
*/
public sealed class Condition
{
    /** <summary>Evaluates the parsed expression.</summary> */
    private readonly Func<IContextKeys, bool> _evaluate;

    /**
    * <summary>
    * Creates a condition.
    * </summary>
    * <param name="text">The condition as written.</param>
    * <param name="evaluate">Evaluates it.</param>
    */
    internal Condition(string text, Func<IContextKeys, bool> evaluate)
    {
        Text = text;
        _evaluate = evaluate;
    }

    /** <summary>The condition that is always true.</summary> */
    public static Condition Always { get; } = new(string.Empty, _ => true);

    /** <summary>The condition as written; empty for <see cref="Always"/>.</summary> */
    public string Text { get; }

    /**
    * <summary>
    * Parses a condition.
    * </summary>
    * <param name="text">The condition; null, empty, or blank means <see cref="Always"/>.</param>
    * <returns>The condition.</returns>
    * <exception cref="ConditionSyntaxException">The condition is not valid; the message says where and why.</exception>
    */
    public static Condition Parse(string? text)
    {
        return string.IsNullOrWhiteSpace(text) ? Always : new Condition(text, new ConditionParser(text).Parse());
    }

    /**
    * <summary>
    * Evaluates the condition against the current context keys.
    * </summary>
    * <param name="context">The context keys.</param>
    * <returns>True when the condition holds.</returns>
    */
    public bool Evaluate(IContextKeys context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return _evaluate(context);
    }

    /**
    * <summary>
    * Returns the condition as written.
    * </summary>
    * <returns><see cref="Text"/>.</returns>
    */
    public override string ToString()
    {
        return Text;
    }

    /**
    * <summary>
    * Whether a value counts as true on its own.
    * </summary>
    * <param name="value">A context key's value, or null.</param>
    * <returns>True for true, a non-empty string, or a non-zero number.</returns>
    */
    internal static bool IsTruthy(object? value)
    {
        return value switch
        {
            null => false,
            bool flag => flag,
            string text => text.Length > 0,
            long number => number != 0,
            _ => true,
        };
    }

    /**
    * <summary>
    * Converts a value to the text it is compared as.
    * </summary>
    * <param name="value">A context key's value (not null).</param>
    * <returns>"true" or "false" for booleans, the number in invariant form, or the string itself.</returns>
    */
    internal static string AsText(object value)
    {
        return value switch
        {
            bool flag => flag ? "true" : "false",
            string text => text,
            _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty,
        };
    }
}

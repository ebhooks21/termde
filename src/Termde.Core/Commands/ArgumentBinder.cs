/**
* ArgumentBinder.cs
* Author: Eric Hooks, 2026
* Purpose: Checks the arguments given to a command against its parameters and converts them
* to the parameters' types, explaining every problem in one message; and checks one argument
* typed as text, as the command palette's prompts do.
*/

using System.Globalization;
using Termde.Sdk.Commands;

namespace Termde.Core.Commands;

/**
* <summary>
* Matches arguments to parameters. Arguments come from many places in different forms: a
* key binding in the configuration file (numbers and booleans), the Vim command line and
* palette prompts (always text), and code; after binding, every value has its parameter's
* type: string, long, or bool.
* </summary>
*/
internal static class ArgumentBinder
{
    /**
    * <summary>
    * Checks and converts arguments.
    * </summary>
    * <param name="command">The command.</param>
    * <param name="arguments">The arguments given.</param>
    * <param name="bound">The converted arguments, when they are valid.</param>
    * <param name="error">Every problem, as one message, when they are not.</param>
    * <returns>True when the arguments are valid.</returns>
    */
    public static bool TryBind(CommandDefinition command, CommandArguments arguments, out CommandArguments bound, out string error)
    {
        if (TryBind(command, arguments, out bound, out IReadOnlyList<string> problems))
        {
            error = string.Empty;
            return true;
        }

        error = $"{command.DisplayName} could not run: {string.Join(" ", problems)}";
        return false;
    }

    /**
    * <summary>
    * Checks and converts arguments, giving each problem separately.
    * </summary>
    * <param name="command">The command.</param>
    * <param name="arguments">The arguments given.</param>
    * <param name="bound">The converted arguments, when they are valid.</param>
    * <param name="problems">Every problem, each a sentence about the command ("It takes no arguments, ..."); empty when they are valid.</param>
    * <returns>True when the arguments are valid.</returns>
    */
    public static bool TryBind(CommandDefinition command, CommandArguments arguments, out CommandArguments bound, out IReadOnlyList<string> problems)
    {
        List<string> found = [];
        problems = found;
        Dictionary<string, object> values = new(StringComparer.Ordinal);
        Dictionary<string, CommandParameter> parameters = command.Parameters.ToDictionary(parameter => parameter.Name, StringComparer.Ordinal);

        foreach (string name in arguments.Names.Order(StringComparer.Ordinal))
        {
            arguments.TryGetValue(name, out object? value);
            if (!parameters.TryGetValue(name, out CommandParameter? parameter))
            {
                found.Add(parameters.Count == 0
                    ? $"It takes no arguments, but was given '{name}'."
                    : $"It has no argument '{name}'; it takes {string.Join(", ", parameters.Keys)}.");
            }
            else if (TryConvert(value!, parameter.Kind, out object converted))
            {
                values[name] = converted;
            }
            else
            {
                found.Add($"The argument '{name}' must be {Describe(parameter.Kind)}, not '{value}'.");
            }
        }

        foreach (CommandParameter parameter in command.Parameters.Where(parameter => parameter.IsRequired && !arguments.Contains(parameter.Name)))
        {
            found.Add($"The argument '{parameter.Name}' is required ({parameter.Description}).");
        }

        if (found.Count > 0)
        {
            bound = CommandArguments.Empty;
            return false;
        }

        bound = values.Count == 0 ? CommandArguments.Empty : new CommandArguments(values);
        return true;
    }

    /**
    * <summary>
    * Checks an argument typed as text for a parameter, as a prompt does while it is typed.
    * </summary>
    * <param name="parameter">The parameter.</param>
    * <param name="text">The text typed.</param>
    * <returns>What is wrong with it, such as "Enter a whole number."; null when it fits.</returns>
    */
    public static string? Check(CommandParameter parameter, string text)
    {
        ArgumentNullException.ThrowIfNull(parameter);
        ArgumentNullException.ThrowIfNull(text);
        return TryConvert(text, parameter.Kind, out _) ? null : $"Enter {Describe(parameter.Kind)}.";
    }

    /**
    * <summary>
    * Describes what a parameter type takes, for a prompt's placeholder.
    * </summary>
    * <param name="kind">The parameter type.</param>
    * <returns>Such as "a whole number"; null for text, which takes anything.</returns>
    */
    public static string? Hint(CommandParameterKind kind)
    {
        return kind == CommandParameterKind.Text ? null : Describe(kind);
    }

    /**
    * <summary>
    * Converts a value to a parameter type.
    * </summary>
    * <param name="value">The value given.</param>
    * <param name="kind">The parameter type.</param>
    * <param name="converted">The converted value.</param>
    * <returns>True when the value fits the type.</returns>
    */
    private static bool TryConvert(object value, CommandParameterKind kind, out object converted)
    {
        object? result = kind switch
        {
            CommandParameterKind.Text => value switch
            {
                string text => text,
                bool flag => flag ? "true" : "false",
                long or int or double => Convert.ToString(value, CultureInfo.InvariantCulture),
                _ => null,
            },
            CommandParameterKind.WholeNumber => value switch
            {
                long number => number,
                int number => (long)number,
                string text when long.TryParse(text.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long number) => number,
                _ => null,
            },
            CommandParameterKind.Boolean => value switch
            {
                bool flag => flag,
                string text when bool.TryParse(text.Trim(), out bool flag) => flag,
                _ => null,
            },
            _ => null,
        };

        converted = result!;
        return result is not null;
    }

    /**
    * <summary>
    * Describes a parameter type for an error message.
    * </summary>
    * <param name="kind">The type.</param>
    * <returns>"text", "a whole number", or "true or false".</returns>
    */
    private static string Describe(CommandParameterKind kind)
    {
        return kind switch
        {
            CommandParameterKind.WholeNumber => "a whole number",
            CommandParameterKind.Boolean => "true or false",
            _ => "text",
        };
    }
}

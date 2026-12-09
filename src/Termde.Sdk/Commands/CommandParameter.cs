/**
* CommandParameter.cs
* Author: Eric Hooks, 2026
* Purpose: Describes one argument a command takes, so arguments from key bindings, the Vim
* command line, the command palette, and code can be checked and converted the same way.
*/

namespace Termde.Sdk.Commands;

/**
* <summary>
* The type of a command argument. Arguments typed as text (on the Vim command line or in a
* palette prompt) are converted to the parameter's type.
* </summary>
*/
public enum CommandParameterKind
{
    /** <summary>Any text. Numbers and true or false are accepted and converted to text.</summary> */
    Text,

    /** <summary>A whole number (stored as a 64-bit integer). Text is accepted when it is a number, such as "42".</summary> */
    WholeNumber,

    /** <summary>True or false. The text "true" and "false" is accepted, in any case.</summary> */
    Boolean,
}

/**
* <summary>
* One argument a command takes.
* </summary>
* <param name="Name">The argument's name: a lowercase letter followed by letters and digits, such as "line" or "createIfMissing".</param>
* <param name="Kind">Its type.</param>
* <param name="Description">What it means, for prompts and help.</param>
* <param name="IsRequired">True when the command cannot run without it.</param>
*/
public sealed record CommandParameter(string Name, CommandParameterKind Kind, string Description, bool IsRequired = false);

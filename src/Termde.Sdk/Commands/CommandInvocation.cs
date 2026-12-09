/**
* CommandInvocation.cs
* Author: Eric Hooks, 2026
* Purpose: What a command handler receives: the command, its checked arguments, and where
* the user invoked it from.
*/

namespace Termde.Sdk.Commands;

/**
* <summary>
* Where a command was invoked from. Handlers rarely need it; it is logged and reported in
* <see cref="CommandExecuted"/>, so features such as "recently used commands" can count
* only what the user did.
* </summary>
*/
public enum CommandSource
{
    /** <summary>Code: another command, a feature, or a plugin.</summary> */
    Program,

    /** <summary>A key binding.</summary> */
    KeyBinding,

    /** <summary>A menu item.</summary> */
    Menu,

    /** <summary>The command palette.</summary> */
    Palette,

    /** <summary>The Vim command line (EX commands).</summary> */
    CommandLine,

    /** <summary>A mouse action, such as clicking a tab or an icon bar button.</summary> */
    Mouse,
}

/**
* <summary>
* One run of a command.
* </summary>
* <param name="Command">The command being run.</param>
* <param name="Arguments">Its arguments, checked and converted to the parameters' types.</param>
* <param name="Source">Where it was invoked from.</param>
*/
public sealed record CommandInvocation(CommandDefinition Command, CommandArguments Arguments, CommandSource Source);

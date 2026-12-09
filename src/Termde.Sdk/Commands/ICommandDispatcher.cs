/**
* ICommandDispatcher.cs
* Author: Eric Hooks, 2026
* Purpose: Declares how commands are run: by id, with arguments, from anywhere in termde,
* with every failure reported to the user instead of thrown.
*/

namespace Termde.Sdk.Commands;

/**
* <summary>
* Runs commands. Key bindings, menus, the command palette, the Vim command line, mouse
* actions, and plugins all run commands through it.
* </summary>
*/
public interface ICommandDispatcher
{
    /**
    * <summary>
    * Checks whether a command exists and applies in the current context, for example to
    * disable a menu item or leave a command out of the command palette.
    * </summary>
    * <param name="commandId">The command's id.</param>
    * <returns>True when the command can run now.</returns>
    */
    bool IsEnabled(string commandId);

    /**
    * <summary>
    * Runs a command: finds it, checks that it applies, checks and converts its arguments,
    * and runs its handler. This method never throws. When the command does not run or
    * fails, the user is told through a notification and the result says what happened.
    * </summary>
    * <param name="commandId">The command's id.</param>
    * <param name="arguments">Its arguments, or null for none.</param>
    * <param name="source">Where the user invoked it from.</param>
    * <param name="cancellationToken">Cancels a long-running command.</param>
    * <returns>How the run ended.</returns>
    */
    Task<CommandResult> ExecuteAsync(
        string commandId,
        CommandArguments? arguments = null,
        CommandSource source = CommandSource.Program,
        CancellationToken cancellationToken = default);
}

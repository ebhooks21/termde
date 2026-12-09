/**
* ICommandRegistry.cs
* Author: Eric Hooks, 2026
* Purpose: Declares the registry every command is added to, by built-in features and by
* plugins, and that the command palette, menus, and key maps read.
*/

using System.Diagnostics.CodeAnalysis;

namespace Termde.Sdk.Commands;

/**
* <summary>
* All commands, by id. Safe to use from any thread.
* </summary>
*/
public interface ICommandRegistry
{
    /**
    * <summary>
    * Every registered command, sorted by category and then title.
    * </summary>
    */
    IReadOnlyList<CommandDefinition> Commands { get; }

    /**
    * <summary>
    * Adds a command. The id, title, category, parameters, and enablement condition are
    * checked first, so a mistake is reported when the command is registered rather than
    * when the user first runs it.
    * </summary>
    * <param name="command">The command.</param>
    * <returns>Removes the command again when disposed (for plugins that are turned off).</returns>
    * <exception cref="ArgumentException">The command is not valid; the message says why.</exception>
    * <exception cref="InvalidOperationException">A command with the same id is already registered.</exception>
    */
    IDisposable Register(CommandDefinition command);

    /**
    * <summary>
    * Finds a command.
    * </summary>
    * <param name="id">The command's id.</param>
    * <param name="command">The command, or null when there is none with that id.</param>
    * <returns>True when the command exists.</returns>
    */
    bool TryGetCommand(string id, [NotNullWhen(true)] out CommandDefinition? command);
}

/**
* <summary>
* A source of built-in commands. Each feature implements one and registers it as a service;
* termde registers all of their commands when it starts.
* </summary>
*/
public interface ICommandContributor
{
    /**
    * <summary>
    * The feature's commands.
    * </summary>
    * <returns>The commands to register.</returns>
    */
    IEnumerable<CommandDefinition> GetCommands();
}

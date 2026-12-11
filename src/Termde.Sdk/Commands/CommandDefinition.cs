/**
* CommandDefinition.cs
* Author: Eric Hooks, 2026
* Purpose: Describes a command: its id, the title shown in the command palette and menus,
* its category, when it applies (and whether the user can run it while a dialog is open),
* the arguments it takes, and the code that runs it.
*/

namespace Termde.Sdk.Commands;

/**
* <summary>
* Runs a command.
* </summary>
* <param name="invocation">The command, its checked arguments, and where it was invoked from.</param>
* <param name="cancellationToken">Canceled when the user cancels a long-running command.</param>
* <returns>A task that completes when the command is done.</returns>
* <exception cref="CommandException">The command cannot do what was asked; the message is shown to the user as is.</exception>
*/
public delegate ValueTask CommandHandler(CommandInvocation invocation, CancellationToken cancellationToken);

/**
* <summary>
* A command. Everything the user can do is a command, whether it is started by a key
* binding, a menu item, the command palette, a Vim command line, the mouse, or a plugin.
* </summary>
*/
public sealed record CommandDefinition
{
    /**
    * <summary>
    * The command's unique id: two or more dot-separated words, each starting with a
    * lowercase letter and continuing with letters and digits, such as "file.save",
    * "buffer.next", or "vcs.commit". Key bindings and configuration refer to it.
    * </summary>
    */
    public required string Id { get; init; }

    /**
    * <summary>
    * What the command does, in a few words, such as "Save" or "Next Buffer".
    * </summary>
    */
    public required string Title { get; init; }

    /**
    * <summary>
    * The group it belongs to, such as "File", "View", or "Git"; the command palette shows
    * "Category: Title".
    * </summary>
    */
    public required string Category { get; init; }

    /**
    * <summary>
    * The code that runs the command.
    * </summary>
    */
    public required CommandHandler Handler { get; init; }

    /**
    * <summary>
    * When the command applies, as a condition on context keys (such as
    * "editorFocus &amp;&amp; !vimMode" or "projectType == dotnet"); null or empty means always. A
    * command that does not apply is left out of the command palette, disabled in menus,
    * and refused when invoked.
    * </summary>
    */
    public string? Enablement { get; init; }

    /**
    * <summary>
    * Whether the user can run the command while a dialog is open. A dialog is modal: while
    * one is open (the context key "dialogOpen"), the user can run only its own commands, so
    * the others are disabled for keys, menus, and the mouse; a program can still run them.
    * The dialogs' commands set it.
    * </summary>
    */
    public bool AvailableInDialogs { get; init; }

    /**
    * <summary>
    * The arguments the command takes. Arguments are passed by name and checked against
    * these before the handler runs.
    * </summary>
    */
    public IReadOnlyList<CommandParameter> Parameters { get; init; } = [];

    /**
    * <summary>
    * The name shown in the command palette and in messages: "Category: Title".
    * </summary>
    */
    public string DisplayName => $"{Category}: {Title}";

    /**
    * <summary>
    * Wraps code that finishes at once (most commands: moving the cursor, switching a mode)
    * as a <see cref="CommandHandler"/>.
    * </summary>
    * <param name="action">The code.</param>
    * <returns>The handler.</returns>
    */
    public static CommandHandler Run(Action<CommandInvocation> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        return (invocation, _) =>
        {
            action(invocation);
            return ValueTask.CompletedTask;
        };
    }
}

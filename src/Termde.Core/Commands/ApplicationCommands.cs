/**
* ApplicationCommands.cs
* Author: Eric Hooks, 2026
* Purpose: The commands that concern termde as a whole, their default key bindings, and their
* menu items; for now, quitting, which first asks whether to save unsaved changes.
*/

using Termde.Core.Editors;
using Termde.Sdk.Commands;
using Termde.Sdk.Events;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Views;

namespace Termde.Core.Commands;

/**
* <summary>
* Contributes the application commands, their default key bindings, and their menu items.
* </summary>
* <param name="events">Announces the quit request to the frontend.</param>
* <param name="files">Asks whether to save unsaved changes before quitting; null to quit without asking.</param>
*/
public sealed class ApplicationCommands(IEventBus events, FileActions? files = null) : ICommandContributor, IKeyBindingContributor, IMenuContributor
{
    /** <summary>The id of the quit command.</summary> */
    public const string QuitId = "app.quit";

    /** <inheritdoc/> */
    public IEnumerable<CommandDefinition> GetCommands()
    {
        yield return new CommandDefinition
        {
            Id = QuitId,
            Title = "Quit",
            Category = "File",

            Handler = QuitAsync,
        };
    }

    /**
    * <summary>
    * Quits, once the user has saved or given up any unsaved changes; Cancel keeps termde
    * open. Asking never throws, so the frontend's fallback for a quit command that fails
    * cannot quit past the question.
    * </summary>
    * <param name="invocation">Not used.</param>
    * <param name="cancellationToken">Takes the question back.</param>
    * <returns>A task that completes when termde was asked to quit, or not.</returns>
    */
    private async ValueTask QuitAsync(CommandInvocation invocation, CancellationToken cancellationToken)
    {
        if (files is null || await files.ConfirmQuitAsync(cancellationToken))
        {
            events.Publish(new QuitRequested());
        }
    }

    /** <inheritdoc/> */
    public IEnumerable<KeyBindingDefinition> GetKeyBindings()
    {
        yield return new KeyBindingDefinition { Keys = "ctrl+q", Command = QuitId };
    }

    /** <inheritdoc/> */
    public IEnumerable<MenuItemDefinition> GetMenuItems()
    {
        yield return new MenuItemDefinition { Menu = Menus.File, Command = QuitId, Group = 90 };
    }
}

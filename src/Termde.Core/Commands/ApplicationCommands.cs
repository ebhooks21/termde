/**
* ApplicationCommands.cs
* Author: Eric Hooks, 2026
* Purpose: The commands that concern termde as a whole, their default key bindings, and their
* menu items; for now, quitting.
*/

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
*/
public sealed class ApplicationCommands(IEventBus events) : ICommandContributor, IKeyBindingContributor, IMenuContributor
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

            // Checking for unsaved changes comes first once there are buffers (Phase 4)
            Handler = CommandDefinition.Run(_ => events.Publish(new QuitRequested())),
        };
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

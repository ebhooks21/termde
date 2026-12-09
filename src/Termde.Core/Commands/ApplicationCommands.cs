/**
* ApplicationCommands.cs
* Author: Eric Hooks, 2026
* Purpose: The commands that concern termde as a whole, and their default key bindings; for
* now, quitting.
*/

using Termde.Sdk.Commands;
using Termde.Sdk.Events;
using Termde.Sdk.Keymaps;

namespace Termde.Core.Commands;

/**
* <summary>
* Contributes the application commands and their default key bindings.
* </summary>
* <param name="events">Announces the quit request to the frontend.</param>
*/
public sealed class ApplicationCommands(IEventBus events) : ICommandContributor, IKeyBindingContributor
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
}

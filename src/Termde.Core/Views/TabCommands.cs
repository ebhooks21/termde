/**
* TabCommands.cs
* Author: Eric Hooks, 2026
* Purpose: The commands that cycle through the editor area's tabs and close the tab shown,
* which apply while a tab is open, the default keys for cycling (Ctrl+Left and Ctrl+Right,
* while the editor area has the focus), and their items in the File and View menus. The
* standard preset closes the tab with Ctrl+W; the mouse and the File menu close it in any
* preset.
*/

using Termde.Sdk.Commands;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Views;

namespace Termde.Core.Views;

/**
* <summary>
* Contributes the tab commands and their default key bindings.
* </summary>
* <param name="workbench">The workbench whose tabs they act on.</param>
*/
public sealed class TabCommands(Workbench workbench) : ICommandContributor, IKeyBindingContributor, IPresetKeyBindingContributor, IMenuContributor
{
    /** <summary>The id of the command that shows the next tab.</summary> */
    public const string NextId = "tabs.next";

    /** <summary>The id of the command that shows the previous tab.</summary> */
    public const string PreviousId = "tabs.previous";

    /** <summary>The id of the command that closes the tab shown.</summary> */
    public const string CloseId = "tabs.close";

    /** <summary>The commands' category.</summary> */
    private const string Category = "Tabs";

    /** <summary>When the default bindings hold: while the editor area has the focus.</summary> */
    private const string When = Workbench.EditorFocusKey;

    /** <inheritdoc/> */
    public IEnumerable<CommandDefinition> GetCommands()
    {
        yield return new CommandDefinition
        {
            Id = NextId,
            Title = "Next Tab",
            Category = Category,
            Enablement = Workbench.EditorHasTabsKey,
            Handler = CommandDefinition.Run(_ => workbench.NextTab(backward: false)),
        };
        yield return new CommandDefinition
        {
            Id = PreviousId,
            Title = "Previous Tab",
            Category = Category,
            Enablement = Workbench.EditorHasTabsKey,
            Handler = CommandDefinition.Run(_ => workbench.NextTab(backward: true)),
        };
        yield return new CommandDefinition
        {
            Id = CloseId,
            Title = "Close Tab",
            Category = Category,
            Enablement = Workbench.EditorHasTabsKey,
            Handler = CommandDefinition.Run(_ => workbench.CloseActiveTab()),
        };
    }

    /** <inheritdoc/> */
    public IEnumerable<KeyBindingDefinition> GetKeyBindings()
    {
        yield return new KeyBindingDefinition { Keys = "ctrl+right", Command = NextId, When = When };
        yield return new KeyBindingDefinition { Keys = "ctrl+left", Command = PreviousId, When = When };
    }

    /** <inheritdoc/> */
    public IEnumerable<KeyBindingDefinition> GetKeyBindings(string preset)
    {
        if (preset == KeymapPresets.Standard)
        {
            yield return new KeyBindingDefinition { Keys = "ctrl+w", Command = CloseId, When = When };
        }
    }

    /** <inheritdoc/> */
    public IEnumerable<MenuItemDefinition> GetMenuItems()
    {
        yield return new MenuItemDefinition { Menu = Menus.File, Command = CloseId, Group = 80 };
        yield return new MenuItemDefinition { Menu = Menus.View, Command = NextId, Group = 40, Order = 100 };
        yield return new MenuItemDefinition { Menu = Menus.View, Command = PreviousId, Group = 40, Order = 200 };
    }
}

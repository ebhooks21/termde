/**
* MenuCommands.cs
* Author: Eric Hooks, 2026
* Purpose: The commands that use the menus from the keyboard (opening a menu of the menu bar
* or the context menu of a tree, moving between menus and along an open menu's items, running
* the selected item, and closing the menu) and their default key bindings: F10 and Alt with a
* menu's letter open a menu, Shift+F10 the context menu, and the arrows, Enter, Space, and
* Escape work in it.
*/

using Termde.Sdk.Commands;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Views;

namespace Termde.Core.Views;

/**
* <summary>
* Contributes the menu commands and their default key bindings.
* </summary>
* <param name="workbench">The workbench whose menus they use.</param>
*/
public sealed class MenuCommands(IWorkbench workbench) : ICommandContributor, IKeyBindingContributor
{
    /** <summary>Opens a menu: the one named, or the first.</summary> */
    public const string OpenId = "menu.open";

    /** <summary>Closes the open menu.</summary> */
    public const string CloseId = "menu.close";

    /** <summary>Opens the menu to the right of the open one.</summary> */
    public const string NextId = "menu.next";

    /** <summary>Opens the menu to the left of the open one.</summary> */
    public const string PreviousId = "menu.previous";

    /** <summary>Moves the selection to the next item of the open menu.</summary> */
    public const string SelectNextId = "menu.selectNext";

    /** <summary>Moves the selection to the previous item of the open menu.</summary> */
    public const string SelectPreviousId = "menu.selectPrevious";

    /** <summary>Runs the selected item of the open menu.</summary> */
    public const string ActivateId = "menu.activate";

    /** <summary>Opens the context menu of the tree with the focus.</summary> */
    public const string OpenContextId = "menu.openContext";

    /** <summary>The parameter of <see cref="OpenId"/> that names the menu.</summary> */
    public const string MenuParameter = "menu";

    /** <summary>The category the commands are listed under.</summary> */
    private const string Category = "Menu";

    /** <summary>The condition of the commands that work in an open menu.</summary> */
    private const string MenuOpen = Workbench.MenuOpenKey;

    /** <inheritdoc/> */
    public IEnumerable<CommandDefinition> GetCommands()
    {
        yield return new CommandDefinition
        {
            Id = OpenId,
            Title = "Open Menu",
            Category = Category,
            Parameters = [new CommandParameter(MenuParameter, CommandParameterKind.Text, $"The id of the menu, one of {string.Join(", ", Menus.All.Select(menu => menu.Id))}; the first menu when left out.")],
            Handler = CommandDefinition.Run(invocation => Open(invocation.Arguments.GetText(MenuParameter))),
        };
        yield return new CommandDefinition
        {
            Id = OpenContextId,
            Title = "Open Context Menu",
            Category = Category,
            Enablement = Workbench.TreeFocusKey,
            Handler = CommandDefinition.Run(_ => workbench.OpenContextMenu()),
        };
        yield return Command(CloseId, "Close Menu", workbench.CloseMenu);
        yield return Command(NextId, "Next Menu", () => workbench.MoveMenu(1));
        yield return Command(PreviousId, "Previous Menu", () => workbench.MoveMenu(-1));
        yield return Command(SelectNextId, "Select Next Menu Item", () => workbench.MoveMenuSelection(1));
        yield return Command(SelectPreviousId, "Select Previous Menu Item", () => workbench.MoveMenuSelection(-1));
        yield return Command(ActivateId, "Run Selected Menu Item", () => workbench.ActivateMenuItem());
    }

    /** <inheritdoc/> */
    public IEnumerable<KeyBindingDefinition> GetKeyBindings()
    {
        yield return new KeyBindingDefinition { Keys = "f10", Command = OpenId, When = $"!{MenuOpen}" };
        yield return new KeyBindingDefinition { Keys = "f10", Command = CloseId, When = MenuOpen };

        yield return new KeyBindingDefinition { Keys = "shift+f10", Command = OpenContextId, When = Workbench.TreeFocusKey };

        // Alt with a menu's letter opens it, where the window manager and the terminal leave Alt free
        foreach (MenuDefinition menu in Menus.All)
        {
            yield return new KeyBindingDefinition
            {
                Keys = $"alt+{char.ToLowerInvariant(menu.Mnemonic)}",
                Command = OpenId,
                Arguments = CommandArguments.Empty.With(MenuParameter, menu.Id),
            };
        }

        yield return new KeyBindingDefinition { Keys = "escape", Command = CloseId, When = MenuOpen };
        yield return new KeyBindingDefinition { Keys = "right", Command = NextId, When = MenuOpen };
        yield return new KeyBindingDefinition { Keys = "left", Command = PreviousId, When = MenuOpen };
        yield return new KeyBindingDefinition { Keys = "down", Command = SelectNextId, When = MenuOpen };
        yield return new KeyBindingDefinition { Keys = "up", Command = SelectPreviousId, When = MenuOpen };
        yield return new KeyBindingDefinition { Keys = "enter", Command = ActivateId, When = MenuOpen };
        yield return new KeyBindingDefinition { Keys = "space", Command = ActivateId, When = MenuOpen };
    }

    /**
    * <summary>
    * Defines a command that works in an open menu.
    * </summary>
    * <param name="id">Its id.</param>
    * <param name="title">Its title.</param>
    * <param name="run">What it does.</param>
    * <returns>The command.</returns>
    */
    private static CommandDefinition Command(string id, string title, Action run)
    {
        return new CommandDefinition
        {
            Id = id,
            Title = title,
            Category = Category,
            Enablement = MenuOpen,
            Handler = CommandDefinition.Run(_ => run()),
        };
    }

    /**
    * <summary>
    * Opens a menu: the one named, or the first.
    * </summary>
    * <param name="id">The menu's id; null for the first menu.</param>
    * <exception cref="CommandException">No menu has the id, or the window is too short for the menu bar.</exception>
    */
    private void Open(string? id)
    {
        id ??= Menus.All[0].Id;
        if (!Menus.All.Any(menu => menu.Id == id))
        {
            throw new CommandException($"There is no menu '{id}': use one of {string.Join(", ", Menus.All.Select(menu => menu.Id))}.");
        }

        if (!workbench.OpenMenu(id))
        {
            throw new CommandException("The window is too short for the menu bar.");
        }
    }
}

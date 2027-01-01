/**
* MenuBar.cs
* Author: Eric Hooks, 2026
* Purpose: The menu bar's contracts: the menus it shows, the items features contribute (each
* runs a command), the context menus that open over a view, and what a snapshot of the menu
* bar holds, laid out in cells: the menus' titles across the top row and, while a menu is
* open, its rows in a box below its title, or where a context menu was asked for.
*/

using Termde.Sdk.Commands;

namespace Termde.Sdk.Views;

/**
* <summary>
* A menu of the menu bar.
* </summary>
* <param name="Id">Its id, which menu items name, such as "file".</param>
* <param name="Title">Its title, such as "File".</param>
* <param name="Mnemonic">The letter of its title that opens it with Alt, such as 'F' for Alt+F.</param>
*/
public sealed record MenuDefinition(string Id, string Title, char Mnemonic)
{
    /**
    * <summary>
    * Where the mnemonic is in the title: the first letter that matches it, ignoring case.
    * </summary>
    */
    public int MnemonicIndex => Title.IndexOf(Mnemonic.ToString(), StringComparison.OrdinalIgnoreCase);
}

/**
* <summary>
* The menus of the menu bar, which features add items to. The bar always shows all of them,
* in this order, so each stays where the user learned it, and a menu with no items yet
* says so. <see cref="Context"/> are the menus that open over a view instead.
* </summary>
*/
public static class Menus
{
    /** <summary>Files and tabs: opening, saving, closing, and quitting.</summary> */
    public const string File = "file";

    /** <summary>Changing text: undo, the clipboard, finding and replacing.</summary> */
    public const string Edit = "edit";

    /** <summary>What the window shows: views, panels, and bars.</summary> */
    public const string View = "view";

    /** <summary>The workspace and its settings.</summary> */
    public const string Workspace = "workspace";

    /** <summary>The code: finding a way around it, and changing it.</summary> */
    public const string Code = "code";

    /** <summary>Building the workspace's projects.</summary> */
    public const string Build = "build";

    /** <summary>Running and debugging.</summary> */
    public const string Run = "run";

    /** <summary>Version control.</summary> */
    public const string Vcs = "vcs";

    /** <summary>Tools that do not belong to another menu.</summary> */
    public const string Tools = "tools";

    /** <summary>Help and reference.</summary> */
    public const string Help = "help";

    /** <summary>The context menu of the Explorer, for the file or folder selected in it.</summary> */
    public const string Explorer = "explorer";

    /** <summary>The context menu of the Source Control view, for the changed file or the group of them selected in it.</summary> */
    public const string SourceControl = "sourceControl";

    /**
    * <summary>
    * The menus, in the order the bar shows them. Each mnemonic is a different letter.
    * </summary>
    */
    public static IReadOnlyList<MenuDefinition> All { get; } =
    [
        new(File, "File", 'F'),
        new(Edit, "Edit", 'E'),
        new(View, "View", 'V'),
        new(Workspace, "Workspace", 'W'),
        new(Code, "Code", 'C'),
        new(Build, "Build", 'B'),
        new(Run, "Run", 'R'),
        new(Vcs, "VCS", 'S'),
        new(Tools, "Tools", 'T'),
        new(Help, "Help", 'H'),
    ];

    /**
    * <summary>
    * The ids of the context menus, which a right click on a view opens there, as the command
    * <c>menu.openContext</c> does from the keyboard. A tree view's has the view's id.
    * </summary>
    */
    public static IReadOnlyList<string> Context { get; } = [Explorer, SourceControl];
}

/**
* <summary>
* An item of a menu: a command, shown with its title and its key binding, and disabled while
* the command does not apply. Features contribute items through
* <see cref="IMenuContributor"/>.
* </summary>
*/
public sealed record MenuItemDefinition
{
    /**
    * <summary>
    * The id of the menu it is in, one of <see cref="Menus"/>, such as "file" or the context
    * menu "explorer".
    * </summary>
    */
    public required string Menu { get; init; }

    /**
    * <summary>
    * The id of the command it runs.
    * </summary>
    */
    public required string Command { get; init; }

    /**
    * <summary>
    * The arguments the command runs with; null for none. The item shows the binding that
    * runs the command with the same arguments.
    * </summary>
    */
    public CommandArguments? Arguments { get; init; }

    /**
    * <summary>
    * What the item says; null for the command's title.
    * </summary>
    */
    public string? Title { get; init; }

    /**
    * <summary>
    * The group it is in: groups are shown lowest first, with a line between them.
    * </summary>
    */
    public int Group { get; init; }

    /**
    * <summary>
    * Where it is in its group, lowest first; items with the same order keep the order they
    * were added in.
    * </summary>
    */
    public int Order { get; init; }
}

/**
* <summary>
* A feature that adds items to the menus.
* </summary>
*/
public interface IMenuContributor
{
    /**
    * <summary>
    * Returns the feature's menu items.
    * </summary>
    * <returns>The items.</returns>
    */
    IEnumerable<MenuItemDefinition> GetMenuItems();
}

/**
* <summary>
* A menu's title in the menu bar, laid out in its row.
* </summary>
* <param name="Id">The menu's id.</param>
* <param name="Title">The menu's title, drawn one cell after <paramref name="Column"/>.</param>
* <param name="Mnemonic">Where the letter that opens it with Alt is in the title; -1 for none.</param>
* <param name="Column">The title's first cell: a space before the title.</param>
* <param name="Width">The cells it takes: the title with a space either side.</param>
*/
public sealed record MenuTitleView(string Id, string Title, int Mnemonic, int Column, int Width)
{
    /**
    * <summary>
    * The column after its last cell.
    * </summary>
    */
    public int Right => Column + Width;
}

/**
* <summary>
* What a row of an open menu is.
* </summary>
*/
public enum MenuRowKind
{
    /** <summary>An item, or the note that the menu has none.</summary> */
    Item,

    /** <summary>The line between two groups of items.</summary> */
    Separator,
}

/**
* <summary>
* A row of an open menu.
* </summary>
* <param name="Kind">An item or a separator.</param>
* <param name="Title">What the item says; empty for a separator.</param>
* <param name="Keys">The keys bound to the item's command, such as "ctrl+q"; empty when none are.</param>
* <param name="IsEnabled">Whether the item's command applies; false for a separator.</param>
* <param name="IsSelected">Whether the selection is on the item.</param>
*/
public sealed record MenuRowView(MenuRowKind Kind, string Title, string Keys, bool IsEnabled, bool IsSelected)
{
    /** <summary>The line between two groups of items.</summary> */
    public static MenuRowView Separator { get; } = new(MenuRowKind.Separator, string.Empty, string.Empty, false, false);
}

/**
* <summary>
* An open menu, laid out in cells: a box below its title, or where a context menu was asked
* for, with a row for each item and separator that fits.
* </summary>
* <param name="Id">The menu's id.</param>
* <param name="Bounds">The box, its border included. Row <c>i</c> of <paramref name="Rows"/> is drawn on the row <c>Bounds.Y + 1 + i</c>.</param>
* <param name="TitleColumn">Where the items' titles start.</param>
* <param name="KeysColumn">Where the items' keys start, one column after the widest title and a gap.</param>
* <param name="Rows">The rows shown, top first: all of them, or those around the selection when the window is too short.</param>
*/
public sealed record MenuView(string Id, CellRectangle Bounds, int TitleColumn, int KeysColumn, IReadOnlyList<MenuRowView> Rows);

/**
* <summary>
* The menu bar, laid out in its row: the titles that fit, and the open menu.
* </summary>
* <param name="Titles">The menus' titles that fit, left to right; when not all of them fit, those around the open menu.</param>
* <param name="Menu">The open menu, which may be a context menu, over a view rather than below a title; null when none is.</param>
*/
public sealed record MenuBarView(IReadOnlyList<MenuTitleView> Titles, MenuView? Menu)
{
    /** <summary>A menu bar with no titles and no open menu.</summary> */
    public static MenuBarView Empty { get; } = new([], null);
}

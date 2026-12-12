/**
* Workbench.Menus.cs
* Author: Eric Hooks, 2026
* Purpose: The workbench's menu bar and context menus: the items features add to the menus,
* the open menu and its selection, the mouse on the menu bar and the open menu, a context
* menu opened over a view, running the selected item's command, and laying the titles and the
* open menu out in cells.
*/

using Termde.Core.Text;
using Termde.Sdk.Commands;
using Termde.Sdk.Input;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Views;

namespace Termde.Core.Views;

/**
* <summary>
* The menu bar and context menu part of the <see cref="Workbench"/>.
* </summary>
*/
public sealed partial class Workbench
{
    /** <summary>Context key: true while a menu is open, when the context keys of the focus are all false.</summary> */
    public const string MenuOpenKey = "menuOpen";

    /** <summary>What an open menu with no items says.</summary> */
    public const string EmptyMenuText = "No items";

    /** <summary>The prefix of the menu's own commands, which leave the menu open when run from a key.</summary> */
    private const string MenuCommandPrefix = "menu.";

    /** <summary>The cells between an item's title and its keys.</summary> */
    private const int MenuKeysGap = 3;

    /** <summary>Every item added, in the order added.</summary> */
    private readonly List<MenuItemDefinition> _menuItems = [];

    /** <summary>Whether each item's command applied when the first menu opened.</summary> */
    private readonly Dictionary<MenuItemDefinition, bool> _menuItemsEnabled = new(ReferenceEqualityComparer.Instance);

    /** <summary>The id of the open menu, of the menu bar or a context menu; null when none is.</summary> */
    private string? _openMenu;

    /** <summary>The cell the open context menu is by; null when none is open, or a menu of the menu bar is.</summary> */
    private (int Column, int Row)? _contextCell;

    /** <summary>The index in the open menu's rows of the selected item; -1 when none is.</summary> */
    private int _menuSelection = -1;

    /** <summary>Whether a menu is open.</summary> */
    private bool IsMenuOpen => _openMenu is not null;

    /** <inheritdoc/> */
    public void AddMenuItem(MenuItemDefinition item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (IndexOfMenu(item.Menu) < 0 && !Menus.Context.Contains(item.Menu))
        {
            throw new ArgumentException($"There is no menu '{item.Menu}': use one of {string.Join(", ", Menus.All.Select(menu => menu.Id).Concat(Menus.Context))}.", nameof(item));
        }

        if (string.IsNullOrWhiteSpace(item.Command))
        {
            throw new ArgumentException($"An item of the menu '{item.Menu}' names no command.", nameof(item));
        }

        _menuItems.Add(item);
        if (IsMenuOpen)
        {
            Publish();
        }
    }

    /** <inheritdoc/> */
    public bool OpenMenu(string id)
    {
        if (IndexOfMenu(id) < 0 || IsDialogOpen)
        {
            return false;
        }

        CheckMenuItems();
        _openMenu = id;
        _contextCell = null;
        _menuSelection = FirstSelectable(BuildMenuRows(id));
        Relayout();
        if (!IsMenuOpen)
        {
            // The window is too short for the menu bar
            Publish();
            return false;
        }

        Publish();
        return true;
    }

    /** <inheritdoc/> */
    public bool OpenContextMenu(string id, int column, int row)
    {
        if (!Menus.Context.Contains(id) || IsDialogOpen || !_menuItems.Exists(item => item.Menu == id && _commands.TryGetCommand(item.Command, out _)))
        {
            return false;
        }

        CheckMenuItems();
        _openMenu = id;
        _contextCell = (column, row);
        _menuSelection = FirstSelectable(BuildMenuRows(id));

        // A menu bar the user hid goes again, if a menu of it was open
        Relayout();
        Publish();
        return true;
    }

    /** <inheritdoc/> */
    public bool OpenContextMenu()
    {
        if (FocusedTree() is not { } tree)
        {
            return false;
        }

        // By the selected item's name, or the panel's corner when the item is scrolled out of view
        CellRectangle content = _layout.Get(tree.Region).Content;
        int line = (tree.Selected?.Row ?? 0) - tree.TopLine;
        return OpenContextMenu(tree.Id, content.X + TreeIndent, content.Y + Math.Clamp(line, 0, Math.Max(0, content.Height - 1)));
    }

    /** <inheritdoc/> */
    public void CloseMenu()
    {
        if (!IsMenuOpen)
        {
            return;
        }

        ForgetMenu();
        Relayout();
        Publish();
    }

    /** <inheritdoc/> */
    public bool MoveMenu(int delta)
    {
        if (_openMenu is not { } open || IndexOfMenu(open) is not (>= 0 and int index))
        {
            return false;
        }

        int count = Menus.All.Count;
        return OpenMenu(Menus.All[(((index + delta) % count) + count) % count].Id);
    }

    /** <inheritdoc/> */
    public bool MoveMenuSelection(int delta)
    {
        if (_openMenu is not { } open)
        {
            return false;
        }

        List<MenuRow> rows = BuildMenuRows(open);
        int[] items = [.. Enumerable.Range(0, rows.Count).Where(index => rows[index].Item is not null)];
        if (items.Length == 0)
        {
            return false;
        }

        int at = Array.IndexOf(items, _menuSelection);
        int next = at < 0 ? (delta >= 0 ? 0 : items.Length - 1) : ((((at + delta) % items.Length) + items.Length) % items.Length);
        if (items[next] != _menuSelection)
        {
            _menuSelection = items[next];
            Publish();
        }

        return true;
    }

    /** <inheritdoc/> */
    public bool ActivateMenuItem()
    {
        if (_openMenu is not { } open || _menuSelection < 0)
        {
            return false;
        }

        MenuRow row = BuildMenuRows(open)[_menuSelection];
        if (row.Item is not { } item || !row.IsEnabled)
        {
            return false;
        }

        CloseMenu();

        // The dispatcher never throws, and reports failures itself
        _ = _dispatcher.ExecuteAsync(item.Command, item.Arguments, CommandSource.Menu);
        return true;
    }

    /**
    * <summary>
    * Handles a press of a mouse button or the wheel on the menu bar, or anywhere while a
    * menu is open. A click on a title opens its menu, or closes it when it is open; a click
    * on an enabled item runs it; while a menu is open, any other press closes it and does
    * nothing else, except a right click away from an open context menu, which opens the
    * context menu there, if there is one.
    * </summary>
    * <param name="mouse">The press.</param>
    * <returns>True when the press was handled here.</returns>
    */
    private bool PressMenu(MouseEvent mouse)
    {
        MenuBarView bar = _current.MenuBar;
        bool onBar = _layout.MenuBar.Bounds.Contains(mouse.Column, mouse.Row);
        if (!IsMenuOpen && !onBar)
        {
            return false;
        }

        bool onMenu = bar.Menu?.Bounds.Contains(mouse.Column, mouse.Row) == true;
        if (mouse.Button != MouseButton.Left)
        {
            bool elsewhere = mouse.Button == MouseButton.Right && _contextCell is not null && !onMenu && !onBar;
            CloseMenu();
            return !elsewhere;
        }

        if (onBar && !onMenu)
        {
            if (bar.Titles.FirstOrDefault(title => mouse.Column >= title.Column && mouse.Column < title.Right) is not { } title)
            {
                CloseMenu();
            }
            else if (bar.Menu?.Id == title.Id)
            {
                CloseMenu();
            }
            else
            {
                OpenMenu(title.Id);
            }

            return true;
        }

        if (onMenu && bar.Menu is { } menu && _openMenu is { } open)
        {
            // A click on the border, a line, or a disabled item does nothing
            int row = mouse.Row - menu.Bounds.Y - 1;
            int index = MenuTop(BuildMenuRows(open).Count, menu.Rows.Count) + row;
            bool inside = mouse.Column > menu.Bounds.X && mouse.Column < menu.Bounds.Right - 1;
            if (inside && row >= 0 && row < menu.Rows.Count && menu.Rows[row] is { Kind: MenuRowKind.Item, IsEnabled: true })
            {
                _menuSelection = index;
                ActivateMenuItem();
            }

            return true;
        }

        CloseMenu();
        return true;
    }

    /**
    * <summary>
    * Closes the open menu when a key ran a command other than the menu's own, such as a
    * global binding pressed while the menu was open.
    * </summary>
    * <param name="executed">The command run.</param>
    */
    private void CloseMenuAfter(CommandExecuted executed)
    {
        if (executed.Source == CommandSource.KeyBinding && !executed.CommandId.StartsWith(MenuCommandPrefix, StringComparison.Ordinal))
        {
            CloseMenu();
        }
    }

    /**
    * <summary>
    * Checks which items' commands apply where the focus is, as the first menu opens: while a
    * menu is open the context keys of the focus are false, so the items keep that answer.
    * </summary>
    */
    private void CheckMenuItems()
    {
        if (IsMenuOpen)
        {
            return;
        }

        _menuItemsEnabled.Clear();
        foreach (MenuItemDefinition item in _menuItems)
        {
            _menuItemsEnabled[item] = _dispatcher.IsEnabled(item.Command);
        }
    }

    /**
    * <summary>
    * Takes the open menu off the screen. The caller lays the window out again and publishes.
    * </summary>
    */
    private void ForgetMenu()
    {
        _openMenu = null;
        _contextCell = null;
        _menuSelection = -1;
    }

    /**
    * <summary>
    * Makes the menu bar's snapshot: the titles that fit in its row and the open menu, below
    * its title or by the cell a context menu was asked for.
    * </summary>
    * <returns>The menu bar; without titles while it is not on screen.</returns>
    */
    private MenuBarView BuildMenuBar()
    {
        CellRectangle bounds = _layout.MenuBar.Bounds;
        List<MenuTitleView> titles = _layout.MenuBar.IsShown ? LayOutMenuTitles(bounds) : [];
        MenuView? menu = null;
        if (_contextCell is { } cell && _openMenu is { } context)
        {
            menu = BuildMenu(context, cell.Column, cell.Row + 1, _windowRows, cell.Row);
        }
        else if (titles.Find(title => title.Id == _openMenu) is { } open)
        {
            menu = BuildMenu(open.Id, open.Column, bounds.Bottom, _windowRows - bounds.Bottom, above: null);
        }

        return titles.Count == 0 && menu is null ? MenuBarView.Empty : new MenuBarView(titles, menu);
    }

    /**
    * <summary>
    * Lays the menus' titles out from the left of the menu bar, each with a space either
    * side: all that fit, and when the open menu's title would not, those before it that fit
    * with it.
    * </summary>
    * <param name="bounds">The menu bar.</param>
    * <returns>The titles.</returns>
    */
    private List<MenuTitleView> LayOutMenuTitles(CellRectangle bounds)
    {
        IReadOnlyList<MenuDefinition> menus = Menus.All;
        int[] widths = [.. menus.Select(menu => TextCells.GetLineWidth(menu.Title, 1) + 2)];
        int first = 0;
        if (_openMenu is { } id && IndexOfMenu(id) is >= 0 and int open)
        {
            int used = widths[..(open + 1)].Sum();
            while (first < open && used > bounds.Width)
            {
                used -= widths[first];
                first++;
            }
        }

        List<MenuTitleView> titles = [];
        int column = bounds.X;
        for (int index = first; index < menus.Count && column + widths[index] <= bounds.Right; index++)
        {
            MenuDefinition menu = menus[index];
            titles.Add(new MenuTitleView(menu.Id, menu.Title, menu.MnemonicIndex, column, widths[index]));
            column += widths[index];
        }

        return titles;
    }

    /**
    * <summary>
    * Lays the open menu out: a box moved left as far as it must be to fit in the window, as
    * tall as its rows or as it may be, showing the rows around the selection when they do not
    * all fit. A context menu without room below its cell goes above it, or, without room
    * there either, up from the window's bottom as far as it must.
    * </summary>
    * <param name="id">The open menu's id.</param>
    * <param name="column">The column its box starts at, where it fits.</param>
    * <param name="top">The row its box starts at.</param>
    * <param name="most">The most rows its box may take.</param>
    * <param name="above">The row of a context menu's cell, which its box may end above instead; null for a menu of the menu bar, which stays below its title.</param>
    * <returns>The open menu.</returns>
    */
    private MenuView BuildMenu(string id, int column, int top, int most, int? above)
    {
        List<MenuRow> rows = BuildMenuRows(id);
        int titleWidth = rows.Max(row => TextCells.GetLineWidth(row.Title, 1));
        int keysWidth = rows.Max(row => TextCells.GetLineWidth(row.Keys, 1));

        // The border and a space either side, the titles, and the keys after a gap
        int width = Math.Min(4 + titleWidth + (keysWidth > 0 ? MenuKeysGap + keysWidth : 0), _windowColumns);
        int height = Math.Min(rows.Count + 2, Math.Max(0, most));
        int x = Math.Max(0, Math.Min(column, _windowColumns - width));
        if (above is { } cell && top + height > _windowRows)
        {
            top = cell >= height ? cell - height : Math.Max(0, _windowRows - height);
        }

        int shown = Math.Max(0, height - 2);
        int first = MenuTop(rows.Count, shown);
        MenuRowView[] views = [.. rows.Skip(first).Take(shown).Select((row, index) => row.Kind == MenuRowKind.Separator
            ? MenuRowView.Separator
            : new MenuRowView(MenuRowKind.Item, row.Title, row.Keys, row.IsEnabled, first + index == _menuSelection))];
        return new MenuView(id, new CellRectangle(x, top, width, height), x + 2, x + 2 + titleWidth + MenuKeysGap, views);
    }

    /**
    * <summary>
    * The first of an open menu's rows shown: the first row, unless the selection would be
    * below the rows shown, when the selection is on the last row shown.
    * </summary>
    * <param name="count">How many rows the menu has.</param>
    * <param name="shown">How many fit.</param>
    * <returns>The index of the first row shown.</returns>
    */
    private int MenuTop(int count, int shown)
    {
        return shown <= 0 || _menuSelection < shown ? 0 : Math.Min(_menuSelection - shown + 1, count - shown);
    }

    /**
    * <summary>
    * Makes a menu's rows: its items whose commands are registered, by group and order, with
    * a line between groups, each with its title, the keys of its command's binding, and
    * whether it applied when the first menu opened; or a disabled row that says the menu has
    * no items.
    * </summary>
    * <param name="id">The menu's id.</param>
    * <returns>The rows.</returns>
    */
    private List<MenuRow> BuildMenuRows(string id)
    {
        List<MenuRow> rows = [];
        int? group = null;
        foreach (MenuItemDefinition item in _menuItems.Where(item => item.Menu == id).OrderBy(item => item.Group).ThenBy(item => item.Order))
        {
            if (!_commands.TryGetCommand(item.Command, out CommandDefinition? command))
            {
                continue;
            }

            if (group is { } previous && previous != item.Group)
            {
                rows.Add(new MenuRow(MenuRowKind.Separator, null, string.Empty, string.Empty, false));
            }

            group = item.Group;
            rows.Add(new MenuRow(MenuRowKind.Item, item, item.Title ?? command.Title, MenuKeys(item), _menuItemsEnabled.GetValueOrDefault(item)));
        }

        if (rows.Count == 0)
        {
            rows.Add(new MenuRow(MenuRowKind.Item, null, EmptyMenuText, string.Empty, false));
        }

        return rows;
    }

    /**
    * <summary>
    * The keys an item shows: those of the binding that runs its command with the same
    * arguments, preferring one without a condition, as the hints do.
    * </summary>
    * <param name="item">The item.</param>
    * <returns>The keys, such as "ctrl+q"; empty when none run it.</returns>
    */
    private string MenuKeys(MenuItemDefinition item)
    {
        CommandArguments arguments = item.Arguments ?? CommandArguments.Empty;
        KeyBinding[] bindings = [.. _keymap.GetBindingsFor(item.Command).Where(binding => SameArguments(binding.Arguments, arguments))];
        KeyBinding? binding = Array.Find(bindings, candidate => candidate.When.Length == 0) ?? (bindings.Length > 0 ? bindings[0] : null);
        return binding?.Keys.ToString() ?? string.Empty;
    }

    /**
    * <summary>
    * Whether two sets of arguments name the same values.
    * </summary>
    * <param name="first">The first.</param>
    * <param name="second">The second.</param>
    * <returns>True when they do.</returns>
    */
    private static bool SameArguments(CommandArguments first, CommandArguments second)
    {
        return first.Count == second.Count
            && first.Names.All(name => first.TryGetValue(name, out object? value) && second.TryGetValue(name, out object? other) && Equals(value, other));
    }

    /**
    * <summary>
    * The first row with an item, where the selection starts.
    * </summary>
    * <param name="rows">A menu's rows.</param>
    * <returns>Its index; -1 when no row has an item.</returns>
    */
    private static int FirstSelectable(List<MenuRow> rows)
    {
        return rows.FindIndex(row => row.Item is not null);
    }

    /**
    * <summary>
    * A menu's index in <see cref="Menus.All"/>.
    * </summary>
    * <param name="id">The menu's id.</param>
    * <returns>The index; -1 when no menu has the id.</returns>
    */
    private static int IndexOfMenu(string id)
    {
        for (int index = 0; index < Menus.All.Count; index++)
        {
            if (Menus.All[index].Id == id)
            {
                return index;
            }
        }

        return -1;
    }

    /**
    * <summary>
    * A row of a menu.
    * </summary>
    * <param name="Kind">An item or a line.</param>
    * <param name="Item">The item; null for a line, and for the row that says the menu has no items.</param>
    * <param name="Title">What the row says.</param>
    * <param name="Keys">The keys of the item's command; empty for none.</param>
    * <param name="IsEnabled">Whether the item's command applied when the first menu opened.</param>
    */
    private sealed record MenuRow(MenuRowKind Kind, MenuItemDefinition? Item, string Title, string Keys, bool IsEnabled);
}

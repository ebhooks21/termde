/**
* Workbench.Menus.cs
* Author: Eric Hooks, 2026
* Purpose: The workbench's menu bar: the items features add to its menus, the open menu and
* its selection, the mouse on the menu bar and the open menu, running the selected item's
* command, and laying the titles and the open menu out in cells.
*/

using Termde.Core.Text;
using Termde.Sdk.Commands;
using Termde.Sdk.Input;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Views;

namespace Termde.Core.Views;

/**
* <summary>
* The menu bar part of the <see cref="Workbench"/>.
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

    /** <summary>The index in <see cref="Menus.All"/> of the open menu; -1 when none is.</summary> */
    private int _openMenu = -1;

    /** <summary>The index in the open menu's rows of the selected item; -1 when none is.</summary> */
    private int _menuSelection = -1;

    /** <summary>Whether a menu is open.</summary> */
    private bool IsMenuOpen => _openMenu >= 0;

    /** <inheritdoc/> */
    public void AddMenuItem(MenuItemDefinition item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!Menus.All.Any(menu => menu.Id == item.Menu))
        {
            throw new ArgumentException($"There is no menu '{item.Menu}': use one of {string.Join(", ", Menus.All.Select(menu => menu.Id))}.", nameof(item));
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
        int index = IndexOfMenu(id);
        if (index < 0 || IsDialogOpen)
        {
            return false;
        }

        if (!IsMenuOpen)
        {
            // While a menu is open the context keys of the focus are false, so the items are checked first
            _menuItemsEnabled.Clear();
            foreach (MenuItemDefinition item in _menuItems)
            {
                _menuItemsEnabled[item] = _dispatcher.IsEnabled(item.Command);
            }
        }

        _openMenu = index;
        _menuSelection = FirstSelectable(BuildMenuRows(index));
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
    public void CloseMenu()
    {
        if (!IsMenuOpen)
        {
            return;
        }

        _openMenu = -1;
        _menuSelection = -1;
        Relayout();
        Publish();
    }

    /** <inheritdoc/> */
    public bool MoveMenu(int delta)
    {
        if (!IsMenuOpen)
        {
            return false;
        }

        int count = Menus.All.Count;
        return OpenMenu(Menus.All[(((_openMenu + delta) % count) + count) % count].Id);
    }

    /** <inheritdoc/> */
    public bool MoveMenuSelection(int delta)
    {
        if (!IsMenuOpen)
        {
            return false;
        }

        List<MenuRow> rows = BuildMenuRows(_openMenu);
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
        if (!IsMenuOpen || _menuSelection < 0)
        {
            return false;
        }

        MenuRow row = BuildMenuRows(_openMenu)[_menuSelection];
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
    * nothing else.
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

        if (mouse.Button != MouseButton.Left)
        {
            CloseMenu();
            return true;
        }

        if (onBar)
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

        if (bar.Menu is { } menu && menu.Bounds.Contains(mouse.Column, mouse.Row))
        {
            // A click on the border, a line, or a disabled item does nothing
            int row = mouse.Row - menu.Bounds.Y - 1;
            int index = MenuTop(BuildMenuRows(_openMenu).Count, menu.Rows.Count) + row;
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
    * Makes the menu bar's snapshot: the titles that fit in its row and the open menu below
    * its title.
    * </summary>
    * <returns>The menu bar; empty while it is not on screen.</returns>
    */
    private MenuBarView BuildMenuBar()
    {
        CellRectangle bounds = _layout.MenuBar.Bounds;
        if (!_layout.MenuBar.IsShown)
        {
            return MenuBarView.Empty;
        }

        List<MenuTitleView> titles = LayOutMenuTitles(bounds);
        MenuTitleView? open = IsMenuOpen ? titles.Find(title => title.Id == Menus.All[_openMenu].Id) : null;
        return new MenuBarView(titles, open is null ? null : BuildMenu(open, bounds.Bottom));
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
        if (IsMenuOpen)
        {
            int used = widths[..(_openMenu + 1)].Sum();
            while (first < _openMenu && used > bounds.Width)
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
    * Lays the open menu out: a box below its title, moved left as far as it must be to fit
    * in the window, as tall as its rows or as the window below the menu bar allows, showing
    * the rows around the selection when they do not all fit.
    * </summary>
    * <param name="title">The open menu's title.</param>
    * <param name="top">The row below the menu bar.</param>
    * <returns>The open menu.</returns>
    */
    private MenuView BuildMenu(MenuTitleView title, int top)
    {
        List<MenuRow> rows = BuildMenuRows(_openMenu);
        int titleWidth = rows.Max(row => TextCells.GetLineWidth(row.Title, 1));
        int keysWidth = rows.Max(row => TextCells.GetLineWidth(row.Keys, 1));

        // The border and a space either side, the titles, and the keys after a gap
        int width = Math.Min(4 + titleWidth + (keysWidth > 0 ? MenuKeysGap + keysWidth : 0), _windowColumns);
        int height = Math.Min(rows.Count + 2, Math.Max(0, _windowRows - top));
        int x = Math.Max(0, Math.Min(title.Column, _windowColumns - width));
        int shown = Math.Max(0, height - 2);
        int first = MenuTop(rows.Count, shown);
        MenuRowView[] views = [.. rows.Skip(first).Take(shown).Select((row, index) => row.Kind == MenuRowKind.Separator
            ? MenuRowView.Separator
            : new MenuRowView(MenuRowKind.Item, row.Title, row.Keys, row.IsEnabled, first + index == _menuSelection))];
        return new MenuView(title.Id, new CellRectangle(x, top, width, height), x + 2, x + 2 + titleWidth + MenuKeysGap, views);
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
    * <param name="menu">The menu's index in <see cref="Menus.All"/>.</param>
    * <returns>The rows.</returns>
    */
    private List<MenuRow> BuildMenuRows(int menu)
    {
        string id = Menus.All[menu].Id;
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

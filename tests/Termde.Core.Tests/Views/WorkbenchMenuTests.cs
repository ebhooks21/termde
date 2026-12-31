/**
* WorkbenchMenuTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the menu bar: every menu's title in order, items grouped and in order
* with their keys, disabled items, the keyboard (F10, Alt with a letter, the arrows, Enter,
* Space, and Escape), the mouse, running an item's command, other commands closing the menu,
* a hidden menu bar, narrow and short windows, and the checks on items; and for context
* menus: a right click on a tree and Shift+F10, where the menu goes, its items, and closing it.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Termde.Core.Commands;
using Termde.Core.Configuration;
using Termde.Core.Context;
using Termde.Core.Events;
using Termde.Core.Keymaps;
using Termde.Core.Notifications;
using Termde.Core.Themes;
using Termde.Core.Views;
using Termde.Sdk.Commands;
using Termde.Sdk.Input;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Keys;
using Termde.Sdk.Threading;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.Views;

/**
* <summary>
* Tests for the menu bar part of <see cref="Workbench"/> and <see cref="MenuCommands"/>.
* </summary>
*/
public sealed class WorkbenchMenuTests : IDisposable
{
    /** <summary>The argument the test commands take.</summary> */
    private const string WhatParameter = "what";

    /** <summary>The event bus.</summary> */
    private readonly EventBus _events = new(NullLogger<EventBus>.Instance);

    /** <summary>The context keys.</summary> */
    private readonly ContextKeys _context;

    /** <summary>The commands.</summary> */
    private readonly CommandRegistry _registry = new();

    /** <summary>The key bindings.</summary> */
    private readonly Keymap _keymap;

    /** <summary>Runs the commands.</summary> */
    private readonly CommandDispatcher _dispatcher;

    /** <summary>Presses keys.</summary> */
    private readonly KeyInput _keys;

    /** <summary>The workbench under test, in an 80 by 24 window.</summary> */
    private readonly Workbench _workbench;

    /** <summary>The test commands run: which, with what argument, from where, and whether a menu was open.</summary> */
    private readonly List<(string Id, string? What, CommandSource Source, bool MenuOpen)> _runs = [];

    /**
    * <summary>
    * Creates the workbench with the layout and menu commands and their default bindings, in
    * an 80 by 24 window.
    * </summary>
    */
    public WorkbenchMenuTests()
    {
        FakeTimeProvider time = new();
        _context = new ContextKeys(_events);
        NotificationService notifications = new(_events, time, NullLogger<NotificationService>.Instance);
        _keymap = new Keymap(_registry, _events, NullLogger<Keymap>.Instance);
        _dispatcher = new CommandDispatcher(_registry, _context, notifications, _events, NullLogger<CommandDispatcher>.Instance);
        _keys = new KeyInput(_keymap, _dispatcher, _context, _events, new Settings(), NullLogger<KeyInput>.Instance);
        _workbench = new Workbench(new ImmediateLoop(), _events, _context, notifications, _keymap, _registry, _dispatcher, new ThemeService([new WorkbenchThemeTokens()], _events), new Settings(), new ConfigurationFiles("/config.toml", "/workspace", "/home"), time);
        LayoutCommands layout = new(_workbench);
        MenuCommands menus = new(_workbench);
        foreach (CommandDefinition command in layout.GetCommands().Concat(menus.GetCommands()))
        {
            _registry.Register(command);
        }

        _keymap.SetLayer(KeymapLayer.Default, [.. layout.GetKeyBindings(), .. menus.GetKeyBindings()]);
        _workbench.SetWindowSize(80, 24);
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _workbench.Dispose();
    }

    /**
    * <summary>
    * The menu bar shows every menu's title in order, each with a space either side and its
    * mnemonic marked, and none while it is hidden; each menu has its own mnemonic, a letter
    * of its title.
    * </summary>
    */
    [Fact]
    public void TheMenuBarShowsEveryMenuInOrder()
    {
        MenuBarView bar = _workbench.Current.MenuBar;
        Assert.Equal(Menus.All.Select(menu => menu.Id), bar.Titles.Select(title => title.Id));
        Assert.Equal(["File", "Edit", "View", "Workspace", "Code", "Build", "Run", "VCS", "Tools", "Help"], bar.Titles.Select(title => title.Title));
        Assert.Equal([0, 6, 12, 18, 29, 35, 42, 47, 52, 59], bar.Titles.Select(title => title.Column));
        Assert.Equal([6, 6, 6, 11, 6, 7, 5, 5, 7, 6], bar.Titles.Select(title => title.Width));
        Assert.Equal([0, 0, 0, 0, 0, 0, 0, 2, 0, 0], bar.Titles.Select(title => title.Mnemonic));
        Assert.Null(bar.Menu);
        Assert.Equal(Menus.All.Count, Menus.All.Select(menu => char.ToLowerInvariant(menu.Mnemonic)).Distinct().Count());

        _workbench.SetRegionVisible(WorkbenchRegion.MenuBar, false);
        Assert.Empty(_workbench.Current.MenuBar.Titles);
    }

    /**
    * <summary>
    * An open menu lists its items by group and order, with a line between groups, each with
    * its title (the command's, or its own) and the keys of the binding that runs its command
    * with the same arguments, one without a condition first; items whose commands are not
    * registered are left out. The menu is a box below its title, as wide as its widest title
    * and keys, with the selection on its first item.
    * </summary>
    */
    [Fact]
    public void ItemsAreGroupedInOrderWithTheirKeys()
    {
        Command("test.open", "Open");
        Command("test.save", "Save");
        Command("test.saveAll", "Save All");
        Command("test.show", "Show");
        _keymap.SetLayer(KeymapLayer.User,
        [
            new KeyBindingDefinition { Keys = "ctrl+s", Command = "test.save", When = Workbench.EditorFocusKey },
            new KeyBindingDefinition { Keys = "f2", Command = "test.save" },
            new KeyBindingDefinition { Keys = "ctrl+k o", Command = "test.show", Arguments = What("one") },
            new KeyBindingDefinition { Keys = "ctrl+k t", Command = "test.show", Arguments = What("two") },
        ]);
        Add(Menus.File, "test.save", group: 20, order: 100);
        Add(Menus.File, "test.saveAll", group: 20, order: 200);
        Add(Menus.File, "test.open", group: 10);
        Add(Menus.File, "test.missing", group: 15);
        Add(Menus.File, "test.show", group: 30, title: "Show Two", what: "two");
        Add(Menus.File, "test.show", group: 30, title: "Show Three", what: "three");

        Assert.True(_workbench.OpenMenu(Menus.File));
        MenuView menu = OpenMenu();
        Assert.Equal(Menus.File, menu.Id);
        Assert.Equal(["Open", "", "Save", "Save All", "", "Show Two", "Show Three"], menu.Rows.Select(row => row.Title));
        Assert.Equal(["", "", "f2", "", "", "ctrl+k t", ""], menu.Rows.Select(row => row.Keys));
        Assert.Equal(
            [MenuRowKind.Item, MenuRowKind.Separator, MenuRowKind.Item, MenuRowKind.Item, MenuRowKind.Separator, MenuRowKind.Item, MenuRowKind.Item],
            menu.Rows.Select(row => row.Kind));
        Assert.Equal([true, false, false, false, false, false, false], menu.Rows.Select(row => row.IsSelected));

        // The border and a space either side, "Show Three", a gap of three, and "ctrl+k t"
        Assert.Equal(new CellRectangle(0, 1, 2 + 10 + 3 + 8 + 2, 9), menu.Bounds);
        Assert.Equal(2, menu.TitleColumn);
        Assert.Equal(15, menu.KeysColumn);
    }

    /**
    * <summary>
    * A menu with no items says so in a row that cannot be selected or run.
    * </summary>
    */
    [Fact]
    public void AnEmptyMenuSaysSo()
    {
        Assert.True(_workbench.OpenMenu(Menus.Build));
        MenuView menu = OpenMenu();
        Assert.Equal([new MenuRowView(MenuRowKind.Item, Workbench.EmptyMenuText, string.Empty, false, false)], menu.Rows);
        Assert.Equal(new CellRectangle(35, 1, 12, 3), menu.Bounds);
        Assert.False(_workbench.MoveMenuSelection(1));
        Assert.False(_workbench.ActivateMenuItem());
        Assert.Equal(Menus.Build, OpenMenuId());
    }

    /**
    * <summary>
    * While a menu is open the context keys of the focus are false, so the region's bindings
    * do not apply, but the items stay enabled or disabled for where the focus was when the
    * menu opened. A disabled item can be selected but not run; an enabled one runs, with the
    * menu closed, where the focus is.
    * </summary>
    */
    [Fact]
    public void ItemsAreDisabledWhereTheirCommandsDoNotApply()
    {
        Command("test.editor", "Editor Only", enablement: Workbench.EditorFocusKey);
        Command("test.never", "Never", enablement: "never");
        Add(Menus.Edit, "test.editor");
        Add(Menus.Edit, "test.never");

        Assert.True(_workbench.OpenMenu(Menus.Edit));
        Assert.Equal([true, false], OpenMenu().Rows.Select(row => row.IsEnabled));
        Assert.Equal(true, _context.GetValue(Workbench.MenuOpenKey));
        Assert.Equal(false, _context.GetValue(Workbench.EditorFocusKey));
        Assert.Equal(WorkbenchRegion.Editor, _workbench.Current.Focus);

        Assert.True(_workbench.MoveMenuSelection(1));
        Assert.True(OpenMenu().Rows[1].IsSelected);
        Assert.False(_workbench.ActivateMenuItem());
        Assert.Equal(Menus.Edit, OpenMenuId());
        Assert.Empty(_runs);

        Assert.True(_workbench.MoveMenuSelection(1));
        Assert.True(_workbench.ActivateMenuItem());
        Assert.Equal([("test.editor", null, CommandSource.Menu, false)], _runs);
        Assert.Equal(false, _context.GetValue(Workbench.MenuOpenKey));
        Assert.Equal(true, _context.GetValue(Workbench.EditorFocusKey));

        // Opened with the focus in the side panel, the item does not apply
        Assert.True(_workbench.Focus(WorkbenchRegion.SidePanel));
        Assert.True(_workbench.OpenMenu(Menus.Edit));
        Assert.Equal([false, false], OpenMenu().Rows.Select(row => row.IsEnabled));
    }

    /**
    * <summary>
    * F10 opens the first menu and closes the open one, Alt with a menu's letter opens that
    * menu, Left and Right move between menus and Up and Down along the items, both wrapping
    * around and passing over the lines, Enter and Space run the selected item, and Escape
    * closes the menu.
    * </summary>
    */
    [Fact]
    public void TheKeyboardOpensMovesRunsAndCloses()
    {
        Command("test.first", "First");
        Command("test.second", "Second");
        Command("test.third", "Third");
        Add(Menus.File, "test.first", group: 10);
        Add(Menus.File, "test.second", group: 20);
        Add(Menus.File, "test.third", group: 20);
        Assert.False(_workbench.MoveMenu(1));
        Assert.False(_workbench.MoveMenuSelection(1));
        Assert.False(_workbench.ActivateMenuItem());

        Press("f10");
        Assert.Equal(Menus.File, OpenMenuId());
        Assert.Equal(0, Selected());
        Press("down");
        Assert.Equal(2, Selected());
        Press("down");
        Assert.Equal(3, Selected());
        Press("down");
        Assert.Equal(0, Selected());
        Press("up");
        Assert.Equal(3, Selected());

        Press("right");
        Assert.Equal(Menus.Edit, OpenMenuId());
        Press("left");
        Press("left");
        Assert.Equal(Menus.Help, OpenMenuId());
        Press("alt+v");
        Assert.Equal(Menus.View, OpenMenuId());
        Press("escape");
        Assert.Null(OpenMenuId());

        Press("alt+f");
        Press("down");
        Press("enter");
        Assert.Null(OpenMenuId());
        Press("f10");
        Press("f10");
        Assert.Null(OpenMenuId());
        Press("f10");
        Press("space");
        Assert.Null(OpenMenuId());
        Assert.Equal([("test.second", null, CommandSource.Menu, false), ("test.first", null, CommandSource.Menu, false)], _runs);
    }

    /**
    * <summary>
    * An item runs its command with its arguments.
    * </summary>
    */
    [Fact]
    public void ItemsRunWithTheirArguments()
    {
        Command("test.show", "Show");
        Add(Menus.Tools, "test.show", what: "this");
        Assert.True(_workbench.OpenMenu(Menus.Tools));
        Assert.True(_workbench.ActivateMenuItem());
        Assert.Equal([("test.show", "this", CommandSource.Menu, false)], _runs);
    }

    /**
    * <summary>
    * A key that runs a command other than the menu's own closes the menu; a command run by a
    * program leaves it open.
    * </summary>
    */
    [Fact]
    public void AnotherCommandFromAKeyClosesTheMenu()
    {
        Press("f10");
        Press("ctrl+b");
        Assert.Null(OpenMenuId());
        Assert.False(_workbench.IsRegionVisible(WorkbenchRegion.SidePanel));

        Assert.True(_workbench.OpenMenu(Menus.View));
        Assert.Equal(CommandOutcome.Succeeded, Execute(LayoutCommands.ToggleSidePanelId));
        Assert.Equal(Menus.View, OpenMenuId());
        Assert.True(_workbench.IsRegionVisible(WorkbenchRegion.SidePanel));
    }

    /**
    * <summary>
    * A click on a title opens its menu, or closes it when it is open; a click on an enabled
    * item runs it, and one on a disabled item, a line, or the border does nothing; while a
    * menu is open, any other press closes it and does nothing else.
    * </summary>
    */
    [Fact]
    public void TheMouseOpensRunsAndCloses()
    {
        Command("test.first", "First");
        Command("test.never", "Never", enablement: "never");
        Add(Menus.File, "test.first");
        Add(Menus.File, "test.never", group: 10);

        Click(8, 0);
        Assert.Equal(Menus.Edit, OpenMenuId());
        Click(2, 0);
        Assert.Equal(Menus.File, OpenMenuId());

        // The rows are on rows 2 to 4: First, the line, and Never
        Click(3, 4);
        Click(3, 3);
        Click(0, 2);
        Assert.Equal(Menus.File, OpenMenuId());
        Assert.Empty(_runs);
        Click(2, 0);
        Assert.Null(OpenMenuId());
        Click(70, 0);
        Assert.Null(OpenMenuId());

        Click(2, 0);
        Click(3, 2);
        Assert.Null(OpenMenuId());
        Assert.Equal([("test.first", null, CommandSource.Menu, false)], _runs);

        Click(2, 0);
        Click(10, 10);
        Assert.Null(OpenMenuId());
        Assert.Equal(WorkbenchRegion.Editor, _workbench.Current.Focus);
        Click(10, 10);
        Assert.Equal(WorkbenchRegion.SidePanel, _workbench.Current.Focus);

        Click(2, 0);
        _workbench.HandleMouse(new MouseEvent(MouseAction.Press, MouseButton.WheelDown, 50, 10, KeyModifiers.None));
        Assert.Null(OpenMenuId());
    }

    /**
    * <summary>
    * A menu bar the user hid shows while a menu is open, and the regions below it move down
    * a row; a window too short for the menu bar opens no menu.
    * </summary>
    */
    [Fact]
    public void AHiddenMenuBarShowsWhileAMenuIsOpen()
    {
        _workbench.SetRegionVisible(WorkbenchRegion.MenuBar, false);
        Assert.Equal(0, _workbench.Current.Layout.Editor.Bounds.Y);
        Assert.Empty(_workbench.Current.MenuBar.Titles);

        Press("f10");
        Assert.Equal(Menus.File, OpenMenuId());
        Assert.True(_workbench.Current.Layout.MenuBar.IsShown);
        Assert.Equal(1, _workbench.Current.Layout.Editor.Bounds.Y);
        Assert.False(_workbench.IsRegionVisible(WorkbenchRegion.MenuBar));

        Press("escape");
        Assert.False(_workbench.Current.Layout.MenuBar.IsShown);
        Assert.Equal(0, _workbench.Current.Layout.Editor.Bounds.Y);

        _workbench.SetWindowSize(80, 2);
        Assert.False(_workbench.OpenMenu(Menus.File));
        Assert.Null(OpenMenuId());
        Assert.Equal(CommandOutcome.Failed, Execute(MenuCommands.OpenId));

        // A window made too short closes the open menu
        _workbench.SetRegionVisible(WorkbenchRegion.MenuBar, true);
        _workbench.SetWindowSize(80, 24);
        Assert.True(_workbench.OpenMenu(Menus.File));
        _workbench.SetWindowSize(80, 2);
        Assert.Null(OpenMenuId());
    }

    /**
    * <summary>
    * A window too narrow for every title shows those that fit from the left, or when the
    * open menu's would not fit, those before it that fit with it; an open menu moves left
    * to fit in the window.
    * </summary>
    */
    [Fact]
    public void ANarrowWindowShowsTheTitlesAroundTheOpenMenu()
    {
        _workbench.SetWindowSize(30, 24);
        Assert.Equal([Menus.File, Menus.Edit, Menus.View, Menus.Workspace], _workbench.Current.MenuBar.Titles.Select(title => title.Id));

        Press("alt+h");
        Assert.Equal([Menus.Build, Menus.Run, Menus.Vcs, Menus.Tools, Menus.Help], _workbench.Current.MenuBar.Titles.Select(title => title.Id));
        Assert.Equal(24, _workbench.Current.MenuBar.Titles[^1].Column);
        Assert.Equal(new CellRectangle(18, 1, 12, 3), OpenMenu().Bounds);
    }

    /**
    * <summary>
    * A window too short for a menu's rows shows those that fit, from the first, or with the
    * selection on the last row shown when it is below them; a click runs the item it is on.
    * </summary>
    */
    [Fact]
    public void AShortWindowShowsTheItemsAroundTheSelection()
    {
        for (int number = 1; number <= 6; number++)
        {
            Command($"test.item{number}", $"Item {number}");
            Add(Menus.File, $"test.item{number}", order: number);
        }

        // Rows 1 to 5 are below the menu bar: the border, three items, and the border
        _workbench.SetWindowSize(80, 6);
        Press("f10");
        Assert.Equal(["Item 1", "Item 2", "Item 3"], OpenMenu().Rows.Select(row => row.Title));
        Assert.Equal(new CellRectangle(0, 1, 10, 5), OpenMenu().Bounds);
        Press("down");
        Press("down");
        Press("down");
        Assert.Equal(["Item 2", "Item 3", "Item 4"], OpenMenu().Rows.Select(row => row.Title));
        Assert.True(OpenMenu().Rows[2].IsSelected);
        Press("down");
        Press("down");
        Assert.Equal(["Item 4", "Item 5", "Item 6"], OpenMenu().Rows.Select(row => row.Title));
        Press("down");
        Assert.Equal(["Item 1", "Item 2", "Item 3"], OpenMenu().Rows.Select(row => row.Title));

        Press("up");
        Click(3, 3);
        Assert.Equal([("test.item5", null, CommandSource.Menu, false)], _runs);
    }

    /**
    * <summary>
    * An item must name a menu and a command; the open command refuses a menu that does not
    * exist.
    * </summary>
    */
    [Fact]
    public void ItemsAreChecked()
    {
        Assert.Throws<ArgumentException>(() => _workbench.AddMenuItem(new MenuItemDefinition { Menu = "nowhere", Command = "test.first" }));
        Assert.Throws<ArgumentException>(() => _workbench.AddMenuItem(new MenuItemDefinition { Menu = Menus.File, Command = " " }));
        Assert.False(_workbench.OpenMenu("nowhere"));
        Assert.Equal(CommandOutcome.Failed, Execute(MenuCommands.OpenId, CommandArguments.Empty.With(MenuCommands.MenuParameter, "nowhere")));
        Assert.Equal(CommandOutcome.Succeeded, Execute(MenuCommands.OpenId, CommandArguments.Empty.With(MenuCommands.MenuParameter, Menus.Vcs)));
        Assert.Equal(Menus.Vcs, OpenMenuId());
    }

    /**
    * <summary>
    * A right click on a tree's item gives the tree the focus, selects the item without
    * opening it, and opens the tree's context menu below it, its items checked for that
    * item; one runs with the menu closed. Below the last item nothing is selected, and the
    * items that need a selection are disabled.
    * </summary>
    */
    [Fact]
    public void ARightClickOpensATreesContextMenu()
    {
        ContextMenu(items: 3);
        CellRectangle content = _workbench.Current.Layout.SidePanel.Content;

        RightClick(content.X + 4, content.Y + 1);
        Assert.Equal("item 1", _workbench.GetTreeSelection(WorkbenchRegion.SidePanel, Menus.Explorer));
        Assert.Equal(WorkbenchRegion.SidePanel, _workbench.Current.Focus);
        MenuView menu = OpenMenu();
        Assert.Equal(Menus.Explorer, menu.Id);
        Assert.Equal((content.X + 4, content.Y + 2), (menu.Bounds.X, menu.Bounds.Y));
        Assert.Equal(["New", "Rename"], menu.Rows.Select(row => row.Title));
        Assert.All(menu.Rows, row => Assert.True(row.IsEnabled));
        Assert.Equal((true, false, string.Empty), (_context.GetValue(Workbench.MenuOpenKey), _context.GetValue(Workbench.TreeFocusKey), _context.GetValue(Workbench.FocusedTreeKey)));

        Click(menu.Bounds.X + 2, menu.Bounds.Y + 2);
        Assert.Equal([("test.rename", null, CommandSource.Menu, false)], _runs);
        Assert.Null(OpenMenuId());
        Assert.Equal((true, Menus.Explorer, true), (_context.GetValue(Workbench.TreeFocusKey), _context.GetValue(Workbench.FocusedTreeKey), _context.GetValue(Workbench.TreeHasSelectionKey)));

        // Another right click, with the menu open, opens it there; a left click only closes it
        RightClick(content.X + 1, content.Y);
        RightClick(content.X + 1, content.Y + 10);
        Assert.Null(_workbench.GetTreeSelection(WorkbenchRegion.SidePanel, Menus.Explorer));
        Assert.Equal([true, false], OpenMenu().Rows.Select(row => row.IsEnabled));
        Click(content.X + 1, content.Y);
        Assert.Null(OpenMenuId());
        Assert.Null(_workbench.GetTreeSelection(WorkbenchRegion.SidePanel, Menus.Explorer));
        Assert.Equal(false, _context.GetValue(Workbench.TreeHasSelectionKey));
    }

    /**
    * <summary>
    * Shift+F10 opens the context menu by the item selected. Up and Down move along it, Left
    * and Right do nothing, as no menu is beside it, Escape and F10 close it, and a hidden
    * menu bar stays hidden. Near the window's bottom it goes above the item, and near the
    * right edge it moves left.
    * </summary>
    */
    [Fact]
    public void ShiftF10OpensTheContextMenu()
    {
        ContextMenu(items: 30);
        _workbench.SetRegionVisible(WorkbenchRegion.MenuBar, false);
        CellRectangle content = _workbench.Current.Layout.SidePanel.Content;
        Press("shift+f10");
        Assert.Null(OpenMenuId());

        _workbench.Focus(WorkbenchRegion.SidePanel);
        _workbench.MoveTreeSelection(ScrollUnit.Line, 1);
        Press("shift+f10");
        Assert.Equal(Menus.Explorer, OpenMenuId());
        Assert.Equal((content.X + 2, content.Y + 1), (OpenMenu().Bounds.X, OpenMenu().Bounds.Y));
        Assert.Empty(_workbench.Current.MenuBar.Titles);
        Assert.Equal(0, Selected());
        Press("down");
        Assert.Equal(1, Selected());
        Press("right");
        Press("left");
        Assert.Equal((Menus.Explorer, 1), (OpenMenuId(), Selected()));
        Press("f10");
        Assert.Null(OpenMenuId());

        _workbench.MoveTreeSelection(ScrollUnit.Document, 1);
        Press("shift+f10");
        Assert.Equal(content.Bottom - 1, OpenMenu().Bounds.Bottom);
        Press("escape");
        Assert.Null(OpenMenuId());

        Assert.True(_workbench.OpenContextMenu(Menus.Explorer, 79, 0));
        Assert.Equal(80, OpenMenu().Bounds.Right);

        // A window too short on both sides shows the menu from its top
        _workbench.SetWindowSize(80, 3);
        Assert.Equal((0, 3), (OpenMenu().Bounds.Y, OpenMenu().Bounds.Height));
    }

    /**
    * <summary>
    * A menu that is not a context menu, one without items, and one asked for while a dialog
    * is open do not open.
    * </summary>
    */
    [Fact]
    public void AContextMenuNeedsItems()
    {
        Assert.False(_workbench.OpenContextMenu(Menus.Explorer, 1, 1));
        Assert.False(_workbench.OpenContextMenu(Menus.File, 1, 1));
        Assert.False(_workbench.OpenMenu(Menus.Explorer));
        Assert.False(_workbench.OpenContextMenu());
        Add(Menus.Explorer, "test.missing");
        Assert.False(_workbench.OpenContextMenu(Menus.Explorer, 1, 1));

        Command("test.new", "New");
        Add(Menus.Explorer, "test.new");
        Assert.True(_workbench.OpenContextMenu(Menus.Explorer, 1, 1));
        _ = _workbench.ConfirmAsync(new Confirmation { Title = "T", Message = "M", Buttons = [new DialogButton("ok", "OK")] }, TestContext.Current.CancellationToken);
        Assert.Null(OpenMenuId());
        Assert.False(_workbench.OpenContextMenu(Menus.Explorer, 1, 1));
    }

    /**
    * <summary>
    * Registers a test command that records each run.
    * </summary>
    * <param name="id">Its id.</param>
    * <param name="title">Its title.</param>
    * <param name="enablement">When it applies; null for always.</param>
    */
    private void Command(string id, string title, string? enablement = null)
    {
        _registry.Register(new CommandDefinition
        {
            Id = id,
            Title = title,
            Category = "Test",
            Enablement = enablement,
            Parameters = [new CommandParameter(WhatParameter, CommandParameterKind.Text, "What to act on.")],
            Handler = CommandDefinition.Run(invocation => _runs.Add((id, invocation.Arguments.GetText(WhatParameter), invocation.Source, _workbench.Current.MenuBar.Menu is not null))),
        });
    }

    /**
    * <summary>
    * Adds an item to a menu.
    * </summary>
    * <param name="menu">The menu's id.</param>
    * <param name="command">The command's id.</param>
    * <param name="group">Its group.</param>
    * <param name="order">Its order in the group.</param>
    * <param name="title">Its title; null for the command's.</param>
    * <param name="what">The command's argument; null for none.</param>
    */
    private void Add(string menu, string command, int group = 0, int order = 0, string? title = null, string? what = null)
    {
        _workbench.AddMenuItem(new MenuItemDefinition
        {
            Menu = menu,
            Command = command,
            Group = group,
            Order = order,
            Title = title,
            Arguments = what is null ? null : What(what),
        });
    }

    /**
    * <summary>
    * Shows a tree in the side panel whose context menu has a "New" item for any place in it
    * and a "Rename" item for the item selected.
    * </summary>
    * <param name="items">How many items the tree has.</param>
    */
    private void ContextMenu(int items)
    {
        Command("test.new", "New", $"{Workbench.FocusedTreeKey} == '{Menus.Explorer}'");
        Command("test.rename", "Rename", Workbench.TreeHasSelectionKey);
        Add(Menus.Explorer, "test.new", order: 1);
        Add(Menus.Explorer, "test.rename", order: 2);
        _workbench.OpenTreeView(WorkbenchRegion.SidePanel, Menus.Explorer, "Explorer", new ItemsProvider(items), string.Empty);
    }

    /**
    * <summary>
    * The test commands' argument.
    * </summary>
    * <param name="what">Its value.</param>
    * <returns>The arguments.</returns>
    */
    private static CommandArguments What(string what)
    {
        return CommandArguments.Empty.With(WhatParameter, what);
    }

    /**
    * <summary>
    * The open menu, which must be open.
    * </summary>
    * <returns>The menu.</returns>
    */
    private MenuView OpenMenu()
    {
        return Assert.IsType<MenuView>(_workbench.Current.MenuBar.Menu);
    }

    /**
    * <summary>
    * The id of the open menu.
    * </summary>
    * <returns>The id; null when no menu is open.</returns>
    */
    private string? OpenMenuId()
    {
        return _workbench.Current.MenuBar.Menu?.Id;
    }

    /**
    * <summary>
    * The index of the selected row of the open menu, which must be open.
    * </summary>
    * <returns>The index; -1 when no row is selected.</returns>
    */
    private int Selected()
    {
        IReadOnlyList<MenuRowView> rows = OpenMenu().Rows;
        return Enumerable.Range(0, rows.Count).FirstOrDefault(index => rows[index].IsSelected, -1);
    }

    /**
    * <summary>
    * Presses a key, which must not leave a sequence waiting.
    * </summary>
    * <param name="key">The key, such as "down".</param>
    */
    private void Press(string key)
    {
        _keys.Press(KeyChord.Parse(key));
        Assert.Equal(KeySequence.Empty, _keys.Pending);
    }

    /**
    * <summary>
    * Runs a command, as a program does.
    * </summary>
    * <param name="id">The command's id.</param>
    * <param name="arguments">Its arguments; none when null.</param>
    * <returns>How it ended.</returns>
    */
    private CommandOutcome Execute(string id, CommandArguments? arguments = null)
    {
        return _dispatcher.ExecuteAsync(id, arguments, cancellationToken: TestContext.Current.CancellationToken).GetAwaiter().GetResult().Outcome;
    }

    /**
    * <summary>
    * Clicks the left button on a cell, and lets it go.
    * </summary>
    * <param name="column">The column.</param>
    * <param name="row">The row.</param>
    */
    private void Click(int column, int row)
    {
        _workbench.HandleMouse(new MouseEvent(MouseAction.Press, MouseButton.Left, column, row, KeyModifiers.None));
        _workbench.HandleMouse(new MouseEvent(MouseAction.Release, MouseButton.Left, column, row, KeyModifiers.None));
    }

    /**
    * <summary>
    * Clicks the right button on a cell, and lets it go.
    * </summary>
    * <param name="column">The column.</param>
    * <param name="row">The row.</param>
    */
    private void RightClick(int column, int row)
    {
        _workbench.HandleMouse(new MouseEvent(MouseAction.Press, MouseButton.Right, column, row, KeyModifiers.None));
        _workbench.HandleMouse(new MouseEvent(MouseAction.Release, MouseButton.Right, column, row, KeyModifiers.None));
    }

    /**
    * <summary>
    * Gives a tree a number of items that cannot be expanded, and must not be opened.
    * </summary>
    * <param name="count">How many.</param>
    */
    private sealed class ItemsProvider(int count) : ITreeDataProvider
    {
        /** <inheritdoc/> */
        public Task<IReadOnlyList<TreeItem>> GetChildrenAsync(string? parentId, CancellationToken cancellationToken)
        {
            return Task.FromResult<IReadOnlyList<TreeItem>>([.. Enumerable.Range(0, count).Select(index => new TreeItem($"item {index}", $"Item {index}"))]);
        }

        /** <inheritdoc/> */
        public void Open(TreeItem item, bool keepFocus)
        {
            Assert.Fail($"{item.Label} was opened.");
        }

        /** <inheritdoc/> */
        public void Collapsed(string id)
        {
        }
    }

    /**
    * <summary>
    * A loop that runs posted work at once, on the caller's thread.
    * </summary>
    */
    private sealed class ImmediateLoop : IEditorLoop
    {
        /** <inheritdoc/> */
        public void Post(Action work)
        {
            work();
        }
    }
}

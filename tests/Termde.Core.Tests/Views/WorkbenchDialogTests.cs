/**
* WorkbenchDialogTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for dialogs: confirmations, text prompts, and pick lists laid out in the
* window, their keys, typed and pasted text (in order with the keys that run commands), the
* mouse, the fuzzy filter and the selection it reports, items' keys at the right of their
* rows, items that follow the text and complete it, as paths, a large list with a preview of
* its selected item, wrapped or cut, and an id for key bindings, a list opened on an item,
* found by descriptions, and filled again in place, dialogs waiting their turn and taken back,
* modality (only the dialogs' commands run for the user), and small windows.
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
* Tests for the dialogs part of <see cref="Workbench"/> and <see cref="DialogCommands"/>.
* </summary>
*/
public sealed class WorkbenchDialogTests : IDisposable
{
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

    /** <summary>The loop, which can hold work posted to it.</summary> */
    private readonly HoldingLoop _loop = new();

    /** <summary>The workbench under test, in an 80 by 24 window.</summary> */
    private readonly Workbench _workbench;

    /** <summary>How many times the test command ran.</summary> */
    private int _runs;

    /**
    * <summary>
    * Creates the workbench with the layout, menu, and dialog commands and their default
    * bindings, and a test command bound to F5, in an 80 by 24 window.
    * </summary>
    */
    public WorkbenchDialogTests()
    {
        FakeTimeProvider time = new();
        _context = new ContextKeys(_events);
        NotificationService notifications = new(_events, time, NullLogger<NotificationService>.Instance);
        _keymap = new Keymap(_registry, _events, NullLogger<Keymap>.Instance);
        _dispatcher = new CommandDispatcher(_registry, _context, notifications, _events, NullLogger<CommandDispatcher>.Instance);
        _keys = new KeyInput(_keymap, _dispatcher, _context, _events, new Settings(), NullLogger<KeyInput>.Instance);
        _workbench = new Workbench(_loop, _events, _context, notifications, _keymap, _registry, _dispatcher, new ThemeService([new WorkbenchThemeTokens()], _events), new Settings(), new ConfigurationFiles("/config.toml", "/workspace", "/home"), time);
        LayoutCommands layout = new(_workbench);
        MenuCommands menus = new(_workbench);
        DialogCommands dialogs = new(_workbench);
        foreach (CommandDefinition command in layout.GetCommands().Concat(menus.GetCommands()).Concat(dialogs.GetCommands()))
        {
            _registry.Register(command);
        }

        _registry.Register(new CommandDefinition
        {
            Id = "test.run",
            Title = "Run",
            Category = "Test",
            Handler = CommandDefinition.Run(_ => _runs++),
        });
        _keymap.SetLayer(KeymapLayer.Default, [.. layout.GetKeyBindings(), .. menus.GetKeyBindings(), .. dialogs.GetKeyBindings(), new KeyBindingDefinition { Keys = "f5", Command = "test.run" }]);
        _workbench.SetWindowSize(80, 24);
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _workbench.Dispose();
    }

    /**
    * <summary>
    * A confirmation is as wide as its message, buttons, and title need, centered, with its
    * message, a blank row, and its buttons centered on the last row, the default selected.
    * While it is open, the context keys say so, those of the focus are false, and the cursor
    * is hidden.
    * </summary>
    */
    [Fact]
    public async Task AConfirmationIsLaidOutInTheMiddle()
    {
        Task<string?> answer = _workbench.ConfirmAsync(ChangedOnDisk(), TestContext.Current.CancellationToken);
        DialogView view = Dialog();
        Assert.Equal(DialogKind.Confirmation, view.Kind);
        Assert.Equal(new CellRectangle(10, 9, 59, 5), view.Bounds);
        Assert.Equal("File Changed on Disk", view.Title);
        Assert.Equal([(10, "a.txt changed on disk, and it has unsaved changes here.")], view.Lines.Select(line => (line.Row, line.Text.Text)));
        Assert.Equal(
            [("reload", "[ Reload ]", 24, 12, false), ("keep", "[ Keep My Changes ]", 36, 12, true)],
            view.Buttons.Select(button => (button.Id, button.Text, button.Column, button.Row, button.IsSelected)));
        Assert.Null(view.Field);
        Assert.Empty(view.Items);
        Assert.Null(_workbench.Current.Cursor);
        Assert.Equal(true, _context.GetValue(Workbench.DialogOpenKey));
        Assert.Equal(true, _context.GetValue(Workbench.DialogHasButtonsKey));
        Assert.Equal(false, _context.GetValue(Workbench.DialogHasInputKey));
        Assert.Equal(false, _context.GetValue(Workbench.EditorFocusKey));
        Assert.False(answer.IsCompleted);

        Press("escape");
        Assert.Null(_workbench.Current.Dialog);
        Assert.Equal(false, _context.GetValue(Workbench.DialogOpenKey));
        Assert.Equal(true, _context.GetValue(Workbench.EditorFocusKey));
        Assert.Null(await answer);
    }

    /**
    * <summary>
    * The arrows, Tab, and Shift+Tab move between the buttons, wrapping around; Enter and
    * Space press the selected one, and the one who asked gets its id.
    * </summary>
    */
    [Fact]
    public async Task TheKeysMoveBetweenButtonsAndPressThem()
    {
        Task<string?> first = _workbench.ConfirmAsync(ChangedOnDisk(), TestContext.Current.CancellationToken);
        Press("right");
        Assert.Equal("reload", SelectedButton());
        Press("left");
        Assert.Equal("keep", SelectedButton());
        Press("tab");
        Assert.Equal("reload", SelectedButton());
        Press("shift+tab");
        Press("down");
        Assert.Equal("reload", SelectedButton());
        Press("enter");
        Assert.Equal("reload", await first);

        Task<string?> second = _workbench.ConfirmAsync(ChangedOnDisk(), TestContext.Current.CancellationToken);
        Press("space");
        Assert.Equal("keep", await second);
    }

    /**
    * <summary>
    * One dialog shows at a time: those asked for while one is open open in turn, in the
    * order asked, and a canceled token takes a dialog back, waiting or open, canceling its
    * task.
    * </summary>
    */
    [Fact]
    public async Task DialogsWaitTheirTurnAndCanBeTakenBack()
    {
        using CancellationTokenSource second = new();
        using CancellationTokenSource third = new();
        Task<string?> one = _workbench.ConfirmAsync(Question("One"), TestContext.Current.CancellationToken);
        Task<string?> two = _workbench.ConfirmAsync(Question("Two"), second.Token);
        Task<string?> three = _workbench.ConfirmAsync(Question("Three"), third.Token);
        Task<string?> four = _workbench.PromptAsync(new TextPrompt { Title = "Four" }, TestContext.Current.CancellationToken);
        Assert.Equal("One", Dialog().Title);

        // Taken back while waiting
        await second.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => two);
        Assert.Equal("One", Dialog().Title);

        Press("enter");
        Assert.Equal("yes", await one);
        Assert.Equal("Three", Dialog().Title);

        // Taken back while open: the next one opens
        await third.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => three);
        Assert.Equal("Four", Dialog().Title);
        Press("escape");
        Assert.Null(await four);
        Assert.Null(_workbench.Current.Dialog);

        // A token canceled already opens nothing
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _workbench.ConfirmAsync(Question("Five"), second.Token));
        Assert.Null(_workbench.Current.Dialog);
    }

    /**
    * <summary>
    * A dialog is modal: while it is open the user can run only the dialogs' commands, so a
    * key bound to another command does nothing (it runs once the dialog closes), menus do
    * not open, from the keys or the mouse, and a click outside the dialog does nothing; a
    * program can still run any command. A dialog that opens closes the open menu.
    * </summary>
    */
    [Fact]
    public void ADialogIsModal()
    {
        Assert.True(_workbench.OpenMenu(Menus.File));
        Task<string?> answer = _workbench.ConfirmAsync(ChangedOnDisk(), TestContext.Current.CancellationToken);
        Assert.Null(_workbench.Current.MenuBar.Menu);
        Assert.Equal(false, _context.GetValue(Workbench.MenuOpenKey));

        Press("f5");
        Assert.Equal(0, _runs);
        Assert.False(_dispatcher.IsEnabled("test.run"));
        Assert.True(_dispatcher.IsEnabled(DialogCommands.AcceptId));
        Assert.Equal(CommandOutcome.Disabled, Execute("test.run", CommandSource.KeyBinding));
        Assert.Equal(CommandOutcome.Disabled, Execute("test.run", CommandSource.Menu));
        Assert.Equal(CommandOutcome.Succeeded, Execute("test.run", CommandSource.Program));
        Assert.Equal(1, _runs);

        Press("f10");
        Press("alt+f");
        Assert.False(_workbench.OpenMenu(Menus.File));
        Click(1, 0);
        Click(0, 23);
        Assert.Null(_workbench.Current.MenuBar.Menu);
        Assert.NotNull(_workbench.Current.Dialog);
        Assert.False(answer.IsCompleted);

        Press("escape");
        Press("f5");
        Assert.Equal(2, _runs);
        Assert.True(_dispatcher.IsEnabled("test.run"));
        Assert.False(_dispatcher.IsEnabled(DialogCommands.AcceptId));
    }

    /**
    * <summary>
    * A prompt is the widest dialog, centered, with its message, its text field after a mark,
    * and a row for what is wrong with the text; the cursor is in the field. Keys type text,
    * Space a space, and the arrows, Home, End, Backspace, and Delete edit it; a paste goes in
    * without its last line break and with the others made spaces. While the check finds
    * something wrong, it shows, and Enter does nothing.
    * </summary>
    */
    [Fact]
    public async Task APromptTakesTypedAndPastedText()
    {
        Task<string?> answer = _workbench.PromptAsync(new TextPrompt
        {
            Title = "Rename",
            Message = "New name:",
            Text = "old.txt",
            Validate = text => text.Length == 0 ? "Enter a name." : null,
        }, TestContext.Current.CancellationToken);
        DialogView view = Dialog();
        Assert.Equal(DialogKind.TextPrompt, view.Kind);
        Assert.Equal(new CellRectangle(10, 9, 60, 5), view.Bounds);
        Assert.Equal([(10, "New name:", StyleTokens.Default), (11, "> ", StyleTokens.DialogBorder)], view.Lines.Select(line => (line.Row, line.Text.Text, line.Text.Spans[0].Style)));
        Assert.Equal(new DialogFieldView(14, 11, 54, "old.txt", false), view.Field);
        Assert.Equal(new CursorView(21, 11, CursorShape.Bar, true), _workbench.Current.Cursor);
        Assert.Equal(true, _context.GetValue(Workbench.DialogHasInputKey));

        Press("backspace");
        Press("backspace");
        Press("backspace");
        Press("m");
        Press("D");
        Assert.Equal("old.mD", FieldText());
        Press("home");
        Press("delete");
        Press("right");
        Press("space");
        Press("end");
        Press("left");
        Assert.Equal("l d.mD", FieldText());
        Assert.Equal(new CursorView(19, 11, CursorShape.Bar, true), _workbench.Current.Cursor);
        _events.Publish(new TextPasted("x\ny\r\n"));
        Assert.Equal("l d.mx yD", FieldText());

        // Nothing typed yet with Ctrl or Alt
        Press("ctrl+x");
        Press("alt+x");
        Assert.Equal("l d.mx yD", FieldText());

        Press("home");
        for (int index = 0; index < 9; index++)
        {
            Press("delete");
        }

        Assert.Equal(string.Empty, FieldText());
        Assert.Equal((12, "Enter a name.", StyleTokens.Error), Dialog().Lines.Select(line => (line.Row, line.Text.Text, line.Text.Spans[0].Style)).Last());
        Press("enter");
        Assert.False(answer.IsCompleted);
        Press("a");
        Assert.Equal(2, Dialog().Lines.Count);
        Press("enter");
        Assert.Equal("a", await answer);
    }

    /**
    * <summary>
    * Keys typed into a dialog stay in order with the keys that run commands, even when the
    * loop handles them all in one go: typed text goes in at once rather than being posted.
    * </summary>
    */
    [Fact]
    public void TypedKeysStayInOrderWithEditingKeys()
    {
        Task<string?> answer = _workbench.PromptAsync(new TextPrompt { Title = "Name" }, TestContext.Current.CancellationToken);
        _loop.Hold();
        Press("a");
        Press("b");
        Press("backspace");
        Press("c");
        _loop.Release();
        Assert.Equal("ac", FieldText());
        Assert.False(answer.IsCompleted);
    }

    /** <summary>A secret is shown as a * for each character, wide and joined ones too, and answered as it was typed.</summary> */
    [Fact]
    public async Task ASecretIsNotShown()
    {
        Task<string?> answer = _workbench.PromptAsync(new TextPrompt { Title = "Git", IsSecret = true, Text = "pé字" }, TestContext.Current.CancellationToken);
        Assert.Equal("***", FieldText());
        Press("x");
        Assert.Equal("****", FieldText());
        Press("left");
        Press("left");
        Press("backspace");
        Assert.Equal("***", FieldText());
        Press("enter");
        Assert.Equal("p字x", await answer);

        _ = _workbench.PromptAsync(new TextPrompt { Title = "Git", IsSecret = true, Text = new string('a', 80) }, TestContext.Current.CancellationToken);
        Assert.Equal(new string('*', 53), FieldText());
    }

    /**
    * <summary>
    * A long text scrolls in its field so the cursor stays in it, and a prompt shows its
    * placeholder while its text is empty.
    * </summary>
    */
    [Fact]
    public void ALongTextScrollsInItsField()
    {
        _ = _workbench.PromptAsync(new TextPrompt { Title = "Name", Placeholder = "untitled.txt" }, TestContext.Current.CancellationToken);
        Assert.Equal(new DialogFieldView(14, 11, 54, "untitled.txt", true), Dialog().Field);
        _events.Publish(new TextPasted(new string('a', 50) + "0123456789"));
        Assert.Equal(new string('a', 43) + "0123456789", Dialog().Field!.Text);
        Assert.Equal(new CursorView(67, 11, CursorShape.Bar, true), _workbench.Current.Cursor);
        Press("home");
        Assert.Equal(new string('a', 50) + "0123", Dialog().Field!.Text);
        Assert.Equal(new CursorView(14, 11, CursorShape.Bar, true), _workbench.Current.Cursor);
    }

    /**
    * <summary>
    * A pick list shows its filter and its items in order, the first selected, and tells its
    * caller of the selection. Typing filters the items, best first, the matched characters
    * marked and the descriptions after the titles; the arrows move the selection, and Enter
    * chooses it. When nothing matches, the list says so, Enter does nothing, and the caller
    * is told nothing is selected.
    * </summary>
    */
    [Fact]
    public async Task APickListFiltersAsTheUserTypes()
    {
        List<string?> selections = [];
        Task<PickListItem<int>?> answer = _workbench.PickAsync(new PickList<int>
        {
            Title = "Open File",
            Placeholder = "Type to search",
            Items =
            [
                new PickListItem<int>(1, "README.md") { Description = "docs" },
                new PickListItem<int>(2, "plan.md"),
                new PickListItem<int>(3, "src/Workbench.cs"),
                new PickListItem<int>(4, "thread.md"),
            ],
            SelectionChanged = item => selections.Add(item?.Title),
        }, TestContext.Current.CancellationToken);
        DialogView view = Dialog();
        Assert.Equal(DialogKind.PickList, view.Kind);
        Assert.Equal(new CellRectangle(10, 5, 60, 8), view.Bounds);
        Assert.Equal([7], view.Separators);
        Assert.Equal(new DialogFieldView(14, 6, 54, "Type to search", true), view.Field);
        Assert.Equal(
            [(8, "README.md  docs", true), (9, "plan.md", false), (10, "src/Workbench.cs", false), (11, "thread.md", false)],
            view.Items.Select(item => (item.Row, item.Text.Text, item.IsSelected)));
        Assert.Equal(["README.md"], selections);
        Assert.Equal(true, _context.GetValue(Workbench.DialogHasListKey));

        foreach (char typed in "read")
        {
            Press(typed.ToString());
        }

        view = Dialog();
        Assert.Equal(new CellRectangle(10, 5, 60, 6), view.Bounds);
        Assert.Equal(["README.md  docs", "thread.md"], view.Items.Select(item => item.Text.Text));
        Assert.Equal(
            [("READ", StyleTokens.DialogMatch), ("ME.md", StyleTokens.Default), ("  docs", StyleTokens.Muted)],
            view.Items[0].Text.Spans.Select(span => (span.Text, span.Style)));
        Assert.Equal([("th", StyleTokens.Default), ("read", StyleTokens.DialogMatch), (".md", StyleTokens.Default)], view.Items[1].Text.Spans.Select(span => (span.Text, span.Style)));
        Assert.Equal(["README.md"], selections);

        Press("down");
        Assert.Equal([false, true], Dialog().Items.Select(item => item.IsSelected));
        Assert.Equal(["README.md", "thread.md"], selections);

        Press("z");
        Assert.Equal([(8, Workbench.NoMatchesText, StyleTokens.Muted, false)], Dialog().Items.Select(item => (item.Row, item.Text.Text, item.Text.Spans[0].Style, item.IsSelected)));
        Assert.Equal(["README.md", "thread.md", null], selections);
        Press("enter");
        Assert.False(answer.IsCompleted);

        Press("backspace");
        Press("down");
        Press("enter");
        PickListItem<int>? chosen = await answer;
        Assert.Equal((4, "thread.md"), (chosen?.Value, chosen?.Title));
    }

    /**
    * <summary>
    * A pick list whose items follow its text opens with its text, gets new items when the
    * text names another folder, and filters them by the part after it. Tab puts the selected
    * item's completion in the filter, and moves the selection for an item without one; Enter
    * on a folder goes into it rather than choosing it, and chooses a file.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task APickListCanCompletePaths()
    {
        Dictionary<string, PickListItem<string>[]> folders = new()
        {
            [""] = [Folder("src/"), FileItem("README.md"), FileItem("plan.md")],
            ["src/"] = [Folder("src/core/"), FileItem("src/main.cs")],
            ["src/core/"] = [FileItem("src/core/a.cs")],
        };
        List<string> asked = [];
        Task<PickListItem<string>?> answer = _workbench.PickAsync(new PickList<string>
        {
            Title = "Open File",
            Items = [],
            Text = "r",
            ItemsFor = text =>
            {
                asked.Add(text);
                string folder = text[..(text.LastIndexOf('/') + 1)];
                return new PickListItems<string>(folders.GetValueOrDefault(folder, []), text[folder.Length..]);
            },
        }, TestContext.Current.CancellationToken);

        Assert.Equal("r", FieldText());
        Assert.Equal(["README.md", "src/"], Dialog().Items.Select(item => item.Text.Text));
        Assert.Equal(false, _context.GetValue(Workbench.DialogCanCompleteKey));

        // Tab completes the folder, whose items follow; Enter on a folder goes into it
        Press("backspace");
        Assert.Equal(true, _context.GetValue(Workbench.DialogCanCompleteKey));
        Press("tab");
        Assert.Equal("src/", FieldText());
        Assert.Equal(["src/core/", "src/main.cs"], Dialog().Items.Select(item => item.Text.Text));
        Press("enter");
        Assert.Equal("src/core/", FieldText());
        Assert.False(answer.IsCompleted);
        Assert.Equal(["src/core/a.cs"], Dialog().Items.Select(item => item.Text.Text));

        // Without a completion, Tab moves the selection
        Press("backspace");
        Press("backspace");
        Press("backspace");
        Press("backspace");
        Press("backspace");
        Assert.Equal("src/", FieldText());
        Press("down");
        Assert.Equal(false, _context.GetValue(Workbench.DialogCanCompleteKey));
        Press("tab");
        Assert.Equal("src/core/", SelectedItem());
        Press("down");
        Press("enter");
        PickListItem<string>? chosen = await answer;
        Assert.Equal("src/main.cs", chosen?.Value);
        Assert.Equal(["r", "", "src/", "src/core/", "src/core", "src/cor", "src/co", "src/c", "src/"], asked);
    }

    /**
    * <summary>
    * A long pick list shows ten items around the selection: Page Down and Page Up move a
    * page and stop at the ends, Down and Up wrap around, the wheel moves one item, and a
    * click on an item chooses it. A pick list with no items says so.
    * </summary>
    */
    [Fact]
    public async Task ALongPickListScrollsWithTheSelection()
    {
        Task<PickListItem<int>?> answer = _workbench.PickAsync(new PickList<int>
        {
            Title = "Items",
            Items = [.. Enumerable.Range(0, 30).Select(index => new PickListItem<int>(index, $"item {index:00}"))],
        }, TestContext.Current.CancellationToken);
        Assert.Equal(new CellRectangle(10, 5, 60, 14), Dialog().Bounds);
        Assert.Equal(("item 00", "item 09"), ShownItems());

        Press("pagedown");
        Assert.Equal("item 10", SelectedItem());
        Assert.Equal(("item 01", "item 10"), ShownItems());
        Press("pageup");
        Assert.Equal("item 00", SelectedItem());
        Assert.Equal(("item 00", "item 09"), ShownItems());
        Press("up");
        Assert.Equal("item 29", SelectedItem());
        Assert.Equal(("item 20", "item 29"), ShownItems());
        Press("pagedown");
        Assert.Equal("item 29", SelectedItem());
        Press("down");
        Assert.Equal("item 00", SelectedItem());

        Wheel(MouseButton.WheelDown, 20, 10);
        Wheel(MouseButton.WheelUp, 20, 10);
        Wheel(MouseButton.WheelUp, 20, 10);
        Assert.Equal("item 00", SelectedItem());
        Wheel(MouseButton.WheelDown, 20, 10);
        Assert.Equal("item 01", SelectedItem());

        Click(20, 11);
        Assert.Equal(3, (await answer)?.Value);

        Task<PickListItem<int>?> empty = _workbench.PickAsync(new PickList<int> { Title = "Nothing", Items = [] }, TestContext.Current.CancellationToken);
        Assert.Equal([Workbench.NoItemsText], Dialog().Items.Select(item => item.Text.Text));
        Press("enter");
        Assert.False(empty.IsCompleted);
        Press("escape");
        Assert.Null(await empty);
    }

    /**
    * <summary>
    * A pick list shows an item's keys at the right end of its row, after its title and
    * description, and leaves them out of a row too narrow for them and a few cells of the
    * title.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task APickListShowsItemsKeysAtTheRight()
    {
        Task<PickListItem<int>?> answer = _workbench.PickAsync(new PickList<int>
        {
            Title = "Commands",
            Items =
            [
                new PickListItem<int>(1, "File: Save") { Description = "the file", Keys = "ctrl+s" },
                new PickListItem<int>(2, "File: Revert"),
            ],
        }, TestContext.Current.CancellationToken);
        DialogView view = Dialog();
        Assert.Equal(
            ["File: Save  the file" + new string(' ', 30) + "ctrl+s", "File: Revert"],
            view.Items.Select(item => item.Text.Text));
        Assert.Equal(
            [("File: Save", StyleTokens.Default), ("  the file", StyleTokens.Muted), (new string(' ', 30), StyleTokens.Default), ("ctrl+s", StyleTokens.Keys)],
            view.Items[0].Text.Spans.Select(span => (span.Text, span.Style)));

        // The filter's matches are marked in the title, not in the keys
        Press("s");
        Assert.Equal(
            [("File: ", StyleTokens.Default), ("S", StyleTokens.DialogMatch), ("ave", StyleTokens.Default), ("  the file", StyleTokens.Muted), (new string(' ', 30), StyleTokens.Default), ("ctrl+s", StyleTokens.Keys)],
            Dialog().Items[0].Text.Spans.Select(span => (span.Text, span.Style)));

        // A narrower window cuts the title before the keys, until the row, 20 cells and then 19, has no room for them and 12 cells of it
        _workbench.SetWindowSize(26, 24);
        Assert.Equal(["File: Save  t…  ctrl+s"], Dialog().Items.Select(item => item.Text.Text));
        _workbench.SetWindowSize(24, 24);
        Assert.Equal(["File: Save    ctrl+s"], Dialog().Items.Select(item => item.Text.Text));
        _workbench.SetWindowSize(23, 24);
        Assert.Equal(["File: Save  the fi…"], Dialog().Items.Select(item => item.Text.Text));

        Press("enter");
        Assert.Equal(1, (await answer)?.Value);
    }

    /**
    * <summary>
    * A click on a button presses it, a click in a text field puts the cursor there, and
    * clicks on the border, the message, or outside the dialog do nothing.
    * </summary>
    */
    [Fact]
    public async Task TheMouseWorksTheDialog()
    {
        Task<string?> confirmed = _workbench.ConfirmAsync(ChangedOnDisk(), TestContext.Current.CancellationToken);
        Click(10, 12);
        Click(23, 12);
        Click(30, 10);
        Click(30, 3);
        Assert.False(confirmed.IsCompleted);
        Click(26, 12);
        Assert.Equal("reload", await confirmed);

        Task<string?> prompted = _workbench.PromptAsync(new TextPrompt { Title = "Name", Text = "abcdef" }, TestContext.Current.CancellationToken);
        Click(16, 11);
        Assert.Equal(new CursorView(16, 11, CursorShape.Bar, true), _workbench.Current.Cursor);
        Press("x");
        Assert.Equal("abxcdef", FieldText());
        Click(60, 11);
        Assert.Equal(new CursorView(21, 11, CursorShape.Bar, true), _workbench.Current.Cursor);
        Press("escape");
        Assert.Null(await prompted);
    }

    /**
    * <summary>
    * A small window fits the dialog in it: a narrow one wraps a confirmation's message and
    * cuts its title short, and a short one shows the message's first lines and fewer of a
    * pick list's items.
    * </summary>
    */
    [Fact]
    public void ASmallWindowFitsTheDialog()
    {
        _workbench.SetWindowSize(30, 7);
        _ = _workbench.ConfirmAsync(ChangedOnDisk(), TestContext.Current.CancellationToken);
        DialogView view = Dialog();
        Assert.Equal(new CellRectangle(0, 0, 30, 7), view.Bounds);
        Assert.Equal(["a.txt changed on disk, and", "it has unsaved changes", "here."], view.Lines.Select(line => line.Text.Text));
        Assert.Equal("File Changed on Disk", view.Title);
        Assert.Equal([5, 5], view.Buttons.Select(button => button.Row));

        _workbench.SetWindowSize(30, 6);
        Assert.Equal(["a.txt changed on disk, and", "it has unsaved changes"], Dialog().Lines.Select(line => line.Text.Text));
        _workbench.SetWindowSize(20, 6);
        Assert.Equal("File Changed…", Dialog().Title);
        Press("escape");

        _ = _workbench.PickAsync(new PickList<int>
        {
            Title = "Items",
            Items = [.. Enumerable.Range(0, 30).Select(index => new PickListItem<int>(index, $"item {index:00}"))],
        }, TestContext.Current.CancellationToken);
        Assert.Equal(new CellRectangle(0, 0, 20, 6), Dialog().Bounds);
        Assert.Equal(2, Dialog().Items.Count);
    }

    /**
    * <summary>
    * Disposing the workbench cancels the dialog open and those waiting, so nobody waits for
    * an answer forever.
    * </summary>
    */
    [Fact]
    public async Task DisposingCancelsTheDialogs()
    {
        Task<string?> open = _workbench.ConfirmAsync(ChangedOnDisk(), TestContext.Current.CancellationToken);
        Task<string?> waiting = _workbench.PromptAsync(new TextPrompt { Title = "Name" }, TestContext.Current.CancellationToken);
        _workbench.Dispose();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => open);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
    }

    /**
    * <summary>
    * The checks on what is asked: a confirmation needs buttons, and a default among them.
    * </summary>
    */
    [Fact]
    public void ConfirmationsAreChecked()
    {
        Assert.Throws<ArgumentException>(() => { _ = _workbench.ConfirmAsync(new Confirmation { Title = "T", Message = "M", Buttons = [] }, TestContext.Current.CancellationToken); });
        Assert.Throws<ArgumentException>(() => { _ = _workbench.ConfirmAsync(ChangedOnDisk() with { DefaultButton = 2 }, TestContext.Current.CancellationToken); });
        Assert.Null(_workbench.Current.Dialog);
    }

    /**
    * <summary>
    * The confirmation the tests ask: a message on one line, and two buttons, the second the
    * default.
    * </summary>
    * <returns>The confirmation.</returns>
    */
    private static Confirmation ChangedOnDisk()
    {
        return new Confirmation
        {
            Title = "File Changed on Disk",
            Message = "a.txt changed on disk, and it has unsaved changes here.",
            Buttons = [new DialogButton("reload", "Reload"), new DialogButton("keep", "Keep My Changes")],
            DefaultButton = 1,
        };
    }

    /**
    * <summary>
    * A confirmation with one button, "yes".
    * </summary>
    * <param name="title">Its title.</param>
    * <returns>The confirmation.</returns>
    */
    private static Confirmation Question(string title)
    {
        return new Confirmation { Title = title, Message = "Sure?", Buttons = [new DialogButton("yes", "Yes")] };
    }

    /**
    * <summary>
    * A pick list with a preview takes most of the window, a tenth left free on each side: its
    * filter across the top, as many rows as fit at the left, a line down the middle, and the
    * selected item's preview at the right, cut to fit. The preview follows the selection, and
    * the list's id is in the context while it is open. A click on a row chooses it; a click
    * on the preview does nothing.
    * </summary>
    */
    [Fact]
    public async Task APickListWithAPreviewIsLargeAndPreviewsTheSelectedItem()
    {
        _workbench.SetWindowSize(100, 30);
        List<string> asked = [];
        Task<PickListItem<int>?> answer = _workbench.PickAsync(new PickList<int>
        {
            Title = "Go to File",
            Id = "finder",
            Items = [.. Enumerable.Range(1, 40).Select(number => new PickListItem<int>(number, $"file{number:00}.txt"))],
            Preview = (item, _) =>
            {
                asked.Add(item.Title);
                return Task.FromResult<IReadOnlyList<StyledLine>>([StyledLine.Plain($"first line of {item.Title}, long enough to be cut at the edge of the preview"), StyledLine.Plain("\tsecond")]);
            },
        }, TestContext.Current.CancellationToken);

        DialogView view = Dialog();
        Assert.Equal(new CellRectangle(10, 3, 80, 24), view.Bounds);
        Assert.Equal([5], view.Separators);
        Assert.Equal(20, view.Items.Count);
        Assert.Equal((6, "file01.txt", true), (view.Items[0].Row, view.Items[0].Text.Text, view.Items[0].IsSelected));
        Assert.Equal(25, view.Items[^1].Row);
        DialogPreviewView preview = Assert.IsType<DialogPreviewView>(view.Preview);
        Assert.Equal(50, preview.Divider);
        Assert.Equal(50, view.ListRight);
        Assert.Equal(new CellRectangle(52, 6, 36, 20), preview.Bounds);
        Assert.Equal(["first line of file01.txt, long enoug", "^Isecond"], preview.Lines.Select(line => line.Text));
        Assert.Equal("finder", _context.GetValue(PickListContextKeys.Id));

        Press("down");
        Assert.Equal(["file01.txt", "file02.txt"], asked);
        Assert.StartsWith("first line of file02.txt", Dialog().Preview!.Lines[0].Text, StringComparison.Ordinal);

        Click(60, 7);
        Assert.False(answer.IsCompleted);
        Click(20, 8);
        PickListItem<int>? chosen = await answer;
        Assert.Equal(3, chosen?.Value);
        Assert.Equal(string.Empty, _context.GetValue(PickListContextKeys.Id));
    }

    /**
    * <summary>
    * A preview's control characters show as their notation, and a narrow window shows a
    * large list's rows across the box without a preview, as does a window too short for any
    * row.
    * </summary>
    */
    [Fact]
    public void ANarrowWindowShowsALargeListWithoutItsPreview()
    {
        _ = _workbench.PickAsync(new PickList<int>
        {
            Title = "Go to File",
            Items = [new PickListItem<int>(1, "a.txt")],
            Preview = (_, _) => Task.FromResult<IReadOnlyList<StyledLine>>([StyledLine.Plain("a\tb")]),
        }, TestContext.Current.CancellationToken);

        DialogView view = Dialog();
        Assert.Equal(new CellRectangle(8, 2, 64, 20), view.Bounds);
        Assert.Null(view.Preview);
        Assert.Equal(71, view.ListRight);
        Assert.Equal(string.Empty, _context.GetValue(PickListContextKeys.Id));

        _workbench.SetWindowSize(100, 30);
        Assert.Equal("a^Ib", Dialog().Preview!.Lines[0].Text);

        // A row free above and below: 6 rows leave the box 4, the filter's row and the line under it inside its border
        _workbench.SetWindowSize(100, 6);
        Assert.Equal((new CellRectangle(10, 1, 80, 4), 0), (Dialog().Bounds, Dialog().Items.Count));
        Assert.Null(Dialog().Preview);
        _workbench.SetWindowSize(100, 7);
        Assert.Single(Dialog().Items);
        Assert.Equal(new CellRectangle(52, 4, 36, 1), Dialog().Preview!.Bounds);
    }

    /**
    * <summary>
    * A preview is asked for each item selected, the request before canceled; one that
    * arrives after its item is no longer selected is not shown, the last one shown stays
    * until the next arrives, one that fails shows nothing, and closing the list cancels the
    * one under way.
    * </summary>
    */
    [Fact]
    public async Task APreviewFollowsTheSelectionAndIsCanceledWhenItChanges()
    {
        _workbench.SetWindowSize(100, 30);
        Dictionary<string, (TaskCompletionSource<IReadOnlyList<StyledLine>> Lines, CancellationToken Token)> asked = [];
        Task<PickListItem<int>?> answer = _workbench.PickAsync(new PickList<int>
        {
            Title = "Go to File",
            Items = [new PickListItem<int>(1, "one"), new PickListItem<int>(2, "two"), new PickListItem<int>(3, "three")],
            Preview = (item, token) =>
            {
                // Completing it runs the workbench's wait for it at once, on the test's thread
                TaskCompletionSource<IReadOnlyList<StyledLine>> lines = new();
                asked[item.Title] = (lines, token);
                return lines.Task;
            },
        }, TestContext.Current.CancellationToken);
        Assert.Empty(Dialog().Preview!.Lines);

        asked["one"].Lines.SetResult([StyledLine.Plain("1")]);
        Assert.Equal(["1"], Dialog().Preview!.Lines.Select(line => line.Text));

        Press("down");
        Assert.Equal(["1"], Dialog().Preview!.Lines.Select(line => line.Text));
        Press("down");
        Assert.True(asked["two"].Token.IsCancellationRequested);
        asked["two"].Lines.SetResult([StyledLine.Plain("2")]);
        Assert.Equal(["1"], Dialog().Preview!.Lines.Select(line => line.Text));
        asked["three"].Lines.SetException(new IOException("gone"));
        Assert.Empty(Dialog().Preview!.Lines);

        Press("up");
        Assert.False(asked["two"].Token.IsCancellationRequested);
        Press("escape");
        Assert.True(asked["two"].Token.IsCancellationRequested);
        Assert.Null(await answer);
    }

    /**
    * <summary>
    * A list can open on an item, which it scrolls to the middle of its rows, while its text
    * keeps the item; otherwise the best match is selected. The context key for text in the
    * field follows the filter.
    * </summary>
    */
    [Fact]
    public void APickListOpensOnTheItemAskedFor()
    {
        PickListItem<int>[] items = [.. Enumerable.Range(0, 30).Select(index => new PickListItem<int>(index, $"item {index:00}"))];
        _ = _workbench.PickAsync(new PickList<int> { Title = "Items", Items = items, SelectedIndex = 20 }, TestContext.Current.CancellationToken);
        Assert.Equal("item 20", SelectedItem());
        Assert.Equal(("item 16", "item 25"), ShownItems());
        Assert.Equal(false, _context.GetValue(Workbench.DialogHasTextKey));
        Press("down");
        Assert.Equal(("item 16", "item 25"), ShownItems());
        Press("escape");

        _ = _workbench.PickAsync(new PickList<int> { Title = "Items", Items = items, Text = "item 2", SelectedIndex = 25 }, TestContext.Current.CancellationToken);
        Assert.Equal("item 25", SelectedItem());
        Assert.Equal(true, _context.GetValue(Workbench.DialogHasTextKey));
        Press("escape");
        _ = _workbench.PickAsync(new PickList<int> { Title = "Items", Items = items, Text = "item 2", SelectedIndex = 5 }, TestContext.Current.CancellationToken);
        Assert.Equal(("item 20", "item 20"), (SelectedItem(), ShownItems().First));
        Press("backspace");
        Press("backspace");
        Press("backspace");
        Press("backspace");
        Press("backspace");
        Press("backspace");
        Assert.Equal(false, _context.GetValue(Workbench.DialogHasTextKey));
    }

    /**
    * <summary>
    * A list that searches descriptions finds an item whose title does not match when each
    * word matches its title or is part of its description, after those whose titles match.
    * </summary>
    */
    [Fact]
    public void APickListCanFindItemsByTheirDescriptions()
    {
        PickListItem<int>[] items =
        [
            new PickListItem<int>(1, "alpha") { Description = "Wraps long lines" },
            new PickListItem<int>(2, "beta") { Description = "Sets the TAB width" },
            new PickListItem<int>(3, "wrapper"),
        ];
        _ = _workbench.PickAsync(new PickList<int> { Title = "Items", Items = items, Text = "wrap", SearchesDescriptions = true }, TestContext.Current.CancellationToken);
        Assert.Equal(["wrapper", "alpha  Wraps long lines"], Dialog().Items.Select(item => item.Text.Text));
        Press("escape");

        _ = _workbench.PickAsync(new PickList<int> { Title = "Items", Items = items, Text = "tab beta", SearchesDescriptions = true }, TestContext.Current.CancellationToken);
        Assert.Equal(["beta  Sets the TAB width"], Dialog().Items.Select(item => item.Text.Text));
        Press("escape");

        _ = _workbench.PickAsync(new PickList<int> { Title = "Items", Items = items, Text = "wrap" }, TestContext.Current.CancellationToken);
        Assert.Equal(["wrapper"], Dialog().Items.Select(item => item.Text.Text));
    }

    /**
    * <summary>
    * A list filled again asks for its items again, keeps the item at the same index
    * selected and its scrolling, tells of the new item, and asks for its preview again; only
    * the list with the id given is filled again.
    * </summary>
    */
    [Fact]
    public void APickListFilledAgainKeepsItsPlace()
    {
        _workbench.SetWindowSize(100, 30);
        int version = 1;
        int previews = 0;
        List<string?> reported = [];
        _ = _workbench.PickAsync(new PickList<int>
        {
            Title = "Settings",
            Id = "settings",
            Items = [],
            ItemsFor = text => new PickListItems<int>([.. Enumerable.Range(0, 40).Select(index => new PickListItem<int>(index, $"setting {index:00}") { Keys = $"v{version}" })], text),
            SelectionChanged = item => reported.Add(item?.Keys),
            Preview = (item, _) =>
            {
                previews++;
                return Task.FromResult<IReadOnlyList<StyledLine>>([StyledLine.Plain($"{item.Title} {item.Keys}")]);
            },
        }, TestContext.Current.CancellationToken);
        Press("pagedown");
        Press("pagedown");
        Press("up");
        string selected = SelectedItem();
        (string First, string Last) shown = ShownItems();
        int asked = previews;

        version = 2;
        Assert.True(_workbench.RefreshPickList("settings"));
        Assert.Equal(selected.Replace("v1", "v2", StringComparison.Ordinal), SelectedItem());
        Assert.Equal((shown.First.Replace("v1", "v2", StringComparison.Ordinal), shown.Last.Replace("v1", "v2", StringComparison.Ordinal)), ShownItems());
        Assert.Equal("v2", reported[^1]);
        Assert.Equal(asked + 1, previews);
        Assert.EndsWith(" v2", Dialog().Preview!.Lines[0].Text, StringComparison.Ordinal);
        Assert.False(_workbench.RefreshPickList("other"));
        Press("escape");
        Assert.False(_workbench.RefreshPickList("settings"));
    }

    /**
    * <summary>
    * A preview that wraps breaks its lines at spaces within its width, and within a word too
    * long for it, keeping their styles; a blank line stays.
    * </summary>
    */
    [Fact]
    public void APreviewCanWrapItsLines()
    {
        _workbench.SetWindowSize(100, 30);
        StyledLine sentence = new([new StyledSpan("Default:", StyleTokens.Muted), new StyledSpan(" the width of a tab stop, in columns, as the editor draws it and as it indents")]);
        _ = _workbench.PickAsync(new PickList<int>
        {
            Title = "Settings",
            Items = [new PickListItem<int>(1, "editor.tab-size")],
            Preview = (_, _) => Task.FromResult<IReadOnlyList<StyledLine>>([sentence, StyledLine.Plain(string.Empty), StyledLine.Plain(new string('x', 40))]),
            WrapsPreview = true,
        }, TestContext.Current.CancellationToken);

        DialogPreviewView preview = Dialog().Preview!;
        Assert.Equal(36, preview.Bounds.Width);
        Assert.Equal(
            ["Default: the width of a tab stop, in", "columns, as the editor draws it and", "as it indents", string.Empty, new string('x', 36), "xxxx"],
            preview.Lines.Select(line => line.Text));
        Assert.Equal([StyleTokens.Muted, StyleTokens.Default], preview.Lines[0].Spans.Select(span => span.Style));
    }

    /**
    * <summary>
    * A list can take more of the box's width than its preview, which shows while both have
    * room: 60 percent of 78 cells is 46 for the rows, 29 for the preview's text; of 62, 37
    * and 22; a list that leaves its preview fewer than 24 cells shows none.
    * </summary>
    */
    [Fact]
    public void APickListCanTakeMoreOfTheWidthThanItsPreview()
    {
        _workbench.SetWindowSize(100, 30);
        PickList<int> list = new()
        {
            Title = "Settings",
            Items = [new PickListItem<int>(1, "editor.tab-size") { Keys = "• 8 (user)" }],
            Preview = (_, _) => Task.FromResult<IReadOnlyList<StyledLine>>([StyledLine.Plain("How many cells apart tab stops are")]),
            ListWidthPercent = 60,
        };
        _ = _workbench.PickAsync(list, TestContext.Current.CancellationToken);
        Assert.Equal(44, Dialog().Items[0].Text.Text.Length);
        Assert.Equal(10 + 1 + 46, Dialog().Preview!.Divider);
        Assert.Equal(29, Dialog().Preview!.Bounds.Width);

        _workbench.SetWindowSize(80, 24);
        Assert.Equal(8 + 1 + 37, Dialog().Preview!.Divider);
        Assert.Equal(22, Dialog().Preview!.Bounds.Width);
        Press("escape");

        _ = _workbench.PickAsync(list with { ListWidthPercent = 70 }, TestContext.Current.CancellationToken);
        Assert.Null(Dialog().Preview);
        Assert.Equal(60, Dialog().Items[0].Text.Text.Length);
    }

    /**
    * <summary>
    * The open dialog, which must be open.
    * </summary>
    * <returns>The dialog.</returns>
    */
    private DialogView Dialog()
    {
        return Assert.IsType<DialogView>(_workbench.Current.Dialog);
    }

    /**
    * <summary>
    * The id of the open confirmation's selected button.
    * </summary>
    * <returns>The id.</returns>
    */
    private string SelectedButton()
    {
        return Dialog().Buttons.Single(button => button.IsSelected).Id;
    }

    /**
    * <summary>
    * The title of the open pick list's selected item.
    * </summary>
    * <returns>The title.</returns>
    */
    private string SelectedItem()
    {
        return Dialog().Items.Single(item => item.IsSelected).Text.Text;
    }

    /**
    * <summary>
    * The first and last items the open pick list shows.
    * </summary>
    * <returns>Their titles.</returns>
    */
    private (string First, string Last) ShownItems()
    {
        IReadOnlyList<DialogItemView> items = Dialog().Items;
        return (items[0].Text.Text, items[^1].Text.Text);
    }

    /**
    * <summary>
    * The open dialog's text, all of it while it fits.
    * </summary>
    * <returns>The text.</returns>
    */
    private string FieldText()
    {
        DialogFieldView field = Assert.IsType<DialogFieldView>(Dialog().Field);
        return field.IsPlaceholder ? string.Empty : field.Text;
    }

    /**
    * <summary>
    * A folder's item for the path completion test: Tab and Enter go into it.
    * </summary>
    * <param name="path">Its path, with a slash after it.</param>
    * <returns>The item.</returns>
    */
    private static PickListItem<string> Folder(string path)
    {
        return new PickListItem<string>(path, path) { Completion = path, CompletesOnAccept = true };
    }

    /**
    * <summary>
    * A file's item for the path completion test: Enter chooses it.
    * </summary>
    * <param name="path">Its path.</param>
    * <returns>The item.</returns>
    */
    private static PickListItem<string> FileItem(string path)
    {
        return new PickListItem<string>(path, path);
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
    * Runs the test command.
    * </summary>
    * <param name="id">The command's id.</param>
    * <param name="source">Where it is run from.</param>
    * <returns>How it ended.</returns>
    */
    private CommandOutcome Execute(string id, CommandSource source)
    {
        return _dispatcher.ExecuteAsync(id, source: source, cancellationToken: TestContext.Current.CancellationToken).GetAwaiter().GetResult().Outcome;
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
    * Turns the wheel one step over a cell.
    * </summary>
    * <param name="button">Up or down.</param>
    * <param name="column">The column.</param>
    * <param name="row">The row.</param>
    */
    private void Wheel(MouseButton button, int column, int row)
    {
        _workbench.HandleMouse(new MouseEvent(MouseAction.Press, button, column, row, KeyModifiers.None));
    }

    /**
    * <summary>
    * A loop that runs posted work at once, on the caller's thread, or holds it until
    * released, as the frontend's loop does with work posted while it handles keys.
    * </summary>
    */
    private sealed class HoldingLoop : IEditorLoop
    {
        /** <summary>The work held, in order; null while work runs at once.</summary> */
        private List<Action>? _held;

        /** <inheritdoc/> */
        public void Post(Action work)
        {
            if (_held is null)
            {
                work();
            }
            else
            {
                _held.Add(work);
            }
        }

        /**
        * <summary>
        * Holds the work posted from now on.
        * </summary>
        */
        public void Hold()
        {
            _held = [];
        }

        /**
        * <summary>
        * Runs the work held, in order, and runs work at once again.
        * </summary>
        */
        public void Release()
        {
            List<Action> held = _held ?? [];
            _held = null;
            foreach (Action work in held)
            {
                work();
            }
        }
    }
}

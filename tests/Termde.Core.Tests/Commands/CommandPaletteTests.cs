/**
* CommandPaletteTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the command palette: Ctrl+P lists the commands that apply where it was
* opened, by name, each with the keys that run it there at its row's right end; the command
* chosen runs from the palette once the list has closed; the commands run from it come first
* next time; required arguments are asked for and checked as they are typed; Escape runs
* nothing; and it opens once at a time.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Termde.Core.Commands;
using Termde.Core.Configuration;
using Termde.Core.Context;
using Termde.Core.Events;
using Termde.Core.Keymaps;
using Termde.Core.Notifications;
using Termde.Core.Sessions;
using Termde.Core.Themes;
using Termde.Core.Views;
using Termde.Sdk.Commands;
using Termde.Sdk.Input;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Keys;
using Termde.Sdk.Views;
using Tomlyn.Model;

namespace Termde.Core.Tests.Commands;

/**
* <summary>
* Tests for <see cref="CommandPalette"/>.
* </summary>
*/
public sealed class CommandPaletteTests : IDisposable
{
    /** <summary>The event bus.</summary> */
    private readonly EventBus _events = new(NullLogger<EventBus>.Instance);

    /** <summary>The context keys.</summary> */
    private readonly ContextKeys _context;

    /** <summary>The commands.</summary> */
    private readonly CommandRegistry _registry = new();

    /** <summary>The key bindings.</summary> */
    private readonly Keymap _keymap;

    /** <summary>Presses keys.</summary> */
    private readonly KeyInput _keys;

    /** <summary>The loop the work runs on, and the context awaits come back to.</summary> */
    private readonly TestEditorLoop _loop = new();

    /** <summary>The workbench, in an 80 by 24 window, which shows the palette.</summary> */
    private readonly Workbench _workbench;

    /** <summary>The palette under test.</summary> */
    private readonly CommandPalette _palette;

    /** <summary>The test commands run, with their arguments and whether a dialog was open then.</summary> */
    private readonly List<string> _runs = [];

    /**
    * <summary>
    * Creates the workbench with the menu, dialog, and palette commands, the quit command, and
    * test commands: Test: Alpha on Ctrl+T and F4 (the first only in the editor area), Test:
    * Beta, Test: Count with a required whole number, Test: Hidden, which never applies, and
    * Test: Typed on keys with arguments, in an 80 by 24 window.
    * </summary>
    */
    public CommandPaletteTests()
    {
        FakeTimeProvider time = new();
        _context = new ContextKeys(_events);
        NotificationService notifications = new(_events, time, NullLogger<NotificationService>.Instance);
        _keymap = new Keymap(_registry, _events, NullLogger<Keymap>.Instance);
        CommandDispatcher dispatcher = new(_registry, _context, notifications, _events, NullLogger<CommandDispatcher>.Instance);
        _keys = new KeyInput(_keymap, dispatcher, _context, _events, new Settings(), NullLogger<KeyInput>.Instance);
        _workbench = new Workbench(_loop, _events, _context, notifications, _keymap, _registry, dispatcher, new ThemeService([new WorkbenchThemeTokens()], _events), new Settings(), new ConfigurationFiles("/config.toml", "/workspace", "/home"), time);
        _palette = new CommandPalette(_registry, dispatcher, _keymap, _context, _workbench);

        object[] contributors = [new MenuCommands(_workbench), new DialogCommands(_workbench), new ApplicationCommands(_events), _palette];
        foreach (ICommandContributor contributor in contributors.OfType<ICommandContributor>())
        {
            foreach (CommandDefinition command in contributor.GetCommands())
            {
                _registry.Register(command);
            }
        }

        _registry.Register(Test("test.alpha", "Alpha"));
        _registry.Register(Test("test.beta", "Beta"));
        _registry.Register(Test("test.hidden", "Hidden") with { Enablement = "false" });
        _registry.Register(Test("test.typed", "Typed") with { Parameters = [new CommandParameter("text", CommandParameterKind.Text, "The text.")] });
        _registry.Register(Test("test.count", "Count") with
        {
            Parameters = [new CommandParameter("count", CommandParameterKind.WholeNumber, "How many times.", IsRequired: true), new CommandParameter("loud", CommandParameterKind.Boolean, "Whether to shout.")],
        });
        _keymap.SetLayer(KeymapLayer.Default,
        [
            .. contributors.OfType<IKeyBindingContributor>().SelectMany(contributor => contributor.GetKeyBindings()),
            new KeyBindingDefinition { Keys = "f4", Command = "test.alpha" },
            new KeyBindingDefinition { Keys = "f6", Command = "test.typed", Arguments = new CommandArguments([new KeyValuePair<string, object>("text", "x")]) },
        ]);
        _keymap.SetLayer(KeymapLayer.User, [new KeyBindingDefinition { Keys = "ctrl+t", Command = "test.alpha", When = Workbench.EditorFocusKey + " && " + Workbench.EditorHasTabsKey }]);
        _workbench.SetWindowSize(80, 24);
    }

    /** <summary>The open dialog.</summary> */
    private DialogView Dialog => _workbench.Current.Dialog ?? throw new InvalidOperationException("No dialog is open.");

    /**
    * <summary>
    * Ctrl+P opens the palette, listing the commands that apply by name ("Category: Title"),
    * without its own, the dialogs' and the open menu's, or one that does not apply; each
    * shows the keys that run it here at its row's right end: Alpha's F4, as its Ctrl+T
    * applies only with a tab open, and Typed none, as its only key passes arguments.
    * </summary>
    */
    [Fact]
    public void CtrlPListsTheCommandsThatApply()
    {
        Press("ctrl+p");
        Assert.Equal((CommandPalette.Title, DialogKind.PickList), (Dialog.Title, Dialog.Kind));
        Assert.True(Dialog.Field!.IsPlaceholder);
        Assert.Equal("Type to find a command", Dialog.Field.Text);
        Assert.Equal(["File: Quit", "Menu: Open Menu", "Test: Alpha", "Test: Beta", "Test: Count", "Test: Typed"], Rows().Select(row => row.TrimEnd().Split("  ")[0]));

        // The rows are the dialog's content width, 56 cells: the keys end at its right edge
        Assert.Equal("File: Quit" + new string(' ', 40) + "ctrl+q", Rows()[0]);
        Assert.Equal("Menu: Open Menu" + new string(' ', 38) + "f10", Rows()[1]);
        Assert.Equal("Test: Alpha" + new string(' ', 43) + "f4", Rows()[2]);
        Assert.Equal("Test: Typed", Rows()[5]);
        Assert.Equal(StyleTokens.Keys, Dialog.Items[0].Text.Spans[^1].Style);
    }

    /**
    * <summary>
    * The command chosen runs from the palette once the list has closed, so the dialog does
    * not hold it back; the filter finds it by its letters, category included.
    * </summary>
    */
    [Fact]
    public void ChoosingACommandRunsItOnceTheListHasClosed()
    {
        Press("ctrl+p");
        Paste("tbe");
        Assert.Equal("Test: Beta", Rows()[0]);
        Press("enter");
        Assert.Null(_workbench.Current.Dialog);
        Assert.Equal(["test.beta from Palette, no dialog"], _runs);
        Assert.Equal(["test.beta"], _palette.Recent);
    }

    /**
    * <summary>
    * The commands run from the palette come first the next time, most recent first, then
    * the others by name.
    * </summary>
    */
    [Fact]
    public void TheCommandsRunFromItComeFirst()
    {
        Run("beta");
        Run("typed");
        Press("ctrl+p");
        Assert.Equal(["Test: Typed", "Test: Beta", "File: Quit", "Menu: Open Menu", "Test: Alpha", "Test: Count"], Rows().Select(row => row.TrimEnd().Split("  ")[0]));
        Press("escape");

        Run("beta");
        Assert.Equal(["test.beta", "test.typed"], _palette.Recent);
    }

    /**
    * <summary>
    * The commands run lately are kept in the session, and come first again once restored:
    * each once, without empty ids, at most the palette's limit; none run keeps nothing.
    * </summary>
    */
    [Fact]
    public void TheRecentCommandsAreKeptInTheSession()
    {
        ISessionPart part = _palette;
        Assert.Equal(CommandPalette.SessionPartName, part.Name);
        SessionTable nothing = new(new TomlTable(), "/workspace");
        part.Save(nothing);
        Assert.True(nothing.IsEmpty);

        SessionTable table = new(new TomlTable(), "/workspace");
        table.Set("recent", ["test.typed", string.Empty, "test.beta", "test.typed", .. Enumerable.Range(0, 60).Select(index => $"gone.{index}")]);
        part.Restore(table);
        Assert.Equal(CommandPalette.RecentLimit, _palette.Recent.Count);
        Assert.Equal(["test.typed", "test.beta", "gone.0"], _palette.Recent.Take(3));
        Press("ctrl+p");
        Assert.Equal(["Test: Typed", "Test: Beta", "File: Quit"], Rows().Take(3).Select(row => row.TrimEnd().Split("  ")[0]));
        Press("escape");

        SessionTable saved = new(new TomlTable(), "/workspace");
        part.Save(saved);
        Assert.Equal(_palette.Recent, saved.GetStrings("recent"));
    }

    /**
    * <summary>
    * A command with a required argument asks for it in a prompt titled with the command,
    * checked as it is typed; the optional one is left out, and the command runs with the
    * text converted. Escape at the prompt runs nothing, and Escape at the list too.
    * </summary>
    */
    [Fact]
    public void RequiredArgumentsAreAskedFor()
    {
        Press("ctrl+p");
        Paste("count");
        Press("enter");
        Assert.Equal(("Test: Count", DialogKind.TextPrompt), (Dialog.Title, Dialog.Kind));
        Assert.Contains(Dialog.Lines, line => line.Text.Text == "count: How many times.");
        Assert.Equal(("a whole number", true), (Dialog.Field!.Text, Dialog.Field.IsPlaceholder));
        Paste("x");
        Assert.Contains(Dialog.Lines, line => line.Text.Text == "Enter a whole number.");
        Press("enter");
        Assert.Equal(DialogKind.TextPrompt, Dialog.Kind);
        Press("backspace");
        Paste("3");
        Press("enter");
        Assert.Null(_workbench.Current.Dialog);
        Assert.Equal(["test.count from Palette, no dialog, count=3"], _runs);

        Press("ctrl+p");
        Paste("count");
        Press("enter");
        Press("escape");
        Press("ctrl+p");
        Press("escape");
        Assert.Null(_workbench.Current.Dialog);
        Assert.Single(_runs);
        Assert.Equal(["test.count"], _palette.Recent);
    }

    /**
    * <summary>
    * The palette opens once at a time: not over its own list, nor twice for Ctrl+P pressed
    * twice before it shows, as with the key held down. Its item is at the top of the View
    * menu.
    * </summary>
    */
    [Fact]
    public void ThePaletteOpensOnceAtATime()
    {
        Press("ctrl+p");
        Press("ctrl+p");
        Assert.Equal(CommandPalette.Title, Dialog.Title);
        Press("escape");
        Assert.Null(_workbench.Current.Dialog);

        _loop.Run(() =>
        {
            _keys.Press(KeyChord.Parse("ctrl+p"));
            _keys.Press(KeyChord.Parse("ctrl+p"));
        });
        Assert.Equal(CommandPalette.Title, Dialog.Title);
        Press("escape");
        Assert.Null(_workbench.Current.Dialog);

        MenuItemDefinition item = Assert.Single(_palette.GetMenuItems());
        Assert.Equal((Menus.View, CommandPalette.ShowId, "Command Palette...", 5), (item.Menu, item.Command, item.Title, item.Group));
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _workbench.Dispose();
    }

    /**
    * <summary>
    * A test command that records each run.
    * </summary>
    * <param name="id">Its id.</param>
    * <param name="title">Its title.</param>
    * <returns>The command.</returns>
    */
    private CommandDefinition Test(string id, string title)
    {
        return new CommandDefinition
        {
            Id = id,
            Title = title,
            Category = "Test",
            Handler = CommandDefinition.Run(invocation =>
            {
                string arguments = string.Concat(invocation.Arguments.Names.Order(StringComparer.Ordinal).Select(name => $", {name}={(invocation.Arguments.TryGetValue(name, out object? value) ? value : null)}"));
                _runs.Add($"{id} from {invocation.Source}, {(_workbench.Current.Dialog is null && _context.GetValue(Workbench.DialogOpenKey) is not true ? "no dialog" : "a dialog")}{arguments}");
            }),
        };
    }

    /**
    * <summary>
    * Runs a command from the palette: opens it, filters it by a word, and chooses the first.
    * </summary>
    * <param name="filter">The word.</param>
    */
    private void Run(string filter)
    {
        Press("ctrl+p");
        Paste(filter);
        Press("enter");
        Assert.Null(_workbench.Current.Dialog);
    }

    /**
    * <summary>
    * Presses a key, then runs the work it posted.
    * </summary>
    * <param name="key">The key, such as "ctrl+p".</param>
    */
    private void Press(string key)
    {
        _loop.Run(() => _keys.Press(KeyChord.Parse(key)));
    }

    /**
    * <summary>
    * Pastes text into the open dialog, as the terminal's bracketed paste does.
    * </summary>
    * <param name="text">The text.</param>
    */
    private void Paste(string text)
    {
        _loop.Run(() => _events.Publish(new TextPasted(text)));
    }

    /**
    * <summary>
    * The open pick list's rows.
    * </summary>
    * <returns>Their text.</returns>
    */
    private List<string> Rows()
    {
        return [.. Dialog.Items.Select(item => item.Text.Text)];
    }
}

/**
* WorkbenchFormTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the dialogs with several fields: how they are laid out, the keys and clicks
* that move between fields and answer, what is wrong with an answer, and low windows.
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
using Termde.Sdk.Views;

namespace Termde.Core.Tests.Views;

/**
* <summary>
* Tests for <see cref="Workbench.FillAsync"/>.
* </summary>
*/
public sealed class WorkbenchFormTests : IDisposable
{
    /** <summary>The loop.</summary> */
    private readonly TestEditorLoop _loop = new();

    /** <summary>Presses keys.</summary> */
    private readonly KeyInput _keys;

    /** <summary>The workbench under test, in an 80 by 24 window.</summary> */
    private readonly Workbench _workbench;

    /** <summary>What the form was told of as it was typed in.</summary> */
    private readonly List<string> _told = [];

    /** <summary>Creates the workbench with the dialogs' commands and keys.</summary> */
    public WorkbenchFormTests()
    {
        EventBus events = new(NullLogger<EventBus>.Instance);
        FakeTimeProvider time = new();
        ContextKeys context = new(events);
        CommandRegistry registry = new();
        NotificationService notifications = new(events, time, NullLogger<NotificationService>.Instance);
        Keymap keymap = new(registry, events, NullLogger<Keymap>.Instance);
        CommandDispatcher dispatcher = new(registry, context, notifications, events, NullLogger<CommandDispatcher>.Instance);
        _keys = new KeyInput(keymap, dispatcher, context, events, new Settings(), NullLogger<KeyInput>.Instance);
        _workbench = new Workbench(_loop, events, context, notifications, keymap, registry, dispatcher, new ThemeService([new WorkbenchThemeTokens()], events), new Settings(), new ConfigurationFiles("/config.toml", "/workspace", "/home"), time);
        DialogCommands dialogs = new(_workbench);
        foreach (CommandDefinition command in dialogs.GetCommands())
        {
            registry.Register(command);
        }

        keymap.SetLayer(KeymapLayer.Default, [.. dialogs.GetKeyBindings()]);
        _loop.Run(() => _workbench.SetWindowSize(80, 24));
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _workbench.Dispose();
    }

    /** <summary>Each field has its label and its rows, the first the keyboard, and empty ones say what they are for.</summary> */
    [Fact]
    public void AFormIsLaidOut()
    {
        _ = Ask(body: "");
        DialogView view = Dialog();
        Assert.Equal((DialogKind.Form, "Commit"), (view.Kind, view.Title));
        Assert.Equal(new CellRectangle(0, 2, 80, 20), view.Bounds);
        Assert.Equal((3, "2 files"), (view.Lines[0].Row, view.Lines[0].Text.Text));
        Assert.Equal((4, "Title"), (view.Lines[1].Row, view.Lines[1].Text.Text));
        Assert.Equal((5, "> one line"), (view.Lines[2].Row, view.Lines[2].Text.Text));
        Assert.Equal((6, "Message"), (view.Lines[3].Row, view.Lines[3].Text.Text));
        Assert.Equal((7, "> why"), (view.Lines[4].Row, view.Lines[4].Text.Text));
        Assert.Equal([("[ Go ]", 20), ("[ Cancel ]", 20)], view.Buttons.Select(button => (button.Text, button.Row)));
        Assert.DoesNotContain(view.Buttons, button => button.IsSelected);
        Assert.Equal((4, 5), Cursor());
    }

    /** <summary>Enter goes from a line to the next field, and makes a line in the longer text; Tab goes on, to the buttons too, and around.</summary> */
    [Fact]
    public async Task TheKeysMoveBetweenFields()
    {
        Task<IReadOnlyList<string>?> answer = Ask(body: "");
        Type("Fix it");
        Press("enter");
        Type("One");
        Press("enter");
        Type("Two");
        Assert.Equal((7, 8), Cursor());
        Press("up", "up");
        Assert.Equal((10, 5), Cursor());
        Type("!");
        Press("down", "down", "down");
        Assert.Null(_workbench.Current.Cursor);
        Assert.True(Dialog().Buttons[0].IsSelected);
        Press("down", "right");
        Assert.True(Dialog().Buttons[1].IsSelected);
        Press("tab");
        Assert.NotNull(_workbench.Current.Cursor);
        Press("shift+tab", "shift+tab", "space");
        Assert.Equal(["Fix it!", "One\nTwo"], (await answer)!);
        Assert.Equal("Fix it!|One\nTwo", _told[^1]);
    }

    /** <summary>Ctrl+S answers from any field, unless something is wrong, which is said until something is typed; Escape gives no answer.</summary> */
    [Fact]
    public async Task AnAnswerIsChecked()
    {
        Task<IReadOnlyList<string>?> answer = Ask(body: "Why");
        Press("ctrl+s");
        Assert.Contains(Dialog().Lines, line => line.Row == 19 && line.Text.Text == "No title");
        Assert.False(answer.IsCompleted);
        Type("x");
        Assert.DoesNotContain(Dialog().Lines, line => line.Text.Text == "No title");
        Press("down", "ctrl+s");
        Assert.Equal(["x", "Why"], (await answer)!);

        Task<IReadOnlyList<string>?> closed = Ask(body: "");
        Press("escape");
        Assert.Null(await closed);
        Task<IReadOnlyList<string>?> canceled = Ask(body: "");
        Press("shift+tab", "enter");
        Assert.Null(await canceled);
    }

    /** <summary>A click puts the cursor in a field, or does what a button does.</summary> */
    [Fact]
    public async Task TheMouseWorks()
    {
        Task<IReadOnlyList<string>?> answer = Ask(body: "One\nTwo");
        Click(6, 8);
        Assert.Equal((6, 8), Cursor());
        Type("x");
        Click(30, 5);
        Assert.Equal((4, 5), Cursor());
        Type("t");
        DialogButtonView go = Dialog().Buttons[0];
        Click(go.Column, go.Row);
        Assert.Equal(["t", "One\nTwxo"], (await answer)!);
    }

    /** <summary>In a low window the message goes first, and the longer text has the rows that are left.</summary> */
    [Fact]
    public void ALowWindowShowsWhatFits()
    {
        _loop.Run(() => _workbench.SetWindowSize(40, 9));
        _ = Ask(body: "One\nTwo\nThree\nFour");
        Press("enter");
        DialogView view = Dialog();
        Assert.Equal(new CellRectangle(0, 0, 40, 9), view.Bounds);
        Assert.Equal(["> One", "  Two"], view.Lines.Where(line => line.Row is 4 or 5).Select(line => line.Text.Text));
        Press("down", "down", "down");
        Assert.Equal(["> Three", "  Four"], Dialog().Lines.Where(line => line.Row is 4 or 5).Select(line => line.Text.Text));
        Assert.Equal((4, 5), Cursor());
        foreach (int rows in new[] { 7, 5, 3, 1 })
        {
            _loop.Run(() => _workbench.SetWindowSize(10, rows));
            Assert.NotNull(_workbench.Current.Dialog);
        }
    }

    /**
    * <summary>Asks for a title and a message.</summary>
    * <param name="body">The message it opens with.</param>
    * <returns>The answer.</returns>
    */
    private Task<IReadOnlyList<string>?> Ask(string body)
    {
        Form form = new()
        {
            Title = "Commit",
            Message = "2 files",
            AcceptTitle = "Go",
            Fields = [new FormField("Title") { Placeholder = "one line" }, new FormField("Message") { Text = body, Placeholder = "why", IsMultiline = true }],
            Validate = values => values[0].Length == 0 ? "No title" : null,
            TextChanged = values => _told.Add(string.Join('|', values)),
        };
        Task<IReadOnlyList<string>?>? answer = null;
        _loop.Run(() => answer = _workbench.FillAsync(form, TestContext.Current.CancellationToken));
        return answer!;
    }

    /** <summary>The dialog open.</summary> <returns>It.</returns> */
    private DialogView Dialog()
    {
        return _workbench.Current.Dialog ?? throw new InvalidOperationException("No dialog is open.");
    }

    /** <summary>Where the text cursor is.</summary> <returns>Its column and row.</returns> */
    private (int Column, int Row) Cursor()
    {
        return (_workbench.Current.Cursor!.Column, _workbench.Current.Cursor.Row);
    }

    /** <summary>Presses keys, one after another.</summary> <param name="chords">The keys.</param> */
    private void Press(params string[] chords)
    {
        foreach (string chord in chords)
        {
            _loop.Run(() => _keys.Press(KeyChord.Parse(chord)));
        }
    }

    /** <summary>Types text.</summary> <param name="text">The text.</param> */
    private void Type(string text)
    {
        _loop.Run(() => _workbench.PasteIntoDialog(text));
    }

    /** <summary>Clicks a cell.</summary> <param name="column">Its column.</param> <param name="row">Its row.</param> */
    private void Click(int column, int row)
    {
        _loop.Run(() => _workbench.HandleMouse(new MouseEvent(MouseAction.Press, MouseButton.Left, column, row, KeyModifiers.None)));
    }
}

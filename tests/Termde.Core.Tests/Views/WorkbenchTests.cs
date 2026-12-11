/**
* WorkbenchTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the workbench (snapshots, hints, text views and scrolling, the status
* bar, notifications and their expiry, the focus context keys), its view commands, and the
* key bindings view.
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
using Termde.Sdk.Keymaps;
using Termde.Sdk.Keys;
using Termde.Sdk.Notifications;
using Termde.Sdk.Themes;
using Termde.Sdk.Threading;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.Views;

/**
* <summary>
* Tests for <see cref="Workbench"/>, <see cref="WorkbenchCommands"/>, and
* <see cref="KeyBindingsView"/>.
* </summary>
*/
public sealed class WorkbenchTests : IDisposable
{
    /** <summary>Where the workbench names files from.</summary> */
    private static readonly ConfigurationFiles Files = new("/config.toml", "/workspace", "/home");

    /** <summary>The clock of the notifications and the expiry timer.</summary> */
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 9, 12, 0, 0, TimeSpan.Zero));

    /** <summary>Runs the work the workbench hands to the loop when the test says so.</summary> */
    private readonly ManualLoop _loop = new();

    /** <summary>The event bus.</summary> */
    private readonly EventBus _events = new(NullLogger<EventBus>.Instance);

    /** <summary>The context keys.</summary> */
    private readonly ContextKeys _context;

    /** <summary>The notifications, on the fake clock.</summary> */
    private readonly NotificationService _notifications;

    /** <summary>The commands.</summary> */
    private readonly CommandRegistry _registry = new();

    /** <summary>The key bindings.</summary> */
    private readonly Keymap _keymap;

    /** <summary>Runs commands, the menu items' among them.</summary> */
    private readonly CommandDispatcher _dispatcher;

    /** <summary>The theme.</summary> */
    private readonly ThemeService _themes;

    /** <summary>The snapshot versions announced, in order.</summary> */
    private readonly List<long> _changes = [];

    /** <summary>Records <see cref="WorkbenchChanged"/>.</summary> */
    private readonly IDisposable _recording;

    /** <summary>The workbench under test.</summary> */
    private readonly Workbench _workbench;

    /**
    * <summary>
    * Creates the services and the workbench.
    * </summary>
    */
    public WorkbenchTests()
    {
        _context = new ContextKeys(_events);
        _notifications = new NotificationService(_events, _time, NullLogger<NotificationService>.Instance);
        _keymap = new Keymap(_registry, _events, NullLogger<Keymap>.Instance);
        _themes = new ThemeService([new WorkbenchThemeTokens()], _events);
        _dispatcher = new CommandDispatcher(_registry, _context, _notifications, _events, NullLogger<CommandDispatcher>.Instance);
        _recording = _events.Subscribe<WorkbenchChanged>(changed => _changes.Add(changed.Version));
        _workbench = new Workbench(_loop, _events, _context, _notifications, _keymap, _registry, _dispatcher, _themes, new Settings(), Files, _time);
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _workbench.Dispose();
        _recording.Dispose();
    }

    /**
    * <summary>
    * The workbench starts with the focus in an empty editor area that shows the product
    * name and, once the commands are bound, their keys in aligned columns, the command
    * palette first; unbound and unregistered commands are left out.
    * </summary>
    */
    [Fact]
    public void StartsWithTheFocusInAnEmptyEditorAreaShowingHints()
    {
        string product = $"{ProductInfo.Name} {ProductInfo.Version}";
        Assert.Equal([product], _workbench.Current.Editor.Hints.Select(line => line.Text));
        Assert.Equal(WorkbenchRegion.Editor, _workbench.Current.Focus);
        Assert.Equal(true, _context.GetValue(Workbench.EditorFocusKey));
        Assert.Equal(false, _context.GetValue(Workbench.TextViewFocusKey));

        Register(ApplicationCommands.QuitId, "Quit");
        Register(KeyBindingsView.ShowCommandId, "Show Key Bindings");
        Register(CommandPalette.ShowId, CommandPalette.Title);
        _keymap.SetLayer(KeymapLayer.Default,
        [
            new KeyBindingDefinition { Keys = "f1", Command = KeyBindingsView.ShowCommandId, When = "textViewFocus" },
            new KeyBindingDefinition { Keys = "ctrl+k ctrl+s", Command = KeyBindingsView.ShowCommandId },
            new KeyBindingDefinition { Keys = "ctrl+q", Command = ApplicationCommands.QuitId },
            new KeyBindingDefinition { Keys = "ctrl+p", Command = CommandPalette.ShowId },
        ]);
        _loop.RunAll();

        IReadOnlyList<StyledLine> hints = _workbench.Current.Editor.Hints;
        Assert.Equal(
            [product, string.Empty, "  Command Palette  ctrl+p       ", "Show Key Bindings  ctrl+k ctrl+s", "             Quit  ctrl+q       "],
            hints.Select(line => line.Text));
        Assert.Equal(StyleTokens.Heading, Assert.Single(hints[0].Spans).Style);
        Assert.Equal([StyleTokens.Muted, StyleTokens.Default, StyleTokens.Keys], hints[2].Spans.Select(span => span.Style));

        _keymap.SetLayer(KeymapLayer.User, [new KeyBindingDefinition { Keys = "ctrl+q", Command = "-" + ApplicationCommands.QuitId }]);
        _loop.RunAll();
        Assert.Equal([product, string.Empty, "  Command Palette  ctrl+p       ", "Show Key Bindings  ctrl+k ctrl+s"], _workbench.Current.Editor.Hints.Select(line => line.Text));
    }

    /**
    * <summary>
    * A text view gives the frontend only the lines that fit, and scrolls by lines, pages
    * (keeping one line for context), and to either end, stopping there.
    * </summary>
    */
    [Fact]
    public void ATextViewShowsTheLinesThatFitAndScrolls()
    {
        ShowEditorRows(4);
        _workbench.OpenTextView("test.view", "Test", Lines(10));
        Assert.Equal(true, _context.GetValue(Workbench.TextViewFocusKey));
        Assert.Empty(_workbench.Current.Editor.Hints);
        AssertView(top: 0, "line 0", "line 1", "line 2", "line 3");

        Assert.True(_workbench.Scroll(ScrollUnit.Line, 1));
        AssertView(top: 1, "line 1", "line 2", "line 3", "line 4");
        Assert.True(_workbench.Scroll(ScrollUnit.Page, 1));
        AssertView(top: 4, "line 4", "line 5", "line 6", "line 7");
        Assert.True(_workbench.Scroll(ScrollUnit.Page, 1));
        AssertView(top: 6, "line 6", "line 7", "line 8", "line 9");

        long version = _workbench.Current.Version;
        Assert.True(_workbench.Scroll(ScrollUnit.Line, 5));
        Assert.Equal(version, _workbench.Current.Version);

        Assert.True(_workbench.Scroll(ScrollUnit.Document, -1));
        AssertView(top: 0, "line 0", "line 1", "line 2", "line 3");
        Assert.True(_workbench.Scroll(ScrollUnit.Document, 1));
        AssertView(top: 6, "line 6", "line 7", "line 8", "line 9");

        // A taller region shows everything from the start
        ShowEditorRows(20);
        Assert.Equal(0, _workbench.Current.Editor.ActiveView!.TopLine);
        Assert.Equal(10, Assert.IsType<TextView>(_workbench.Current.Editor.ActiveView).Lines.Count);
    }

    /**
    * <summary>
    * Views stack: opening one that is open replaces its text and brings it to the top in
    * its place, and closing shows the one below until none is left.
    * </summary>
    */
    [Fact]
    public void ViewsStackAndKeepTheirPlace()
    {
        ShowEditorRows(3);
        _workbench.OpenTextView("a", "A", Lines(10));
        _workbench.Scroll(ScrollUnit.Line, 6);
        _workbench.OpenTextView("b", "B", Lines(2));
        Assert.Equal("b", _workbench.Current.Editor.ActiveView!.Id);

        _workbench.OpenTextView("a", "A again", Lines(8));
        TextView a = Assert.IsType<TextView>(_workbench.Current.Editor.ActiveView);
        Assert.Equal(("a", "A again", 8, 5), (a.Id, a.Title, a.LineCount, a.TopLine));

        Assert.True(_workbench.CloseActiveView());
        Assert.Equal("b", _workbench.Current.Editor.ActiveView!.Id);
        Assert.True(_workbench.CloseActiveView());
        Assert.Null(_workbench.Current.Editor.ActiveView);
        Assert.NotEmpty(_workbench.Current.Editor.Hints);
        Assert.Equal(false, _context.GetValue(Workbench.TextViewFocusKey));
        Assert.False(_workbench.CloseActiveView());
        Assert.False(_workbench.Scroll(ScrollUnit.Line, 1));
    }

    /**
    * <summary>
    * Every change makes a new snapshot with a higher version and announces it; a change
    * that changes nothing does not.
    * </summary>
    */
    [Fact]
    public void ChangesMakeNewSnapshots()
    {
        _workbench.SetWindowSize(80, 24);
        _changes.Clear();
        WorkbenchView first = _workbench.Current;
        _workbench.SetStatus(new StatusSegment("a", "A", StyleTokens.StatusBar, StatusAlignment.Left));
        _workbench.SetStatus(new StatusSegment("b", "B", StyleTokens.StatusBar, StatusAlignment.Right));
        _workbench.SetStatus(new StatusSegment("a", "A2", StyleTokens.StatusBar, StatusAlignment.Left));
        _workbench.SetStatus(new StatusSegment("a", "A2", StyleTokens.StatusBar, StatusAlignment.Left));
        _workbench.RemoveStatus("missing");
        _workbench.SetWindowSize(80, 24);

        Assert.Equal(["A2", "B"], _workbench.Current.StatusBar.Items.Select(item => item.Text));
        Assert.Equal([first.Version + 1, first.Version + 2, first.Version + 3], _changes);
        Assert.Equal(first.Version + 3, _workbench.Current.Version);
        Assert.Empty(first.StatusBar.Items);

        _workbench.RemoveStatus("b");
        Assert.Equal(["A2"], _workbench.Current.StatusBar.Items.Select(item => item.Text));
    }

    /**
    * <summary>
    * Notifications stay on screen for a time that depends on their severity, at most
    * <see cref="Workbench.MaxNotifications"/> at once; those posted before the workbench
    * existed are shown for the rest of their time.
    * </summary>
    */
    [Fact]
    public void NotificationsStayUntilTheyExpire()
    {
        _workbench.Dispose();
        _notifications.Post(NotificationSeverity.Information, "too old");
        _time.Advance(TimeSpan.FromSeconds(6));
        _notifications.Post(NotificationSeverity.Error, "posted early");
        _time.Advance(TimeSpan.FromSeconds(1));
        using Workbench workbench = new(_loop, _events, _context, _notifications, _keymap, _registry, _dispatcher, _themes, new Settings(), Files, _time);
        _loop.RunAll();
        Assert.Equal(["posted early"], Shown(workbench));

        _notifications.Post(NotificationSeverity.Information, "info");
        _notifications.Post(NotificationSeverity.Warning, "warning");
        _loop.RunAll();
        Assert.Equal(["posted early", "info", "warning"], Shown(workbench));

        _time.Advance(TimeSpan.FromMilliseconds(4999));
        _loop.RunAll();
        Assert.Equal(["posted early", "info", "warning"], Shown(workbench));
        _time.Advance(TimeSpan.FromMilliseconds(1));
        _loop.RunAll();
        Assert.Equal(["posted early", "warning"], Shown(workbench));

        _notifications.Post(NotificationSeverity.Information, "one");
        _notifications.Post(NotificationSeverity.Information, "two");
        _loop.RunAll();
        Assert.Equal(["warning", "one", "two"], Shown(workbench));

        _time.Advance(TimeSpan.FromSeconds(10));
        _loop.RunAll();
        Assert.Empty(Shown(workbench));
    }

    /**
    * <summary>
    * The status bar shows the key sequence in progress at the right, and a message when a
    * sequence is dropped, until it expires or the next sequence starts; a single unbound
    * key gets no message, because the editor types it.
    * </summary>
    */
    [Fact]
    public void TheStatusBarShowsPendingKeysAndDroppedSequences()
    {
        _workbench.SetWindowSize(80, 24);
        _events.Publish(new PendingKeysChanged(KeySequence.Parse("ctrl+k")));
        _loop.RunAll();
        StatusItemView pending = Assert.Single(_workbench.Current.StatusBar.Items);
        Assert.Equal(new StatusItemView(Workbench.PendingKeysSegmentId, "ctrl+k", StyleTokens.StatusBarPendingKeys, 72, 8), pending);

        _events.Publish(new KeysNotBound(KeySequence.Parse("ctrl+k x")));
        _events.Publish(new PendingKeysChanged(KeySequence.Empty));
        _events.Publish(new KeysNotBound(KeySequence.Parse("x")));
        _loop.RunAll();
        StatusItemView message = Assert.Single(_workbench.Current.StatusBar.Items);
        Assert.Equal(new StatusItemView(Workbench.MessageSegmentId, "ctrl+k x is not bound to a command", StyleTokens.StatusBarMessage, 0, 36), message);

        _events.Publish(new PendingKeysChanged(KeySequence.Parse("ctrl+k")));
        _loop.RunAll();
        Assert.Equal([Workbench.PendingKeysSegmentId], _workbench.Current.StatusBar.Items.Select(item => item.Id));

        _workbench.ShowStatusMessage("hello", TimeSpan.FromSeconds(2));
        _time.Advance(TimeSpan.FromSeconds(2));
        _loop.RunAll();
        Assert.Equal([Workbench.PendingKeysSegmentId], _workbench.Current.StatusBar.Items.Select(item => item.Id));
    }

    /**
    * <summary>
    * The view commands scroll and close the view on top through their default bindings,
    * which hold only while a text view has the focus.
    * </summary>
    */
    [Fact]
    public void TheViewCommandsWorkThroughTheirDefaultBindings()
    {
        KeyInput input = new(_keymap, _dispatcher, _context, _events, new Settings(), NullLogger<KeyInput>.Instance);
        WorkbenchCommands commands = new(_workbench);
        foreach (CommandDefinition command in commands.GetCommands())
        {
            _registry.Register(command);
        }

        _keymap.SetLayer(KeymapLayer.Default, commands.GetKeyBindings());
        Assert.Empty(_keymap.GetDiagnostics());
        Assert.False(_dispatcher.IsEnabled("view.scrollDown"));

        ShowEditorRows(3);
        _workbench.OpenTextView("test.view", "Test", Lines(10));
        foreach (string key in new[] { "down", "down", "pagedown", "up", "pageup", "end", "home", "ctrl+end" })
        {
            input.Press(KeyChord.Parse(key));
            Assert.Equal(KeySequence.Empty, input.Pending);
        }

        Assert.Equal(7, _workbench.Current.Editor.ActiveView!.TopLine);
        input.Press(KeyChord.Parse("escape"));
        Assert.Null(_workbench.Current.Editor.ActiveView);
    }

    /**
    * <summary>
    * "Show Key Bindings" opens the report in a view, which follows changes to the keymap
    * while it is open, shown or not.
    * </summary>
    */
    [Fact]
    public void TheKeyBindingsViewShowsTheReportAndFollowsChanges()
    {
        using KeyBindingsView view = new(_workbench, _keymap, _registry, _events, _loop);
        foreach (CommandDefinition command in view.GetCommands())
        {
            _registry.Register(command);
        }

        _keymap.SetLayer(KeymapLayer.Default, view.GetKeyBindings());
        ShowEditorRows(40);
        _registry.TryGetCommand(KeyBindingsView.ShowCommandId, out CommandDefinition? show);
        RunCommand(show!);

        TextView shown = Assert.IsType<TextView>(_workbench.Current.Editor.ActiveView);
        Assert.Equal((KeyBindingsView.ViewId, KeyBindingsView.Title), (shown.Id, shown.Title));
        Assert.Equal(KeymapReport.FormatLines(_keymap, _registry).Select(line => line.Text), shown.Lines.Select(line => line.Text));
        Assert.Contains(shown.Lines, line => line.Text.StartsWith("ctrl+k ctrl+s", StringComparison.Ordinal));

        _keymap.SetLayer(KeymapLayer.User, [new KeyBindingDefinition { Keys = "f1", Command = KeyBindingsView.ShowCommandId }]);
        _loop.RunAll();
        Assert.Contains(Assert.IsType<TextView>(_workbench.Current.Editor.ActiveView).Lines, line => line.Text.StartsWith("f1 ", StringComparison.Ordinal));

        // Under another view it is refreshed where it is, and stays behind
        _workbench.OpenTextView("other", "Other", Lines(1));
        _keymap.SetLayer(KeymapLayer.User, []);
        _loop.RunAll();
        Assert.Equal("other", _workbench.Current.Editor.ActiveView!.Id);
        Assert.True(_workbench.ShowTab(KeyBindingsView.ViewId));
        Assert.DoesNotContain(Assert.IsType<TextView>(_workbench.Current.Editor.ActiveView).Lines, line => line.Text.StartsWith("f1 ", StringComparison.Ordinal));
    }

    /**
    * <summary>
    * Makes numbered plain lines.
    * </summary>
    * <param name="count">How many.</param>
    * <returns>"line 0", "line 1", and so on.</returns>
    */
    private static StyledLine[] Lines(int count)
    {
        return [.. Enumerable.Range(0, count).Select(index => StyledLine.Plain($"line {index}"))];
    }

    /**
    * <summary>
    * The messages of the notifications a workbench shows.
    * </summary>
    * <param name="workbench">The workbench.</param>
    * <returns>The messages, oldest first.</returns>
    */
    private static List<string> Shown(Workbench workbench)
    {
        return [.. workbench.Current.Notifications.Select(notification => notification.Message)];
    }

    /**
    * <summary>
    * Runs a command's handler as the dispatcher would, synchronously.
    * </summary>
    * <param name="command">The command.</param>
    */
    private static void RunCommand(CommandDefinition command)
    {
        ValueTask run = command.Handler(new CommandInvocation(command, CommandArguments.Empty, CommandSource.Program), CancellationToken.None);
        Assert.True(run.IsCompletedSuccessfully);
    }

    /**
    * <summary>
    * Snapshots carry the theme in use, and a new theme makes a new snapshot on the loop.
    * </summary>
    */
    [Fact]
    public void ANewThemeMakesANewSnapshot()
    {
        Assert.Same(_themes.Default, _workbench.Current.Theme);
        Theme theme = _themes.CreateTheme("test", new Dictionary<string, ThemeStyle> { [StyleTokens.StatusBar] = new() { Background = ThemeColor.Blue } });

        _themes.Apply(theme);
        Assert.Same(_themes.Default, _workbench.Current.Theme);
        _loop.RunAll();

        Assert.Same(theme, _workbench.Current.Theme);
        Assert.Equal(_workbench.Current.Version, Assert.Single(_changes));
    }

    /**
    * <summary>
    * Sets a window size, 80 columns wide, whose editor area shows a number of a view's lines
    * below its title row, between the menu bar and the status bar.
    * </summary>
    * <param name="rows">The lines to show.</param>
    */
    private void ShowEditorRows(int rows)
    {
        _workbench.SetWindowSize(80, rows + 3);
        Assert.Equal(rows, _workbench.Current.Layout.Editor.Content.Height);
    }

    /**
    * <summary>
    * Registers a command that does nothing, with a title.
    * </summary>
    * <param name="id">Its id.</param>
    * <param name="title">Its title.</param>
    */
    private void Register(string id, string title)
    {
        _registry.Register(new CommandDefinition { Id = id, Title = title, Category = "Test", Handler = CommandDefinition.Run(_ => { }) });
    }

    /**
    * <summary>
    * Checks the view on top: its top line and its visible lines.
    * </summary>
    * <param name="top">The top line expected.</param>
    * <param name="lines">The visible lines expected.</param>
    */
    private void AssertView(int top, params string[] lines)
    {
        TextView view = Assert.IsType<TextView>(_workbench.Current.Editor.ActiveView);
        Assert.Equal(top, view.TopLine);
        Assert.Equal(lines, view.Lines.Select(line => line.Text));
    }

    /**
    * <summary>
    * An editor loop that keeps posted work until the test runs it.
    * </summary>
    */
    private sealed class ManualLoop : IEditorLoop
    {
        /** <summary>The work posted, in order.</summary> */
        private readonly List<Action> _posted = [];

        /** <inheritdoc/> */
        public void Post(Action work)
        {
            lock (_posted)
            {
                _posted.Add(work);
            }
        }

        /**
        * <summary>
        * Runs the work posted, in order, including work posted while it runs.
        * </summary>
        */
        public void RunAll()
        {
            while (true)
            {
                Action[] work;
                lock (_posted)
                {
                    work = [.. _posted];
                    _posted.Clear();
                }

                if (work.Length == 0)
                {
                    return;
                }

                foreach (Action item in work)
                {
                    item();
                }
            }
        }
    }
}

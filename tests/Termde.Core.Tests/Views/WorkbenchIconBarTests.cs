/**
* WorkbenchIconBarTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the icon bar: entries in order and shown while their conditions hold,
* activating an entry (its view in the side panel, or the side panel hidden when it shows it
* already) by keyboard, command, and click, the keyboard selection and the focus, the icon
* style setting, the checks on entries, and the built-in entries.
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
using Termde.Sdk.Configuration;
using Termde.Sdk.Input;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Keys;
using Termde.Sdk.Threading;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.Views;

/**
* <summary>
* Tests for the icon bar part of <see cref="Workbench"/>, <see cref="IconBarCommands"/>, and
* <see cref="SidePanelViews"/>.
* </summary>
*/
public sealed class WorkbenchIconBarTests : IDisposable
{
    /** <summary>An icon every test entry can use.</summary> */
    private static readonly Icon TestIcon = new("", "≡", "F");

    /** <summary>The event bus.</summary> */
    private readonly EventBus _events = new(NullLogger<EventBus>.Instance);

    /** <summary>The context keys.</summary> */
    private readonly ContextKeys _context;

    /** <summary>The settings, for the icon style.</summary> */
    private readonly Settings _settings = new();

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

    /** <summary>How many times each test entry opened its view.</summary> */
    private readonly Dictionary<string, int> _opened = [];

    /**
    * <summary>
    * Creates the workbench with the layout and icon bar commands and their default bindings,
    * in an 80 by 24 window.
    * </summary>
    */
    public WorkbenchIconBarTests()
    {
        FakeTimeProvider time = new();
        _context = new ContextKeys(_events);
        NotificationService notifications = new(_events, time, NullLogger<NotificationService>.Instance);
        _keymap = new Keymap(_registry, _events, NullLogger<Keymap>.Instance);
        _dispatcher = new CommandDispatcher(_registry, _context, notifications, _events, NullLogger<CommandDispatcher>.Instance);
        _keys = new KeyInput(_keymap, _dispatcher, _context, _events, _settings, NullLogger<KeyInput>.Instance);
        _workbench = new Workbench(new ImmediateLoop(), _events, _context, notifications, _keymap, _registry, _dispatcher, new ThemeService([new WorkbenchThemeTokens()], _events), _settings, new ConfigurationFiles("/config.toml", "/workspace", "/home"), time);
        LayoutCommands layout = new(_workbench);
        IconBarCommands iconBar = new(_workbench);
        foreach (CommandDefinition command in layout.GetCommands().Concat(iconBar.GetCommands()))
        {
            _registry.Register(command);
        }

        _keymap.SetLayer(KeymapLayer.Default, [.. layout.GetKeyBindings(), .. iconBar.GetKeyBindings()]);
        _workbench.SetWindowSize(80, 24);
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _workbench.Dispose();
    }

    /**
    * <summary>
    * Entries go in ascending order, those with the same order in the order they were added,
    * and are in the icon bar only while their conditions hold.
    * </summary>
    */
    [Fact]
    public void EntriesAreInOrderWhileTheirConditionsHold()
    {
        Add("second", order: 200);
        Add("first", order: 100);
        Add("nuget", order: 150, when: "projectType == dotnet");
        Add("alsoFirst", order: 100);
        Assert.Equal(["first", "alsoFirst", "second"], Ids());
        Assert.Equal(-1, _workbench.Current.IconBar.Selected);

        _context.SetValue("projectType", "dotnet");
        Assert.Equal(["first", "alsoFirst", "nuget", "second"], Ids());
        Assert.False(_workbench.ActivateIconBarEntry("missing"));

        _context.SetValue("projectType", "node");
        Assert.Equal(["first", "alsoFirst", "second"], Ids());
        Assert.False(_workbench.OpenIconBarEntry("nuget"));
        Assert.Equal("≡", _workbench.Current.IconBar.Items[0].Icon);
    }

    /**
    * <summary>
    * Activating an entry shows its view in the side panel, opened by the entry the first
    * time and brought to the top after, and gives the side panel the focus; activating the
    * entry whose view the side panel shows hides the side panel.
    * </summary>
    */
    [Fact]
    public void ActivatingAnEntrySwitchesTheSidePanel()
    {
        Add("explorer", order: 1);
        Add("sourceControl", order: 2);

        Assert.True(_workbench.ActivateIconBarEntry("explorer"));
        AssertSidePanel("explorer", focus: WorkbenchRegion.SidePanel);
        Assert.True(_workbench.ActivateIconBarEntry("sourceControl"));
        AssertSidePanel("sourceControl", focus: WorkbenchRegion.SidePanel);
        Assert.True(_workbench.ActivateIconBarEntry("explorer"));
        AssertSidePanel("explorer", focus: WorkbenchRegion.SidePanel);
        Assert.Equal(1, _opened["explorer"]);

        Assert.True(_workbench.ActivateIconBarEntry("explorer"));
        Assert.False(_workbench.IsRegionVisible(WorkbenchRegion.SidePanel));
        Assert.Equal(WorkbenchRegion.Editor, _workbench.Current.Focus);
        Assert.DoesNotContain(_workbench.Current.IconBar.Items, item => item.IsActive);

        Assert.True(_workbench.ActivateIconBarEntry("explorer"));
        AssertSidePanel("explorer", focus: WorkbenchRegion.SidePanel);
        Assert.Equal(1, _opened["explorer"]);

        // Ctrl+B hides the side panel too, and showing it again shows the same view
        Press("ctrl+b");
        Assert.DoesNotContain(_workbench.Current.IconBar.Items, item => item.IsActive);
        Press("ctrl+b");
        Assert.True(_workbench.Current.IconBar.Items[0].IsActive);
    }

    /**
    * <summary>
    * Opening an entry shows its view without moving the focus, showing a hidden side panel
    * first; the side panel's views stay open when Escape is pressed in it.
    * </summary>
    */
    [Fact]
    public void OpeningAnEntryKeepsTheFocus()
    {
        Add("explorer");
        _workbench.SetRegionVisible(WorkbenchRegion.SidePanel, false);

        Assert.True(_workbench.OpenIconBarEntry("explorer"));
        AssertSidePanel("explorer", focus: WorkbenchRegion.Editor);
        Assert.True(_workbench.OpenIconBarEntry("explorer"));
        Assert.Equal(1, _opened["explorer"]);

        Assert.True(_workbench.Focus(WorkbenchRegion.SidePanel));
        Assert.False(_workbench.CloseActiveView());
        AssertSidePanel("explorer", focus: WorkbenchRegion.SidePanel);
    }

    /**
    * <summary>
    * F6 reaches the icon bar, whose selection starts on the active entry and shows its title
    * in the status bar; Up and Down move it, stopping at the ends, and Enter and Space
    * activate the entry selected.
    * </summary>
    */
    [Fact]
    public void TheKeyboardSelectsAndActivatesEntries()
    {
        Add("explorer", title: "Explorer", order: 1);
        Add("sourceControl", title: "Source Control", order: 2);
        _workbench.OpenIconBarEntry("explorer");

        Press("f6");
        Assert.Equal(WorkbenchRegion.IconBar, _workbench.Current.Focus);
        Assert.Equal(true, _context.GetValue(Workbench.IconBarFocusKey));
        Assert.Equal(0, _workbench.Current.IconBar.Selected);
        Assert.Equal(new StatusItemView(Workbench.IconBarSelectionSegmentId, "Explorer", StyleTokens.StatusBarMessage, 0, 10), _workbench.Current.StatusBar.Items[0]);

        Press("down");
        Press("down");
        Assert.Equal(1, _workbench.Current.IconBar.Selected);
        Assert.Equal("Source Control", _workbench.Current.StatusBar.Items[0].Text);
        Press("up");
        Press("up");
        Assert.Equal(0, _workbench.Current.IconBar.Selected);

        Press("down");
        Press("enter");
        AssertSidePanel("sourceControl", focus: WorkbenchRegion.SidePanel);
        Assert.Equal(false, _context.GetValue(Workbench.IconBarFocusKey));
        Assert.Empty(_workbench.Current.StatusBar.Items);

        // Back on the icon bar the selection is on the active entry; Space on it hides the side panel
        Press("shift+f6");
        Assert.Equal(1, _workbench.Current.IconBar.Selected);
        Press("up");
        Press("down");
        Press("space");
        Assert.False(_workbench.IsRegionVisible(WorkbenchRegion.SidePanel));
        Assert.Equal(WorkbenchRegion.IconBar, _workbench.Current.Focus);
        Assert.Equal(1, _workbench.Current.IconBar.Selected);
    }

    /**
    * <summary>
    * The activate command takes the entry to activate, or activates the one selected while
    * the icon bar has the focus, and fails for an entry the icon bar does not show.
    * </summary>
    */
    [Fact]
    public void TheActivateCommandTakesAnEntry()
    {
        Add("explorer", order: 1);
        Add("sourceControl", order: 2);

        Assert.Equal(CommandOutcome.Succeeded, Execute(IconBarCommands.ActivateId, "sourceControl"));
        AssertSidePanel("sourceControl", focus: WorkbenchRegion.SidePanel);
        Assert.Equal(CommandOutcome.Failed, Execute(IconBarCommands.ActivateId, "missing"));
        Assert.Equal(CommandOutcome.Failed, Execute(IconBarCommands.ActivateId, entry: null));

        Assert.Equal(CommandOutcome.Succeeded, Execute(IconBarCommands.FocusId, entry: null));
        Assert.Equal(CommandOutcome.Succeeded, Execute(IconBarCommands.SelectPreviousId, entry: null));
        Assert.Equal(CommandOutcome.Succeeded, Execute(IconBarCommands.ActivateId, entry: null));
        AssertSidePanel("explorer", focus: WorkbenchRegion.SidePanel);
        Assert.Equal(CommandOutcome.Disabled, Execute(IconBarCommands.SelectNextId, entry: null));
    }

    /**
    * <summary>
    * A click on an entry's icon, or the row below it, activates the entry; clicks on the
    * rest of the icon bar and on its border do nothing.
    * </summary>
    */
    [Fact]
    public void ClicksActivateEntries()
    {
        Add("explorer", order: 1);
        Add("sourceControl", order: 2);

        // The icon bar's content is columns 0 to 4 of rows 1 to 22, its border column 5; entries take rows 1-2 and 3-4
        Click(0, 1);
        AssertSidePanel("explorer", focus: WorkbenchRegion.SidePanel);
        Click(4, 4);
        AssertSidePanel("sourceControl", focus: WorkbenchRegion.SidePanel);
        _workbench.Focus(WorkbenchRegion.Editor);
        Click(1, 5);
        Click(5, 1);
        AssertSidePanel("sourceControl", focus: WorkbenchRegion.Editor);
        Click(1, 3);
        Assert.False(_workbench.IsRegionVisible(WorkbenchRegion.SidePanel));
    }

    /**
    * <summary>
    * The icon bar loses the focus when it is hidden, when the window is too narrow for it,
    * or when its last entry goes; it cannot have the focus without entries.
    * </summary>
    */
    [Fact]
    public void TheIconBarCanLoseTheFocus()
    {
        Assert.False(_workbench.Focus(WorkbenchRegion.IconBar));
        Assert.False(_workbench.MoveIconBarSelection(1));
        Add("explorer", when: "hasFolder");
        Assert.False(_workbench.Focus(WorkbenchRegion.IconBar));
        _context.SetValue("hasFolder", true);

        Assert.True(_workbench.Focus(WorkbenchRegion.IconBar));
        Execute(LayoutCommands.ToggleIconBarId, entry: null);
        Assert.Equal(WorkbenchRegion.Editor, _workbench.Current.Focus);

        Assert.True(_workbench.Focus(WorkbenchRegion.IconBar));
        Assert.True(_workbench.IsRegionVisible(WorkbenchRegion.IconBar));
        _workbench.SetWindowSize(WorkbenchLayoutCalculator.IconBarWidth + WorkbenchLayoutCalculator.MinEditorColumns - 1, 24);
        Assert.Equal(WorkbenchRegion.Editor, _workbench.Current.Focus);
        Assert.Single(_workbench.Current.IconBar.Items);
        _workbench.SetWindowSize(80, 24);

        Assert.True(_workbench.Focus(WorkbenchRegion.IconBar));
        _context.SetValue("hasFolder", false);
        Assert.Equal(WorkbenchRegion.Editor, _workbench.Current.Focus);
        Assert.Equal(IconBarView.Empty, _workbench.Current.IconBar);
    }

    /**
    * <summary>
    * Icons are drawn in the style the setting asks for, changed while termde runs; the
    * setting takes only the three styles.
    * </summary>
    * <param name="value">The setting's value.</param>
    * <param name="icon">The glyph expected.</param>
    */
    [Theory]
    [InlineData("nerd-font", "")]
    [InlineData("ascii", "F")]
    [InlineData("unicode", "≡")]
    public void IconsFollowTheStyleSetting(string value, string icon)
    {
        Add("explorer");
        long version = _workbench.Current.Version;

        _settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object> { [WorkbenchSettings.IconStyleSetting.Key] = value });
        _events.Publish(new ConfigurationChanged([WorkbenchSettings.IconStyleSetting.Key]));

        Assert.Equal(icon, _workbench.Current.IconBar.Items[0].Icon);
        Assert.True(_workbench.Current.Version > version);
        Assert.False(WorkbenchSettings.IconStyleSetting.TryConvert("emoji", out _, out string problem));
        Assert.Equal("must be unicode, nerd-font, or ascii", problem);
    }

    /**
    * <summary>
    * Entries with a bad id, no title, an icon that is not one character one cell wide, or
    * a condition that does not parse are refused, and so is an id added twice.
    * </summary>
    */
    [Fact]
    public void EntriesAreChecked()
    {
        Assert.Throws<ArgumentException>(() => Add("Explorer"));
        Assert.Throws<ArgumentException>(() => Add("files..tree"));
        Assert.Throws<ArgumentException>(() => Add("explorer", title: " "));
        Assert.Throws<ArgumentException>(() => Add("explorer", icon: TestIcon with { Unicode = "界" }));
        Assert.Throws<ArgumentException>(() => Add("explorer", icon: TestIcon with { NerdFont = "ab" }));
        Assert.Throws<ArgumentException>(() => Add("explorer", icon: TestIcon with { Unicode = string.Empty }));
        Assert.Throws<ArgumentException>(() => Add("explorer", icon: TestIcon with { Ascii = "é" }));
        Assert.Throws<ArgumentException>(() => Add("explorer", icon: TestIcon with { Ascii = " " }));
        Assert.Throws<ArgumentException>(() => Add("explorer", when: "projectType =="));
        Assert.Empty(_workbench.Current.IconBar.Items);

        Add("explorer", icon: TestIcon with { Unicode = "é" });
        Assert.Throws<InvalidOperationException>(() => Add("explorer"));
    }

    /**
    * <summary>
    * The built-in entries, Explorer and Source Control, are valid, have Unicode icons most
    * fonts have, and open views that say when their features come.
    * </summary>
    */
    [Fact]
    public void TheBuiltInEntriesOpenTheirViews()
    {
        foreach (IconBarEntry entry in new SidePanelViews(_workbench).GetIconBarEntries())
        {
            _workbench.AddIconBarEntry(entry);
        }

        Assert.Equal([SidePanelViews.ExplorerId, SidePanelViews.SourceControlId], Ids());
        Assert.Equal(["≡", "±"], _workbench.Current.IconBar.Items.Select(item => item.Icon));
        Assert.True(_workbench.OpenIconBarEntry(SidePanelViews.ExplorerId));
        Assert.Equal("Explorer", _workbench.Current.SidePanel.ActiveView!.Title);
        Assert.Equal("Files come in Phase 5", Assert.IsType<TextView>(_workbench.Current.SidePanel.ActiveView).Lines[0].Text);
        Assert.True(_workbench.OpenIconBarEntry(SidePanelViews.SourceControlId));
        Assert.Equal("Source Control", _workbench.Current.SidePanel.ActiveView!.Title);
        Assert.Equal("Git comes in Phase 10", Assert.IsType<TextView>(_workbench.Current.SidePanel.ActiveView).Lines[0].Text);
    }

    /**
    * <summary>
    * Adds a test entry whose view counts how often it is opened.
    * </summary>
    * <param name="id">The entry's id.</param>
    * <param name="title">Its title; the id when null.</param>
    * <param name="order">Its order.</param>
    * <param name="when">Its condition.</param>
    * <param name="icon">Its icon; <see cref="TestIcon"/> when null.</param>
    */
    private void Add(string id, string? title = null, int order = 0, string when = "", Icon? icon = null)
    {
        _workbench.AddIconBarEntry(new IconBarEntry
        {
            Id = id,
            Title = title ?? id,
            Icon = icon ?? TestIcon,
            Order = order,
            When = when,
            Open = () =>
            {
                _opened[id] = _opened.GetValueOrDefault(id) + 1;
                _workbench.OpenTextView(WorkbenchRegion.SidePanel, id, title ?? id, [StyledLine.Plain(id)]);
            },
        });
    }

    /**
    * <summary>
    * The ids of the entries the icon bar shows, from the top.
    * </summary>
    * <returns>The ids.</returns>
    */
    private string[] Ids()
    {
        return [.. _workbench.Current.IconBar.Items.Select(item => item.Id)];
    }

    /**
    * <summary>
    * Checks that the side panel is on screen with an entry's view on top, that only that
    * entry is active, and where the focus is.
    * </summary>
    * <param name="id">The entry's id.</param>
    * <param name="focus">The region expected to have the focus.</param>
    */
    private void AssertSidePanel(string id, WorkbenchRegion focus)
    {
        WorkbenchView view = _workbench.Current;
        Assert.True(view.Layout.SidePanel.IsShown);
        Assert.Equal(id, view.SidePanel.ActiveView?.Id);
        Assert.Equal([id], view.IconBar.Items.Where(item => item.IsActive).Select(item => item.Id));
        Assert.Equal(focus, view.Focus);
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
    * Runs a command.
    * </summary>
    * <param name="id">The command's id.</param>
    * <param name="entry">The entry argument, or null for none.</param>
    * <returns>How it ended.</returns>
    */
    private CommandOutcome Execute(string id, string? entry)
    {
        CommandArguments arguments = entry is null ? CommandArguments.Empty : CommandArguments.Empty.With(IconBarCommands.EntryParameter, entry);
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

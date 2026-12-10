/**
* WorkbenchLayoutTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the workbench's regions: panels and their hints and views, the focus
* moving between regions and its context keys, showing and hiding regions, resizing panels
* with the keyboard and the mouse, and the mouse focusing and scrolling regions.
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
* Tests for the layout part of <see cref="Workbench"/> and for <see cref="LayoutCommands"/>.
* </summary>
*/
public sealed class WorkbenchLayoutTests : IDisposable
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

    /** <summary>The workbench under test, in an 80 by 24 window.</summary> */
    private readonly Workbench _workbench;

    /**
    * <summary>
    * Creates the workbench with the layout commands and their default bindings, in an 80 by
    * 24 window.
    * </summary>
    */
    public WorkbenchLayoutTests()
    {
        FakeTimeProvider time = new();
        _context = new ContextKeys(_events);
        NotificationService notifications = new(_events, time, NullLogger<NotificationService>.Instance);
        _keymap = new Keymap(_registry, _events, NullLogger<Keymap>.Instance);
        _dispatcher = new CommandDispatcher(_registry, _context, notifications, _events, NullLogger<CommandDispatcher>.Instance);
        _keys = new KeyInput(_keymap, _dispatcher, _context, _events, new Settings(), NullLogger<KeyInput>.Instance);
        _workbench = new Workbench(new ImmediateLoop(), _events, _context, notifications, _keymap, _registry, _dispatcher, new ThemeService([new WorkbenchThemeTokens()], _events), new Settings(), new ConfigurationFiles("/config.toml", "/workspace", "/home"), time);
        LayoutCommands commands = new(_workbench);
        foreach (CommandDefinition command in commands.GetCommands())
        {
            _registry.Register(command);
        }

        _keymap.SetLayer(KeymapLayer.Default, commands.GetKeyBindings());
        _workbench.SetWindowSize(80, 24);
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _workbench.Dispose();
    }

    /**
    * <summary>
    * The default bindings are valid, and a side panel with no view shows hints with the keys
    * that hide it and move the focus; a hidden panel shows nothing.
    * </summary>
    */
    [Fact]
    public void EmptyPanelsShowHints()
    {
        Assert.Empty(_keymap.GetDiagnostics());

        Assert.Equal(
            ["No view to show", string.Empty, "Toggle Side Panel  ctrl+b", "Focus Next Region  f6    "],
            _workbench.Current.SidePanel.Hints.Select(line => line.Text));
        Assert.Equal(AreaView.Empty, _workbench.Current.BottomPanel);

        Press("ctrl+j");
        Assert.Equal("Toggle Bottom Panel  ctrl+j", _workbench.Current.BottomPanel.Hints[2].Text);
    }

    /**
    * <summary>
    * Text views open in any region that shows views, and the view commands act on the region
    * with the focus; the side panel's views are switched with the icon bar rather than
    * closed.
    * </summary>
    */
    [Fact]
    public void TextViewsOpenInPanelsAndFollowTheFocus()
    {
        _workbench.OpenTextView(WorkbenchRegion.SidePanel, "files", "Files", Lines(40));
        _workbench.OpenTextView("keys", "Keys", Lines(40));
        Assert.Equal("files", _workbench.Current.SidePanel.ActiveView!.Id);
        Assert.Empty(_workbench.Current.SidePanel.Hints);
        Assert.Equal(21, Assert.IsType<TextView>(_workbench.Current.SidePanel.ActiveView).Lines.Count);
        Assert.Equal(true, _context.GetValue(Workbench.TextViewFocusKey));

        Assert.True(_workbench.Focus(WorkbenchRegion.SidePanel));
        Assert.True(_workbench.Scroll(ScrollUnit.Line, 5));
        Assert.Equal((5, 0), (_workbench.Current.SidePanel.ActiveView!.TopLine, _workbench.Current.Editor.ActiveView!.TopLine));
        Assert.False(_workbench.CloseActiveView());
        Assert.Equal("files", _workbench.Current.SidePanel.ActiveView!.Id);

        _workbench.OpenTextView(WorkbenchRegion.BottomPanel, "output", "Output", Lines(3));
        Assert.True(_workbench.Focus(WorkbenchRegion.BottomPanel));
        Assert.True(_workbench.CloseActiveView());
        Assert.Null(_workbench.Current.BottomPanel.ActiveView);
        Assert.NotNull(_workbench.Current.Editor.ActiveView);
        Assert.Equal(false, _context.GetValue(Workbench.TextViewFocusKey));
        Assert.False(_workbench.Scroll(ScrollUnit.Line, 1));

        Assert.Throws<ArgumentException>(() => _workbench.OpenTextView(WorkbenchRegion.MenuBar, "menu", "Menu", Lines(1)));
        Assert.Equal(AreaView.Empty, _workbench.Current.GetArea(WorkbenchRegion.StatusBar));
    }

    /**
    * <summary>
    * F6 and Shift+F6 move the focus through the regions on screen (side panel, editor area,
    * bottom panel, and around), with their context keys.
    * </summary>
    */
    [Fact]
    public void TheFocusMovesThroughTheRegionsOnScreen()
    {
        Assert.Equal(WorkbenchRegion.Editor, _workbench.Current.Focus);
        Press("f6");
        Assert.Equal(WorkbenchRegion.SidePanel, _workbench.Current.Focus);
        AssertFocusKeys(sidePanel: true);
        Press("f6");
        Assert.Equal(WorkbenchRegion.Editor, _workbench.Current.Focus);
        AssertFocusKeys(editor: true);

        Press("ctrl+j");
        Press("f6");
        Assert.Equal(WorkbenchRegion.BottomPanel, _workbench.Current.Focus);
        AssertFocusKeys(bottomPanel: true);
        Press("f6");
        Assert.Equal(WorkbenchRegion.SidePanel, _workbench.Current.Focus);
        Press("shift+f6");
        Press("shift+f6");
        Assert.Equal(WorkbenchRegion.Editor, _workbench.Current.Focus);
    }

    /**
    * <summary>
    * Hiding the panel with the focus, or a window too small for it, gives the editor area the
    * focus; focusing a hidden panel shows it, unless the window has no room for it.
    * </summary>
    */
    [Fact]
    public void ThePanelWithTheFocusCanGo()
    {
        Assert.True(_workbench.Focus(WorkbenchRegion.SidePanel));
        Press("ctrl+b");
        Assert.False(_workbench.IsRegionVisible(WorkbenchRegion.SidePanel));
        Assert.False(_workbench.Current.Layout.SidePanel.IsShown);
        Assert.Equal(WorkbenchRegion.Editor, _workbench.Current.Focus);
        Assert.Equal(false, _context.GetValue(Workbench.SidePanelVisibleKey));

        Assert.True(_workbench.Focus(WorkbenchRegion.SidePanel));
        Assert.True(_workbench.IsRegionVisible(WorkbenchRegion.SidePanel));
        Assert.Equal(WorkbenchRegion.SidePanel, _workbench.Current.Focus);

        _workbench.SetWindowSize(30, 24);
        Assert.Equal(WorkbenchRegion.Editor, _workbench.Current.Focus);
        Assert.False(_workbench.Focus(WorkbenchRegion.SidePanel));
        Assert.False(_workbench.Focus(WorkbenchRegion.StatusBar));
        Press("f6");
        Assert.Equal(WorkbenchRegion.Editor, _workbench.Current.Focus);

        _workbench.SetWindowSize(80, 24);
        Assert.True(_workbench.Current.Layout.SidePanel.IsShown);
        Assert.Equal(WorkbenchRegion.Editor, _workbench.Current.Focus);
    }

    /**
    * <summary>
    * Every region but the editor area and the status bar can be hidden, by command or in
    * code, and the command line shows below the status bar.
    * </summary>
    */
    [Fact]
    public void RegionsShowAndHide()
    {
        Execute(LayoutCommands.ToggleMenuBarId);
        Execute(LayoutCommands.ToggleIconBarId);
        Assert.False(_workbench.Current.Layout.MenuBar.IsShown);
        Assert.Equal(new CellRectangle(0, 0, 30, 23), _workbench.Current.Layout.SidePanel.Bounds);

        _workbench.SetRegionVisible(WorkbenchRegion.CommandLine, true);
        Assert.Equal(new CellRectangle(0, 23, 80, 1), _workbench.Current.Layout.CommandLine.Bounds);
        Assert.Equal(22, _workbench.Current.Layout.StatusBar.Bounds.Y);

        Execute(LayoutCommands.FocusBottomPanelId);
        Assert.Equal(WorkbenchRegion.BottomPanel, _workbench.Current.Focus);
        Execute(LayoutCommands.FocusEditorId);
        Assert.Equal(WorkbenchRegion.Editor, _workbench.Current.Focus);
        Execute(LayoutCommands.FocusSidePanelId);
        Assert.Equal(WorkbenchRegion.SidePanel, _workbench.Current.Focus);

        long version = _workbench.Current.Version;
        _workbench.SetRegionVisible(WorkbenchRegion.CommandLine, true);
        Assert.Equal(version, _workbench.Current.Version);
        Assert.True(_workbench.IsRegionVisible(WorkbenchRegion.StatusBar));
        Assert.Throws<ArgumentException>(() => _workbench.SetRegionVisible(WorkbenchRegion.Editor, false));
        Assert.Throws<ArgumentException>(() => _workbench.GetPanelSize(WorkbenchRegion.Editor));
        Assert.Throws<ArgumentException>(() => _workbench.SetPanelSize(WorkbenchRegion.MenuBar, 3));
    }

    /**
    * <summary>
    * Ctrl+K with an arrow resizes the panels from the size they are shown at, no smaller
    * than their least; the bottom panel's keys do nothing while it is hidden.
    * </summary>
    */
    [Fact]
    public void PanelsResizeWithTheKeyboard()
    {
        Press("ctrl+k", "right");
        Assert.Equal(34, _workbench.Current.Layout.SidePanel.Bounds.Width);
        Press("ctrl+k", "left");
        Press("ctrl+k", "left");
        Assert.Equal(26, _workbench.GetPanelSize(WorkbenchRegion.SidePanel));
        _workbench.SetPanelSize(WorkbenchRegion.SidePanel, 1);
        Assert.Equal(WorkbenchLayoutCalculator.MinSidePanelWidth, _workbench.GetPanelSize(WorkbenchRegion.SidePanel));

        // A window with room for 34 columns: growing past them keeps the size wanted, and shrinking starts from what shows
        _workbench.SetWindowSize(60, 24);
        _workbench.SetPanelSize(WorkbenchRegion.SidePanel, 50);
        Assert.Equal(34, _workbench.Current.Layout.SidePanel.Bounds.Width);
        Press("ctrl+k", "left");
        Assert.Equal(30, _workbench.Current.Layout.SidePanel.Bounds.Width);

        Press("ctrl+k", "up");
        Assert.False(_workbench.IsRegionVisible(WorkbenchRegion.BottomPanel));
        Press("ctrl+j");
        Press("ctrl+k", "up");
        Assert.Equal(12, _workbench.Current.Layout.BottomPanel.Bounds.Height);
        Press("ctrl+k", "down");
        Press("ctrl+k", "down");
        Assert.Equal(8, _workbench.GetPanelSize(WorkbenchRegion.BottomPanel));
    }

    /**
    * <summary>
    * A click gives the region under it the focus when it can have it; dragging a panel's
    * border resizes the panel as far as the editor area leaves room, until the button is
    * released.
    * </summary>
    */
    [Fact]
    public void TheMouseFocusesAndResizes()
    {
        Mouse(MouseAction.Press, MouseButton.Left, 10, 5);
        Assert.Equal(WorkbenchRegion.SidePanel, _workbench.Current.Focus);
        Mouse(MouseAction.Press, MouseButton.Left, 1, 5);
        Mouse(MouseAction.Press, MouseButton.Left, 70, 0);
        Assert.Equal(WorkbenchRegion.SidePanel, _workbench.Current.Focus);
        Mouse(MouseAction.Press, MouseButton.Left, 50, 5);
        Assert.Equal(WorkbenchRegion.Editor, _workbench.Current.Focus);

        // The side panel's border is its last column, 35
        Mouse(MouseAction.Press, MouseButton.Left, 35, 5);
        Assert.Equal(WorkbenchRegion.Editor, _workbench.Current.Focus);
        Mouse(MouseAction.Drag, MouseButton.Left, 40, 7);
        Assert.Equal(35, _workbench.Current.Layout.SidePanel.Bounds.Width);
        Mouse(MouseAction.Drag, MouseButton.Left, 79, 7);
        Assert.Equal(54, _workbench.GetPanelSize(WorkbenchRegion.SidePanel));
        Mouse(MouseAction.Drag, MouseButton.Left, 0, 7);
        Assert.Equal(WorkbenchLayoutCalculator.MinSidePanelWidth, _workbench.GetPanelSize(WorkbenchRegion.SidePanel));
        Mouse(MouseAction.Release, MouseButton.None, 0, 7);
        Mouse(MouseAction.Drag, MouseButton.Left, 40, 7);
        Assert.Equal(WorkbenchLayoutCalculator.MinSidePanelWidth, _workbench.GetPanelSize(WorkbenchRegion.SidePanel));

        // With the side panel 12 wide, the bottom panel spans columns 18 to 79 of rows 13 to 22, its border row 13
        Press("ctrl+j");
        Mouse(MouseAction.Press, MouseButton.Left, 50, 13);
        Mouse(MouseAction.Drag, MouseButton.Left, 50, 8);
        Assert.Equal(15, _workbench.Current.Layout.BottomPanel.Bounds.Height);
        Mouse(MouseAction.Drag, MouseButton.Left, 50, 0);
        Assert.Equal(18, _workbench.GetPanelSize(WorkbenchRegion.BottomPanel));
        Mouse(MouseAction.Release, MouseButton.Left, 50, 0);
        Assert.Equal(WorkbenchRegion.Editor, _workbench.Current.Focus);
    }

    /**
    * <summary>
    * The wheel scrolls the view under the pointer, whichever region has the focus.
    * </summary>
    */
    [Fact]
    public void TheWheelScrollsTheViewUnderThePointer()
    {
        _workbench.OpenTextView("keys", "Keys", Lines(50));
        _workbench.Focus(WorkbenchRegion.SidePanel);

        Mouse(MouseAction.Press, MouseButton.WheelDown, 50, 10);
        Mouse(MouseAction.Press, MouseButton.WheelDown, 50, 10);
        Assert.Equal(2 * Workbench.WheelLines, _workbench.Current.Editor.ActiveView!.TopLine);
        Mouse(MouseAction.Press, MouseButton.WheelUp, 50, 10);
        Assert.Equal(Workbench.WheelLines, _workbench.Current.Editor.ActiveView!.TopLine);
        Mouse(MouseAction.Press, MouseButton.WheelDown, 10, 10);
        Mouse(MouseAction.Press, MouseButton.WheelDown, 0, 23);
        Assert.Equal(Workbench.WheelLines, _workbench.Current.Editor.ActiveView!.TopLine);
        Assert.Equal(WorkbenchRegion.SidePanel, _workbench.Current.Focus);
    }

    /**
    * <summary>
    * Makes numbered lines of text.
    * </summary>
    * <param name="count">How many.</param>
    * <returns>The lines.</returns>
    */
    private static StyledLine[] Lines(int count)
    {
        return [.. Enumerable.Range(0, count).Select(index => StyledLine.Plain($"line {index}"))];
    }

    /**
    * <summary>
    * Presses keys, one after another.
    * </summary>
    * <param name="keys">The keys, such as "ctrl+k" and "right".</param>
    */
    private void Press(params string[] keys)
    {
        foreach (string key in keys)
        {
            _keys.Press(KeyChord.Parse(key));
        }

        Assert.Equal(KeySequence.Empty, _keys.Pending);
    }

    /**
    * <summary>
    * Runs a command, which must succeed.
    * </summary>
    * <param name="id">The command's id.</param>
    */
    private void Execute(string id)
    {
        CommandResult result = _dispatcher.ExecuteAsync(id, cancellationToken: TestContext.Current.CancellationToken).GetAwaiter().GetResult();
        Assert.Equal(CommandOutcome.Succeeded, result.Outcome);
    }

    /**
    * <summary>
    * Sends the workbench a mouse event.
    * </summary>
    * <param name="action">What happened.</param>
    * <param name="button">The button.</param>
    * <param name="column">The column.</param>
    * <param name="row">The row.</param>
    */
    private void Mouse(MouseAction action, MouseButton button, int column, int row)
    {
        _workbench.HandleMouse(new MouseEvent(action, button, column, row, KeyModifiers.None));
    }

    /**
    * <summary>
    * Checks the focus context keys: only the one given is true.
    * </summary>
    * <param name="editor">Whether the editor area has the focus.</param>
    * <param name="sidePanel">Whether the side panel has it.</param>
    * <param name="bottomPanel">Whether the bottom panel has it.</param>
    */
    private void AssertFocusKeys(bool editor = false, bool sidePanel = false, bool bottomPanel = false)
    {
        Assert.Equal(editor, _context.GetValue(Workbench.EditorFocusKey));
        Assert.Equal(sidePanel, _context.GetValue(Workbench.SidePanelFocusKey));
        Assert.Equal(bottomPanel, _context.GetValue(Workbench.BottomPanelFocusKey));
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

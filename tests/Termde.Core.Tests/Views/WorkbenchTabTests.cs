/**
* WorkbenchTabTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the editor area's tabs: their order and labels, cycling with Ctrl+Left
* and Ctrl+Right, closing a tab (which closes its buffer, or warns while it has unsaved
* changes), the modified marker and the disk marks, text views' tabs, the mouse on the strip,
* and scrolling the strip when the tabs do not fit.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Termde.Core.Buffers;
using Termde.Core.Commands;
using Termde.Core.Configuration;
using Termde.Core.Context;
using Termde.Core.Editors;
using Termde.Core.Events;
using Termde.Core.Files;
using Termde.Core.Keymaps;
using Termde.Core.Notifications;
using Termde.Core.Themes;
using Termde.Core.Views;
using Termde.Sdk.Commands;
using Termde.Sdk.Configuration;
using Termde.Sdk.Input;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Keys;
using Termde.Sdk.Notifications;
using Termde.Sdk.Threading;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.Views;

/**
* <summary>
* Tests for the tabs part of <see cref="Workbench"/>, <see cref="TabCommands"/>, and how
* <see cref="EditorService"/> closes buffers from their tabs.
* </summary>
*/
public sealed class WorkbenchTabTests : IDisposable
{
    /** <summary>A folder for the test's files, with an .editorconfig marked root so none above it applies.</summary> */
    private readonly string _folder = Directory.CreateTempSubdirectory("termde-tabs-").FullName;

    /** <summary>The event bus.</summary> */
    private readonly EventBus _events = new(NullLogger<EventBus>.Instance);

    /** <summary>The context keys.</summary> */
    private readonly ContextKeys _context;

    /** <summary>The settings, with the file, buffer, editor, and workbench settings registered.</summary> */
    private readonly Settings _settings = new();

    /** <summary>The commands.</summary> */
    private readonly CommandRegistry _registry = new();

    /** <summary>Presses keys.</summary> */
    private readonly KeyInput _keys;

    /** <summary>The notifications posted.</summary> */
    private readonly NotificationService _notifications;

    /** <summary>The buffers.</summary> */
    private readonly BufferManager _buffers;

    /** <summary>The workbench under test, in an 80 by 24 window.</summary> */
    private readonly Workbench _workbench;

    /** <summary>Opens files in editors.</summary> */
    private readonly EditorService _service;

    /**
    * <summary>
    * Creates the workbench with the view, layout, editor, and tab commands and their default
    * bindings, the buffers, and the editor service, in an 80 by 24 window.
    * </summary>
    */
    public WorkbenchTabTests()
    {
        File.WriteAllText(Path.Combine(_folder, ".editorconfig"), "root = true\n");
        FakeTimeProvider time = new();
        _context = new ContextKeys(_events);
        foreach (SettingDefinition setting in new FileSettings().GetSettings().Concat(new BufferSettings().GetSettings()).Concat(new EditorSettings().GetSettings()).Concat(new WorkbenchSettings().GetSettings()))
        {
            _settings.Register(setting);
        }

        _notifications = new NotificationService(_events, time, NullLogger<NotificationService>.Instance);
        Keymap keymap = new(_registry, _events, NullLogger<Keymap>.Instance);
        CommandDispatcher dispatcher = new(_registry, _context, _notifications, _events, NullLogger<CommandDispatcher>.Instance);
        _keys = new KeyInput(keymap, dispatcher, _context, _events, _settings, NullLogger<KeyInput>.Instance);
        ImmediateLoop loop = new();
        _workbench = new Workbench(loop, _events, _context, _notifications, keymap, _registry, dispatcher, new ThemeService([new WorkbenchThemeTokens()], _events), _settings, new ConfigurationFiles(Path.Combine(_folder, "config.toml"), _folder, "/home"), time);
        _buffers = new BufferManager(_settings, _notifications, _events, loop, time, NullLogger<BufferManager>.Instance);
        _service = new EditorService(_buffers, _workbench, _notifications);

        List<KeyBindingDefinition> bindings = [];
        object[] contributors = [new WorkbenchCommands(_workbench), new LayoutCommands(_workbench), new EditorCommands(_workbench), new TabCommands(_workbench)];
        foreach (object contributor in contributors)
        {
            foreach (CommandDefinition command in ((ICommandContributor)contributor).GetCommands())
            {
                _registry.Register(command);
            }

            bindings.AddRange(((IKeyBindingContributor)contributor).GetKeyBindings());
        }

        keymap.SetLayer(KeymapLayer.Default, bindings);
        Assert.Empty(keymap.GetDiagnostics());
        _workbench.SetWindowSize(80, 24);
    }

    /** <summary>The tab strip in the last snapshot.</summary> */
    private TabStripView Strip => Assert.IsType<TabStripView>(_workbench.Current.Editor.Tabs);

    /** <summary>The editor area's first row, which the strip takes.</summary> */
    private CellRectangle StripRow => _workbench.Current.Layout.Editor.Title;

    /**
    * <summary>
    * Each file opens in a tab after the others, laid out from the strip's first cell, the
    * last one opened shown; opening one again shows its tab where it is.
    * </summary>
    */
    [Fact]
    public void FilesOpenInTabsInOrder()
    {
        Assert.Null(_workbench.Current.Editor.Tabs);
        Editor a = Open("a.txt");
        Editor b = Open("b.txt");
        Editor c = Open("c.txt");

        Assert.Equal([a.Id, b.Id, c.Id], _workbench.TabIds);
        Assert.Equal(
        [
            new TabView(a.Id, "a.txt", string.Empty, "×", false, false, StripRow.X, 9),
            new TabView(b.Id, "b.txt", string.Empty, "×", false, false, StripRow.X + 9, 9),
            new TabView(c.Id, "c.txt", string.Empty, "×", false, true, StripRow.X + 18, 9),
        ],
        Strip.Tabs);
        Assert.False(Strip.Overflows);

        Assert.Same(a, _service.Open(Path.Combine(_folder, "a.txt")));
        Assert.Equal([a.Id, b.Id, c.Id], _workbench.TabIds);
        Assert.Equal([true, false, false], Strip.Tabs.Select(tab => tab.IsActive));
    }

    /**
    * <summary>
    * Ctrl+Right and Ctrl+Left show the next and the previous tab, going around at either
    * end, while the editor area has the focus; the commands also give it the focus.
    * </summary>
    */
    [Fact]
    public void CtrlLeftAndRightCycleTabs()
    {
        Editor a = Open("a.txt");
        Editor b = Open("b.txt");
        Editor c = Open("c.txt");

        Press("ctrl+right");
        Assert.Same(a, _workbench.ActiveEditor);
        Press("ctrl+left");
        Assert.Same(c, _workbench.ActiveEditor);
        Press("ctrl+left");
        Assert.Same(b, _workbench.ActiveEditor);
        Assert.Same(b.Buffer, _buffers.RecentlyUsed[0]);

        _workbench.Focus(WorkbenchRegion.SidePanel);
        Press("ctrl+right");
        Assert.Same(b, _workbench.ActiveEditor);
        Assert.True(_workbench.NextTab(backward: false));
        Assert.Same(c, _workbench.ActiveEditor);
        Assert.Equal(WorkbenchRegion.Editor, _workbench.Current.Focus);
    }

    /**
    * <summary>
    * Closing a tab closes its buffer and shows the view shown before it; the tabs keep
    * their order. The tab commands apply while a tab is open.
    * </summary>
    */
    [Fact]
    public void ClosingTabClosesBufferAndShowsTheOneBefore()
    {
        Assert.Equal(false, _context.GetValue(Workbench.EditorHasTabsKey));
        Editor a = Open("a.txt");
        Assert.Equal(true, _context.GetValue(Workbench.EditorHasTabsKey));
        Editor b = Open("b.txt");
        Editor c = Open("c.txt");
        Assert.True(_workbench.ShowTab(a.Id));

        Assert.True(_workbench.CloseActiveTab());

        Assert.True(a.Buffer.IsClosed);
        Assert.Same(c, _workbench.ActiveEditor);
        Assert.Equal([b.Id, c.Id], _workbench.TabIds);
        Assert.Equal([c.Buffer, b.Buffer], _buffers.RecentlyUsed);

        Assert.True(_workbench.CloseTab(b.Id));
        Assert.True(_workbench.CloseActiveView());
        Assert.False(_workbench.CloseActiveTab());
        Assert.Empty(_buffers.Buffers);
        Assert.Null(_workbench.Current.Editor.Tabs);
        Assert.Equal(false, _context.GetValue(Workbench.EditorHasTabsKey));
    }

    /**
    * <summary>
    * A buffer with unsaved changes shows the modified marker in place of the close button,
    * and its file deleted on disk is marked; its tab stays open when closed, with a warning.
    * </summary>
    */
    [Fact]
    public void TabsShowUnsavedChangesAndTheDisk()
    {
        Editor a = Open("a.txt");
        Open("b.txt");
        File.Delete(Path.Combine(_folder, "a.txt"));

        _buffers.CheckAll();

        TabView tab = Strip.Tabs[0];
        Assert.Equal(("a.txt", Workbench.DeletedMark, "●", true), (tab.Title, tab.Mark, tab.Button, tab.IsModified));
        Assert.Equal(1 + 5 + 1 + 9 + 1 + 1 + 1, tab.Width);
        Assert.Equal(tab.Right, Strip.Tabs[1].Column);

        Assert.True(_workbench.CloseTab(a.Id));
        Assert.False(a.Buffer.IsClosed);
        Assert.Equal(2, _workbench.TabIds.Count);
        Notification warning = _notifications.Recent[^1];
        Assert.Equal((NotificationSeverity.Warning, "Cannot close the tab: a.txt has unsaved changes."), (warning.Severity, warning.Message));
    }

    /**
    * <summary>
    * Text views in the editor area have tabs too: one opened again keeps its place, and its
    * tab closes it. Control characters in titles are shown as the editor shows them.
    * </summary>
    */
    [Fact]
    public void TextViewsHaveTabs()
    {
        Editor a = Open("a.txt");
        _workbench.OpenTextView("view", "A\tview", [StyledLine.Plain("text")]);
        Editor b = Open("b.txt");

        Assert.Equal([a.Id, "view", b.Id], _workbench.TabIds);
        Assert.Equal("A^Iview", Strip.Tabs[1].Title);

        _workbench.OpenTextView("view", "View", [StyledLine.Plain("new text")]);
        Assert.Equal([a.Id, "view", b.Id], _workbench.TabIds);
        Assert.Equal("View", Strip.Tabs[1].Title);
        Assert.True(Strip.Tabs[1].IsActive);

        Assert.True(_workbench.CloseTab("view"));
        Assert.Equal([a.Id, b.Id], _workbench.TabIds);
        Assert.Same(b, _workbench.ActiveEditor);
        Assert.False(_workbench.CloseTab("view"));
    }

    /**
    * <summary>
    * A click on a tab shows it and gives the editor area the focus, a click on its button
    * (or the cell after it) closes it, and so does a middle click anywhere on it.
    * </summary>
    */
    [Fact]
    public void MouseShowsAndClosesTabs()
    {
        Editor a = Open("a.txt");
        Editor b = Open("b.txt");
        Editor c = Open("c.txt");
        _workbench.Focus(WorkbenchRegion.SidePanel);

        Click(Strip.Tabs[1].Column + 2);
        Assert.Same(b, _workbench.ActiveEditor);
        Assert.Equal(WorkbenchRegion.Editor, _workbench.Current.Focus);

        Click(Strip.Tabs[0].Right - 1);
        Assert.True(a.Buffer.IsClosed);
        Assert.Same(b, _workbench.ActiveEditor);

        Mouse(MouseAction.Press, MouseButton.Middle, Strip.Tabs[1].Column, StripRow.Y);
        Assert.True(c.Buffer.IsClosed);
        Assert.Equal([b.Id], _workbench.TabIds);

        // Past the last tab, nothing happens
        Click(StripRow.Right - 1);
        Assert.Equal([b.Id], _workbench.TabIds);
    }

    /**
    * <summary>
    * Tabs that do not fit scroll: the strip shows the active tab whole, its scroll buttons
    * and the wheel move it by a tab and it stays where it is put until another tab is
    * shown, and it stops when the first or the last tab is shown.
    * </summary>
    */
    [Fact]
    public void TabsThatDoNotFitScroll()
    {
        _workbench.SetRegionVisible(WorkbenchRegion.IconBar, false);
        _workbench.SetRegionVisible(WorkbenchRegion.SidePanel, false);
        _workbench.SetWindowSize(40, 24);
        Editor[] editors = [.. Enumerable.Range(1, 6).Select(number => Open($"file{number}.txt"))];

        // Each tab takes 13 cells, and 38 are left between the scroll buttons: two fit
        Assert.True(Strip.Overflows);
        Assert.Equal((4, 0), (Strip.HiddenBefore, Strip.HiddenAfter));
        Assert.Equal([(editors[4].Id, 1), (editors[5].Id, 14)], Strip.Tabs.Select(tab => (tab.Id, tab.Column)));
        Assert.Equal(("‹", "›"), (Strip.BackGlyph, Strip.ForwardGlyph));

        Assert.True(_workbench.ScrollTabs(-1));
        Assert.Equal((3, 1), (Strip.HiddenBefore, Strip.HiddenAfter));
        Assert.DoesNotContain(Strip.Tabs, tab => tab.IsActive);
        _workbench.Focus(WorkbenchRegion.BottomPanel);
        Assert.Equal(3, Strip.HiddenBefore);

        Click(StripRow.X);
        Assert.Equal(2, Strip.HiddenBefore);
        Mouse(MouseAction.Press, MouseButton.WheelDown, StripRow.X + 5, StripRow.Y);
        Assert.Equal(3, Strip.HiddenBefore);
        Click(StripRow.Right - 1);
        Assert.Equal(4, Strip.HiddenBefore);
        Assert.False(_workbench.ScrollTabs(10));

        Assert.True(_workbench.NextTab(backward: false));
        Assert.Same(editors[0], _workbench.ActiveEditor);
        Assert.Equal((0, 4), (Strip.HiddenBefore, Strip.HiddenAfter));
        Assert.False(_workbench.ScrollTabs(-1));

        // Once they fit again, the strip stops scrolling
        _workbench.SetWindowSize(80, 24);
        Assert.False(Strip.Overflows);
        Assert.Equal(6, Strip.Tabs.Count);
        Assert.False(_workbench.ScrollTabs(1));
    }

    /**
    * <summary>
    * Ends the service, the workbench, and the buffers, and deletes the test's folder.
    * </summary>
    */
    public void Dispose()
    {
        _service.Dispose();
        _workbench.Dispose();
        _buffers.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    /**
    * <summary>
    * Writes a file with its name as its text in the test's folder, and opens it.
    * </summary>
    * <param name="name">The file's name.</param>
    * <returns>Its editor.</returns>
    */
    private Editor Open(string name)
    {
        string path = Path.Combine(_folder, name);
        File.WriteAllText(path, name);
        return Assert.IsType<Editor>(_service.Open(path));
    }

    /**
    * <summary>
    * Presses keys, one after another.
    * </summary>
    * <param name="keys">The keys, such as "ctrl+right".</param>
    */
    private void Press(params string[] keys)
    {
        foreach (string key in keys)
        {
            _keys.Press(KeyChord.Parse(key));
        }
    }

    /**
    * <summary>
    * Clicks a column of the tab strip with the left button, and lets it go.
    * </summary>
    * <param name="column">The column.</param>
    */
    private void Click(int column)
    {
        Mouse(MouseAction.Press, MouseButton.Left, column, StripRow.Y);
        Mouse(MouseAction.Release, MouseButton.Left, column, StripRow.Y);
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

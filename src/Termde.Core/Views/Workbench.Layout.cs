/**
* Workbench.Layout.cs
* Author: Eric Hooks, 2026
* Purpose: The workbench's regions: the window's size and its layout, the regions shown and
* the panels' sizes, which region has the focus, and the mouse (a click activates the icon
* bar entry or focuses the region under it, on the tab strip shows or closes a tab, on the
* find bar works it, and in an editor places the cursor; a middle click closes a tab;
* dragging a panel's border resizes the panel, and dragging in an editor selects; the wheel
* scrolls the view or the strip).
*/

using Termde.Core.Editors;
using Termde.Sdk.Input;
using Termde.Sdk.Views;

namespace Termde.Core.Views;

/**
* <summary>
* The layout, focus, and mouse part of the <see cref="Workbench"/>.
* </summary>
*/
public sealed partial class Workbench
{
    /** <summary>How many lines one step of the mouse wheel scrolls.</summary> */
    public const int WheelLines = 3;

    /** <summary>The regions that can have the focus, in the order the focus moves through them.</summary> */
    private static readonly WorkbenchRegion[] FocusOrder = [WorkbenchRegion.IconBar, WorkbenchRegion.SidePanel, WorkbenchRegion.Editor, WorkbenchRegion.BottomPanel];

    /** <summary>The panels, whose borders the mouse can drag.</summary> */
    private static readonly WorkbenchRegion[] Panels = [WorkbenchRegion.SidePanel, WorkbenchRegion.BottomPanel];

    /** <summary>The regions wanted on screen and the panels' sizes.</summary> */
    private LayoutPreferences _preferences = LayoutPreferences.Default;

    /** <summary>Where each region is, for the window's size and the preferences.</summary> */
    private WorkbenchLayout _layout = WorkbenchLayoutCalculator.Calculate(0, 0, LayoutPreferences.Default);

    /** <summary>The window's columns, as the frontend reported them.</summary> */
    private int _windowColumns;

    /** <summary>The window's rows, as the frontend reported them.</summary> */
    private int _windowRows;

    /** <summary>The region with the focus: the editor area, or a panel or the icon bar on screen.</summary> */
    private WorkbenchRegion _focus = WorkbenchRegion.Editor;

    /** <summary>The panel whose border the mouse is dragging; null when none is.</summary> */
    private WorkbenchRegion? _resizing;

    /** <inheritdoc/> */
    public void SetWindowSize(int columns, int rows)
    {
        columns = Math.Max(0, columns);
        rows = Math.Max(0, rows);
        if (columns == _windowColumns && rows == _windowRows)
        {
            return;
        }

        _windowColumns = columns;
        _windowRows = rows;
        Relayout();
        Publish();
    }

    /** <inheritdoc/> */
    public bool Focus(WorkbenchRegion region)
    {
        if (Array.IndexOf(FocusOrder, region) < 0 || (region == WorkbenchRegion.IconBar && _shownEntries.Length == 0))
        {
            return false;
        }

        if (region != WorkbenchRegion.Editor)
        {
            SetRegionVisible(region, true);
            if (!CanFocus(region))
            {
                return false;
            }
        }

        MoveFocus(region);
        return true;
    }

    /** <inheritdoc/> */
    public void FocusNextRegion(bool backward)
    {
        WorkbenchRegion[] shown = [.. FocusOrder.Where(CanFocus)];
        int index = Array.IndexOf(shown, _focus);
        MoveFocus(shown[(index + (backward ? shown.Length - 1 : 1)) % shown.Length]);
    }

    /** <inheritdoc/> */
    public bool IsRegionVisible(WorkbenchRegion region)
    {
        return region switch
        {
            WorkbenchRegion.MenuBar => _preferences.MenuBar,
            WorkbenchRegion.IconBar => _preferences.IconBar,
            WorkbenchRegion.SidePanel => _preferences.SidePanel,
            WorkbenchRegion.BottomPanel => _preferences.BottomPanel,
            WorkbenchRegion.CommandLine => _preferences.CommandLine,
            _ => true,
        };
    }

    /** <inheritdoc/> */
    public void SetRegionVisible(WorkbenchRegion region, bool visible)
    {
        Apply(region switch
        {
            WorkbenchRegion.MenuBar => _preferences with { MenuBar = visible },
            WorkbenchRegion.IconBar => _preferences with { IconBar = visible },
            WorkbenchRegion.SidePanel => _preferences with { SidePanel = visible },
            WorkbenchRegion.BottomPanel => _preferences with { BottomPanel = visible },
            WorkbenchRegion.CommandLine => _preferences with { CommandLine = visible },
            _ => throw new ArgumentException($"The {region} is always shown.", nameof(region)),
        });
    }

    /** <inheritdoc/> */
    public int GetPanelSize(WorkbenchRegion region)
    {
        return region switch
        {
            WorkbenchRegion.SidePanel => _preferences.SidePanelWidth,
            WorkbenchRegion.BottomPanel => _preferences.BottomPanelHeight,
            _ => throw new ArgumentException($"The {region} is not a panel.", nameof(region)),
        };
    }

    /**
    * <summary>
    * The view on top of a panel: the one it shows, or would show if it is hidden.
    * </summary>
    * <param name="region">The panel.</param>
    * <returns>The view's id; null when the panel has no view open.</returns>
    * <exception cref="ArgumentException">The region is not a panel.</exception>
    */
    public string? GetPanelViewId(WorkbenchRegion region)
    {
        if (region is not (WorkbenchRegion.SidePanel or WorkbenchRegion.BottomPanel))
        {
            throw new ArgumentException($"The {region} is not a panel.", nameof(region));
        }

        return _views[region] is [.., OpenView top] ? top.Id : null;
    }

    /** <inheritdoc/> */
    public void SetPanelSize(WorkbenchRegion region, int size)
    {
        Apply(region switch
        {
            WorkbenchRegion.SidePanel => _preferences with { SidePanelWidth = Math.Max(WorkbenchLayoutCalculator.MinSidePanelWidth, size) },
            WorkbenchRegion.BottomPanel => _preferences with { BottomPanelHeight = Math.Max(WorkbenchLayoutCalculator.MinBottomPanelHeight, size) },
            _ => throw new ArgumentException($"The {region} is not a panel.", nameof(region)),
        });
    }

    /** <inheritdoc/> */
    public void HandleMouse(MouseEvent mouse)
    {
        ArgumentNullException.ThrowIfNull(mouse);

        // An open dialog has the mouse
        if (IsDialogOpen)
        {
            HandleDialogMouse(mouse);
            return;
        }

        if (mouse.Action == MouseAction.Press && PressMenu(mouse))
        {
            return;
        }

        if (mouse.Action == MouseAction.Press && (PressCompletion(mouse) || PressNote(mouse)))
        {
            return;
        }

        switch (mouse.Action)
        {
            case MouseAction.Press when mouse.Button == MouseButton.Left:
                Press(mouse.Column, mouse.Row);
                break;
            case MouseAction.Press when mouse.Button == MouseButton.Middle:
                if (OnTabStrip(mouse.Column, mouse.Row) is { } strip && TabAt(strip, mouse.Column) is { } tab)
                {
                    CloseTab(tab.Id);
                }
                else if (_layout.Editor.Content is CellRectangle area && area.Contains(mouse.Column, mouse.Row) && OnFindBar(mouse.Column, mouse.Row) is null && ActiveEditor is { } clicked)
                {
                    EditorMiddleClicked?.Invoke(this, new EditorClick(clicked, mouse.Column - area.X, mouse.Row - area.Y));
                }

                break;
            case MouseAction.Press when mouse.Button == MouseButton.Right:
                if (_layout.RegionAt(mouse.Column, mouse.Row) is { } pressed && Array.IndexOf(Panels, pressed.Region) >= 0)
                {
                    PressTreeMenu(pressed.Region, mouse.Column, mouse.Row);
                }

                break;
            case MouseAction.Press when mouse.Button is MouseButton.WheelUp or MouseButton.WheelDown:
                if (OnTabStrip(mouse.Column, mouse.Row) is not null)
                {
                    ScrollTabs(mouse.Button == MouseButton.WheelUp ? -1 : 1);
                }
                else if (_layout.RegionAt(mouse.Column, mouse.Row) is { } under)
                {
                    Scroll(under.Region, ScrollUnit.Line, mouse.Button == MouseButton.WheelUp ? -WheelLines : WheelLines);
                }

                break;
            case MouseAction.Drag when _resizing is { } panel:
                DragBorder(panel, mouse.Column, mouse.Row);
                break;
            case MouseAction.Drag when _selecting is { } editor:
                CellRectangle content = _layout.Editor.Content;
                DragInEditor(editor, mouse.Column - content.X, mouse.Row - content.Y);
                break;
            case MouseAction.Release:
                _resizing = null;
                Editor? selected = _selecting;
                _selecting = null;

                // A drag or a double click that left text selected hands it to the primary selection
                if (selected is not null && Editors.Contains(selected) && selected.HasSelection)
                {
                    MouseSelectionEnded?.Invoke(this, selected);
                }

                break;
        }
    }

    /**
    * <summary>
    * Handles a click: on a panel's border it starts resizing the panel, on an icon bar entry
    * it activates the entry, and elsewhere it gives the region under it the focus, when that
    * region can have it; on the tab strip, it also shows or closes the tab under it; on a
    * tree's item, it selects the item and expands, collapses, or opens it; in an editor's text
    * or gutter, it places the cursor and starts a selection that dragging extends.
    * </summary>
    * <param name="column">The column clicked.</param>
    * <param name="row">The row clicked.</param>
    */
    private void Press(int column, int row)
    {
        _resizing = null;
        _selecting = null;
        foreach (WorkbenchRegion panel in Panels)
        {
            if (_layout.Get(panel).Border.Contains(column, row))
            {
                _resizing = panel;
                return;
            }
        }

        // An entry takes its icon's row and the space below it; the rest of the icon bar does nothing
        CellRectangle icons = _layout.IconBar.Content;
        if (icons.Contains(column, row) || _layout.IconBar.Border.Contains(column, row))
        {
            int index = (row - icons.Y) / IconBarView.RowsPerItem;
            if (icons.Contains(column, row) && index < _shownEntries.Length)
            {
                ActivateIconBarEntry(_shownEntries[index].Entry.Id);
            }

            return;
        }

        // The strip as drawn, before the focus moves
        TabStripView? strip = OnTabStrip(column, row);
        if (_layout.RegionAt(column, row) is { } under && Array.IndexOf(FocusOrder, under.Region) >= 0)
        {
            Focus(under.Region);
        }

        if (strip is not null)
        {
            PressTabStrip(strip, column);
            return;
        }

        // A tree in a panel, which the click focused
        if (_layout.RegionAt(column, row) is { } clicked && Array.IndexOf(Panels, clicked.Region) >= 0 && PressTree(clicked.Region, column, row))
        {
            return;
        }

        // The find bar as drawn, over the editor's last rows
        if (OnFindBar(column, row) is { } bar)
        {
            PressFind(bar, column, row);
            return;
        }

        CellRectangle content = _layout.Editor.Content;
        if (content.Contains(column, row) && ActiveEditor is { } editor)
        {
            _find.HasFocus = false;
            PressEditor(editor, column - content.X, row - content.Y);
        }
    }

    /**
    * <summary>
    * The tab strip as last drawn, when a cell is on it.
    * </summary>
    * <param name="column">The cell's column.</param>
    * <param name="row">The cell's row.</param>
    * <returns>The strip; null when the cell is not on it, or no view is open in the editor area.</returns>
    */
    private TabStripView? OnTabStrip(int column, int row)
    {
        return _current.Editor.Tabs is { } strip && _layout.Editor.Title.Contains(column, row) ? strip : null;
    }

    /**
    * <summary>
    * Resizes a panel so its border follows the pointer, as far as the editor area leaves
    * room, so the size wanted is the size shown.
    * </summary>
    * <param name="panel">The side panel or the bottom panel.</param>
    * <param name="column">The pointer's column.</param>
    * <param name="row">The pointer's row.</param>
    */
    private void DragBorder(WorkbenchRegion panel, int column, int row)
    {
        RegionLayout layout = _layout.Get(panel);
        if (!layout.IsShown)
        {
            _resizing = null;
            return;
        }

        CellRectangle editor = _layout.Editor.Bounds;
        int size = panel == WorkbenchRegion.SidePanel
            ? Math.Min(column - layout.Bounds.X + 1, layout.Bounds.Width + editor.Width - WorkbenchLayoutCalculator.MinEditorColumns)
            : Math.Min(layout.Bounds.Bottom - row, layout.Bounds.Height + editor.Height - WorkbenchLayoutCalculator.MinEditorRows);
        SetPanelSize(panel, size);
    }

    /**
    * <summary>
    * Puts new preferences in effect: lays the window out again and publishes a snapshot.
    * </summary>
    * <param name="preferences">The preferences.</param>
    */
    private void Apply(LayoutPreferences preferences)
    {
        if (preferences == _preferences)
        {
            return;
        }

        _preferences = preferences;
        Relayout();
        Publish();
    }

    /**
    * <summary>
    * Lays the window out for its size and the preferences, with the menu bar while a menu of
    * it is open, keeps every text view's top line in range for its region's new height, sizes the
    * editors to the editor area, gives the editor area the focus when the region that had it
    * is no longer on screen, and closes the open menu when the window has no room for the
    * menu bar. The caller publishes.
    * </summary>
    */
    private void Relayout()
    {
        // The menu bar shows while a menu of it is open, even when the user hid it
        bool fromBar = IsMenuOpen && _contextCell is null;
        _layout = WorkbenchLayoutCalculator.Calculate(_windowColumns, _windowRows, fromBar ? _preferences with { MenuBar = true } : _preferences);
        if (fromBar && !_layout.MenuBar.IsShown)
        {
            ForgetMenu();
        }

        CellRectangle content = _layout.Editor.Content;
        _quiet = true;
        try
        {
            foreach ((WorkbenchRegion region, List<OpenView> views) in _views)
            {
                int rows = VisibleRows(region);
                foreach (OpenView view in views)
                {
                    switch (view)
                    {
                        case TextOpenView text:
                            text.TopLine = ClampTop(text, text.TopLine, rows);
                            break;
                        case TreeOpenView tree:
                            tree.TopLine = ClampTop(tree.TopLine, tree.Rows.Count, rows);
                            break;
                        case EditorOpenView editor:
                            editor.Editor.SetSize(content.Width, EditorRows(content));
                            break;
                    }
                }
            }
        }
        finally
        {
            _quiet = false;
        }

        if (!CanFocus(_focus))
        {
            _focus = WorkbenchRegion.Editor;
        }
    }

    /**
    * <summary>
    * Whether a region can have the focus now: the editor area always, a panel while it is on
    * screen, and the icon bar while it is on screen with entries.
    * </summary>
    * <param name="region">The region.</param>
    * <returns>True when it can.</returns>
    */
    private bool CanFocus(WorkbenchRegion region)
    {
        return region switch
        {
            WorkbenchRegion.Editor => true,
            WorkbenchRegion.SidePanel or WorkbenchRegion.BottomPanel => _layout.Get(region).IsShown,
            WorkbenchRegion.IconBar => _layout.IconBar.IsShown && _shownEntries.Length > 0,
            _ => false,
        };
    }

    /**
    * <summary>
    * Gives a region the focus and publishes a snapshot, unless it has it already. The icon
    * bar's selection starts on the active entry.
    * </summary>
    * <param name="region">A region that can have the focus.</param>
    */
    private void MoveFocus(WorkbenchRegion region)
    {
        if (region == _focus)
        {
            return;
        }

        if (region == WorkbenchRegion.IconBar)
        {
            SelectActiveEntry();
        }

        _focus = region;
        Publish();
    }

    /**
    * <summary>
    * How many lines of its view a region shows.
    * </summary>
    * <param name="region">The region.</param>
    * <returns>The rows of its content.</returns>
    */
    private int VisibleRows(WorkbenchRegion region)
    {
        return _layout.Get(region).Content.Height;
    }
}

/**
* WorkbenchSession.cs
* Author: Eric Hooks, 2026
* Purpose: The workbench's part of the session: which bars and panels are shown, the panels'
* sizes, the side panel's view, and the region with the focus. Restored last, as it gives the
* focus back after the editors took it.
*/

using Termde.Core.Sessions;
using Termde.Sdk.Views;

namespace Termde.Core.Views;

/**
* <summary>
* Keeps the workbench's layout in the session.
* </summary>
* <param name="workbench">The workbench.</param>
*/
public sealed class WorkbenchSession(Workbench workbench) : ISessionPart
{
    /** <summary>The part's table in the session file.</summary> */
    public const string PartName = "workbench";

    /** <summary>The key of the side panel's width.</summary> */
    private const string SidePanelWidthKey = "side-panel-width";

    /** <summary>The key of the bottom panel's height.</summary> */
    private const string BottomPanelHeightKey = "bottom-panel-height";

    /** <summary>The key of the side panel's view: an icon bar entry's id.</summary> */
    private const string SidePanelViewKey = "side-panel-view";

    /** <summary>The key of the region with the focus.</summary> */
    private const string FocusKey = "focus";

    /** <summary>The bars and panels whose visibility is kept, by their keys.</summary> */
    private static readonly (string Key, WorkbenchRegion Region)[] Shown =
    [
        ("menu-bar", WorkbenchRegion.MenuBar),
        ("icon-bar", WorkbenchRegion.IconBar),
        ("side-panel", WorkbenchRegion.SidePanel),
        ("bottom-panel", WorkbenchRegion.BottomPanel),
    ];

    /** <summary>The regions whose focus is kept, by the names written.</summary> */
    private static readonly (string Name, WorkbenchRegion Region)[] Focusable =
    [
        ("editor", WorkbenchRegion.Editor),
        ("side-panel", WorkbenchRegion.SidePanel),
        ("bottom-panel", WorkbenchRegion.BottomPanel),
        ("icon-bar", WorkbenchRegion.IconBar),
    ];

    /** <inheritdoc/> */
    public string Name => PartName;

    /** <inheritdoc/> */
    public void Save(SessionTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        foreach ((string key, WorkbenchRegion region) in Shown)
        {
            table.Set(key, workbench.IsRegionVisible(region));
        }

        table.Set(SidePanelWidthKey, workbench.GetPanelSize(WorkbenchRegion.SidePanel));
        table.Set(BottomPanelHeightKey, workbench.GetPanelSize(WorkbenchRegion.BottomPanel));
        if (workbench.GetPanelViewId(WorkbenchRegion.SidePanel) is { } view)
        {
            table.Set(SidePanelViewKey, view);
        }

        // The menu bar has the focus only while a menu is open, which a new start does not reopen
        WorkbenchRegion focus = workbench.Current.Focus;
        if (Array.FindIndex(Focusable, focusable => focusable.Region == focus) is >= 0 and int index)
        {
            table.Set(FocusKey, Focusable[index].Name);
        }
    }

    /**
    * <summary>
    * Puts the layout back: the panels' sizes, the side panel's view when it is an icon bar
    * entry still there, which bars and panels show, then the focus, in a region that can
    * still take it: one on screen, so the workbench needs the window's size by then.
    * </summary>
    * <param name="table">The part's table.</param>
    */
    public void Restore(SessionTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        if (table.IsEmpty)
        {
            return;
        }

        workbench.SetPanelSize(WorkbenchRegion.SidePanel, table.GetInt(SidePanelWidthKey, workbench.GetPanelSize(WorkbenchRegion.SidePanel)));
        workbench.SetPanelSize(WorkbenchRegion.BottomPanel, table.GetInt(BottomPanelHeightKey, workbench.GetPanelSize(WorkbenchRegion.BottomPanel)));

        // Opening the view shows the side panel, so it comes before the panel's visibility
        if (table.GetString(SidePanelViewKey) is { } view)
        {
            workbench.OpenIconBarEntry(view);
        }

        foreach ((string key, WorkbenchRegion region) in Shown)
        {
            workbench.SetRegionVisible(region, table.GetBool(key, workbench.IsRegionVisible(region)));
        }

        string? focus = table.GetString(FocusKey);
        if (Array.FindIndex(Focusable, focusable => focusable.Name == focus) is >= 0 and int index)
        {
            workbench.Focus(Focusable[index].Region);
        }
    }
}

/**
* WorkbenchLayoutCalculator.cs
* Author: Eric Hooks, 2026
* Purpose: Lays a window out into the workbench's regions: the menu bar on top, then the
* icon bar, side panel, and editor area side by side with the bottom panel under the editor
* area, then the status bar and the command line. Panels keep the size the user chose while
* the window has room, and give way to the editor area when it does not.
*/

using Termde.Sdk.Views;

namespace Termde.Core.Views;

/**
* <summary>
* The regions the user wants shown and the sizes they chose for the panels.
* </summary>
*/
public sealed record LayoutPreferences
{
    /** <summary>As termde starts: everything but the bottom panel and the command line shown.</summary> */
    public static LayoutPreferences Default { get; } = new();

    /** <summary>Whether the menu bar is shown.</summary> */
    public bool MenuBar { get; init; } = true;

    /** <summary>Whether the icon bar is shown.</summary> */
    public bool IconBar { get; init; } = true;

    /** <summary>Whether the side panel is shown.</summary> */
    public bool SidePanel { get; init; } = true;

    /** <summary>The side panel's width, with its border.</summary> */
    public int SidePanelWidth { get; init; } = WorkbenchLayoutCalculator.DefaultSidePanelWidth;

    /** <summary>Whether the bottom panel is shown.</summary> */
    public bool BottomPanel { get; init; }

    /** <summary>The bottom panel's height, with its border.</summary> */
    public int BottomPanelHeight { get; init; } = WorkbenchLayoutCalculator.DefaultBottomPanelHeight;

    /** <summary>Whether the command line is shown (in Vim mode).</summary> */
    public bool CommandLine { get; init; }
}

/**
* <summary>
* Lays out the workbench's regions in a window of cells.
* </summary>
*/
public static class WorkbenchLayoutCalculator
{
    /**
    * <summary>
    * The icon bar's width: the two-cell icon slot with two columns of space before it and one
    * after, so the icon is centered, and its border.
    * </summary>
    */
    public const int IconBarWidth = 6;

    /** <summary>The side panel's width when termde starts.</summary> */
    public const int DefaultSidePanelWidth = 30;

    /** <summary>The narrowest the side panel gets; a window without room for it hides it.</summary> */
    public const int MinSidePanelWidth = 12;

    /** <summary>The bottom panel's height when it is first shown.</summary> */
    public const int DefaultBottomPanelHeight = 10;

    /** <summary>The shortest the bottom panel gets: its border and three lines.</summary> */
    public const int MinBottomPanelHeight = 4;

    /** <summary>The columns the editor area keeps before the icon bar and side panel give way.</summary> */
    public const int MinEditorColumns = 20;

    /** <summary>The rows the editor area keeps before the bottom panel gives way.</summary> */
    public const int MinEditorRows = 4;

    /**
    * <summary>
    * Lays out a window. The status bar takes the last row, or the row above the command line;
    * the menu bar is shown while a row is left for the editor area. Across the middle, the
    * icon bar and the side panel are shown while the editor area keeps
    * <see cref="MinEditorColumns"/>, the side panel no wider than leaves it that and no
    * narrower than <see cref="MinSidePanelWidth"/>; below the editor area, the bottom panel
    * likewise leaves it <see cref="MinEditorRows"/>.
    * </summary>
    * <param name="columns">The window's width.</param>
    * <param name="rows">The window's height.</param>
    * <param name="preferences">The regions wanted and the panels' sizes.</param>
    * <returns>The layout.</returns>
    */
    public static WorkbenchLayout Calculate(int columns, int rows, LayoutPreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        columns = Math.Max(0, columns);
        rows = Math.Max(0, rows);

        // Rows: the menu bar, the middle, the status bar, and the command line
        int statusHeight = Math.Min(1, rows);
        int commandHeight = preferences.CommandLine && rows >= 2 ? 1 : 0;
        int middleBottom = rows - statusHeight - commandHeight;
        int menuHeight = preferences.MenuBar && middleBottom >= 2 ? 1 : 0;
        CellRectangle middle = new(0, menuHeight, columns, middleBottom - menuHeight);

        // Columns of the middle: the icon bar, the side panel, and the editor area
        int iconWidth = preferences.IconBar && middle.Width >= IconBarWidth + MinEditorColumns ? IconBarWidth : 0;
        int sideRoom = middle.Width - iconWidth - MinEditorColumns;
        int sideWidth = preferences.SidePanel && sideRoom >= MinSidePanelWidth ? Math.Clamp(preferences.SidePanelWidth, MinSidePanelWidth, sideRoom) : 0;
        int editorX = iconWidth + sideWidth;
        int editorWidth = middle.Width - editorX;

        // Rows under the editor area's columns: the editor area and the bottom panel
        int bottomRoom = middle.Height - MinEditorRows;
        int bottomHeight = preferences.BottomPanel && bottomRoom >= MinBottomPanelHeight ? Math.Clamp(preferences.BottomPanelHeight, MinBottomPanelHeight, bottomRoom) : 0;

        CellRectangle editor = new(editorX, middle.Y, editorWidth, middle.Height - bottomHeight);
        CellRectangle bottom = new(editorX, editor.Bottom, editorWidth, bottomHeight);
        return new WorkbenchLayout(
            columns,
            rows,
            Bar(WorkbenchRegion.MenuBar, new CellRectangle(0, 0, columns, menuHeight)),
            WithRightBorder(WorkbenchRegion.IconBar, new CellRectangle(0, middle.Y, iconWidth, middle.Height), titled: false),
            WithRightBorder(WorkbenchRegion.SidePanel, new CellRectangle(iconWidth, middle.Y, sideWidth, middle.Height), titled: true),
            EditorArea(editor),
            WithTopBorder(WorkbenchRegion.BottomPanel, bottom),
            Bar(WorkbenchRegion.StatusBar, new CellRectangle(0, middleBottom, columns, statusHeight)),
            Bar(WorkbenchRegion.CommandLine, new CellRectangle(0, middleBottom + statusHeight, columns, commandHeight)));
    }

    /**
    * <summary>
    * Lays out a bar: one row, all of it content.
    * </summary>
    * <param name="region">The region.</param>
    * <param name="bounds">Its cells.</param>
    * <returns>Its layout.</returns>
    */
    private static RegionLayout Bar(WorkbenchRegion region, CellRectangle bounds)
    {
        return bounds.IsEmpty
            ? RegionLayout.Hidden(region)
            : new RegionLayout(region, bounds, CellRectangle.Empty, bounds, CellRectangle.Empty, BorderEdge.None);
    }

    /**
    * <summary>
    * Lays out a region with a border in its last column and, when titled, a title row.
    * </summary>
    * <param name="region">The region.</param>
    * <param name="bounds">Its cells.</param>
    * <param name="titled">Whether its first row is its title.</param>
    * <returns>Its layout.</returns>
    */
    private static RegionLayout WithRightBorder(WorkbenchRegion region, CellRectangle bounds, bool titled)
    {
        if (bounds.IsEmpty)
        {
            return RegionLayout.Hidden(region);
        }

        int inner = bounds.Width - 1;
        int titleHeight = titled ? 1 : 0;
        return new RegionLayout(
            region,
            bounds,
            titled ? new CellRectangle(bounds.X, bounds.Y, inner, 1) : CellRectangle.Empty,
            new CellRectangle(bounds.X, bounds.Y + titleHeight, inner, bounds.Height - titleHeight),
            new CellRectangle(bounds.Right - 1, bounds.Y, 1, bounds.Height),
            BorderEdge.Right);
    }

    /**
    * <summary>
    * Lays out a region with a border along its top row, the title in that border after its
    * first cell.
    * </summary>
    * <param name="region">The region.</param>
    * <param name="bounds">Its cells.</param>
    * <returns>Its layout.</returns>
    */
    private static RegionLayout WithTopBorder(WorkbenchRegion region, CellRectangle bounds)
    {
        if (bounds.IsEmpty)
        {
            return RegionLayout.Hidden(region);
        }

        return new RegionLayout(
            region,
            bounds,
            new CellRectangle(bounds.X + 1, bounds.Y, Math.Max(0, bounds.Width - 2), 1),
            new CellRectangle(bounds.X, bounds.Y + 1, bounds.Width, bounds.Height - 1),
            new CellRectangle(bounds.X, bounds.Y, bounds.Width, 1),
            BorderEdge.Top);
    }

    /**
    * <summary>
    * Lays out the editor area: the title row of the view on top, then the view's text.
    * </summary>
    * <param name="bounds">Its cells.</param>
    * <returns>Its layout.</returns>
    */
    private static RegionLayout EditorArea(CellRectangle bounds)
    {
        if (bounds.IsEmpty)
        {
            return RegionLayout.Hidden(WorkbenchRegion.Editor);
        }

        return new RegionLayout(
            WorkbenchRegion.Editor,
            bounds,
            new CellRectangle(bounds.X, bounds.Y, bounds.Width, 1),
            new CellRectangle(bounds.X, bounds.Y + 1, bounds.Width, bounds.Height - 1),
            CellRectangle.Empty,
            BorderEdge.None);
    }
}

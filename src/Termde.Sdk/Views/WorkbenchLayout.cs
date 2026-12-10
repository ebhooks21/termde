/**
* WorkbenchLayout.cs
* Author: Eric Hooks, 2026
* Purpose: Where each region of the workbench is on screen, in cells: its bounds and, within
* them, its title, its content, and the border it owns. The core lays the window out, so
* every frontend draws the same regions and the core knows each view's size.
*/

namespace Termde.Sdk.Views;

/**
* <summary>
* A rectangle of cells, counted from the top left of the window.
* </summary>
* <param name="X">The left column.</param>
* <param name="Y">The top row.</param>
* <param name="Width">The columns.</param>
* <param name="Height">The rows.</param>
*/
public readonly record struct CellRectangle(int X, int Y, int Width, int Height)
{
    /** <summary>A rectangle with no cells.</summary> */
    public static CellRectangle Empty => default;

    /** <summary>The column just right of it.</summary> */
    public int Right => X + Width;

    /** <summary>The row just below it.</summary> */
    public int Bottom => Y + Height;

    /** <summary>Whether it has no cells.</summary> */
    public bool IsEmpty => Width <= 0 || Height <= 0;

    /**
    * <summary>
    * Whether a cell is inside it.
    * </summary>
    * <param name="column">The cell's column.</param>
    * <param name="row">The cell's row.</param>
    * <returns>True when it is.</returns>
    */
    public bool Contains(int column, int row)
    {
        return !IsEmpty && column >= X && column < Right && row >= Y && row < Bottom;
    }
}

/**
* <summary>
* Which edge of a region its border runs along.
* </summary>
*/
public enum BorderEdge
{
    /** <summary>The region has no border.</summary> */
    None,

    /** <summary>A vertical line along its right edge.</summary> */
    Right,

    /** <summary>A horizontal line along its top edge, with the title in it.</summary> */
    Top,
}

/**
* <summary>
* Where one region is on screen. Every rectangle is empty when the region is not shown.
* </summary>
* <param name="Region">The region.</param>
* <param name="Bounds">All of its cells.</param>
* <param name="Title">Where its title goes: a row of its own, or a part of its top border.</param>
* <param name="Content">Where its view, or its hints when no view is open, go.</param>
* <param name="Border">The line between it and its neighbor, which it owns and draws.</param>
* <param name="Edge">Which edge the border runs along.</param>
*/
public sealed record RegionLayout(WorkbenchRegion Region, CellRectangle Bounds, CellRectangle Title, CellRectangle Content, CellRectangle Border, BorderEdge Edge)
{
    /** <summary>Whether the region is on screen.</summary> */
    public bool IsShown => !Bounds.IsEmpty;

    /**
    * <summary>
    * A region that is not shown.
    * </summary>
    * <param name="region">The region.</param>
    * <returns>Its layout, with every rectangle empty.</returns>
    */
    public static RegionLayout Hidden(WorkbenchRegion region)
    {
        return new RegionLayout(region, CellRectangle.Empty, CellRectangle.Empty, CellRectangle.Empty, CellRectangle.Empty, BorderEdge.None);
    }
}

/**
* <summary>
* Where every region is in a window: the menu bar at the top, the icon bar, side panel, and
* editor area across the middle with the bottom panel under the editor area, then the status
* bar and, below it, the command line.
* </summary>
* <param name="Columns">The window's columns.</param>
* <param name="Rows">The window's rows.</param>
* <param name="MenuBar">The menu bar.</param>
* <param name="IconBar">The icon bar.</param>
* <param name="SidePanel">The side panel.</param>
* <param name="Editor">The editor area.</param>
* <param name="BottomPanel">The bottom panel.</param>
* <param name="StatusBar">The status bar.</param>
* <param name="CommandLine">The command line.</param>
*/
public sealed record WorkbenchLayout(
    int Columns,
    int Rows,
    RegionLayout MenuBar,
    RegionLayout IconBar,
    RegionLayout SidePanel,
    RegionLayout Editor,
    RegionLayout BottomPanel,
    RegionLayout StatusBar,
    RegionLayout CommandLine)
{
    /** <summary>Every region, top to bottom and left to right.</summary> */
    public IEnumerable<RegionLayout> Regions => [MenuBar, IconBar, SidePanel, Editor, BottomPanel, StatusBar, CommandLine];

    /**
    * <summary>
    * The layout of a region.
    * </summary>
    * <param name="region">The region.</param>
    * <returns>Its layout.</returns>
    */
    public RegionLayout Get(WorkbenchRegion region)
    {
        return region switch
        {
            WorkbenchRegion.MenuBar => MenuBar,
            WorkbenchRegion.IconBar => IconBar,
            WorkbenchRegion.SidePanel => SidePanel,
            WorkbenchRegion.BottomPanel => BottomPanel,
            WorkbenchRegion.StatusBar => StatusBar,
            WorkbenchRegion.CommandLine => CommandLine,
            _ => Editor,
        };
    }

    /**
    * <summary>
    * The region a cell is in.
    * </summary>
    * <param name="column">The cell's column.</param>
    * <param name="row">The cell's row.</param>
    * <returns>The region, or null when the cell is outside the window.</returns>
    */
    public RegionLayout? RegionAt(int column, int row)
    {
        return Regions.FirstOrDefault(region => region.Bounds.Contains(column, row));
    }
}

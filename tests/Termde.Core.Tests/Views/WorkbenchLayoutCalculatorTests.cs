/**
* WorkbenchLayoutCalculatorTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for laying the window out: where every region goes with its title, content,
* and border, panels keeping their size while the window has room and giving way to the
* editor area when it does not, and small windows keeping the status bar.
*/

using Termde.Core.Views;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.Views;

/**
* <summary>
* Tests for <see cref="WorkbenchLayoutCalculator"/> and <see cref="WorkbenchLayout"/>.
* </summary>
*/
public sealed class WorkbenchLayoutCalculatorTests
{
    /**
    * <summary>
    * As termde starts: the menu bar on top, the icon bar, the side panel, and the editor area
    * across the middle, and the status bar at the bottom; no bottom panel or command line.
    * </summary>
    */
    [Fact]
    public void TheDefaultLayoutHasTheMenuIconBarSidePanelEditorAndStatusBar()
    {
        WorkbenchLayout layout = WorkbenchLayoutCalculator.Calculate(80, 24, LayoutPreferences.Default);

        Assert.Equal((80, 24), (layout.Columns, layout.Rows));
        AssertRegion(layout.MenuBar, bounds: new(0, 0, 80, 1), content: new(0, 0, 80, 1));
        AssertRegion(layout.IconBar, bounds: new(0, 1, 6, 22), content: new(0, 1, 5, 22), border: new(5, 1, 1, 22), edge: BorderEdge.Right);
        AssertRegion(layout.SidePanel, bounds: new(6, 1, 30, 22), title: new(6, 1, 29, 1), content: new(6, 2, 29, 21), border: new(35, 1, 1, 22), edge: BorderEdge.Right);
        AssertRegion(layout.Editor, bounds: new(36, 1, 44, 22), title: new(36, 1, 44, 1), content: new(36, 2, 44, 21));
        Assert.False(layout.BottomPanel.IsShown);
        AssertRegion(layout.StatusBar, bounds: new(0, 23, 80, 1), content: new(0, 23, 80, 1));
        Assert.Equal(RegionLayout.Hidden(WorkbenchRegion.CommandLine), layout.CommandLine);
    }

    /**
    * <summary>
    * The bottom panel goes under the editor area, its title in its top border, and the
    * command line below the status bar.
    * </summary>
    */
    [Fact]
    public void TheBottomPanelGoesUnderTheEditorAreaAndTheCommandLineAtTheBottom()
    {
        LayoutPreferences preferences = LayoutPreferences.Default with { BottomPanel = true, CommandLine = true };

        WorkbenchLayout layout = WorkbenchLayoutCalculator.Calculate(80, 24, preferences);

        AssertRegion(layout.Editor, bounds: new(36, 1, 44, 11), title: new(36, 1, 44, 1), content: new(36, 2, 44, 10));
        AssertRegion(layout.BottomPanel, bounds: new(36, 12, 44, 10), title: new(37, 12, 42, 1), content: new(36, 13, 44, 9), border: new(36, 12, 44, 1), edge: BorderEdge.Top);
        Assert.Equal(new CellRectangle(0, 1, 30 + 6, 21), Union(layout.IconBar.Bounds, layout.SidePanel.Bounds));
        AssertRegion(layout.StatusBar, bounds: new(0, 22, 80, 1), content: new(0, 22, 80, 1));
        AssertRegion(layout.CommandLine, bounds: new(0, 23, 80, 1), content: new(0, 23, 80, 1));
    }

    /**
    * <summary>
    * The side panel keeps its width while the editor area keeps its least, narrows to its
    * own least, and then goes; the icon bar goes after it.
    * </summary>
    * <param name="columns">The window's columns.</param>
    * <param name="wanted">The side panel's width wanted.</param>
    * <param name="iconBar">The icon bar's width expected.</param>
    * <param name="sidePanel">The side panel's width expected.</param>
    */
    [Theory]
    [InlineData(80, 30, 6, 30)]
    [InlineData(80, 100, 6, 54)]
    [InlineData(80, 3, 6, 12)]
    [InlineData(40, 30, 6, 14)]
    [InlineData(38, 30, 6, 12)]
    [InlineData(37, 30, 6, 0)]
    [InlineData(26, 30, 6, 0)]
    [InlineData(25, 30, 0, 0)]
    [InlineData(0, 30, 0, 0)]
    public void PanelsGiveWayToTheEditorArea(int columns, int wanted, int iconBar, int sidePanel)
    {
        WorkbenchLayout layout = WorkbenchLayoutCalculator.Calculate(columns, 10, LayoutPreferences.Default with { SidePanelWidth = wanted });

        Assert.Equal(iconBar, layout.IconBar.Bounds.Width);
        Assert.Equal(sidePanel, layout.SidePanel.Bounds.Width);
        Assert.Equal(columns - iconBar - sidePanel, layout.Editor.Bounds.Width);
        Assert.Equal(iconBar + sidePanel, layout.Editor.Bounds.X);
    }

    /**
    * <summary>
    * The bottom panel keeps its height while the editor area keeps its least rows, shortens
    * to its own least, and then goes.
    * </summary>
    * <param name="rows">The window's rows.</param>
    * <param name="wanted">The bottom panel's height wanted.</param>
    * <param name="bottomPanel">Its height expected.</param>
    */
    [Theory]
    [InlineData(40, 10, 10)]
    [InlineData(40, 100, 34)]
    [InlineData(40, 1, 4)]
    [InlineData(10, 10, 4)]
    [InlineData(9, 10, 0)]
    public void TheBottomPanelGivesWayToTheEditorArea(int rows, int wanted, int bottomPanel)
    {
        WorkbenchLayout layout = WorkbenchLayoutCalculator.Calculate(80, rows, LayoutPreferences.Default with { BottomPanel = true, BottomPanelHeight = wanted });

        Assert.Equal(bottomPanel, layout.BottomPanel.Bounds.Height);
        Assert.Equal(rows - 2 - bottomPanel, layout.Editor.Bounds.Height);
    }

    /**
    * <summary>
    * Short windows keep the status bar first, then the command line, the editor area, and
    * the menu bar.
    * </summary>
    * <param name="rows">The window's rows.</param>
    * <param name="menuBar">The menu bar's rows expected.</param>
    * <param name="editor">The editor area's rows expected.</param>
    * <param name="statusBar">The status bar's rows expected.</param>
    */
    [Theory]
    [InlineData(4, 1, 1, 1)]
    [InlineData(3, 0, 1, 1)]
    [InlineData(2, 0, 0, 1)]
    [InlineData(1, 0, 0, 1)]
    [InlineData(0, 0, 0, 0)]
    public void ShortWindowsKeepTheStatusBar(int rows, int menuBar, int editor, int statusBar)
    {
        WorkbenchLayout layout = WorkbenchLayoutCalculator.Calculate(80, rows, LayoutPreferences.Default with { CommandLine = true });

        Assert.Equal(menuBar, layout.MenuBar.Bounds.Height);
        Assert.Equal(editor, layout.Editor.Bounds.Height);
        Assert.Equal(statusBar, layout.StatusBar.Bounds.Height);
        Assert.Equal(rows >= 2 ? 1 : 0, layout.CommandLine.Bounds.Height);
        Assert.Equal(0, layout.Editor.Content.Height);
    }

    /**
    * <summary>
    * Hidden regions leave their room to the others.
    * </summary>
    */
    [Fact]
    public void HiddenRegionsLeaveTheirRoom()
    {
        WorkbenchLayout layout = WorkbenchLayoutCalculator.Calculate(80, 24, new LayoutPreferences { MenuBar = false, IconBar = false, SidePanel = false });

        AssertRegion(layout.Editor, bounds: new(0, 0, 80, 23), title: new(0, 0, 80, 1), content: new(0, 1, 80, 22));
        Assert.All([layout.MenuBar, layout.IconBar, layout.SidePanel, layout.BottomPanel, layout.CommandLine], region => Assert.False(region.IsShown));
    }

    /**
    * <summary>
    * A cell belongs to the region whose bounds hold it, and each region's layout can be
    * looked up.
    * </summary>
    */
    [Fact]
    public void CellsBelongToRegions()
    {
        WorkbenchLayout layout = WorkbenchLayoutCalculator.Calculate(80, 24, LayoutPreferences.Default with { BottomPanel = true });

        Assert.Equal(WorkbenchRegion.MenuBar, layout.RegionAt(10, 0)?.Region);
        Assert.Equal(WorkbenchRegion.IconBar, layout.RegionAt(5, 5)?.Region);
        Assert.Equal(WorkbenchRegion.SidePanel, layout.RegionAt(35, 5)?.Region);
        Assert.Equal(WorkbenchRegion.Editor, layout.RegionAt(36, 5)?.Region);
        Assert.Equal(WorkbenchRegion.BottomPanel, layout.RegionAt(79, 22)?.Region);
        Assert.Equal(WorkbenchRegion.StatusBar, layout.RegionAt(0, 23)?.Region);
        Assert.Null(layout.RegionAt(80, 0));
        Assert.Null(layout.RegionAt(-1, 5));
        Assert.All(Enum.GetValues<WorkbenchRegion>(), region => Assert.Equal(region, layout.Get(region).Region));
        Assert.True(new CellRectangle(2, 3, 4, 5).Contains(5, 7));
        Assert.False(new CellRectangle(2, 3, 4, 5).Contains(6, 7));
        Assert.Equal((6, 8), (new CellRectangle(2, 3, 4, 5).Right, new CellRectangle(2, 3, 4, 5).Bottom));
        Assert.True(CellRectangle.Empty.IsEmpty);
    }

    /**
    * <summary>
    * Checks a region's layout.
    * </summary>
    * <param name="region">The region's layout.</param>
    * <param name="bounds">Its bounds expected.</param>
    * <param name="title">Its title expected; empty when not given.</param>
    * <param name="content">Its content expected.</param>
    * <param name="border">Its border expected; empty when not given.</param>
    * <param name="edge">Its border's edge expected.</param>
    */
    private static void AssertRegion(RegionLayout region, CellRectangle bounds, CellRectangle content, CellRectangle title = default, CellRectangle border = default, BorderEdge edge = BorderEdge.None)
    {
        Assert.Equal(new RegionLayout(region.Region, bounds, title, content, border, edge), region);
        Assert.True(region.IsShown);
    }

    /**
    * <summary>
    * The smallest rectangle holding two that touch.
    * </summary>
    * <param name="first">One rectangle.</param>
    * <param name="second">The other.</param>
    * <returns>The rectangle holding both.</returns>
    */
    private static CellRectangle Union(CellRectangle first, CellRectangle second)
    {
        int x = Math.Min(first.X, second.X);
        int y = Math.Min(first.Y, second.Y);
        return new CellRectangle(x, y, Math.Max(first.Right, second.Right) - x, Math.Max(first.Bottom, second.Bottom) - y);
    }
}

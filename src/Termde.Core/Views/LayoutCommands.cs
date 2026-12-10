/**
* LayoutCommands.cs
* Author: Eric Hooks, 2026
* Purpose: The commands that arrange the workbench (showing and hiding regions, moving the
* focus between them, and resizing the panels), their default key bindings, and their items
* in the View menu.
*/

using Termde.Sdk.Commands;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Views;

namespace Termde.Core.Views;

/**
* <summary>
* Contributes the layout commands and their default key bindings.
* </summary>
* <param name="workbench">The workbench they arrange.</param>
*/
public sealed class LayoutCommands(IWorkbench workbench) : ICommandContributor, IKeyBindingContributor, IMenuContributor
{
    /** <summary>Shows or hides the side panel.</summary> */
    public const string ToggleSidePanelId = "layout.toggleSidePanel";

    /** <summary>Shows or hides the bottom panel.</summary> */
    public const string ToggleBottomPanelId = "layout.toggleBottomPanel";

    /** <summary>Shows or hides the menu bar.</summary> */
    public const string ToggleMenuBarId = "layout.toggleMenuBar";

    /** <summary>Shows or hides the icon bar.</summary> */
    public const string ToggleIconBarId = "layout.toggleIconBar";

    /** <summary>Moves the focus to the next region.</summary> */
    public const string FocusNextRegionId = "layout.focusNextRegion";

    /** <summary>Moves the focus to the previous region.</summary> */
    public const string FocusPreviousRegionId = "layout.focusPreviousRegion";

    /** <summary>Gives the editor area the focus.</summary> */
    public const string FocusEditorId = "layout.focusEditor";

    /** <summary>Gives the side panel the focus, showing it first.</summary> */
    public const string FocusSidePanelId = "layout.focusSidePanel";

    /** <summary>Gives the bottom panel the focus, showing it first.</summary> */
    public const string FocusBottomPanelId = "layout.focusBottomPanel";

    /** <summary>Makes the side panel wider.</summary> */
    public const string GrowSidePanelId = "layout.growSidePanel";

    /** <summary>Makes the side panel narrower.</summary> */
    public const string ShrinkSidePanelId = "layout.shrinkSidePanel";

    /** <summary>Makes the bottom panel taller.</summary> */
    public const string GrowBottomPanelId = "layout.growBottomPanel";

    /** <summary>Makes the bottom panel shorter.</summary> */
    public const string ShrinkBottomPanelId = "layout.shrinkBottomPanel";

    /** <summary>How many columns one resize of the side panel adds or takes away.</summary> */
    public const int SidePanelStep = 4;

    /** <summary>How many rows one resize of the bottom panel adds or takes away.</summary> */
    public const int BottomPanelStep = 2;

    /** <summary>The category the commands are listed under.</summary> */
    private const string Category = "View";

    /** <inheritdoc/> */
    public IEnumerable<CommandDefinition> GetCommands()
    {
        yield return Command(ToggleSidePanelId, "Toggle Side Panel", () => Toggle(WorkbenchRegion.SidePanel));
        yield return Command(ToggleBottomPanelId, "Toggle Bottom Panel", () => Toggle(WorkbenchRegion.BottomPanel));
        yield return Command(ToggleMenuBarId, "Toggle Menu Bar", () => Toggle(WorkbenchRegion.MenuBar));
        yield return Command(ToggleIconBarId, "Toggle Icon Bar", () => Toggle(WorkbenchRegion.IconBar));
        yield return Command(FocusNextRegionId, "Focus Next Region", () => workbench.FocusNextRegion(backward: false));
        yield return Command(FocusPreviousRegionId, "Focus Previous Region", () => workbench.FocusNextRegion(backward: true));
        yield return Command(FocusEditorId, "Focus Editor Area", () => workbench.Focus(WorkbenchRegion.Editor));
        yield return Command(FocusSidePanelId, "Focus Side Panel", () => workbench.Focus(WorkbenchRegion.SidePanel));
        yield return Command(FocusBottomPanelId, "Focus Bottom Panel", () => workbench.Focus(WorkbenchRegion.BottomPanel));
        yield return Command(GrowSidePanelId, "Make Side Panel Wider", () => Resize(WorkbenchRegion.SidePanel, SidePanelStep), Workbench.SidePanelVisibleKey);
        yield return Command(ShrinkSidePanelId, "Make Side Panel Narrower", () => Resize(WorkbenchRegion.SidePanel, -SidePanelStep), Workbench.SidePanelVisibleKey);
        yield return Command(GrowBottomPanelId, "Make Bottom Panel Taller", () => Resize(WorkbenchRegion.BottomPanel, BottomPanelStep), Workbench.BottomPanelVisibleKey);
        yield return Command(ShrinkBottomPanelId, "Make Bottom Panel Shorter", () => Resize(WorkbenchRegion.BottomPanel, -BottomPanelStep), Workbench.BottomPanelVisibleKey);
    }

    /** <inheritdoc/> */
    public IEnumerable<KeyBindingDefinition> GetKeyBindings()
    {
        yield return new KeyBindingDefinition { Keys = "ctrl+b", Command = ToggleSidePanelId };
        yield return new KeyBindingDefinition { Keys = "ctrl+j", Command = ToggleBottomPanelId };
        yield return new KeyBindingDefinition { Keys = "f6", Command = FocusNextRegionId };
        yield return new KeyBindingDefinition { Keys = "shift+f6", Command = FocusPreviousRegionId };
        yield return new KeyBindingDefinition { Keys = "ctrl+k right", Command = GrowSidePanelId, When = Workbench.SidePanelVisibleKey };
        yield return new KeyBindingDefinition { Keys = "ctrl+k left", Command = ShrinkSidePanelId, When = Workbench.SidePanelVisibleKey };
        yield return new KeyBindingDefinition { Keys = "ctrl+k up", Command = GrowBottomPanelId, When = Workbench.BottomPanelVisibleKey };
        yield return new KeyBindingDefinition { Keys = "ctrl+k down", Command = ShrinkBottomPanelId, When = Workbench.BottomPanelVisibleKey };
    }

    /** <inheritdoc/> */
    public IEnumerable<MenuItemDefinition> GetMenuItems()
    {
        string[] toggles = [ToggleMenuBarId, ToggleIconBarId, ToggleSidePanelId, ToggleBottomPanelId];
        for (int index = 0; index < toggles.Length; index++)
        {
            yield return new MenuItemDefinition { Menu = Menus.View, Command = toggles[index], Group = 20, Order = (index + 1) * 100 };
        }

        yield return new MenuItemDefinition { Menu = Menus.View, Command = FocusNextRegionId, Group = 30, Order = 100 };
        yield return new MenuItemDefinition { Menu = Menus.View, Command = FocusPreviousRegionId, Group = 30, Order = 200 };
    }

    /**
    * <summary>
    * Defines a layout command.
    * </summary>
    * <param name="id">Its id.</param>
    * <param name="title">Its title.</param>
    * <param name="run">What it does.</param>
    * <param name="enablement">When it can run; empty for always.</param>
    * <returns>The command.</returns>
    */
    private static CommandDefinition Command(string id, string title, Action run, string enablement = "")
    {
        return new CommandDefinition
        {
            Id = id,
            Title = title,
            Category = Category,
            Enablement = enablement,
            Handler = CommandDefinition.Run(_ => run()),
        };
    }

    /**
    * <summary>
    * Shows a region that is hidden, or hides one that is shown.
    * </summary>
    * <param name="region">The region.</param>
    */
    private void Toggle(WorkbenchRegion region)
    {
        workbench.SetRegionVisible(region, !workbench.IsRegionVisible(region));
    }

    /**
    * <summary>
    * Resizes a panel from the size it is shown at, which a small window makes less than the
    * size wanted, so every step shows.
    * </summary>
    * <param name="panel">The side panel or the bottom panel.</param>
    * <param name="step">The cells to add; negative to take away.</param>
    */
    private void Resize(WorkbenchRegion panel, int step)
    {
        RegionLayout shown = workbench.Current.Layout.Get(panel);
        int size = !shown.IsShown ? workbench.GetPanelSize(panel)
            : panel == WorkbenchRegion.SidePanel ? shown.Bounds.Width
            : shown.Bounds.Height;
        workbench.SetPanelSize(panel, size + step);
    }
}

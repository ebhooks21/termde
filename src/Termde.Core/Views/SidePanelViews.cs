/**
* SidePanelViews.cs
* Author: Eric Hooks, 2026
* Purpose: The icon bar's built-in entries: Explorer and Source Control, which the View menu
* also opens. Until the file tree (Phase 5) and version control (Phase 10) arrive, their
* views say when they come; those features replace these views with their own.
*/

using Termde.Sdk.Commands;
using Termde.Sdk.Views;

namespace Termde.Core.Views;

/**
* <summary>
* Contributes the built-in icon bar entries and their items in the View menu, and opens their
* views in the side panel.
* </summary>
* <param name="workbench">The workbench whose side panel shows the views.</param>
*/
public sealed class SidePanelViews(IWorkbench workbench) : IIconBarContributor, IMenuContributor
{
    /** <summary>The Explorer entry and its view.</summary> */
    public const string ExplorerId = "explorer";

    /** <summary>The Source Control entry and its view.</summary> */
    public const string SourceControlId = "sourceControl";

    /**
    * <summary>
    * Explorer's icon: a folder in Nerd Font glyphs, as in the Phase 0 spike, and a list
    * otherwise. Most monospaced fonts have the Unicode symbol (findings/0028).
    * </summary>
    */
    public static readonly Icon ExplorerIcon = new("", "≡", "F");

    /**
    * <summary>
    * Source Control's icon: a branch in Nerd Font glyphs, as in the Phase 0 spike, and the
    * plus-minus sign of a change otherwise, which almost every font has (findings/0028).
    * </summary>
    */
    public static readonly Icon SourceControlIcon = new("", "±", "G");

    /** <inheritdoc/> */
    public IEnumerable<IconBarEntry> GetIconBarEntries()
    {
        yield return new IconBarEntry
        {
            Id = ExplorerId,
            Title = "Explorer",
            Icon = ExplorerIcon,
            Order = 100,
            Open = () => Show(ExplorerId, "Explorer", "Files come in Phase 5"),
        };
        yield return new IconBarEntry
        {
            Id = SourceControlId,
            Title = "Source Control",
            Icon = SourceControlIcon,
            Order = 200,
            Open = () => Show(SourceControlId, "Source Control", "Git comes in Phase 10"),
        };
    }

    /** <inheritdoc/> */
    public IEnumerable<MenuItemDefinition> GetMenuItems()
    {
        // As a click on the entry: shows the view, or hides the side panel when it shows it
        yield return Item(ExplorerId, "Explorer", 100);
        yield return Item(SourceControlId, "Source Control", 200);
    }

    /**
    * <summary>
    * Makes the View menu's item for an entry.
    * </summary>
    * <param name="id">The entry's id.</param>
    * <param name="title">The entry's title.</param>
    * <param name="order">Where it goes among the views.</param>
    * <returns>The item.</returns>
    */
    private static MenuItemDefinition Item(string id, string title, int order)
    {
        return new MenuItemDefinition
        {
            Menu = Menus.View,
            Command = IconBarCommands.ActivateId,
            Arguments = CommandArguments.Empty.With(IconBarCommands.EntryParameter, id),
            Title = title,
            Group = 10,
            Order = order,
        };
    }

    /**
    * <summary>
    * Opens a view in the side panel that says when its feature comes.
    * </summary>
    * <param name="id">The view's id: its entry's.</param>
    * <param name="title">The view's title.</param>
    * <param name="text">What it says.</param>
    */
    private void Show(string id, string title, string text)
    {
        workbench.OpenTextView(WorkbenchRegion.SidePanel, id, title, [StyledLine.Plain(text, StyleTokens.Muted)]);
    }
}

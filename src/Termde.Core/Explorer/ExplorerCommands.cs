/**
* ExplorerCommands.cs
* Author: Eric Hooks, 2026
* Purpose: The Explorer's icon bar entry and View menu item, which show it in the side panel,
* and its commands: revealing the active editor's file, and listing the folders again. The
* tree's own keys are the tree commands' (TreeCommands).
*/

using Termde.Core.Views;
using Termde.Sdk.Commands;
using Termde.Sdk.Views;

namespace Termde.Core.Explorer;

/**
* <summary>
* Contributes the Explorer's icon bar entry, its View menu item, and its commands.
* </summary>
* <param name="workbench">The workbench whose side panel shows the Explorer.</param>
* <param name="explorer">The Explorer.</param>
*/
public sealed class ExplorerCommands(IWorkbench workbench, FileExplorer explorer) : ICommandContributor, IIconBarContributor, IMenuContributor
{
    /** <summary>The id of the command that shows the Explorer and selects the active editor's file in it.</summary> */
    public const string RevealActiveFileId = "explorer.revealActiveFile";

    /** <summary>The id of the command that lists the Explorer's folders again.</summary> */
    public const string RefreshId = "explorer.refresh";

    /**
    * <summary>
    * The Explorer's icon: a folder in Nerd Font glyphs, as in the Phase 0 spike, and a list
    * otherwise. Most monospaced fonts have the Unicode symbol (findings/0028).
    * </summary>
    */
    public static readonly Icon ExplorerIcon = new("\uF07B", "≡", "F");

    /** <summary>The commands' category.</summary> */
    private const string Category = "Explorer";

    /** <inheritdoc/> */
    public IEnumerable<CommandDefinition> GetCommands()
    {
        yield return new CommandDefinition
        {
            Id = RevealActiveFileId,
            Title = "Reveal Active File",
            Category = Category,
            Enablement = Workbench.ActiveEditorKey,
            Handler = CommandDefinition.Run(_ =>
            {
                if (!workbench.OpenIconBarEntry(FileExplorer.ViewId))
                {
                    explorer.Show();
                }

                workbench.Focus(WorkbenchRegion.SidePanel);
                explorer.RevealActiveFile();
            }),
        };
        yield return new CommandDefinition
        {
            Id = RefreshId,
            Title = "Refresh",
            Category = Category,
            Handler = CommandDefinition.Run(_ => explorer.Refresh()),
        };
    }

    /** <inheritdoc/> */
    public IEnumerable<IconBarEntry> GetIconBarEntries()
    {
        yield return new IconBarEntry
        {
            Id = FileExplorer.ViewId,
            Title = FileExplorer.Title,
            Icon = ExplorerIcon,
            Order = 100,
            Open = explorer.Show,
        };
    }

    /** <inheritdoc/> */
    public IEnumerable<MenuItemDefinition> GetMenuItems()
    {
        // As a click on the entry: shows the Explorer, or hides the side panel when it shows it
        yield return new MenuItemDefinition
        {
            Menu = Menus.View,
            Command = IconBarCommands.ActivateId,
            Arguments = CommandArguments.Empty.With(IconBarCommands.EntryParameter, FileExplorer.ViewId),
            Title = FileExplorer.Title,
            Group = 10,
            Order = 100,
        };
    }
}

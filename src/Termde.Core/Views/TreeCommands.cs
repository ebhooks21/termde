/**
* TreeCommands.cs
* Author: Eric Hooks, 2026
* Purpose: The commands that work the tree view with the focus, such as the Explorer's
* (moving the selection, expanding and collapsing items, and opening them), and their default
* key bindings, which apply while a tree has the focus, with Vim's h, j, k, l, g g, and G in
* the Vim preset.
*/

using Termde.Sdk.Commands;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Views;

namespace Termde.Core.Views;

/**
* <summary>
* Contributes the tree commands and their default key bindings.
* </summary>
* <param name="workbench">The workbench whose tree they work.</param>
*/
public sealed class TreeCommands(IWorkbench workbench) : ICommandContributor, IKeyBindingContributor, IPresetKeyBindingContributor
{
    /** <summary>The id of the command that selects the next item.</summary> */
    public const string DownId = "tree.down";

    /** <summary>The id of the command that selects the previous item.</summary> */
    public const string UpId = "tree.up";

    /** <summary>The id of the command that expands the selected item, or selects its first child.</summary> */
    public const string ExpandId = "tree.expand";

    /** <summary>The id of the command that collapses the selected item, or selects its parent.</summary> */
    public const string CollapseId = "tree.collapse";

    /** <summary>The id of the command that opens the selected item, giving the focus to what opens, or expands or collapses it.</summary> */
    public const string OpenId = "tree.open";

    /** <summary>The id of the command that opens the selected item, keeping the focus in the tree, or expands or collapses it.</summary> */
    public const string OpenKeepingFocusId = "tree.openKeepingFocus";

    /** <summary>The id of the command that collapses every item.</summary> */
    public const string CollapseAllId = "tree.collapseAll";

    /** <summary>The id of the command that selects the first item.</summary> */
    private const string FirstId = "tree.first";

    /** <summary>The id of the command that selects the last item.</summary> */
    private const string LastId = "tree.last";

    /** <summary>When the tree commands apply and their bindings hold.</summary> */
    private const string TreeFocus = Workbench.TreeFocusKey;

    /** <summary>The commands' category.</summary> */
    private const string Category = "Tree";

    /** <summary>The commands that move the selection: id, title, unit, count, and default key.</summary> */
    private static readonly (string Id, string Title, ScrollUnit Unit, int Count, string Keys)[] MoveCommands =
    [
        (DownId, "Select Next", ScrollUnit.Line, 1, "down"),
        (UpId, "Select Previous", ScrollUnit.Line, -1, "up"),
        ("tree.pageDown", "Select a Page Down", ScrollUnit.Page, 1, "pagedown"),
        ("tree.pageUp", "Select a Page Up", ScrollUnit.Page, -1, "pageup"),
        (FirstId, "Select First", ScrollUnit.Document, -1, "home"),
        (LastId, "Select Last", ScrollUnit.Document, 1, "end"),
    ];

    /** <summary>The Vim preset's keys.</summary> */
    private static readonly (string Keys, string Id)[] VimKeys = [("h", CollapseId), ("j", DownId), ("k", UpId), ("l", ExpandId), ("g g", FirstId), ("G", LastId)];

    /** <inheritdoc/> */
    public IEnumerable<CommandDefinition> GetCommands()
    {
        foreach ((string id, string title, ScrollUnit unit, int count, string _) in MoveCommands)
        {
            yield return Command(id, title, () => workbench.MoveTreeSelection(unit, count));
        }

        yield return Command(ExpandId, "Expand", workbench.ExpandTreeItem);
        yield return Command(CollapseId, "Collapse", workbench.CollapseTreeItem);
        yield return Command(OpenId, "Open", () => workbench.OpenTreeItem(keepFocus: false));
        yield return Command(OpenKeepingFocusId, "Open, Keeping the Focus", () => workbench.OpenTreeItem(keepFocus: true));
        yield return Command(CollapseAllId, "Collapse All", workbench.CollapseTree);
    }

    /** <inheritdoc/> */
    public IEnumerable<KeyBindingDefinition> GetKeyBindings()
    {
        foreach ((string id, string _, ScrollUnit _, int _, string keys) in MoveCommands)
        {
            yield return new KeyBindingDefinition { Keys = keys, Command = id, When = TreeFocus };
        }

        yield return new KeyBindingDefinition { Keys = "right", Command = ExpandId, When = TreeFocus };
        yield return new KeyBindingDefinition { Keys = "left", Command = CollapseId, When = TreeFocus };
        yield return new KeyBindingDefinition { Keys = "enter", Command = OpenId, When = TreeFocus };
        yield return new KeyBindingDefinition { Keys = "space", Command = OpenKeepingFocusId, When = TreeFocus };
    }

    /** <inheritdoc/> */
    public IEnumerable<KeyBindingDefinition> GetKeyBindings(string preset)
    {
        return preset == KeymapPresets.Vim
            ? VimKeys.Select(binding => new KeyBindingDefinition { Keys = binding.Keys, Command = binding.Id, When = TreeFocus })
            : [];
    }

    /**
    * <summary>
    * Makes a tree command, which applies while a tree has the focus.
    * </summary>
    * <param name="id">Its id.</param>
    * <param name="title">Its title.</param>
    * <param name="run">What it does.</param>
    * <returns>The command.</returns>
    */
    private static CommandDefinition Command(string id, string title, Func<bool> run)
    {
        return new CommandDefinition
        {
            Id = id,
            Title = title,
            Category = Category,
            Enablement = TreeFocus,
            Handler = CommandDefinition.Run(_ => run()),
        };
    }
}

/**
* CompletionCommands.cs
* Author: Eric Hooks, 2026
* Purpose: The commands of completing what is typed, and their keys in each preset.
*/

using Termde.Core.Vim;
using Termde.Core.Views;
using Termde.Sdk.Commands;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Views;

namespace Termde.Core.Completion;

/**
* <summary>
* The commands that show completions, go through them, and accept one.
* </summary>
* <param name="completion">Completes what is typed.</param>
* <param name="workbench">Shows the list.</param>
*/
public sealed class CompletionCommands(CompletionService completion, Workbench workbench) : ICommandContributor, IPresetKeyBindingContributor, IMenuContributor
{
    /** <summary>The id of the command that shows the completions.</summary> */
    public const string ShowId = "completion.show";

    /** <summary>The id of the command that puts the selected one in the text.</summary> */
    public const string AcceptId = "completion.accept";

    /** <summary>The id of the command that closes the list.</summary> */
    public const string CloseId = "completion.close";

    /** <summary>The id of the command that selects the next one.</summary> */
    public const string NextId = "completion.next";

    /** <summary>The id of the command that selects the previous one.</summary> */
    public const string PreviousId = "completion.previous";

    /** <summary>The id of the command that goes a page down.</summary> */
    public const string NextPageId = "completion.nextPage";

    /** <summary>The id of the command that goes a page up.</summary> */
    public const string PreviousPageId = "completion.previousPage";

    /** <summary>The commands' category.</summary> */
    private const string Category = "Completion";

    /** <summary>While the list is open.</summary> */
    private const string Open = CompletionService.OpenKey;

    /** <summary>Where Vim's preset types text.</summary> */
    private const string InInsert = $"{Workbench.EditorTextFocusKey} && {VimContextKeys.State} == insert";

    /** <inheritdoc/> */
    public IEnumerable<CommandDefinition> GetCommands()
    {
        yield return Command(ShowId, "Show Completions", Workbench.EditorTextFocusKey, completion.Show);
        yield return Command(AcceptId, "Accept", Open, completion.Accept);
        yield return Command(CloseId, "Close", Open, completion.Dismiss);
        yield return Command(NextId, "Next", Open, () => completion.Step(1, wraps: true));
        yield return Command(PreviousId, "Previous", Open, () => completion.Step(-1, wraps: true));
        yield return Command(NextPageId, "Page Down", Open, () => completion.Step(PageRows(), wraps: false));
        yield return Command(PreviousPageId, "Page Up", Open, () => completion.Step(-PageRows(), wraps: false));
    }

    /** <inheritdoc/> */
    public IEnumerable<KeyBindingDefinition> GetKeyBindings(string preset)
    {
        bool isVim = preset == KeymapPresets.Vim;
        if (!isVim && preset != KeymapPresets.Standard)
        {
            yield break;
        }

        string typing = isVim ? InInsert : Workbench.EditorTextFocusKey;
        yield return Binding("tab", ShowId, $"{typing} && {CompletionService.AtWordKey}");

        // The last of a command's keys is the one menus show
        yield return Binding("ctrl+space", ShowId, typing);
        yield return Binding("tab", AcceptId, Open);
        yield return Binding("enter", AcceptId, CompletionService.TakesEnterKey);
        yield return Binding("down", NextId, Open);
        yield return Binding("up", PreviousId, Open);
        yield return Binding("pagedown", NextPageId, Open);
        yield return Binding("pageup", PreviousPageId, Open);
        if (isVim)
        {
            // Vim's own keys for its completion; its Escape closes the list as it leaves Insert mode
            yield return Binding("ctrl+n", NextId, Open);
            yield return Binding("ctrl+p", PreviousId, Open);
            yield return Binding("ctrl+y", AcceptId, Open);
            yield return Binding("ctrl+e", CloseId, Open);
        }
        else
        {
            yield return Binding("escape", CloseId, Open);
        }
    }

    /** <inheritdoc/> */
    public IEnumerable<MenuItemDefinition> GetMenuItems()
    {
        yield return new MenuItemDefinition { Menu = Menus.Edit, Command = ShowId, Group = 60, Order = 300 };
    }

    /**
    * <summary>
    * Gives how many completions a page has.
    * </summary>
    * <returns>As many as are in view.</returns>
    */
    private int PageRows()
    {
        return Math.Max(1, workbench.Current.Completion?.Rows.Count ?? 1);
    }

    /**
    * <summary>
    * Makes a command.
    * </summary>
    * <param name="id">Its id.</param>
    * <param name="title">Its title.</param>
    * <param name="when">When it applies.</param>
    * <param name="run">What it does.</param>
    * <returns>The command.</returns>
    */
    private static CommandDefinition Command(string id, string title, string when, Action run)
    {
        return new CommandDefinition { Id = id, Title = title, Category = Category, Enablement = when, Handler = CommandDefinition.Run(_ => run()) };
    }

    /**
    * <summary>
    * Makes a key binding.
    * </summary>
    * <param name="keys">The keys.</param>
    * <param name="command">The command.</param>
    * <param name="when">When it applies.</param>
    * <returns>The binding.</returns>
    */
    private static KeyBindingDefinition Binding(string keys, string command, string when)
    {
        return new KeyBindingDefinition { Keys = keys, Command = command, When = when };
    }
}

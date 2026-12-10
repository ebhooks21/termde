/**
* IconBarCommands.cs
* Author: Eric Hooks, 2026
* Purpose: The commands that use the icon bar from the keyboard (giving it the focus, moving
* its selection, and activating an entry, the selected one or one named by its id) and their
* default key bindings, which apply while the icon bar has the focus.
*/

using Termde.Sdk.Commands;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Views;

namespace Termde.Core.Views;

/**
* <summary>
* Contributes the icon bar commands and their default key bindings.
* </summary>
* <param name="workbench">The workbench whose icon bar they use.</param>
*/
public sealed class IconBarCommands(IWorkbench workbench) : ICommandContributor, IKeyBindingContributor
{
    /** <summary>Gives the icon bar the focus.</summary> */
    public const string FocusId = "iconBar.focus";

    /** <summary>Moves the selection to the next entry.</summary> */
    public const string SelectNextId = "iconBar.selectNext";

    /** <summary>Moves the selection to the previous entry.</summary> */
    public const string SelectPreviousId = "iconBar.selectPrevious";

    /** <summary>Activates an entry, as a click on it does.</summary> */
    public const string ActivateId = "iconBar.activate";

    /** <summary>The parameter of <see cref="ActivateId"/> that names the entry.</summary> */
    public const string EntryParameter = "entry";

    /** <summary>The category the commands are listed under.</summary> */
    private const string Category = "View";

    /** <inheritdoc/> */
    public IEnumerable<CommandDefinition> GetCommands()
    {
        yield return new CommandDefinition
        {
            Id = FocusId,
            Title = "Focus Icon Bar",
            Category = Category,
            Handler = CommandDefinition.Run(_ => workbench.Focus(WorkbenchRegion.IconBar)),
        };
        yield return new CommandDefinition
        {
            Id = SelectNextId,
            Title = "Select Next Icon",
            Category = Category,
            Enablement = Workbench.IconBarFocusKey,
            Handler = CommandDefinition.Run(_ => workbench.MoveIconBarSelection(1)),
        };
        yield return new CommandDefinition
        {
            Id = SelectPreviousId,
            Title = "Select Previous Icon",
            Category = Category,
            Enablement = Workbench.IconBarFocusKey,
            Handler = CommandDefinition.Run(_ => workbench.MoveIconBarSelection(-1)),
        };
        yield return new CommandDefinition
        {
            Id = ActivateId,
            Title = "Activate Icon",
            Category = Category,
            Parameters = [new CommandParameter(EntryParameter, CommandParameterKind.Text, "The id of the icon bar entry, such as explorer; the selected entry when left out.")],
            Handler = CommandDefinition.Run(invocation => Activate(invocation.Arguments.GetText(EntryParameter))),
        };
    }

    /** <inheritdoc/> */
    public IEnumerable<KeyBindingDefinition> GetKeyBindings()
    {
        yield return new KeyBindingDefinition { Keys = "down", Command = SelectNextId, When = Workbench.IconBarFocusKey };
        yield return new KeyBindingDefinition { Keys = "up", Command = SelectPreviousId, When = Workbench.IconBarFocusKey };
        yield return new KeyBindingDefinition { Keys = "enter", Command = ActivateId, When = Workbench.IconBarFocusKey };
        yield return new KeyBindingDefinition { Keys = "space", Command = ActivateId, When = Workbench.IconBarFocusKey };
    }

    /**
    * <summary>
    * Activates an entry: the one named, or the one selected while the icon bar has the
    * focus.
    * </summary>
    * <param name="id">The entry's id, or null for the selected entry.</param>
    * <exception cref="CommandException">No entry is named or selected, or the icon bar does not show the one named.</exception>
    */
    private void Activate(string? id)
    {
        IconBarView iconBar = workbench.Current.IconBar;
        if (id is null)
        {
            if (iconBar.Selected < 0)
            {
                throw new CommandException("Select an icon bar entry first, or name one with the argument entry.");
            }

            id = iconBar.Items[iconBar.Selected].Id;
        }

        if (!workbench.ActivateIconBarEntry(id))
        {
            throw new CommandException($"The icon bar has no entry '{id}'.");
        }
    }
}

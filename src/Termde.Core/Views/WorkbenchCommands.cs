/**
* WorkbenchCommands.cs
* Author: Eric Hooks, 2026
* Purpose: The commands that act on the views of the workbench (scrolling and closing the
* view on top), and their default key bindings, which apply while a text view has the focus.
*/

using Termde.Sdk.Commands;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Views;

namespace Termde.Core.Views;

/**
* <summary>
* Contributes the view commands and their default key bindings.
* </summary>
* <param name="workbench">The workbench they act on.</param>
*/
public sealed class WorkbenchCommands(IWorkbench workbench) : ICommandContributor, IKeyBindingContributor
{
    /** <summary>The id of the command that closes the view on top.</summary> */
    public const string CloseViewId = "view.close";

    /** <summary>When the view commands apply and their bindings hold.</summary> */
    private const string TextViewFocus = Workbench.TextViewFocusKey;

    /** <summary>The scrolling commands: id, title, unit, count, and default keys.</summary> */
    private static readonly (string Id, string Title, ScrollUnit Unit, int Count, string[] Keys)[] ScrollCommands =
    [
        ("view.scrollUp", "Scroll Up", ScrollUnit.Line, -1, ["up"]),
        ("view.scrollDown", "Scroll Down", ScrollUnit.Line, 1, ["down"]),
        ("view.pageUp", "Page Up", ScrollUnit.Page, -1, ["pageup"]),
        ("view.pageDown", "Page Down", ScrollUnit.Page, 1, ["pagedown"]),
        ("view.scrollToTop", "Scroll to Top", ScrollUnit.Document, -1, ["home", "ctrl+home"]),
        ("view.scrollToBottom", "Scroll to Bottom", ScrollUnit.Document, 1, ["end", "ctrl+end"]),
    ];

    /** <inheritdoc/> */
    public IEnumerable<CommandDefinition> GetCommands()
    {
        foreach ((string id, string title, ScrollUnit unit, int count, string[] _) in ScrollCommands)
        {
            yield return new CommandDefinition
            {
                Id = id,
                Title = title,
                Category = "View",
                Enablement = TextViewFocus,
                Handler = CommandDefinition.Run(_ => workbench.Scroll(unit, count)),
            };
        }

        yield return new CommandDefinition
        {
            Id = CloseViewId,
            Title = "Close View",
            Category = "View",
            Enablement = TextViewFocus,
            Handler = CommandDefinition.Run(_ => workbench.CloseActiveView()),
        };
    }

    /** <inheritdoc/> */
    public IEnumerable<KeyBindingDefinition> GetKeyBindings()
    {
        foreach ((string id, string _, ScrollUnit _, int _, string[] keys) in ScrollCommands)
        {
            foreach (string key in keys)
            {
                yield return new KeyBindingDefinition { Keys = key, Command = id, When = TextViewFocus };
            }
        }

        yield return new KeyBindingDefinition { Keys = "escape", Command = CloseViewId, When = TextViewFocus };
    }
}

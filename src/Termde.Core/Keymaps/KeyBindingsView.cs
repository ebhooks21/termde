/**
* KeyBindingsView.cs
* Author: Eric Hooks, 2026
* Purpose: The command that shows the key bindings in effect and their problems in a view in
* the editor area, kept up to date while it is open (on its tab, shown or not) when the
* bindings change, and its item in the Help menu.
*/

using Termde.Sdk.Commands;
using Termde.Sdk.Events;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Threading;
using Termde.Sdk.Views;

namespace Termde.Core.Keymaps;

/**
* <summary>
* Contributes the "Show Key Bindings" command, its default binding, and its item in the Help
* menu, and refreshes the view when the keymap changes while the view is open.
* </summary>
*/
public sealed class KeyBindingsView : ICommandContributor, IKeyBindingContributor, IMenuContributor, IDisposable
{
    /** <summary>The id of the command that shows the view.</summary> */
    public const string ShowCommandId = "keys.showBindings";

    /** <summary>The id of the view.</summary> */
    public const string ViewId = "keys.bindings";

    /** <summary>The view's title.</summary> */
    public const string Title = "Key Bindings";

    /** <summary>Shows the view.</summary> */
    private readonly IWorkbench _workbench;

    /** <summary>The key bindings.</summary> */
    private readonly IKeymap _keymap;

    /** <summary>The commands, for their titles.</summary> */
    private readonly ICommandRegistry _commands;

    /** <summary>Ends the keymap subscription.</summary> */
    private readonly IDisposable _subscription;

    /**
    * <summary>
    * Creates the contributor.
    * </summary>
    * <param name="workbench">Shows the view.</param>
    * <param name="keymap">The key bindings.</param>
    * <param name="commands">The commands, for their titles.</param>
    * <param name="events">Announces keymap changes.</param>
    * <param name="loop">Runs the refresh on the loop thread.</param>
    */
    public KeyBindingsView(IWorkbench workbench, IKeymap keymap, ICommandRegistry commands, IEventBus events, IEditorLoop loop)
    {
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(loop);
        _workbench = workbench;
        _keymap = keymap;
        _commands = commands;
        _subscription = events.Subscribe<KeymapChanged>(_ => loop.Post(RefreshIfOpen));
    }

    /** <inheritdoc/> */
    public IEnumerable<CommandDefinition> GetCommands()
    {
        yield return new CommandDefinition
        {
            Id = ShowCommandId,
            Title = "Show Key Bindings",
            Category = "Help",
            Handler = CommandDefinition.Run(_ => Show()),
        };
    }

    /** <inheritdoc/> */
    public IEnumerable<KeyBindingDefinition> GetKeyBindings()
    {
        // VS Code's chord for its keyboard shortcuts
        yield return new KeyBindingDefinition { Keys = "ctrl+k ctrl+s", Command = ShowCommandId };
    }

    /** <inheritdoc/> */
    public IEnumerable<MenuItemDefinition> GetMenuItems()
    {
        yield return new MenuItemDefinition { Menu = Menus.Help, Command = ShowCommandId, Title = Title, Group = 10 };
    }

    /**
    * <summary>
    * Ends the keymap subscription.
    * </summary>
    */
    public void Dispose()
    {
        _subscription.Dispose();
    }

    /**
    * <summary>
    * Opens the view, or brings it to the top with fresh contents.
    * </summary>
    */
    private void Show()
    {
        _workbench.OpenTextView(ViewId, Title, KeymapReport.FormatLines(_keymap, _commands));
    }

    /**
    * <summary>
    * Refreshes the view when it is open, without showing it, so a changed configuration
    * file shows at once.
    * </summary>
    */
    private void RefreshIfOpen()
    {
        _workbench.UpdateTextView(WorkbenchRegion.Editor, ViewId, KeymapReport.FormatLines(_keymap, _commands));
    }
}

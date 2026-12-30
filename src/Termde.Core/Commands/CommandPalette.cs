/**
* CommandPalette.cs
* Author: Eric Hooks, 2026
* Purpose: The command palette: a pick list of every command that applies where it was
* opened, recently run ones first, each shown as "Category: Title" with the keys that run it
* there, filtered as you type. The command chosen runs once the list has closed, after its
* required arguments are asked for. Contributes the command that opens it, its default key
* (Ctrl+P), and its item at the top of the View menu. It opens once at a time, however often
* its key is pressed before it shows. The commands run lately are kept in the session.
*/

using Termde.Core.Conditions;
using Termde.Core.Sessions;
using Termde.Sdk.Commands;
using Termde.Sdk.Context;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Views;

namespace Termde.Core.Commands;

/**
* <summary>
* Finds and runs commands by name. The list is made when the palette opens, before its dialog
* holds the other commands back, so it has the commands that apply where the user was; the
* command chosen runs as invoked from the palette (<see cref="CommandSource.Palette"/>) after
* the list closed, in that same place. It remembers the commands run from it, for this
* session, and lists them first.
* </summary>
* <param name="commands">The commands.</param>
* <param name="dispatcher">Tells which commands apply, and runs the one chosen.</param>
* <param name="keymap">The keys that run each command.</param>
* <param name="context">The context keys, against which a binding's condition is checked.</param>
* <param name="dialogs">Shows the list and asks for arguments.</param>
*/
public sealed class CommandPalette(ICommandRegistry commands, ICommandDispatcher dispatcher, IKeymap keymap, IContextKeys context, IDialogService dialogs) : ICommandContributor, IKeyBindingContributor, IMenuContributor, ISessionPart
{
    /** <summary>The id of the command that opens the palette.</summary> */
    public const string ShowId = "palette.show";

    /** <summary>The palette's title.</summary> */
    public const string Title = "Command Palette";

    /** <summary>How many commands run from the palette it remembers, most recent first, as VS Code's history does.</summary> */
    public const int RecentLimit = 50;

    /** <summary>The palette's table in the session file.</summary> */
    public const string SessionPartName = "palette";

    /** <summary>The key of the recent commands in the palette's table.</summary> */
    private const string RecentKey = "recent";

    /** <summary>The ids of the commands run from the palette, most recent first.</summary> */
    private readonly List<string> _recent = [];

    /** <summary>Whether the palette's list is open, or asked for and about to open.</summary> */
    private bool _open;

    /** <summary>The ids of the commands run from the palette, most recent first.</summary> */
    public IReadOnlyList<string> Recent => _recent;

    /** <inheritdoc/> */
    public IEnumerable<CommandDefinition> GetCommands()
    {
        yield return new CommandDefinition
        {
            Id = ShowId,
            Title = Title,
            Category = "View",
            Handler = (_, cancellationToken) => new ValueTask(ShowAsync(cancellationToken)),
        };
    }

    /** <inheritdoc/> */
    public IEnumerable<KeyBindingDefinition> GetKeyBindings()
    {
        // Ctrl+P rather than VS Code's Ctrl+Shift+P, which most terminals send as Ctrl+P
        yield return new KeyBindingDefinition { Keys = "ctrl+p", Command = ShowId };
    }

    /** <inheritdoc/> */
    public IEnumerable<MenuItemDefinition> GetMenuItems()
    {
        yield return new MenuItemDefinition { Menu = Menus.View, Command = ShowId, Title = Title + "...", Group = 5, Order = 100 };
    }

    /**
    * <summary>
    * Opens the palette, and runs the command chosen with the arguments asked for. Closing
    * the list or a prompt with Escape runs nothing. While the list is open, or about to
    * open, opening it again does nothing.
    * </summary>
    * <param name="cancellationToken">Takes the list and the prompts back.</param>
    * <returns>A task that completes when the command chosen has run, or nothing was chosen.</returns>
    */
    public async Task ShowAsync(CancellationToken cancellationToken = default)
    {
        if (_open)
        {
            return;
        }

        PickListItem<CommandDefinition>? chosen;
        _open = true;
        try
        {
            chosen = await dialogs.PickAsync(
                new PickList<CommandDefinition>
                {
                    Title = Title,
                    Placeholder = "Type to find a command",
                    Items = [.. Applicable().Select(command => new PickListItem<CommandDefinition>(command, command.DisplayName) { Keys = KeysFor(command.Id) })],
                },
                cancellationToken);
        }
        finally
        {
            _open = false;
        }

        if (chosen is null)
        {
            return;
        }

        CommandDefinition command = chosen.Value;
        CommandArguments? arguments = await AskArgumentsAsync(command, cancellationToken);
        if (arguments is null)
        {
            return;
        }

        Remember(command.Id);
        await dispatcher.ExecuteAsync(command.Id, arguments, CommandSource.Palette, cancellationToken);
    }

    /**
    * <summary>
    * The commands to list: those that apply now, but the palette's own, the ones run from it
    * first, most recent first, then the others by name.
    * </summary>
    * <returns>The commands, in order.</returns>
    */
    private List<CommandDefinition> Applicable()
    {
        List<CommandDefinition> applicable = [.. commands.Commands.Where(command => command.Id != ShowId && dispatcher.IsEnabled(command.Id))];
        Dictionary<string, int> recency = _recent.Select((id, index) => (id, index)).ToDictionary(pair => pair.id, pair => pair.index, StringComparer.Ordinal);
        return
        [
            .. applicable
                .OrderBy(command => recency.TryGetValue(command.Id, out int index) ? index : int.MaxValue)
                .ThenBy(command => command.DisplayName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(command => command.Id, StringComparer.Ordinal),
        ];
    }

    /**
    * <summary>
    * The keys that run a command, without arguments, where the palette was opened: those of
    * the binding with the highest priority whose condition holds there.
    * </summary>
    * <param name="commandId">The command's id.</param>
    * <returns>The keys, such as "ctrl+s"; null when no key runs it there.</returns>
    */
    private string? KeysFor(string commandId)
    {
        foreach (KeyBinding binding in keymap.GetBindingsFor(commandId))
        {
            if (binding.Arguments.Count == 0 && Holds(binding.When))
            {
                return binding.Keys.ToString();
            }
        }

        return null;
    }

    /**
    * <summary>
    * Whether a binding's condition holds now.
    * </summary>
    * <param name="when">The condition; empty for always.</param>
    * <returns>True when it holds; false when it does not, or cannot be read.</returns>
    */
    private bool Holds(string when)
    {
        try
        {
            return Condition.Parse(when).Evaluate(context);
        }
        catch (ConditionSyntaxException)
        {
            return false;
        }
    }

    /**
    * <summary>
    * Asks for each argument a command requires, one prompt at a time, checking each as it is
    * typed. Optional arguments are left to their defaults.
    * </summary>
    * <param name="command">The command.</param>
    * <param name="cancellationToken">Takes the prompts back.</param>
    * <returns>The arguments, as text; null when a prompt was closed with Escape.</returns>
    */
    private async Task<CommandArguments?> AskArgumentsAsync(CommandDefinition command, CancellationToken cancellationToken)
    {
        Dictionary<string, object> values = new(StringComparer.Ordinal);
        foreach (CommandParameter parameter in command.Parameters.Where(parameter => parameter.IsRequired))
        {
            string? text = await dialogs.PromptAsync(
                new TextPrompt
                {
                    Title = command.DisplayName,
                    Message = $"{parameter.Name}: {parameter.Description}",
                    Placeholder = ArgumentBinder.Hint(parameter.Kind),
                    Validate = typed => ArgumentBinder.Check(parameter, typed),
                },
                cancellationToken);
            if (text is null)
            {
                return null;
            }

            values[parameter.Name] = text;
        }

        return values.Count == 0 ? CommandArguments.Empty : new CommandArguments(values);
    }

    /** <inheritdoc/> */
    string ISessionPart.Name => SessionPartName;

    /** <inheritdoc/> */
    void ISessionPart.Save(SessionTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        if (_recent.Count > 0)
        {
            table.Set(RecentKey, _recent);
        }
    }

    /**
    * <summary>
    * Takes back the commands run lately, the most recent first, each once, at most
    * <see cref="RecentLimit"/>. A command no longer registered is kept, and simply not listed.
    * </summary>
    * <param name="table">The palette's table.</param>
    */
    void ISessionPart.Restore(SessionTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        IReadOnlyList<string> recent = table.GetStrings(RecentKey);
        if (recent.Count > 0)
        {
            _recent.Clear();
            _recent.AddRange(recent.Where(id => id.Length > 0).Distinct(StringComparer.Ordinal).Take(RecentLimit));
        }
    }

    /**
    * <summary>
    * Puts a command first among those run from the palette.
    * </summary>
    * <param name="commandId">The command's id.</param>
    */
    private void Remember(string commandId)
    {
        _recent.Remove(commandId);
        _recent.Insert(0, commandId);
        if (_recent.Count > RecentLimit)
        {
            _recent.RemoveAt(_recent.Count - 1);
        }
    }
}

/**
* ExIdeCommands.cs
* Author: Eric Hooks, 2026
* Purpose: Runs every command of termde from Vim mode's command line, by names made of its id:
* file.saveAs is :File saveAs, with its arguments after that.
*/
using Termde.Core.Commands;
using Termde.Core.Editors;
using Termde.Core.Views;
using Termde.Sdk.Commands;
using Termde.Sdk.Context;
using Termde.Sdk.Events;
using Termde.Sdk.Text;
using Termde.Sdk.Views;

namespace Termde.Core.Vim;

/**
* <summary>
* The commands of termde as commands of the command line. Those whose ids start alike are one
* command, with a capital letter, as Vim has it for commands that are not its own; the rest of
* the id is the first word after it. They are looked up when they are typed, so those of
* extensions registered later are there too. Both words can be shortened as far as only one
* starts like that.
* </summary>
* <param name="commands">The commands.</param>
* <param name="dispatcher">Tells which commands apply, and runs them.</param>
* <param name="context">Tells when a command asks something.</param>
* <param name="events">Tells when the window changes, as when a dialog opens.</param>
* <param name="workbench">Shows the file whose lines are selected for a command.</param>
*/
public sealed class ExIdeCommands(ICommandRegistry commands, ICommandDispatcher dispatcher, IContextKeys context, IEventBus events, Workbench workbench)
{
    /** <summary>What a command that is named without its second word is, besides one of the same name as the first, and the only one.</summary> */
    private static readonly string[] Usual = ["open", "show"];

    /** <summary>How long the keys, and the rest of the line, wait for a command that asks nothing and is not done.</summary> */
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(1);

    /**
    * <summary>
    * The names that commands which apply now start with.
    * </summary>
    * <returns>The names, in order.</returns>
    */
    internal IEnumerable<string> GetNames()
    {
        return commands.Commands.Where(command => dispatcher.IsEnabled(command.Id)).Select(command => Split(command.Id).Group).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
    }

    /**
    * <summary>
    * Finds the command of the command line for a name.
    * </summary>
    * <param name="typed">The name, or its start.</param>
    * <returns>The command; null when no command of termde starts like that.</returns>
    */
    internal ExCommand? Find(string typed)
    {
        if (typed.Length == 0 || !char.IsAsciiLetterUpper(typed[0]))
        {
            return null;
        }

        string[] groups = [.. commands.Commands.Select(command => Split(command.Id).Group).Distinct(StringComparer.Ordinal).Where(group => group.StartsWith(typed, StringComparison.Ordinal)).Order(StringComparer.Ordinal)];
        if (groups.Length == 0)
        {
            return null;
        }

        string? name = groups.Contains(typed, StringComparer.Ordinal) ? typed : groups.Length == 1 ? groups[0] : null;
        return new ExCommand
        {
            Name = name ?? typed,
            Shortest = 1,
            Range = ExRangeKind.Lines,
            NeedsFile = false,
            Run = call => name is null ? Task.FromResult<ExMessage?>(ExMessage.Error($"More than one command starts like that: {string.Join(", ", groups)}")) : RunAsync(name, call),
            Complete = name is null ? null : argument => Complete(name, argument),
        };
    }

    /**
    * <summary>
    * Splits an id into the two words it is typed as.
    * </summary>
    * <param name="id">The id, such as "file.saveAs".</param>
    * <returns>The words, such as "File" and "saveAs".</returns>
    */
    private static (string Group, string Name) Split(string id)
    {
        int dot = id.IndexOf('.', StringComparison.Ordinal);
        return (char.ToUpperInvariant(id[0]) + id[1..dot], id[(dot + 1)..]);
    }

    /**
    * <summary>
    * Offers the second words that commands which apply now have.
    * </summary>
    * <param name="group">The first word.</param>
    * <param name="argument">What is typed after it.</param>
    * <returns>The choices.</returns>
    */
    private ExChoices Complete(string group, string argument)
    {
        return argument.Contains(' ', StringComparison.Ordinal)
            ? ExChoices.None
            : ExChoices.Of(0, OfGroup(group).Where(command => dispatcher.IsEnabled(command.Id)).Select(command => Split(command.Id).Name).Where(name => name.StartsWith(argument, StringComparison.OrdinalIgnoreCase)));
    }

    /**
    * <summary>
    * The commands with a first word.
    * </summary>
    * <param name="group">The word.</param>
    * <returns>The commands, by their second word.</returns>
    */
    private IEnumerable<CommandDefinition> OfGroup(string group)
    {
        return commands.Commands.Where(command => Split(command.Id).Group == group).OrderBy(command => command.Id, StringComparer.OrdinalIgnoreCase);
    }

    /**
    * <summary>
    * Runs a command of termde.
    * </summary>
    * <param name="group">Its first word.</param>
    * <param name="call">The second, its arguments, and the lines to select for it.</param>
    * <returns>Why it could not be done; null when it was, or goes on.</returns>
    */
    private async Task<ExMessage?> RunAsync(string group, ExCall call)
    {
        int end = call.Argument.IndexOf(' ', StringComparison.Ordinal);
        string name = end < 0 ? call.Argument : call.Argument[..end];
        (CommandDefinition? command, string? error) = Choose(group, name);
        if (command is null)
        {
            return ExMessage.Error(error!);
        }

        (CommandArguments arguments, error) = ReadArguments(command, end < 0 ? string.Empty : call.Argument[end..].Trim());
        if (error is null && !ArgumentBinder.TryBind(command, arguments, out _, out string wrong))
        {
            error = wrong;
        }

        if (error is not null)
        {
            return ExMessage.Error(error);
        }

        if (call.Range.IsTyped && workbench.ActiveEditor is { } editor)
        {
            Select(editor, call.Range);
        }

        return dispatcher.IsEnabled(command.Id) ? await RunAsync(command, arguments) : ExMessage.Error($"{command.DisplayName} is not available here.");
    }

    /**
    * <summary>
    * Runs a command, and waits until it is done, asks something, or takes long. The keys typed
    * wait too, which are what answers a dialog, so the line cannot wait for that.
    * </summary>
    * <param name="command">The command.</param>
    * <param name="arguments">Its arguments.</param>
    * <returns>Why it failed; null when it did not, or goes on.</returns>
    */
    private async Task<ExMessage?> RunAsync(CommandDefinition command, CommandArguments arguments)
    {
        TaskCompletionSource asks = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using IDisposable subscription = events.Subscribe<WorkbenchChanged>(_ =>
        {
            if (context.GetValue(CommandDispatcher.DialogOpenKey) is true)
            {
                asks.TrySetResult();
            }
        });

        Task<CommandResult> run = dispatcher.ExecuteAsync(command.Id, arguments, CommandSource.CommandLine);
        if (!run.IsCompleted)
        {
            await Task.WhenAny(run, asks.Task, Task.Delay(Patience));
        }

        return run.IsCompleted && await run is { Succeeded: false } result ? ExMessage.Error(result.Message ?? $"{command.DisplayName} was canceled.") : null;
    }

    /**
    * <summary>
    * Finds the command of a second word. Without one it is that of the same name as the first
    * word, the one that opens or shows something, or the only one.
    * </summary>
    * <param name="group">The first word.</param>
    * <param name="typed">The second word, or its start, in any case.</param>
    * <returns>The command, or why there is none.</returns>
    */
    private (CommandDefinition? Command, string? Error) Choose(string group, string typed)
    {
        CommandDefinition[] all = [.. OfGroup(group)];
        CommandDefinition? Named(string name)
        {
            return all.FirstOrDefault(command => string.Equals(Split(command.Id).Name, name, StringComparison.OrdinalIgnoreCase));
        }

        if (typed.Length == 0)
        {
            CommandDefinition? usual = all.Length == 1 ? all[0] : Usual.Prepend(group).Select(Named).FirstOrDefault(command => command is not null);
            return (usual, usual is null ? $"Argument required: {List(all)}" : null);
        }

        CommandDefinition[] matching = [.. all.Where(command => Split(command.Id).Name.StartsWith(typed, StringComparison.OrdinalIgnoreCase))];
        CommandDefinition? found = Named(typed) ?? (matching.Length == 1 ? matching[0] : null);
        return (found, found is not null ? null : matching.Length == 0 ? $"Not a command of :{group}: {typed}" : $"More than one command starts like that: {List(matching)}");
    }

    /**
    * <summary>
    * Lists commands by their second words.
    * </summary>
    * <param name="listed">The commands.</param>
    * <returns>The words.</returns>
    */
    private static string List(IEnumerable<CommandDefinition> listed)
    {
        return string.Join(", ", listed.Select(command => Split(command.Id).Name));
    }

    /**
    * <summary>
    * Reads the arguments of a command: in the order it has them, or as name=value. The last
    * one may have blanks when it is a text.
    * </summary>
    * <param name="command">The command.</param>
    * <param name="text">What is typed after its name.</param>
    * <returns>The arguments, as text, and what is wrong with them; null for nothing.</returns>
    */
    private static (CommandArguments Arguments, string? Error) ReadArguments(CommandDefinition command, string text)
    {
        Dictionary<string, object> values = new(StringComparer.Ordinal);
        for (string rest = text; rest.Length > 0;)
        {
            int end = rest.IndexOf(' ', StringComparison.Ordinal);
            string word = end < 0 ? rest : rest[..end];
            int equals = word.IndexOf('=', StringComparison.Ordinal);
            CommandParameter? named = equals <= 0 ? null : command.Parameters.FirstOrDefault(parameter => string.Equals(parameter.Name, word[..equals], StringComparison.OrdinalIgnoreCase));
            CommandParameter[] left = [.. command.Parameters.Where(parameter => !values.ContainsKey(parameter.Name))];
            if ((named ?? left.FirstOrDefault()) is not { } parameter || values.ContainsKey(parameter.Name))
            {
                return (CommandArguments.Empty, $"Trailing characters: {rest}");
            }

            string value = named is null ? rest : rest[(equals + 1)..];
            if (left.Length > 1 || parameter.Kind != CommandParameterKind.Text)
            {
                value = named is null ? word : word[(equals + 1)..];
                rest = end < 0 ? string.Empty : rest[end..].TrimStart();
            }
            else
            {
                rest = string.Empty;
            }

            values[parameter.Name] = value;
        }

        return (values.Count == 0 ? CommandArguments.Empty : new CommandArguments(values), null);
    }

    /**
    * <summary>
    * Selects whole lines, as V does, for a command that works on what is selected.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="range">The lines.</param>
    */
    private static void Select(Editor editor, ExRange range)
    {
        editor.SelectVisually(new Selection(editor.Text.GetLineStart(range.First - 1), editor.Text.GetLineStart(range.Last - 1), SelectionKind.Line));
    }
}

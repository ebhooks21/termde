/**
* CommandRegistry.cs
* Author: Eric Hooks, 2026
* Purpose: Holds every command by id, checking each one when it is registered (id form,
* title, parameters, and enablement condition) so mistakes surface at startup.
*/

using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;
using Termde.Core.Conditions;
using Termde.Sdk.Commands;

namespace Termde.Core.Commands;

/**
* <summary>
* <see cref="ICommandRegistry"/> implementation. It also keeps each command's parsed
* enablement condition for the dispatcher. Safe to use from any thread.
* </summary>
*/
public sealed partial class CommandRegistry : ICommandRegistry
{
    /** <summary>Guards the commands.</summary> */
    private readonly Lock _lock = new();

    /** <summary>The commands by id.</summary> */
    private readonly Dictionary<string, RegisteredCommand> _commands = new(StringComparer.Ordinal);

    /** <summary>The commands sorted for <see cref="Commands"/>; null when it must be rebuilt.</summary> */
    private CommandDefinition[]? _sorted;

    /** <inheritdoc/> */
    public IReadOnlyList<CommandDefinition> Commands
    {
        get
        {
            lock (_lock)
            {
                return _sorted ??= [.. _commands.Values
                    .Select(registered => registered.Definition)
                    .OrderBy(command => command.Category, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(command => command.Title, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(command => command.Id, StringComparer.Ordinal)];
            }
        }
    }

    /** <inheritdoc/> */
    public IDisposable Register(CommandDefinition command)
    {
        ArgumentNullException.ThrowIfNull(command);

        RegisteredCommand registered = new(command, Check(command));
        lock (_lock)
        {
            if (!_commands.TryAdd(command.Id, registered))
            {
                throw new InvalidOperationException($"A command with the id '{command.Id}' is already registered ({_commands[command.Id].Definition.DisplayName}).");
            }

            _sorted = null;
        }

        return new Registration(this, registered);
    }

    /** <inheritdoc/> */
    public bool TryGetCommand(string id, [NotNullWhen(true)] out CommandDefinition? command)
    {
        command = TryGetRegistered(id, out RegisteredCommand? registered) ? registered.Definition : null;
        return command is not null;
    }

    /**
    * <summary>
    * Finds a command with its parsed enablement condition.
    * </summary>
    * <param name="id">The command's id.</param>
    * <param name="registered">The command, or null.</param>
    * <returns>True when the command exists.</returns>
    */
    internal bool TryGetRegistered(string id, [NotNullWhen(true)] out RegisteredCommand? registered)
    {
        lock (_lock)
        {
            return _commands.TryGetValue(id, out registered);
        }
    }

    /**
    * <summary>
    * Checks a command before it is registered.
    * </summary>
    * <param name="command">The command.</param>
    * <returns>Its parsed enablement condition.</returns>
    * <exception cref="ArgumentException">The command is not valid.</exception>
    */
    private static Condition Check(CommandDefinition command)
    {
        if (!IsValidId(command.Id))
        {
            throw new ArgumentException(
                $"'{command.Id}' is not a valid command id: use two or more dot-separated words, each starting with a lowercase letter, such as 'file.save'.",
                nameof(command));
        }

        if (string.IsNullOrWhiteSpace(command.Title) || string.IsNullOrWhiteSpace(command.Category))
        {
            throw new ArgumentException($"The command '{command.Id}' needs a title and a category.", nameof(command));
        }

        if (command.Handler is null)
        {
            throw new ArgumentException($"The command '{command.Id}' has no handler.", nameof(command));
        }

        CheckParameters(command);

        try
        {
            return Condition.Parse(command.Enablement);
        }
        catch (ConditionSyntaxException exception)
        {
            throw new ArgumentException($"The enablement condition of the command '{command.Id}' is not valid: {exception.Message}", nameof(command), exception);
        }
    }

    /**
    * <summary>
    * Checks a command's parameters: valid names, used once, with a known type.
    * </summary>
    * <param name="command">The command.</param>
    * <exception cref="ArgumentException">A parameter is not valid.</exception>
    */
    private static void CheckParameters(CommandDefinition command)
    {
        if (command.Parameters is null)
        {
            throw new ArgumentException($"The command '{command.Id}' has a null parameter list.", nameof(command));
        }

        HashSet<string> names = new(StringComparer.Ordinal);
        foreach (CommandParameter? parameter in command.Parameters)
        {
            if (parameter?.Name is null || !ParameterNamePattern().IsMatch(parameter.Name))
            {
                throw new ArgumentException(
                    $"The command '{command.Id}' has a parameter named '{parameter?.Name}': use a lowercase letter followed by letters and digits.",
                    nameof(command));
            }

            if (!names.Add(parameter.Name))
            {
                throw new ArgumentException($"The command '{command.Id}' declares the parameter '{parameter.Name}' twice.", nameof(command));
            }

            if (!Enum.IsDefined(parameter.Kind))
            {
                throw new ArgumentException($"The parameter '{parameter.Name}' of the command '{command.Id}' has an unknown type ({parameter.Kind}).", nameof(command));
            }
        }
    }

    /**
    * <summary>
    * Removes a command, if it is still the one registered under its id.
    * </summary>
    * <param name="registered">The command.</param>
    */
    private void Remove(RegisteredCommand registered)
    {
        lock (_lock)
        {
            if (_commands.TryGetValue(registered.Definition.Id, out RegisteredCommand? current) && current == registered)
            {
                _commands.Remove(registered.Definition.Id);
                _sorted = null;
            }
        }
    }

    /**
    * <summary>
    * Checks the form of a command id: dot-separated words, at least two, each starting with
    * a lowercase letter and continuing with letters and digits.
    * </summary>
    * <param name="id">The id.</param>
    * <returns>True when the id has that form.</returns>
    */
    internal static bool IsValidId(string? id)
    {
        return id is not null && IdPattern().IsMatch(id);
    }

    /**
    * <summary>
    * The form of a command id: dot-separated words, at least two.
    * </summary>
    * <returns>The pattern.</returns>
    */
    [GeneratedRegex(@"^[a-z][A-Za-z0-9]*(\.[a-z][A-Za-z0-9]*)+$", RegexOptions.CultureInvariant)]
    private static partial Regex IdPattern();

    /**
    * <summary>
    * The form of a parameter name.
    * </summary>
    * <returns>The pattern.</returns>
    */
    [GeneratedRegex(@"^[a-z][A-Za-z0-9]*$", RegexOptions.CultureInvariant)]
    private static partial Regex ParameterNamePattern();

    /**
    * <summary>
    * Removes its command when disposed.
    * </summary>
    * <param name="registry">The registry.</param>
    * <param name="registered">The command.</param>
    */
    private sealed class Registration(CommandRegistry registry, RegisteredCommand registered) : IDisposable
    {
        /** <inheritdoc/> */
        public void Dispose()
        {
            registry.Remove(registered);
        }
    }
}

/**
* <summary>
* A registered command with its parsed enablement condition.
* </summary>
* <param name="Definition">The command.</param>
* <param name="Enablement">When it applies.</param>
*/
internal sealed record RegisteredCommand(CommandDefinition Definition, Condition Enablement);

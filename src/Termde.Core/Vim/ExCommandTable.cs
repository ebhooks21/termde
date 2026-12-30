/**
* ExCommandTable.cs
* Author: Eric Hooks, 2026
* Purpose: The commands of Vim mode's command line by name: reads a line, runs the command it
* names, and completes the line.
*/
namespace Termde.Core.Vim;

/**
* <summary>
* The commands of the command line. A line is a name, which may be shortened, and an argument;
* blanks and colons before the name are passed over, as in Vim.
* </summary>
*/
public sealed class ExCommandTable
{
    /** <summary>The commands, by name.</summary> */
    private readonly ExCommand[] _commands;

    /**
    * <summary>
    * Collects the commands.
    * </summary>
    * <param name="contributors">Who contributes them.</param>
    * <exception cref="InvalidOperationException">Two commands have the same name, or can be typed the same.</exception>
    */
    public ExCommandTable(IEnumerable<IExCommandContributor> contributors)
    {
        ArgumentNullException.ThrowIfNull(contributors);
        _commands = [.. contributors.SelectMany(contributor => contributor.GetExCommands()).OrderBy(command => command.Name, StringComparer.Ordinal)];
        for (int index = 0; index < _commands.Length; index++)
        {
            ExCommand command = _commands[index];
            string shortest = command.Name[..command.Shortest];
            if (_commands.Where((other, at) => at != index && other.IsNamed(shortest)).FirstOrDefault() is { } same)
            {
                throw new InvalidOperationException($":{shortest} is both :{command.Name} and :{same.Name}.");
            }
        }
    }

    /**
    * <summary>
    * Runs the command a line names.
    * </summary>
    * <param name="line">The line, without the colon before it.</param>
    * <returns>What it says; null for nothing. An empty line does nothing.</returns>
    */
    public Task<ExMessage?> RunAsync(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        Parts parts = Read(line);
        if (parts.Start == line.Length)
        {
            return Task.FromResult<ExMessage?>(null);
        }

        if (Find(parts.Name) is not { } command)
        {
            return Task.FromResult<ExMessage?>(ExMessage.Error($"Not an editor command: {line[parts.Start..].TrimEnd()}"));
        }

        return parts.HasBang
            ? Task.FromResult<ExMessage?>(ExMessage.Error($"No ! allowed: {command.Name}"))
            : command.Run(line[parts.Argument..].TrimEnd());
    }

    /**
    * <summary>
    * Finds what can complete a line: the name of a command, or else its argument.
    * </summary>
    * <param name="line">The line up to the cursor, without the colon before it.</param>
    * <returns>The choices.</returns>
    */
    public ExChoices Complete(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        Parts parts = Read(line);
        if (parts.Start + parts.Name.Length == line.Length)
        {
            return ExChoices.Of(parts.Start, _commands.Select(command => command.Name).Where(name => name.StartsWith(parts.Name, StringComparison.Ordinal)));
        }

        if (Find(parts.Name)?.Complete is not { } complete)
        {
            return ExChoices.None;
        }

        ExChoices choices = complete(line[parts.Argument..]);
        return choices with { Start = parts.Argument + choices.Start };
    }

    /**
    * <summary>
    * Splits a line in its parts.
    * </summary>
    * <param name="line">The line.</param>
    * <returns>The parts.</returns>
    */
    private static Parts Read(string line)
    {
        int start = 0;
        while (start < line.Length && (line[start] == ':' || char.IsWhiteSpace(line[start])))
        {
            start++;
        }

        // The name ends at the first character that is no letter, so :b2 is :b 2
        int end = start;
        while (end < line.Length && char.IsAsciiLetter(line[end]))
        {
            end++;
        }

        int argument = end;
        bool hasBang = end > start && end < line.Length && line[end] == '!';
        if (hasBang)
        {
            argument++;
        }

        while (argument < line.Length && char.IsWhiteSpace(line[argument]))
        {
            argument++;
        }

        return new Parts(start, line[start..end], hasBang, argument);
    }

    /**
    * <summary>
    * Finds a command by the name typed.
    * </summary>
    * <param name="typed">The name.</param>
    * <returns>The command; null when no command has it.</returns>
    */
    private ExCommand? Find(string typed)
    {
        return typed.Length == 0 ? null : Array.Find(_commands, command => command.IsNamed(typed));
    }

    /**
    * <summary>
    * The parts of a line.
    * </summary>
    * <param name="Start">Where the name starts, after blanks and colons.</param>
    * <param name="Name">The name typed; empty for none.</param>
    * <param name="HasBang">Whether ! is after the name.</param>
    * <param name="Argument">Where the argument starts.</param>
    */
    private readonly record struct Parts(int Start, string Name, bool HasBang, int Argument);
}

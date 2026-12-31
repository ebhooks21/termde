/**
* ExCommandTable.cs
* Author: Eric Hooks, 2026
* Purpose: The commands of Vim mode's command line by name: reads a line, runs the command it
* names, and completes the line.
*/
using System.Globalization;

namespace Termde.Core.Vim;

/**
* <summary>
* The commands of the command line. A line is a name, which may be shortened, and an argument;
* blanks and colons before the name are passed over, as in Vim.
* </summary>
*/
public sealed class ExCommandTable
{
    /** <summary>What is said of lines the text does not have.</summary> */
    internal const string InvalidRange = "Invalid range";

    /** <summary>The commands, by name.</summary> */
    private ExCommand[] _commands = [];

    /** <summary>The commands of termde, which have capital letters; null for none.</summary> */
    private readonly ExIdeCommands? _ide;

    /**
    * <summary>
    * Collects the commands.
    * </summary>
    * <param name="contributors">Who contributes them.</param>
    * <param name="ide">The commands of termde, for names with a capital letter; null for none.</param>
    * <exception cref="InvalidOperationException">Two commands have the same name, or can be typed the same.</exception>
    */
    public ExCommandTable(IEnumerable<IExCommandContributor> contributors, ExIdeCommands? ide = null)
    {
        ArgumentNullException.ThrowIfNull(contributors);
        _ide = ide;
        Add(contributors.SelectMany(contributor => contributor.GetExCommands()));
    }

    /**
    * <summary>
    * Adds commands.
    * </summary>
    * <param name="commands">The commands.</param>
    * <exception cref="InvalidOperationException">Two commands have the same name, or can be typed the same.</exception>
    */
    public void Add(IEnumerable<ExCommand> commands)
    {
        _commands = [.. _commands.Concat(commands).OrderBy(command => command.Name, StringComparer.OrdinalIgnoreCase)];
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
    * Reads the first command of a text, which ends where the command it names says.
    * </summary>
    * <param name="text">The text, without the colon before it.</param>
    * <returns>The command.</returns>
    */
    internal ExLine Read(string text)
    {
        return ExLine.Read(text, Find);
    }

    /**
    * <summary>
    * Runs the command a line names, when all that was typed with it is something it takes.
    * </summary>
    * <param name="line">The line.</param>
    * <param name="locate">Finds the lines typed before a command, or the cursor's, or says why it cannot. Only a command for lines asks.</param>
    * <returns>What it says; null for nothing.</returns>
    */
    internal Task<ExMessage?> RunAsync(ExLine line, Func<ExLine, (ExRange Range, string? Error)> locate)
    {
        if (Find(line.Name) is not { } command)
        {
            return Refuse($"Not an editor command: {line.Command}");
        }

        if (line.HasBang && !command.TakesBang)
        {
            return Refuse($"No ! allowed: {command.Name}");
        }

        ExCall call = new(line.ArgumentText) { HasBang = line.HasBang, Times = line.Times };
        string? error = null;
        switch (command.Range)
        {
            case ExRangeKind.None when line.Addresses.Count > 0:
                return Refuse($"No range allowed: {command.Name}");
            case ExRangeKind.Number when line.Addresses.Count > 0:
                if (line.Addresses is not [{ Parts: [{ Kind: ExAddressKind.Number } number] }])
                {
                    return Refuse(InvalidRange);
                }

                call = call with { Number = number.Amount };
                error = call.Argument.Length > 0 ? $"Trailing characters: {call.Argument}" : null;
                break;
            case ExRangeKind.Lines or ExRangeKind.File:
                (ExRange range, error) = locate(line);
                if (error is null)
                {
                    range = command.Range == ExRangeKind.File && !range.IsTyped ? range with { First = 1, Last = range.LineCount } : range;
                    (call, error) = Take(command, call, range);
                }
                else if (!command.NeedsFile && line.Addresses.Count == 0)
                {
                    // The cursor's line is only missing when no file is shown
                    error = null;
                }

                break;
        }

        if (error is null && command.Argument == ExArgument.Line)
        {
            (call, error) = TakeLine(call, locate);
        }

        error ??= command.Argument switch
        {
            ExArgument.None when call.Argument.Length > 0 => $"Trailing characters: {call.Argument}",
            ExArgument.Required when call.Argument.Length == 0 => "Argument required",
            _ => null,
        };
        return error is null ? command.Run(call) : Refuse(error);
    }

    /**
    * <summary>
    * Finds what can complete a text: the name of its last command, or else that one's argument.
    * </summary>
    * <param name="text">The text up to the cursor, without the colon before it.</param>
    * <returns>The choices.</returns>
    */
    public ExChoices Complete(string text)
    {
        ExLine line = Read(text);
        while (line.ReadNext() is { } next)
        {
            line = next;
        }

        if (line.Error is not null || line.IsInPattern)
        {
            return ExChoices.None;
        }

        if (line.NameEnd == text.Length)
        {
            return ExChoices.Of(line.Start, _commands.Select(command => command.Name).Concat(_ide?.GetNames() ?? []).Where(name => char.IsAsciiLetter(name[0]) && name.StartsWith(line.Name, StringComparison.Ordinal)));
        }

        if (Find(line.Name)?.Complete is not { } complete)
        {
            return ExChoices.None;
        }

        string typed = text[line.Argument..];
        ExChoices choices = complete(ExLine.Unescape(typed));

        // Where the part completed starts, counted with the backslashes the command did not see
        int start = 0;
        while (ExLine.Unescape(typed[..start]).Length < choices.Start || (start > 0 && typed.AsSpan(start - 1).StartsWith("\\|", StringComparison.Ordinal)))
        {
            start++;
        }

        return new ExChoices(line.Argument + start, [.. choices.Choices.Select(choice => choice with { Text = ExLine.Escape(choice.Text) })]);
    }

    /**
    * <summary>
    * Checks that a command can work on lines.
    * </summary>
    * <param name="range">The lines.</param>
    * <returns>Why it cannot; null when it can.</returns>
    */
    internal static string? Check(ExRange range)
    {
        return range.First < 0 || range.Last < 0 || range.First > range.LineCount || range.Last > range.LineCount ? InvalidRange
            : range.First > range.Last ? "Backwards range given"
            : null;
    }

    /**
    * <summary>
    * Gives a command its lines, with the count after its name.
    * </summary>
    * <param name="command">The command.</param>
    * <param name="call">What was typed with it.</param>
    * <param name="range">The lines typed before it, or the cursor's.</param>
    * <returns>What was typed, with the lines, or why it cannot be done.</returns>
    */
    private static (ExCall Call, string? Error) Take(ExCommand command, ExCall call, ExRange range)
    {
        if (Check(range) is { } error)
        {
            return (call, error);
        }

        // Line 0 is before the first, for the commands that put lines after one; for others it is the first
        range = range with { First = Math.Max(1, range.First), Last = Math.Max(1, range.Last) };
        if (command.TakesRegister && call.Argument.Length > 0 && call.Argument[0] is var register and not VimRegisters.Unnamed && !char.IsAsciiDigit(register) && VimRegisters.CanWrite(register))
        {
            call = call with { Register = register, Argument = call.Argument[1..].TrimStart() };
        }

        int digits = call.Argument.TakeWhile(char.IsAsciiDigit).Count();
        if (command.TakesCount && digits > 0)
        {
            int count = int.TryParse(call.Argument.AsSpan(0, digits), NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : int.MaxValue;
            if (count == 0)
            {
                return (call, "Positive count required");
            }

            range = range with { First = range.Last, Last = (int)Math.Min(range.LineCount, range.Last + (long)count - 1), IsTyped = true };
            call = call with { Argument = call.Argument[digits..].TrimStart() };
        }

        // What follows a quote is a comment, unless it can be an argument
        call = command.Argument == ExArgument.None && call.Argument.StartsWith('"') ? call with { Argument = string.Empty } : call;
        return (call with { Range = range }, null);
    }

    /**
    * <summary>
    * Gives a command the line that is its argument.
    * </summary>
    * <param name="call">What was typed with it.</param>
    * <param name="locate">Finds lines.</param>
    * <returns>What was typed, with the line, or why it cannot be done.</returns>
    */
    private static (ExCall Call, string? Error) TakeLine(ExCall call, Func<ExLine, (ExRange Range, string? Error)> locate)
    {
        ExLine typed = ExLine.Read(call.Argument);
        if (typed.Error is not null)
        {
            return (call, typed.Error);
        }

        if (typed.Addresses is not [{ Parts.Count: > 0 }, ..])
        {
            return (call, InvalidRange);
        }

        if (typed.Addresses.Count > 1 || !typed.IsEmpty)
        {
            return (call, $"Trailing characters: {call.Argument}");
        }

        (ExRange range, string? error) = locate(typed);
        error ??= range.Last < 0 || range.Last > range.LineCount ? InvalidRange : null;
        return (call with { Line = range.Last }, error);
    }

    /**
    * <summary>
    * Says why a command does not run.
    * </summary>
    * <param name="error">Why.</param>
    * <returns>A task that is done.</returns>
    */
    private static Task<ExMessage?> Refuse(string error)
    {
        return Task.FromResult<ExMessage?>(ExMessage.Error(error));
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
        return typed.Length == 0 ? null : Array.Find(_commands, command => command.IsNamed(typed)) ?? _ide?.Find(typed);
    }
}

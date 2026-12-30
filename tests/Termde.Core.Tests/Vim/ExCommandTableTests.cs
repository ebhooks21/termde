/**
* ExCommandTableTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the table of the command line's commands: how a line is read, which
* command a shortened name is, and what completes a line.
*/
using Termde.Core.Vim;

namespace Termde.Core.Tests.Vim;

/**
* <summary>
* Tests for <see cref="ExCommandTable"/>.
* </summary>
*/
public sealed class ExCommandTableTests
{
    /** <summary>The commands :earlier, whose shortest is ea, and :edit, whose shortest is e; each says its name and argument; and others that take more than an argument.</summary> */
    private readonly ExCommandTable _table = new([new Contributor(
        Command("edit", 1),
        Command("earlier", 2),
        Command("lines", 1) with { Range = ExRangeKind.Lines, TakesBang = true, TakesCount = true, Argument = ExArgument.None },
        Command("move", 1) with { Range = ExRangeKind.Lines },
        Command("number", 1) with { Range = ExRangeKind.Number },
        Command("need", 2) with
        {
            Argument = ExArgument.Required,
            Complete = argument => ExChoices.Of(argument.LastIndexOfAny([' ', '|']) + 1, [argument[(argument.LastIndexOfAny([' ', '|']) + 1)..] + "1", argument[(argument.LastIndexOfAny([' ', '|']) + 1)..] + "2"]),
        })]);

    /** <summary>A line is a name, which may be shortened, and an argument, after any blanks and colons.</summary> */
    [Theory]
    [InlineData("edit a b", "edit(a b)")]
    [InlineData("e", "edit()")]
    [InlineData("ea x ", "earlier(x)")]
    [InlineData(" : :e  x", "edit(x)")]
    [InlineData("e2", "edit(2)")]
    [InlineData("e/tmp", "edit(/tmp)")]
    [InlineData("e a\\|b|e c", "edit(a|b)")]
    [InlineData("e a\"b", "edit(a\"b)")]
    public async Task ACommandGetsItsArgument(string line, string expected)
    {
        Assert.Equal(expected, (await RunAsync(line))?.Text);
    }

    /** <summary>A line that names no command, or has a ! after it, is an error.</summary> */
    [Theory]
    [InlineData("editor x", "Not an editor command: editor x")]
    [InlineData(":x", "Not an editor command: x")]
    [InlineData("2,3zz a | e", "Not an editor command: zz a")]
    [InlineData("%+1", "Not an editor command: +1")]
    [InlineData("2e x", "No range allowed: edit")]
    [InlineData("e! x", "No ! allowed: edit")]
    public async Task ALineThatCannotRunSaysWhy(string line, string expected)
    {
        Assert.Equal(ExMessage.Error(expected), await RunAsync(line));
    }

    /** <summary>A name is completed until something follows it, and then the argument, from where it starts.</summary> */
    [Theory]
    [InlineData("", 0, "earlier edit lines move need number")]
    [InlineData(" :e", 2, "earlier edit")]
    [InlineData("ed", 0, "edit")]
    [InlineData("x", 0, "")]
    [InlineData("e a", 2, "a1 a2")]
    [InlineData("e ", 2, "1 2")]
    [InlineData("x a", 0, "")]
    [InlineData("'<,'>ed", 5, "edit")]
    [InlineData("/a|b/,3 e a", 10, "a1 a2")]
    [InlineData("/ed", 0, "")]
    [InlineData("'", 0, "")]
    [InlineData("e a|ed", 4, "edit")]
    [InlineData("e a\\|", 2, "a\\|1 a\\|2")]
    [InlineData("need a\\|b c", 10, "c1 c2")]
    [InlineData("need a\\|b", 8, "b1 b2")]
    public void ALineIsCompleted(string line, int start, string expected)
    {
        ExChoices choices = _table.Complete(line);

        Assert.Equal(expected, string.Join(' ', choices.Choices.Select(choice => choice.Text)));
        Assert.Equal(start, choices.Start);
    }

    /** <summary>A command that takes lines gets them, with the count after its name from the last of them.</summary> */
    [Theory]
    [InlineData("l", 4, 4, "lines() 4-4 of 9")]
    [InlineData("2,3l!", 2, 3, "lines()! 2-3 of 9 typed")]
    [InlineData("0l", 0, 0, "lines() 1-1 of 9 typed")]
    [InlineData("l3", 4, 4, "lines() 4-6 of 9 typed")]
    [InlineData("2,3l 2", 2, 3, "lines() 3-4 of 9 typed")]
    [InlineData("l 99", 4, 4, "lines() 4-9 of 9 typed")]
    [InlineData("l 99999999999", 4, 4, "lines() 4-9 of 9 typed")]
    [InlineData("m 3", 4, 4, "move(3) 4-4 of 9")]
    [InlineData("l 0", 4, 4, "Positive count required")]
    [InlineData("l 2 x", 4, 4, "Trailing characters: x")]
    [InlineData("l x", 4, 4, "Trailing characters: x")]
    [InlineData("5,2l", 5, 2, "Backwards range given")]
    [InlineData("2,10l", 2, 10, "Invalid range")]
    [InlineData("-9l", -1, -1, "Invalid range")]
    [InlineData("m!", 4, 4, "No ! allowed: move")]
    public async Task ACommandGetsItsLines(string line, int first, int last, string expected)
    {
        ExLine read = ExLine.Read(line);

        Assert.Equal(expected, (await _table.RunAsync(read, () => (new ExRange(first, last, 9, read.Addresses.Count > 0), null)))?.Text);
    }

    /** <summary>Lines that cannot be found are why the command does not run.</summary> */
    [Fact]
    public async Task LinesNotFoundAreSaid()
    {
        Assert.Equal(ExMessage.Error("No such line"), await _table.RunAsync(ExLine.Read("'al"), () => (default, "No such line")));
    }

    /** <summary>A command that takes a number gets it from before its name, instead of an argument.</summary> */
    [Theory]
    [InlineData("3n", "number() #3")]
    [InlineData("n 3", "number(3)")]
    [InlineData("3n a", "Trailing characters: a")]
    [InlineData("2,3n", "Invalid range")]
    [InlineData(".n", "Invalid range")]
    [InlineData("3+1n", "Invalid range")]
    [InlineData("nee", "Argument required")]
    public async Task ACommandGetsItsNumber(string line, string expected)
    {
        Assert.Equal(expected, (await RunAsync(line))?.Text);
    }

    /** <summary>Two commands that can be typed the same are refused.</summary> */
    [Fact]
    public void NamesMustBeTold()
    {
        ExCommand edit = Command("edit", 1);

        Assert.Throws<InvalidOperationException>(() => new ExCommandTable([new Contributor(edit, Command("earlier", 1))]));
        Assert.Throws<InvalidOperationException>(() => new ExCommandTable([new Contributor(edit), new Contributor(edit)]));
    }

    /**
    * <summary>
    * Runs a line whose command must not ask for lines.
    * </summary>
    * <param name="line">The line.</param>
    * <returns>What it says.</returns>
    */
    private Task<ExMessage?> RunAsync(string line)
    {
        return _table.RunAsync(ExLine.Read(line), () => throw new InvalidOperationException("No lines are asked for."));
    }

    /**
    * <summary>
    * Makes a command that says its name and argument, and completes an argument with 1 and 2.
    * </summary>
    * <param name="name">Its name.</param>
    * <param name="shortest">The fewest characters of it.</param>
    * <returns>The command.</returns>
    */
    private static ExCommand Command(string name, int shortest)
    {
        return new ExCommand
        {
            Name = name,
            Shortest = shortest,
            Run = call => Task.FromResult<ExMessage?>(new ExMessage($"{name}({call.Argument}){(call.HasBang ? "!" : "")}{(call.Number is { } number ? $" #{number}" : "")}"
                + (call.Range == default ? "" : $" {call.Range.First}-{call.Range.Last} of {call.Range.LineCount}{(call.Range.IsTyped ? " typed" : "")}"))),
            Complete = argument => ExChoices.Of(0, [argument + "1", argument + "2"]),
        };
    }

    /**
    * <summary>
    * Contributes some commands.
    * </summary>
    * <param name="commands">The commands.</param>
    */
    private sealed class Contributor(params ExCommand[] commands) : IExCommandContributor
    {
        /** <inheritdoc/> */
        public IEnumerable<ExCommand> GetExCommands()
        {
            return commands;
        }
    }
}

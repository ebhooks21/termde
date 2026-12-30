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
    /** <summary>The commands :earlier, whose shortest is ea, and :edit, whose shortest is e; each says its name and argument.</summary> */
    private readonly ExCommandTable _table = new([new Contributor(Command("edit", 1), Command("earlier", 2))]);

    /** <summary>A line is a name, which may be shortened, and an argument, after any blanks and colons.</summary> */
    [Theory]
    [InlineData("edit a b", "edit(a b)")]
    [InlineData("e", "edit()")]
    [InlineData("ea x ", "earlier(x)")]
    [InlineData(" : :e  x", "edit(x)")]
    [InlineData("e2", "edit(2)")]
    [InlineData("e/tmp", "edit(/tmp)")]
    [InlineData("", null)]
    [InlineData(" : ", null)]
    public async Task ACommandGetsItsArgument(string line, string? expected)
    {
        Assert.Equal(expected, (await _table.RunAsync(line))?.Text);
    }

    /** <summary>A line that names no command, or has a ! after it, is an error.</summary> */
    [Theory]
    [InlineData("editor x", "Not an editor command: editor x")]
    [InlineData(":x", "Not an editor command: x")]
    [InlineData("5", "Not an editor command: 5")]
    [InlineData("e! x", "No ! allowed: edit")]
    public async Task ALineThatCannotRunSaysWhy(string line, string expected)
    {
        Assert.Equal(ExMessage.Error(expected), await _table.RunAsync(line));
    }

    /** <summary>A name is completed until something follows it, and then the argument, from where it starts.</summary> */
    [Theory]
    [InlineData("", 0, "earlier edit")]
    [InlineData(" :e", 2, "earlier edit")]
    [InlineData("ed", 0, "edit")]
    [InlineData("x", 0, "")]
    [InlineData("e a", 2, "a1 a2")]
    [InlineData("e ", 2, "1 2")]
    [InlineData("x a", 0, "")]
    public void ALineIsCompleted(string line, int start, string expected)
    {
        ExChoices choices = _table.Complete(line);

        Assert.Equal(expected, string.Join(' ', choices.Choices.Select(choice => choice.Text)));
        Assert.Equal(start, choices.Start);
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
            Run = argument => Task.FromResult<ExMessage?>(new ExMessage($"{name}({argument})")),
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

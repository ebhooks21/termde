/**
* ExCommand.cs
* Author: Eric Hooks, 2026
* Purpose: A command of Vim mode's command line, such as :edit: its name, how short it may be
* typed, what completes its argument, what it does, and what it says.
*/
namespace Termde.Core.Vim;

/**
* <summary>
* What a command says in the command line when it is done.
* </summary>
* <param name="Text">The text, on one line.</param>
* <param name="IsError">Whether it says why the command did not do what it should, which also ends a macro.</param>
*/
public sealed record ExMessage(string Text, bool IsError = false)
{
    /**
    * <summary>
    * Says why a command did not do what it should.
    * </summary>
    * <param name="text">Why.</param>
    * <returns>The message.</returns>
    */
    public static ExMessage Error(string text)
    {
        return new ExMessage(text, IsError: true);
    }
}

/**
* <summary>
* One of the texts that can complete what is typed.
* </summary>
* <param name="Text">What takes the place of the part completed.</param>
* <param name="Title">How it is shown among the others, such as a path's last name.</param>
*/
public sealed record ExChoice(string Text, string Title);

/**
* <summary>
* What can complete a text, up to its end.
* </summary>
* <param name="Start">Where the part completed starts.</param>
* <param name="Choices">What it can become, in the order to offer them; empty for nothing.</param>
*/
public sealed record ExChoices(int Start, IReadOnlyList<ExChoice> Choices)
{
    /** <summary>Nothing completes the text.</summary> */
    public static ExChoices None { get; } = new(0, []);

    /**
    * <summary>
    * Offers words that are shown as they are written.
    * </summary>
    * <param name="start">Where the part completed starts.</param>
    * <param name="words">The words.</param>
    * <returns>The choices.</returns>
    */
    public static ExChoices Of(int start, IEnumerable<string> words)
    {
        return new ExChoices(start, [.. words.Select(word => new ExChoice(word, word))]);
    }
}

/**
* <summary>
* A command of the command line. It runs on the editor's loop, where its task goes on after
* each wait. The keys typed after it wait until it is done, so it must not wait for a dialog
* they would answer.
* </summary>
*/
public sealed record ExCommand
{
    /** <summary>The whole name, such as "edit".</summary> */
    public required string Name { get; init; }

    /** <summary>The fewest characters of the name that are enough, such as 1 for ":e".</summary> */
    public required int Shortest { get; init; }

    /** <summary>What it does with the argument, which is empty when none was typed. Its result is what it says; null for nothing.</summary> */
    public required Func<string, Task<ExMessage?>> Run { get; init; }

    /** <summary>What can complete the argument typed so far; null when nothing does.</summary> */
    public Func<string, ExChoices>? Complete { get; init; }

    /**
    * <summary>
    * Whether a name typed is this command's: the start of its own, and long enough.
    * </summary>
    * <param name="typed">The name typed.</param>
    * <returns>True when it is.</returns>
    */
    public bool IsNamed(string typed)
    {
        ArgumentNullException.ThrowIfNull(typed);
        return typed.Length >= Shortest && Name.StartsWith(typed, StringComparison.Ordinal);
    }
}

/**
* <summary>
* Contributes commands to the command line.
* </summary>
*/
public interface IExCommandContributor
{
    /**
    * <summary>
    * The commands.
    * </summary>
    * <returns>The commands.</returns>
    */
    IEnumerable<ExCommand> GetExCommands();
}

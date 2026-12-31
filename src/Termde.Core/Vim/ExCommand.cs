/**
* ExCommand.cs
* Author: Eric Hooks, 2026
* Purpose: A command of Vim mode's command line, such as :edit: its name, how short it may be
* typed, what may be typed with it, what completes its argument, what it does, and what it says.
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

/** <summary>What the lines typed before a command are to it.</summary> */
public enum ExRangeKind
{
    /** <summary>Nothing: it takes none.</summary> */
    None,

    /** <summary>A number, such as that of an open file in ":3b".</summary> */
    Number,

    /** <summary>The lines it works on; without any, the cursor's.</summary> */
    Lines,

    /** <summary>The lines it works on; without any, all of them.</summary> */
    File,
}

/** <summary>Whether a command takes an argument.</summary> */
public enum ExArgument
{
    /** <summary>It may have one.</summary> */
    Optional,

    /** <summary>It has none.</summary> */
    None,

    /** <summary>It needs one.</summary> */
    Required,

    /** <summary>It needs a line, typed as the lines before a command are, which may be 0 for before the first.</summary> */
    Line,
}

/**
* <summary>
* The lines a command is for.
* </summary>
* <param name="First">The first line, from 1.</param>
* <param name="Last">The last line.</param>
* <param name="LineCount">How many lines the text has.</param>
* <param name="IsTyped">Whether they were typed, and are not only the cursor's.</param>
*/
public readonly record struct ExRange(int First, int Last, int LineCount, bool IsTyped);

/**
* <summary>
* What was typed with a command.
* </summary>
* <param name="Argument">The argument; empty when none was typed.</param>
*/
public sealed record ExCall(string Argument)
{
    /** <summary>Whether ! was typed after the name.</summary> */
    public bool HasBang { get; init; }

    /** <summary>The number typed before it, for a command that takes one; null for none.</summary> */
    public int? Number { get; init; }

    /** <summary>The lines it is for, when it takes any.</summary> */
    public ExRange Range { get; init; }

    /** <summary>The register typed after the name, for a command that takes one; null for none.</summary> */
    public char? Register { get; init; }

    /** <summary>The line that is its argument, from 1, or 0 for before the first, when it takes one.</summary> */
    public int Line { get; init; }

    /** <summary>How often a name that is a sign was typed, such as 2 for "&gt;&gt;".</summary> */
    public int Times { get; init; } = 1;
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

    /** <summary>What the lines typed before it are to it.</summary> */
    public ExRangeKind Range { get; init; }

    /** <summary>Whether a command for lines needs a file; without one, it otherwise runs with no lines, unless some were typed.</summary> */
    public bool NeedsFile { get; init; } = true;

    /** <summary>Whether ! may follow the name.</summary> */
    public bool TakesBang { get; init; }

    /** <summary>Whether a number after the name is how many lines it is for, from the last one typed before it.</summary> */
    public bool TakesCount { get; init; }

    /** <summary>Whether a register may follow the name, before the count.</summary> */
    public bool TakesRegister { get; init; }

    /** <summary>Whether it takes an argument, other than the register and the count.</summary> */
    public ExArgument Argument { get; init; }

    /**
    * <summary>
    * Finds where the argument ends, for a command to which not every | is the start of the next
    * one, such as in a pattern: from what was typed and the argument's start, to its end. The
    * argument then is as typed, blanks at its end and backslashes before a | included. Null for
    * a command that ends at the first | without a backslash.
    * </summary>
    */
    public Func<string, int, int>? FindEnd { get; init; }

    /** <summary>What it does with what was typed. Its result is what it says; null for nothing.</summary> */
    public required Func<ExCall, Task<ExMessage?>> Run { get; init; }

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

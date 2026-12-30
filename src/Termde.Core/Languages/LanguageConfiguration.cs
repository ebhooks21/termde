/**
* LanguageConfiguration.cs
* Author: Eric Hooks, 2026
* Purpose: What a language's language-configuration.json says, as VS Code reads it: its
* comments, its brackets, the pairs typed together (with the kinds of text each is not paired
* in), the characters before which pairing happens, the pairs that go around a selection, and
* how lines are indented: patterns that indent the next line or outdent the current one, and
* rules for Enter. The editor's typing help follows it for files of the language.
*/

using System.Text.RegularExpressions;
using Termde.Sdk.Syntax;

namespace Termde.Core.Languages;

/**
* <summary>
* Two strings that go together, such as a bracket and the one that closes it.
* </summary>
* <param name="Open">The opening string, such as "{".</param>
* <param name="Close">The closing string, such as "}".</param>
*/
public sealed record CharacterPair(string Open, string Close);

/**
* <summary>
* A pair typed together: typing <paramref name="Open"/> adds <paramref name="Close"/> after
* the cursor, except in the kinds of text listed in <paramref name="NotIn"/>.
* </summary>
* <param name="Open">What is typed, such as "(", or the start of a documentation comment.</param>
* <param name="Close">What is added, such as ")", or the end of the comment.</param>
* <param name="NotIn">The kinds of text it is not paired in, such as strings and comments for a quote.</param>
*/
public sealed record AutoClosingPair(string Open, string Close, IReadOnlyList<SyntaxKind> NotIn)
{
    /**
    * <summary>
    * Whether the pair is a quote's: it closes with a single quote character, so
    * <c>editor.auto-close-quotes</c> turns it on and off rather than
    * <c>editor.auto-close-brackets</c>.
    * </summary>
    */
    public bool IsQuote => Close is "\"" or "'" or "`";
}

/**
* <summary>
* How Enter indents the new line when a rule applies.
* </summary>
*/
public enum IndentAction
{
    /** <summary>As the line it breaks.</summary> */
    None,

    /** <summary>One level more than the line it breaks.</summary> */
    Indent,

    /** <summary>One level more, and the text after the cursor goes on a line after it, as the line it breaks: Enter between brackets. With text to add, no level more, as in VS Code.</summary> */
    IndentOutdent,

    /** <summary>One level less than the line it breaks.</summary> */
    Outdent,
}

/**
* <summary>
* What Enter does when a rule applies.
* </summary>
* <param name="Indent">How the new line is indented.</param>
* <param name="AppendText">Text added after the new line's indentation, before the cursor, such as " * " in a block comment.</param>
* <param name="RemoveText">How many cells of indentation the new line gives up.</param>
*/
public sealed record EnterAction(IndentAction Indent, string AppendText, int RemoveText);

/**
* <summary>
* A rule for Enter (<c>onEnterRules</c>): when the text before the cursor matches, and the
* text after it and the line above match the patterns given, Enter does the action.
* </summary>
* <param name="BeforeText">What the line's text before the cursor matches.</param>
* <param name="AfterText">What the line's text after the cursor matches; null for anything.</param>
* <param name="PreviousLineText">What the line above matches; null for anything.</param>
* <param name="Action">What Enter does.</param>
*/
public sealed record OnEnterRule(Regex BeforeText, Regex? AfterText, Regex? PreviousLineText, EnterAction Action);

/**
* <summary>
* A language's indentation patterns (<c>indentationRules</c>), each null when not given.
* </summary>
* <param name="Increase">A line that matches indents the lines after it one level more, such as one ending in "{".</param>
* <param name="Decrease">A line that matches is one level less indented than the lines before it, such as one starting with "}".</param>
* <param name="IndentNextLine">A line that matches indents only the next line one level more, such as an "if" without braces.</param>
* <param name="UnIndentedLine">A line that matches is left out when working out indentation.</param>
*/
public sealed record IndentationRules(Regex? Increase, Regex? Decrease, Regex? IndentNextLine, Regex? UnIndentedLine);

/**
* <summary>
* A language's configuration: what its <c>language-configuration.json</c> says that termde
* uses. Word patterns are not read yet, nor is folding but for whether indentation matters.
* </summary>
*/
public sealed record LanguageConfiguration
{
    /** <summary>How long a configuration's pattern may take on one line before it counts as not matching.</summary> */
    public static readonly TimeSpan MatchTimeout = TimeSpan.FromMilliseconds(100);

    /** <summary>A configuration that says nothing.</summary> */
    public static LanguageConfiguration Empty { get; } = new();

    /** <summary>What starts a comment to the end of the line, such as "//"; null when the language has none.</summary> */
    public string? LineComment { get; init; }

    /** <summary>What starts and ends a block comment, such as C's; null when the language has none.</summary> */
    public CharacterPair? BlockComment { get; init; }

    /** <summary>The brackets, which are matched, and which indent the line after an opening one.</summary> */
    public IReadOnlyList<CharacterPair> Brackets { get; init; } = [];

    /** <summary>The pairs typed together; the brackets when the file does not list them.</summary> */
    public IReadOnlyList<AutoClosingPair> AutoClosingPairs { get; init; } = [];

    /** <summary>The characters before which a pair is typed together; null for the editor's own.</summary> */
    public string? AutoCloseBefore { get; init; }

    /** <summary>The pairs that go around a selection when the opening one is typed; the auto-closing pairs when the file does not list them.</summary> */
    public IReadOnlyList<CharacterPair> SurroundingPairs { get; init; } = [];

    /** <summary>The indentation patterns; null when the language has none.</summary> */
    public IndentationRules? IndentationRules { get; init; }

    /** <summary>Whether indentation says what belongs together, as in Python and YAML (<c>folding.offSide</c>), so lines cannot be indented again from their text.</summary> */
    public bool IndentationMatters { get; init; }

    /** <summary>The rules for Enter, the first that applies winning.</summary> */
    public IReadOnlyList<OnEnterRule> OnEnterRules { get; init; } = [];

    /**
    * <summary>
    * Whether text matches a configuration's pattern, a pattern that takes too long counting
    * as not matching.
    * </summary>
    * <param name="pattern">The pattern.</param>
    * <param name="text">The text.</param>
    * <returns>True when it matches.</returns>
    */
    public static bool Matches(Regex pattern, string text)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        ArgumentNullException.ThrowIfNull(text);
        try
        {
            return pattern.IsMatch(text);
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }
}

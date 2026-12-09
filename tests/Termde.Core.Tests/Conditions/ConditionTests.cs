/**
* ConditionTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the condition language: truthiness, comparisons, operators and their
* precedence, quoting, and the error messages for invalid conditions.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Termde.Core.Conditions;
using Termde.Core.Context;
using Termde.Core.Events;

namespace Termde.Core.Tests.Conditions;

/**
* <summary>
* Tests for <see cref="Condition"/>, evaluated against a fixed set of context keys.
* </summary>
*/
public sealed class ConditionTests
{
    /** <summary>The context: editorFocus = true, vimMode = false, projectType = "dotnet", tabCount = 3, emptyText = "", zero = 0.</summary> */
    private readonly ContextKeys _context = new(new EventBus(NullLogger<EventBus>.Instance));

    /**
    * <summary>
    * Sets up the context keys.
    * </summary>
    */
    public ConditionTests()
    {
        _context.SetValue("editorFocus", true);
        _context.SetValue("vimMode", false);
        _context.SetValue("projectType", "dotnet");
        _context.SetValue("tabCount", 3);
        _context.SetValue("emptyText", string.Empty);
        _context.SetValue("zero", 0);
        _context.SetValue("language", "c#");
        _context.SetValue("git.branch", "main");
    }

    /**
    * <summary>
    * Conditions evaluate as the language describes.
    * </summary>
    * <param name="text">The condition.</param>
    * <param name="expected">Its value in the test context.</param>
    */
    [Theory]
    [InlineData("editorFocus", true)]
    [InlineData("vimMode", false)]
    [InlineData("missingKey", false)]
    [InlineData("projectType", true)]
    [InlineData("emptyText", false)]
    [InlineData("tabCount", true)]
    [InlineData("zero", false)]
    [InlineData("!vimMode", true)]
    [InlineData("!!editorFocus", true)]
    [InlineData("editorFocus && !vimMode", true)]
    [InlineData("editorFocus && vimMode", false)]
    [InlineData("vimMode || editorFocus", true)]
    [InlineData("vimMode || missingKey", false)]
    [InlineData("vimMode && editorFocus || true", true)]
    [InlineData("true || vimMode && false", true)]
    [InlineData("(true || vimMode) && false", false)]
    [InlineData("!(vimMode || missingKey)", true)]
    [InlineData("projectType == dotnet", true)]
    [InlineData("projectType == node", false)]
    [InlineData("projectType != node", true)]
    [InlineData("projectType==dotnet&&editorFocus", true)]
    [InlineData("tabCount == 3", true)]
    [InlineData("editorFocus == true", true)]
    [InlineData("vimMode == false", true)]
    [InlineData("missingKey == ''", false)]
    [InlineData("missingKey != anything", true)]
    [InlineData("language == 'c#'", true)]
    [InlineData("language == \"c#\"", true)]
    [InlineData("git.branch == main", true)]
    [InlineData("  editorFocus  ", true)]
    [InlineData("", true)]
    [InlineData("   ", true)]
    [InlineData("false", false)]
    public void EvaluatesAsDescribed(string text, bool expected)
    {
        Assert.Equal(expected, Condition.Parse(text).Evaluate(_context));
    }

    /**
    * <summary>
    * A quoted value can contain the quote itself, escaped with a backslash, and operator
    * characters.
    * </summary>
    */
    [Fact]
    public void QuotedValuesKeepSpecialCharacters()
    {
        _context.SetValue("title", "it's (a && b)");

        Assert.True(Condition.Parse(@"title == 'it\'s (a && b)'").Evaluate(_context));
    }

    /**
    * <summary>
    * Conditions are evaluated against the current values, not the values when they were parsed.
    * </summary>
    */
    [Fact]
    public void EvaluationFollowsTheContext()
    {
        Condition condition = Condition.Parse("vimMode");

        Assert.False(condition.Evaluate(_context));
        _context.SetValue("vimMode", true);
        Assert.True(condition.Evaluate(_context));
    }

    /**
    * <summary>
    * Invalid conditions are rejected with the problem and its column.
    * </summary>
    * <param name="text">The condition.</param>
    * <param name="position">The expected position, counted from 0.</param>
    * <param name="messageStart">The expected start of the message.</param>
    */
    [Theory]
    [InlineData("editorFocus &&", 14, "Expected a context key, '!', or '(', but found 'end of condition'")]
    [InlineData("editorFocus & vimMode", 12, "Expected '&&'")]
    [InlineData("editorFocus | vimMode", 12, "Expected '||'")]
    [InlineData("projectType = dotnet", 12, "Expected '=='")]
    [InlineData("(editorFocus", 12, "Expected ')' to close the '(' at column 1")]
    [InlineData("editorFocus)", 11, "Unexpected ')'")]
    [InlineData("editorFocus vimMode", 12, "Unexpected 'vimMode'")]
    [InlineData("projectType ==", 14, "Expected a value to compare 'projectType' with")]
    [InlineData("language == 'c#", 12, "The value starting with ' has no closing '")]
    [InlineData("3d == yes", 0, "'3d' is not a valid context key")]
    [InlineData("!", 1, "Expected a context key")]
    public void InvalidConditionsAreExplained(string text, int position, string messageStart)
    {
        ConditionSyntaxException exception = Assert.Throws<ConditionSyntaxException>(() => Condition.Parse(text));

        Assert.Equal(position, exception.Position);
        Assert.Equal(text, exception.Condition);
        Assert.StartsWith(messageStart, exception.Message, StringComparison.Ordinal);
        Assert.Contains($"at column {position + 1}", exception.Message, StringComparison.Ordinal);
    }

    /**
    * <summary>
    * A condition remembers its text; the empty condition is the shared "always" condition.
    * </summary>
    */
    [Fact]
    public void KeepsItsText()
    {
        Assert.Equal("editorFocus && !vimMode", Condition.Parse("editorFocus && !vimMode").ToString());
        Assert.Same(Condition.Always, Condition.Parse(null));
        Assert.Same(Condition.Always, Condition.Parse(" "));
    }
}

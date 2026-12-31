/**
* MarkdownTextTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests turning Markdown into lines to read.
*/

using Termde.Core.Text;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.Text;

/**
* <summary>
* Tests for <see cref="MarkdownText"/>.
* </summary>
*/
public sealed class MarkdownTextTests
{
    /**
    * <summary>
    * Marks go, paragraphs are joined, and code and lists keep their lines.
    * </summary>
    * <param name="markdown">The Markdown.</param>
    * <param name="expected">The lines.</param>
    */
    [Theory]
    [InlineData("one\ntwo\n\n\n\nthree\n", "one two||three")]
    [InlineData("**bold** *slanted* `a*b*c` a_b_c 2 * 3 * 4", "bold slanted a*b*c a_b_c 2 * 3 * 4")]
    [InlineData("a\\.b \\<c\\> x&nbsp;y &lt;T&gt; \\d", "a.b <c> x y <T> \\d")]
    [InlineData("See [the `docs`](https://example.com/a_b) and [this][1].", "See the docs and this.")]
    [InlineData("text\n```csharp\nint  *a* = 1;\n\n  b();\n```\nmore", "text|int  *a* = 1;||  b();|more")]
    [InlineData("- one\n- two\n  goes on\n1. three", "- one|- two goes on|1. three")]
    [InlineData("a  \nb\\\nc", "a|b|c")]
    [InlineData("", "")]
    public void MarksGo(string markdown, string expected)
    {
        Assert.Equal(expected, string.Join('|', MarkdownText.ToLines(markdown).Select(line => string.Concat(line.Spans.Select(span => span.Text)))));
    }

    /** <summary>A heading has its own style.</summary> */
    [Fact]
    public void AHeadingIsStyled()
    {
        Assert.Equal(new StyledSpan("Examples", StyleTokens.Heading), Assert.Single(MarkdownText.ToLines("# Examples #")[0].Spans));
    }
}

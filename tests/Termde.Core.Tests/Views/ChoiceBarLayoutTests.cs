/**
* ChoiceBarLayoutTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the row that shows what can complete the command line: what fits, the
* page of the chosen one, and the marks for more.
*/
using Termde.Core.Views;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.Views;

/**
* <summary>
* Tests for <see cref="ChoiceBarLayout"/>.
* </summary>
*/
public sealed class ChoiceBarLayoutTests
{
    /** <summary>The choices show in pages, each as full as it can be with its marks.</summary> */
    [Theory]
    [InlineData(20, -1, "aaa bbb ccc ddd")]
    [InlineData(20, 3, "aaa bbb ccc [ddd]")]
    [InlineData(19, -1, "aaa bbb ccc >")]
    [InlineData(19, 2, "aaa bbb [ccc] >")]
    [InlineData(19, 3, "< [ddd]")]
    [InlineData(13, 1, "aaa [bbb] >")]
    [InlineData(13, 2, "< [ccc] ddd")]
    [InlineData(11, 2, "< [ccc] >")]
    [InlineData(5, 1, "< [bbb]")]
    public void ThePageOfTheChosenOneShows(int width, int selected, string expected)
    {
        StatusBarView bar = ChoiceBarLayout.LayOut(["aaa", "bbb", "ccc", "ddd"], selected, 2, width);

        Assert.Equal(expected, string.Join(' ', bar.Items.Select(item => item.Style == StyleTokens.StatusBarChoice ? $"[{item.Text}]" : item.Text)));
        Assert.Equal(2, bar.Items[0].Column);
        Assert.All(bar.Items.Zip(bar.Items.Skip(1)), pair => Assert.Equal(pair.First.Right, pair.Second.Column));
        Assert.True(bar.Items[^1].Right <= 2 + width);
    }

    /** <summary>Wide characters take their cells, and control characters show as ^X.</summary> */
    [Fact]
    public void TextIsMeasuredAsItShows()
    {
        StatusBarView bar = ChoiceBarLayout.LayOut(["漢字", "a\u0001"], 0, 0, 80);

        Assert.Equal([6, 5], bar.Items.Select(item => item.Width));
        Assert.Equal("a^A", bar.Items[1].Text);
    }
}

/**
* InputHistoryTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for InputHistory: the order of the texts, filtering, and the limit.
*/
using Termde.Core.Views;

namespace Termde.Core.Tests.Views;

/**
* <summary>
* Tests for <see cref="InputHistory"/>.
* </summary>
*/
public sealed class InputHistoryTests
{
    /** <summary>A text entered again moves to the end, and an empty one is left out.</summary> */
    [Fact]
    public void EachTextIsKeptOnce()
    {
        InputHistory history = new();
        foreach (string text in (string[])["a", "b", "", "a"])
        {
            history.Add(text);
        }

        Assert.Equal(["b", "a"], history.Entries);
    }

    /** <summary>The oldest texts go when there are too many.</summary> */
    [Fact]
    public void TheOldestGo()
    {
        InputHistory history = new();
        for (int index = 0; index <= InputHistory.Limit; index++)
        {
            history.Add($"{index}");
        }

        Assert.Equal((InputHistory.Limit, "1"), (history.Entries.Count, history.Entries[0]));
    }

    /** <summary>Going back passes over texts that start otherwise, and going on ends at what was typed.</summary> */
    [Fact]
    public void StepsKeepToWhatWasTyped()
    {
        InputHistory history = new();
        history.Add("two");
        history.Add("one");
        history.Add("ten");

        Assert.Null(history.Step(older: false, "t"));
        Assert.Equal("ten", history.Step(older: true, "t"));
        Assert.Equal("two", history.Step(older: true, "ten"));
        Assert.Null(history.Step(older: true, "two"));
        Assert.Equal("ten", history.Step(older: false, "two"));
        Assert.Equal("t", history.Step(older: false, "ten"));

        history.Step(older: true, "t");
        history.Reset();
        Assert.Equal("one", history.Step(older: true, "o"));
    }
}

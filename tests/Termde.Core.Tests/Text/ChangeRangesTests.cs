/**
* ChangeRangesTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for composing edits into change ranges: typing, deleting, and editing far
* apart give the ranges expected, and thousands of random edits compose into ranges that
* turn the first text into the last.
*/

using System.Text;
using Termde.Core.Text;
using Termde.Sdk.Text;

namespace Termde.Core.Tests.Text;

/**
* <summary>
* Tests for <see cref="ChangeRanges"/>.
* </summary>
*/
public sealed class ChangeRangesTests
{
    /**
    * <summary>
    * Typing a word one character at a time is one range.
    * </summary>
    */
    [Fact]
    public void TypingIsOneRange()
    {
        Assert.Equal([new ChangeRange(5, 5, 5, 8)], Compose("hello world", buffer =>
        {
            buffer.Insert(5, "a");
            buffer.Insert(6, "b");
            buffer.Insert(7, "c");
        }));
    }

    /**
    * <summary>
    * Typing and deleting what was typed leaves no range.
    * </summary>
    */
    [Fact]
    public void TypingAndDeletingItLeavesNothing()
    {
        Assert.Empty(Compose("hello world", buffer =>
        {
            buffer.Insert(5, "ab");
            buffer.Delete(6, 1);
            buffer.Delete(5, 1);
        }));
    }

    /**
    * <summary>
    * Deleting backwards from a place is one range, and so is typing over what was deleted.
    * </summary>
    */
    [Fact]
    public void DeletingAndTypingOverItIsOneRange()
    {
        Assert.Equal([new ChangeRange(2, 5, 2, 4)], Compose("hello world", buffer =>
        {
            buffer.Delete(4, 1);
            buffer.Delete(3, 1);
            buffer.Delete(2, 1);
            buffer.Insert(2, "XY");
        }));
    }

    /**
    * <summary>
    * Edits far apart stay apart, each range in its own text's offsets.
    * </summary>
    */
    [Fact]
    public void EditsFarApartStayApart()
    {
        Assert.Equal([new ChangeRange(1, 1, 1, 3), new ChangeRange(6, 8, 8, 8)], Compose("hello world", buffer =>
        {
            buffer.Delete(6, 2);
            buffer.Insert(1, "ab");
        }));
    }

    /**
    * <summary>
    * Several inserts at one offset are one range.
    * </summary>
    */
    [Fact]
    public void InsertsAtOneOffsetAreOneRange()
    {
        Assert.Equal([new ChangeRange(3, 3, 3, 5)], Compose("hello", buffer => buffer.Edit([TextEdit.Insert(3, "a"), TextEdit.Insert(3, "b")])));
    }

    /**
    * <summary>
    * Ranges that replaced text by the same text are left out.
    * </summary>
    */
    [Fact]
    public void UnchangedRangesAreLeftOut()
    {
        TextBuffer buffer = TextBuffer.FromText("hello world");
        TextSnapshot before = buffer.Current;
        List<ChangeRange> ranges = ChangeRanges.Compose([], ChangeRanges.FromChanges(buffer.Edit([new TextEdit(1, 1, "e"), new TextEdit(7, 1, "O")])));

        Assert.Equal([new ChangeRange(7, 8, 7, 8)], ChangeRanges.WithoutUnchanged(ranges, before, buffer.Current));
    }

    /**
    * <summary>
    * Random edits compose into ranges that turn the first text into the last, sorted and apart.
    * </summary>
    * <param name="seed">The random seed.</param>
    */
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void RandomEditsComposeIntoTheirResult(int seed)
    {
        Random random = new(seed);
        for (int round = 0; round < 300; round++)
        {
            TextBuffer buffer = TextBuffer.FromText(RandomText(random, random.Next(0, 60)));
            TextSnapshot first = buffer.Current;
            List<ChangeRange> ranges = [];
            for (int edit = random.Next(1, 12); edit > 0; edit--)
            {
                ranges = ChangeRanges.Compose(ranges, ChangeRanges.FromChanges(buffer.Edit(RandomEdits(random, buffer.Current.Length))));
            }

            TextSnapshot last = buffer.Current;
            StringBuilder text = new(first.GetText());
            for (int index = ranges.Count - 1; index >= 0; index--)
            {
                ChangeRange range = ranges[index];
                text.Remove(range.OldStart, range.OldEnd - range.OldStart).Insert(range.OldStart, last.GetText(range.NewStart, range.NewEnd - range.NewStart));
                if (index > 0)
                {
                    Assert.True(ranges[index - 1].OldEnd < range.OldStart && ranges[index - 1].NewEnd < range.NewStart, string.Join(", ", ranges));
                    Assert.Equal(range.OldStart - ranges[index - 1].OldEnd, range.NewStart - ranges[index - 1].NewEnd);
                }
            }

            Assert.Equal(last.GetText(), text.ToString());
        }
    }

    /**
    * <summary>
    * Two texts differ in the one range between their common start and end, as reloading a
    * file reports; texts that are the same differ in none.
    * </summary>
    * <param name="before">One text.</param>
    * <param name="after">The other.</param>
    * <param name="expected">The range, as OldStart-OldEnd/NewStart-NewEnd, or empty.</param>
    */
    [Theory]
    [InlineData("abc", "abc", "")]
    [InlineData("a\nb\nc", "a\nX\nc", "2-3/2-3")]
    [InlineData("abc", "abXc", "2-2/2-3")]
    [InlineData("aaa", "aa", "2-3/2-2")]
    [InlineData("", "new", "0-0/0-3")]
    [InlineData("old", "", "0-3/0-0")]
    [InlineData("abcd", "xbcy", "0-4/0-4")]
    public void TextsDifferBetweenTheirCommonStartAndEnd(string before, string after, string expected)
    {
        List<ChangeRange> ranges = ChangeRanges.Between(TextBuffer.FromText(before).Current, TextBuffer.FromText(after).Current);

        Assert.Equal(expected, string.Join(", ", ranges.Select(range => $"{range.OldStart}-{range.OldEnd}/{range.NewStart}-{range.NewEnd}")));
    }

    /**
    * <summary>
    * Long texts are compared a block at a time, finding a change anywhere in them.
    * </summary>
    * <param name="offset">Where the one character changes.</param>
    */
    [Theory]
    [InlineData(0)]
    [InlineData(4095)]
    [InlineData(4096)]
    [InlineData(10_000)]
    [InlineData(19_999)]
    public void LongTextsDifferWhereTheyChange(int offset)
    {
        char[] text = [.. Enumerable.Repeat('a', 20_000)];
        TextSnapshot before = TextBuffer.FromText(new string(text)).Current;
        text[offset] = 'b';

        Assert.Equal([new ChangeRange(offset, offset + 1, offset, offset + 1)], ChangeRanges.Between(before, TextBuffer.FromText(new string(text)).Current));
    }

    /**
    * <summary>
    * Makes edits on a buffer and composes their ranges.
    * </summary>
    * <param name="text">The text to start with.</param>
    * <param name="edits">The edits.</param>
    * <returns>The composed ranges.</returns>
    */
    private static List<ChangeRange> Compose(string text, Action<TextBuffer> edits)
    {
        TextBuffer buffer = TextBuffer.FromText(text);
        List<ChangeRange> ranges = [];
        buffer.Changed += (_, changes) => ranges = ChangeRanges.Compose(ranges, ChangeRanges.FromChanges(changes));
        edits(buffer);
        return ranges;
    }

    /**
    * <summary>
    * Makes random text of a few letters and line breaks.
    * </summary>
    * <param name="random">The random numbers.</param>
    * <param name="length">How long it is.</param>
    * <returns>The text.</returns>
    */
    private static string RandomText(Random random, int length)
    {
        const string Characters = "abc\n";
        return new string([.. Enumerable.Range(0, length).Select(_ => Characters[random.Next(Characters.Length)])]);
    }

    /**
    * <summary>
    * Makes one to four random edits that do not overlap.
    * </summary>
    * <param name="random">The random numbers.</param>
    * <param name="length">The text's length.</param>
    * <returns>The edits, in random order.</returns>
    */
    private static TextEdit[] RandomEdits(Random random, int length)
    {
        int count = random.Next(1, 5);
        int[] bounds = [.. Enumerable.Range(0, count * 2).Select(_ => random.Next(length + 1)).Order()];
        TextEdit[] edits = new TextEdit[count];
        for (int index = 0; index < count; index++)
        {
            int start = bounds[index * 2];
            int end = random.Next(2) == 0 ? start : bounds[(index * 2) + 1];
            edits[index] = new TextEdit(start, end - start, RandomText(random, random.Next(0, 4)));
        }

        return [.. edits.OrderBy(_ => random.Next())];
    }
}

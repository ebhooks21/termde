/**
* SelectionTrackerTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the selection tracker: setting selections, following the buffer's
* edits (from any editor of it), the changes it reports, the checks on what is set, and
* thousands of random edits that keep random selections in the text and in their place.
*/

using Termde.Core.Text;
using Termde.Sdk.Text;

namespace Termde.Core.Tests.Text;

/**
* <summary>
* Tests for <see cref="SelectionTracker"/>.
* </summary>
*/
public sealed class SelectionTrackerTests
{
    /**
    * <summary>
    * A tracker starts with a caret at the text's start, in the buffer's current text.
    * </summary>
    */
    [Fact]
    public void TrackersStartWithACaretAtTheStart()
    {
        TextBuffer buffer = TextBuffer.FromText("hello");
        using SelectionTracker tracker = new(buffer);

        Assert.Equal(SelectionSet.Caret(0), tracker.Selections);
        Assert.Same(buffer.Current, tracker.Snapshot);
        Assert.Same(buffer, tracker.Buffer);
    }

    /**
    * <summary>
    * Setting selections reports the change once, and setting the same ones reports nothing.
    * </summary>
    */
    [Fact]
    public void SettingSelectionsReportsTheChange()
    {
        TextBuffer buffer = TextBuffer.FromText("hello world");
        using SelectionTracker tracker = new(buffer);
        List<SelectionChange> changes = [];
        tracker.Changed += (_, change) => changes.Add(change);

        tracker.Set(SelectionSet.Of(new Selection(0, 5)));
        tracker.Set(SelectionSet.Of(new Selection(0, 5)));

        SelectionChange only = Assert.Single(changes);
        Assert.Equal(new SelectionChange(SelectionSet.Caret(0), SelectionSet.Of(new Selection(0, 5)), SelectionChangeReason.Set), only);
    }

    /**
    * <summary>
    * Edits move the selections with the text and report it; edits after every selection move
    * nothing and report nothing, but the tracker's text is the buffer's.
    * </summary>
    */
    [Fact]
    public void SelectionsFollowEdits()
    {
        TextBuffer buffer = TextBuffer.FromText("hello world");
        using SelectionTracker tracker = new(buffer, SelectionSet.Caret(6));
        List<SelectionChange> changes = [];
        tracker.Changed += (_, change) => changes.Add(change);

        buffer.Insert(0, ">> ");
        buffer.Insert(14, "!");

        Assert.Equal(SelectionSet.Caret(9), tracker.Selections);
        Assert.Same(buffer.Current, tracker.Snapshot);
        SelectionChange only = Assert.Single(changes);
        Assert.Equal(SelectionChangeReason.Edit, only.Reason);
        Assert.Equal(SelectionSet.Caret(6), only.Before);
    }

    /**
    * <summary>
    * Cursors whose text is deleted merge into one.
    * </summary>
    */
    [Fact]
    public void CursorsInDeletedTextMerge()
    {
        TextBuffer buffer = TextBuffer.FromText("0123456789");
        using SelectionTracker tracker = new(buffer, new SelectionSet([Selection.Caret(2), Selection.Caret(4), Selection.Caret(8)], primary: 1));

        buffer.Delete(1, 5);

        Assert.Equal("*1-1, 3-3", tracker.Selections.ToString());
    }

    /**
    * <summary>
    * Each editor of a buffer has its own selections, and each follows edits made in any of them.
    * </summary>
    */
    [Fact]
    public void EveryEditorOfABufferFollowsItsEdits()
    {
        TextBuffer buffer = TextBuffer.FromText("one two three");
        using SelectionTracker left = new(buffer, SelectionSet.Caret(4));
        using SelectionTracker right = new(buffer, SelectionSet.Of(new Selection(8, 13)));

        buffer.Insert(4, "big ");

        Assert.Equal(SelectionSet.Caret(8), left.Selections);
        Assert.Equal(SelectionSet.Of(new Selection(12, 17)), right.Selections);
    }

    /**
    * <summary>
    * A disposed tracker stops following edits and can no longer be set.
    * </summary>
    */
    [Fact]
    public void DisposedTrackersStopFollowing()
    {
        TextBuffer buffer = TextBuffer.FromText("hello");
        SelectionTracker tracker = new(buffer, SelectionSet.Caret(3));

        tracker.Dispose();
        tracker.Dispose();
        buffer.Insert(0, "abc");

        Assert.Equal(SelectionSet.Caret(3), tracker.Selections);
        Assert.Throws<ObjectDisposedException>(() => tracker.Set(SelectionSet.Caret(0)));
    }

    /**
    * <summary>
    * Selections must be in the text, with no negative desired cell.
    * </summary>
    */
    [Fact]
    public void SelectionsMustBeInTheText()
    {
        TextBuffer buffer = TextBuffer.FromText("hello");
        using SelectionTracker tracker = new(buffer);

        Assert.Throws<ArgumentOutOfRangeException>(() => tracker.Set(SelectionSet.Of(new Selection(2, 6))));
        Assert.Throws<ArgumentOutOfRangeException>(() => tracker.Set(SelectionSet.Caret(-1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => tracker.Set(SelectionSet.Of(Selection.Caret(1, -2))));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SelectionTracker(buffer, SelectionSet.Caret(9)));
        Assert.Throws<ArgumentNullException>(() => tracker.Set(null!));
        Assert.Equal(SelectionSet.Caret(0), tracker.Selections);
    }

    /**
    * <summary>
    * Through thousands of random edits, random selections stay in the text, sorted and
    * apart, and every cursor outside the changed text keeps the same characters around it.
    * </summary>
    * <param name="seed">The random seed.</param>
    */
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void RandomEditsKeepSelectionsInPlace(int seed)
    {
        Random random = new(seed);
        TextBuffer buffer = TextBuffer.FromText(RandomText(random, 300));
        using SelectionTracker tracker = new(buffer);
        for (int round = 0; round < 1000; round++)
        {
            if (round % 50 == 0)
            {
                tracker.Set(RandomSelections(random, buffer.Current.Length));
            }

            TextSnapshot before = buffer.Current;
            SelectionSet selections = tracker.Selections;
            TextChangeSet changes = buffer.Edit(RandomEdits(random, before.Length));
            TextSnapshot after = buffer.Current;

            CheckSet(tracker.Selections, after.Length);
            foreach (Selection selection in selections.Selections.Where(selection => selection.IsCaret))
            {
                int caret = selection.Active;
                if (changes.Changes.Any(change => change.Offset <= caret && caret <= change.Offset + change.RemovedText.Length))
                {
                    continue;
                }

                int mapped = changes.MapOffset(caret, OffsetBias.After);
                Assert.Contains(tracker.Selections.Selections, other => other.Start <= mapped && mapped <= other.End);
                if (caret < before.Length)
                {
                    Assert.Equal(before[caret], after[mapped]);
                }

                if (caret > 0)
                {
                    Assert.Equal(before[caret - 1], after[mapped - 1]);
                }
            }
        }
    }

    /**
    * <summary>
    * Checks that a set's selections are in the text, sorted, and apart as merging leaves them.
    * </summary>
    * <param name="set">The set.</param>
    * <param name="length">The text's length.</param>
    */
    private static void CheckSet(SelectionSet set, int length)
    {
        Assert.InRange(set.PrimaryIndex, 0, set.Count - 1);
        for (int index = 0; index < set.Count; index++)
        {
            Selection selection = set.Selections[index];
            Assert.InRange(selection.Start, 0, length);
            Assert.InRange(selection.End, 0, length);
            if (index > 0)
            {
                Selection previous = set.Selections[index - 1];
                bool eitherEmpty = previous.Start == previous.End || selection.Start == selection.End;
                Assert.True(eitherEmpty ? selection.Start > previous.End : selection.Start >= previous.End, set.ToString());
            }
        }
    }

    /**
    * <summary>
    * Makes random text of letters, spaces, and line breaks.
    * </summary>
    * <param name="random">The random numbers.</param>
    * <param name="length">How long it is.</param>
    * <returns>The text.</returns>
    */
    private static string RandomText(Random random, int length)
    {
        const string Characters = "abcdefghij  \n";
        return new string([.. Enumerable.Range(0, length).Select(_ => Characters[random.Next(Characters.Length)])]);
    }

    /**
    * <summary>
    * Makes up to eight random selections, carets and ranges facing either way.
    * </summary>
    * <param name="random">The random numbers.</param>
    * <param name="length">The text's length.</param>
    * <returns>The selections.</returns>
    */
    private static SelectionSet RandomSelections(Random random, int length)
    {
        int count = random.Next(1, 9);
        Selection[] selections = new Selection[count];
        for (int index = 0; index < count; index++)
        {
            int anchor = random.Next(length + 1);
            selections[index] = random.Next(3) == 0 ? new Selection(anchor, random.Next(length + 1)) : Selection.Caret(anchor);
        }

        return new SelectionSet(selections, random.Next(count));
    }

    /**
    * <summary>
    * Makes one to three random edits that do not overlap: inserts, deletes, and replaces.
    * </summary>
    * <param name="random">The random numbers.</param>
    * <param name="length">The text's length.</param>
    * <returns>The edits, in random order.</returns>
    */
    private static TextEdit[] RandomEdits(Random random, int length)
    {
        int count = random.Next(1, 4);
        int[] bounds = [.. Enumerable.Range(0, count * 2).Select(_ => random.Next(length + 1)).Order()];
        TextEdit[] edits = new TextEdit[count];
        for (int index = 0; index < count; index++)
        {
            int start = bounds[index * 2];
            int end = random.Next(2) == 0 ? start : bounds[(index * 2) + 1];
            edits[index] = new TextEdit(start, end - start, RandomText(random, random.Next(0, 6)));
        }

        return [.. edits.OrderBy(_ => random.Next())];
    }
}

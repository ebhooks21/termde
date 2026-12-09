/**
* SelectionTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the selection model in the SDK: offsets mapped through changes,
* selections (their ends, and how they follow edits), and selection sets (sorting, merging,
* the primary selection, and several cursors following one edit).
*/

using Termde.Core.Text;
using Termde.Sdk.Text;

namespace Termde.Core.Tests.Text;

/**
* <summary>
* Tests for <see cref="TextChange.MapOffset"/>, <see cref="Selection"/>, and <see cref="SelectionSet"/>.
* </summary>
*/
public sealed class SelectionTests
{
    /**
    * <summary>
    * An offset keeps its place in the text through one change: the bias matters only inside
    * removed text and where text was only inserted.
    * </summary>
    * <param name="changeOffset">Where the change starts.</param>
    * <param name="removed">The text it removes.</param>
    * <param name="inserted">The text it inserts.</param>
    * <param name="offset">The offset before the change.</param>
    * <param name="bias">The bias.</param>
    * <param name="expected">The offset after it.</param>
    */
    [Theory]
    [InlineData(5, "abc", "xy", 4, OffsetBias.After, 4)]
    [InlineData(5, "abc", "xy", 5, OffsetBias.After, 5)]
    [InlineData(5, "abc", "xy", 6, OffsetBias.Before, 5)]
    [InlineData(5, "abc", "xy", 6, OffsetBias.After, 7)]
    [InlineData(5, "abc", "xy", 7, OffsetBias.Before, 5)]
    [InlineData(5, "abc", "xy", 8, OffsetBias.Before, 7)]
    [InlineData(5, "abc", "xy", 10, OffsetBias.Before, 9)]
    [InlineData(5, "", "xy", 5, OffsetBias.Before, 5)]
    [InlineData(5, "", "xy", 5, OffsetBias.After, 7)]
    [InlineData(5, "", "xy", 6, OffsetBias.Before, 8)]
    [InlineData(5, "abc", "", 6, OffsetBias.After, 5)]
    [InlineData(5, "abc", "", 8, OffsetBias.After, 5)]
    [InlineData(5, "abc", "", 9, OffsetBias.After, 6)]
    public void OffsetsKeepTheirPlaceThroughAChange(int changeOffset, string removed, string inserted, int offset, OffsetBias bias, int expected)
    {
        TextChange change = new(changeOffset, removed, inserted, TextPosition.Zero, TextPosition.Zero, TextPosition.Zero);

        Assert.Equal(expected, change.MapOffset(offset, bias));
    }

    /**
    * <summary>
    * An offset keeps its place through every change of an edit.
    * </summary>
    */
    [Fact]
    public void OffsetsKeepTheirPlaceThroughSeveralChanges()
    {
        TextBuffer buffer = TextBuffer.FromText("0123456789");
        TextChangeSet changes = buffer.Edit([TextEdit.Insert(2, "ab"), TextEdit.Delete(5, 2), new TextEdit(8, 1, "XYZ")]);

        Assert.Equal("01ab2347XYZ9", buffer.Current.GetText());
        int[] before = [0, 2, 3, 5, 6, 7, 8, 9, 10];
        int[] after = [0, 4, 5, 7, 7, 7, 8, 11, 12];
        Assert.Equal(after, before.Select(offset => changes.MapOffset(offset, OffsetBias.After)));
        Assert.Equal(2, changes.MapOffset(2, OffsetBias.Before));
    }

    /**
    * <summary>
    * A span knows its end, and is made from its bounds.
    * </summary>
    */
    [Fact]
    public void SpansKnowTheirEnds()
    {
        TextSpan span = TextSpan.FromBounds(3, 8);

        Assert.Equal(new TextSpan(3, 5), span);
        Assert.Equal(8, span.End);
        Assert.False(span.IsEmpty);
        Assert.True(new TextSpan(4, 0).IsEmpty);
    }

    /**
    * <summary>
    * A selection knows which end comes first, and whether it is only a caret.
    * </summary>
    */
    [Fact]
    public void SelectionsKnowTheirEnds()
    {
        Selection backwards = new(5, 2);
        Selection caret = Selection.Caret(3, 7);
        Selection line = new(3, 3, SelectionKind.Line);

        Assert.Equal((2, 5), (backwards.Start, backwards.End));
        Assert.True(backwards.IsReversed);
        Assert.False(backwards.IsCaret);
        Assert.True(caret.IsCaret);
        Assert.Equal(7, caret.DesiredCell);
        Assert.False(line.IsCaret);
        Assert.Equal(new Selection(3, 9), caret.ExtendTo(9));
        Assert.Equal("5-2", backwards.ToString());
        Assert.Equal("3-3 Line", line.ToString());
    }

    /**
    * <summary>
    * A caret moves after text typed where it is, and stays before text typed after it.
    * </summary>
    */
    [Fact]
    public void CaretsMoveAfterTextTypedAtThem()
    {
        TextBuffer buffer = TextBuffer.FromText("hello world");

        Assert.Equal(Selection.Caret(7), Selection.Caret(5).Map(buffer.Insert(5, "XX")));
        Assert.Equal(Selection.Caret(4), Selection.Caret(4).Map(buffer.Insert(5, "YY")));
        Assert.Equal(Selection.Caret(2), Selection.Caret(8).Map(buffer.Delete(1, 6)));
    }

    /**
    * <summary>
    * A selection grows to take in text inserted at either of its edges, whichever way it
    * faces, and ends inside removed text go to the edge of what replaced it.
    * </summary>
    */
    [Fact]
    public void SelectionsGrowWithTextInsertedAtTheirEdges()
    {
        TextBuffer buffer = TextBuffer.FromText("hello world");

        Assert.Equal(new Selection(0, 7), new Selection(0, 5).Map(buffer.Insert(5, "XX")));
        Assert.Equal(new Selection(9, 0), new Selection(7, 0).Map(buffer.Insert(0, "YY")));
        Assert.Equal(new Selection(2, 4), new Selection(2, 8).Map(buffer.Delete(4, 6)));
        Assert.Equal(new Selection(2, 7, SelectionKind.Block), new Selection(2, 4, SelectionKind.Block).Map(buffer.Replace(3, 3, "ZZZZ")));
    }

    /**
    * <summary>
    * The cell vertical moves aim for is kept while the cursor stays where it is, and always
    * when it is each line's end; it is dropped when an edit moves the cursor.
    * </summary>
    */
    [Fact]
    public void DesiredCellsAreKeptWhileTheCursorStays()
    {
        TextBuffer buffer = TextBuffer.FromText("hello world");

        Assert.Equal(Selection.Caret(5, 9), Selection.Caret(5, 9).Map(buffer.Insert(8, "Z")));
        Assert.Equal(Selection.Caret(6), Selection.Caret(5, 9).Map(buffer.Insert(0, "Z")));
        Assert.Equal(Selection.Caret(6, Selection.EndOfLine), Selection.Caret(5, Selection.EndOfLine).Map(buffer.Insert(0, "Z")));
        Assert.Equal(Selection.Caret(5, 9), Selection.Caret(5, 9).Map(buffer.Insert(3, string.Empty)));
    }

    /**
    * <summary>
    * A set sorts its selections and keeps track of the primary one.
    * </summary>
    */
    [Fact]
    public void SetsSortTheirSelections()
    {
        SelectionSet set = new([Selection.Caret(8), Selection.Caret(2), Selection.Caret(5)]);

        Assert.Equal([Selection.Caret(2), Selection.Caret(5), Selection.Caret(8)], set.Selections);
        Assert.Equal(3, set.Count);
        Assert.Equal(2, set.PrimaryIndex);
        Assert.Equal(Selection.Caret(8), set.Primary);
        Assert.Equal("2-2, 5-5, *8-8", set.ToString());
    }

    /**
    * <summary>
    * Selections that share text are merged, and so are carets in the same place or at or
    * inside a selection; selections that only touch stay apart.
    * </summary>
    * <param name="first">The first selection, as "anchor-active".</param>
    * <param name="second">The second.</param>
    * <param name="expected">The set after merging.</param>
    */
    [Theory]
    [InlineData("3-3", "3-3", "*3-3")]
    [InlineData("2-6", "4-4", "*2-6")]
    [InlineData("2-6", "6-6", "*2-6")]
    [InlineData("2-6", "2-2", "*2-6")]
    [InlineData("2-6", "5-9", "*2-9")]
    [InlineData("2-6", "6-9", "*2-6, 6-9")]
    [InlineData("2-6", "7-7", "*2-6, 7-7")]
    [InlineData("6-2", "9-5", "*9-2")]
    [InlineData("2-6", "9-5", "*2-9")]
    public void OverlappingSelectionsMerge(string first, string second, string expected)
    {
        SelectionSet set = new([Parse(first), Parse(second)]);

        Assert.Equal(expected, set.ToString());
    }

    /**
    * <summary>
    * A merged selection is the primary when either part was, and faces the way the primary did.
    * </summary>
    */
    [Fact]
    public void MergedSelectionsKeepThePrimary()
    {
        SelectionSet set = new([Selection.Caret(1), new Selection(8, 4), Selection.Caret(6)], primary: 2);

        Assert.Equal("1-1, *4-8", set.ToString());
        Assert.Equal("*9-2", new SelectionSet([new Selection(2, 6), new Selection(9, 5)], primary: 1).ToString());
    }

    /**
    * <summary>
    * Added cursors become the primary unless asked not to; Escape's keeping only the primary
    * leaves one.
    * </summary>
    */
    [Fact]
    public void CursorsAreAddedAndRemoved()
    {
        SelectionSet set = SelectionSet.Caret(5);

        SelectionSet added = set.Add(Selection.Caret(2));
        SelectionSet behind = set.Add(Selection.Caret(2), makePrimary: false);

        Assert.Equal("*2-2, 5-5", added.ToString());
        Assert.Equal("2-2, *5-5", behind.ToString());
        Assert.Equal(SelectionSet.Caret(2), added.KeepPrimary());
        Assert.Equal(SelectionSet.Of(Selection.Caret(5)), set);
    }

    /**
    * <summary>
    * A change made at every cursor merges the cursors it brings together.
    * </summary>
    */
    [Fact]
    public void TransformsMergeCursorsTheyBringTogether()
    {
        SelectionSet set = new([Selection.Caret(2), Selection.Caret(3), Selection.Caret(8)], primary: 1);

        SelectionSet moved = set.Transform(selection => Selection.Caret(selection.Active / 5 * 5));

        Assert.Equal("*0-0, 5-5", moved.ToString());
    }

    /**
    * <summary>
    * Sets are equal when their selections and primary are.
    * </summary>
    */
    [Fact]
    public void SetsAreEqualByValue()
    {
        SelectionSet set = new([Selection.Caret(2), Selection.Caret(5)]);

        Assert.Equal(new SelectionSet([Selection.Caret(5), Selection.Caret(2)], primary: 1), set);
        Assert.Equal(new SelectionSet([Selection.Caret(5), Selection.Caret(2)], primary: 1).GetHashCode(), set.GetHashCode());
        Assert.NotEqual(new SelectionSet([Selection.Caret(2), Selection.Caret(5)], primary: 1), set);
        Assert.False(set.Equals(null));
    }

    /**
    * <summary>
    * Several cursors follow one edit that types at each of them.
    * </summary>
    */
    [Fact]
    public void SeveralCursorsFollowOneEdit()
    {
        TextBuffer buffer = TextBuffer.FromText("aaa\nbbb\nccc");
        SelectionSet set = new([Selection.Caret(1), Selection.Caret(5), Selection.Caret(9)]);

        TextChangeSet changes = buffer.Edit([.. set.Selections.Select(selection => TextEdit.Insert(selection.Active, "X"))]);

        Assert.Equal("aXaa\nbXbb\ncXcc", buffer.Current.GetText());
        Assert.Equal("*2-2, 7-7, 12-12", set.Map(changes).ToString());
        Assert.Same(set, set.Map(buffer.Insert(0, string.Empty)));
    }

    /**
    * <summary>
    * A set needs a selection, and a primary among them.
    * </summary>
    */
    [Fact]
    public void SetsCheckTheirArguments()
    {
        Assert.Throws<ArgumentException>(() => new SelectionSet([]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SelectionSet([Selection.Caret(0)], primary: 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SelectionSet([Selection.Caret(0)], primary: -1));
    }

    /**
    * <summary>
    * Reads a selection written as "anchor-active".
    * </summary>
    * <param name="text">The selection.</param>
    * <returns>The selection.</returns>
    */
    private static Selection Parse(string text)
    {
        string[] ends = text.Split('-');
        return new Selection(int.Parse(ends[0], System.Globalization.CultureInfo.InvariantCulture), int.Parse(ends[1], System.Globalization.CultureInfo.InvariantCulture));
    }
}

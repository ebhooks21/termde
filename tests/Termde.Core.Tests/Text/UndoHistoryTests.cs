/**
* UndoHistoryTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the undo history: steps and transactions, the earlier tree put back,
* the changes undo and redo report, selections restored, typing merged into one step (over
* a cursor moved as part of it) and where merging stops, groups of steps made one, the modified flag and save points, edits recorded as saved in one
* change, the step limit, and thousands of random edits, undos, redos, and saves checked
* against a model.
*/

using System.Text;
using Termde.Core.Text;
using Termde.Sdk.Text;

namespace Termde.Core.Tests.Text;

/**
* <summary>
* Tests for <see cref="UndoHistory"/> and <see cref="UndoTransaction"/>.
* </summary>
*/
public sealed class UndoHistoryTests
{
    /**
    * <summary>
    * Each edit made outside a transaction is a step, undone and redone in turn.
    * </summary>
    */
    [Fact]
    public void EditsAreStepsOfTheirOwn()
    {
        TextBuffer buffer = TextBuffer.FromText("hello");
        using UndoHistory history = new(buffer);

        buffer.Insert(5, " world");
        buffer.Delete(0, 1);

        Assert.Equal(2, history.UndoCount);
        Assert.NotNull(history.Undo());
        Assert.Equal("hello world", buffer.Current.GetText());
        Assert.NotNull(history.Undo());
        Assert.Equal("hello", buffer.Current.GetText());
        Assert.Null(history.Undo());
        Assert.Equal(2, history.RedoCount);
        Assert.NotNull(history.Redo());
        Assert.NotNull(history.Redo());
        Assert.Equal("ello world", buffer.Current.GetText());
        Assert.Null(history.Redo());
    }

    /**
    * <summary>
    * The steps of a group are one, whatever came between them; one before the group, and one
    * after it, stay apart, even with the same merge key.
    * </summary>
    */
    [Fact]
    public void AGroupIsOneStep()
    {
        TextBuffer buffer = TextBuffer.FromText("a");
        using UndoHistory history = new(buffer);
        Type(1, "b");

        history.BeginGroup();
        Type(2, "c");
        history.Break();
        buffer.Delete(0, 1);
        Type(0, "d");
        Assert.Equal((2, "dbc"), (history.UndoCount, buffer.Current.GetText()));

        history.EndGroup();
        Type(3, "e");
        Assert.Equal(3, history.UndoCount);

        history.Undo();
        history.Undo();
        Assert.Equal("ab", buffer.Current.GetText());
        history.Redo();
        Assert.Equal("dbc", buffer.Current.GetText());

        void Type(int offset, string text)
        {
            using UndoTransaction transaction = history.Begin(SelectionSet.Caret(offset), "type");
            buffer.Insert(offset, text);
            transaction.Complete(SelectionSet.Caret(offset + text.Length));
        }
    }

    /** <summary>A group of many edits all over the text is undone and redone as one, and is no step when they came back to the text it started with.</summary> */
    [Theory]
    [InlineData(3)]
    [InlineData(70)]
    [InlineData(3000)]
    public void AGroupMayHaveManyEdits(int edits)
    {
        string text = new('-', 5000);
        TextBuffer buffer = TextBuffer.FromText(text);
        using UndoHistory history = new(buffer);
        Random random = new(edits);

        history.BeginGroup();
        for (int edit = 0; edit < edits; edit++)
        {
            int offset = random.Next(buffer.Current.Length - 2);
            buffer.Replace(offset, random.Next(3), new string('x', random.Next(1, 4)));
        }

        history.EndGroup();
        string changed = buffer.Current.GetText();
        Assert.Equal(1, history.UndoCount);
        history.Undo();
        Assert.Equal(text, buffer.Current.GetText());
        history.Redo();
        Assert.Equal(changed, buffer.Current.GetText());
        history.Undo();

        history.BeginGroup();
        for (int edit = 0; edit < edits; edit++)
        {
            buffer.Replace(edit, 1, "x");
        }

        for (int edit = 0; edit < edits; edit++)
        {
            buffer.Replace(edit, 1, "-");
        }

        history.EndGroup();
        Assert.Equal((0, false), (history.UndoCount, history.IsModified));
    }

    /**
    * <summary>
    * A save and an undo in an open group work: undo can return to the saved text, and an
    * edit after the undo starts the group's step again.
    * </summary>
    */
    [Fact]
    public void AGroupCanBeSavedAndUndoneWhileOpen()
    {
        TextBuffer buffer = TextBuffer.FromText("a");
        using UndoHistory history = new(buffer);
        history.BeginGroup();
        buffer.Insert(1, "b");
        history.MarkSaved(buffer.Current);
        Assert.False(history.IsModified);

        buffer.Insert(2, "c");
        buffer.Insert(3, "d");
        Assert.Equal((2, true), (history.UndoCount, history.IsModified));
        history.Undo();
        Assert.Equal(("ab", false), (buffer.Current.GetText(), history.IsModified));

        buffer.Insert(2, "e");
        buffer.Insert(3, "f");
        history.RecordSaved(() => buffer.Insert(0, "> "));
        Assert.Equal(("> abef", 3), (buffer.Current.GetText(), history.UndoCount));
        history.Undo();
        history.Undo();
        Assert.Equal("ab", buffer.Current.GetText());
    }

    /**
    * <summary>
    * Undo and redo both give the selections from before the step.
    * </summary>
    */
    [Fact]
    public void TheSelectionsBeforeTheStepComeBothWays()
    {
        TextBuffer buffer = TextBuffer.FromText("abc");
        using UndoHistory history = new(buffer);
        using (UndoTransaction transaction = history.Begin(SelectionSet.Caret(1)))
        {
            buffer.Delete(1, 1);
            transaction.Complete(SelectionSet.Caret(2));
        }

        Assert.Equal(SelectionSet.Caret(1), history.Undo()!.SelectionsBefore);
        UndoResult redo = history.Redo()!;
        Assert.Equal((SelectionSet.Caret(1), SelectionSet.Caret(2)), (redo.SelectionsBefore, redo.Selections));

        // A group's own selections win over its steps'
        history.BeginGroup(SelectionSet.Caret(0));
        using (UndoTransaction transaction = history.Begin(SelectionSet.Caret(2)))
        {
            buffer.Insert(2, "d");
        }

        history.EndGroup();
        Assert.Equal(SelectionSet.Caret(0), history.Undo()!.Selections);
    }

    /**
    * <summary>
    * Undo and redo put back the very trees the text had, in new versions.
    * </summary>
    */
    [Fact]
    public void UndoPutsBackTheEarlierTree()
    {
        TextBuffer buffer = TextBuffer.FromText("hello world");
        using UndoHistory history = new(buffer);
        TextSnapshot before = buffer.Current;
        buffer.Edit([TextEdit.Insert(0, ">> "), TextEdit.Delete(5, 6)]);
        TextSnapshot after = buffer.Current;

        history.Undo();
        TextSnapshot undone = buffer.Current;
        history.Redo();

        Assert.Same(before.Root, undone.Root);
        Assert.Equal(after.Version + 1, undone.Version);
        Assert.Same(after.Root, buffer.Current.Root);
        Assert.Equal(after.Version + 2, buffer.Current.Version);
    }

    /**
    * <summary>
    * Undo and redo report their changes as edits do, through the buffer too.
    * </summary>
    */
    [Fact]
    public void UndoReportsItsChanges()
    {
        TextBuffer buffer = TextBuffer.FromText("one\ntwo\nthree");
        using UndoHistory history = new(buffer);
        using (history.Begin())
        {
            buffer.Edit([TextEdit.Insert(0, "zero\n"), new TextEdit(9, 3, "2\n2")]);
            buffer.Delete(14, 3);
        }

        string edited = buffer.Current.GetText();
        TextChangeSet? reported = null;
        buffer.Changed += (_, changes) => reported = changes;

        UndoResult undo = history.Undo()!;
        Assert.Same(undo.Changes, reported);
        AssertChangesTurn(edited, undo.Changes, "one\ntwo\nthree");
        Assert.Equal(2, undo.Changes.Changes.Count);
        UndoResult redo = history.Redo()!;
        AssertChangesTurn("one\ntwo\nthree", redo.Changes, edited);
    }

    /**
    * <summary>
    * A transaction's edits are one step, transactions inside it join it, and undo and redo
    * give back the selections from before and after it.
    * </summary>
    */
    [Fact]
    public void TransactionsGroupEdits()
    {
        TextBuffer buffer = TextBuffer.FromText("hello");
        using UndoHistory history = new(buffer);

        UndoTransaction outer = history.Begin(SelectionSet.Caret(5));
        buffer.Insert(5, " big");
        using (UndoTransaction inner = history.Begin(SelectionSet.Caret(9)))
        {
            Assert.True(history.InTransaction);
            buffer.Insert(9, " world");
            inner.Complete(SelectionSet.Caret(15));
        }

        buffer.Insert(0, "Oh, ");
        outer.Complete(SelectionSet.Of(new Selection(0, 4)));

        Assert.False(history.InTransaction);
        Assert.Equal(1, history.UndoCount);
        Assert.Equal(SelectionSet.Caret(5), history.Undo()!.Selections);
        Assert.Equal("hello", buffer.Current.GetText());
        Assert.Equal(SelectionSet.Of(new Selection(0, 4)), history.Redo()!.Selections);
        Assert.Equal("Oh, hello big world", buffer.Current.GetText());
    }

    /**
    * <summary>
    * A transaction disposed of without completing keeps the selections an inner one gave.
    * </summary>
    */
    [Fact]
    public void DisposedTransactionsKeepInnerSelections()
    {
        TextBuffer buffer = TextBuffer.FromText("hello");
        using UndoHistory history = new(buffer);

        using (history.Begin(SelectionSet.Caret(0)))
        {
            UndoTransaction inner = history.Begin();
            buffer.Insert(0, "a");
            inner.Complete(SelectionSet.Caret(1));
        }

        history.Undo();
        Assert.Equal(SelectionSet.Caret(1), history.Redo()!.Selections);
    }

    /**
    * <summary>
    * Characters typed one after another merge into one step.
    * </summary>
    */
    [Fact]
    public void TypingMergesIntoOneStep()
    {
        TextBuffer buffer = TextBuffer.FromText("hello");
        using UndoHistory history = new(buffer);

        Type(history, 5, " you");

        Assert.Equal("hello you", buffer.Current.GetText());
        Assert.Equal(1, history.UndoCount);
        UndoResult undo = history.Undo()!;
        Assert.Equal("hello", buffer.Current.GetText());
        Assert.Equal(SelectionSet.Caret(5), undo.Selections);
        Assert.Equal(SelectionSet.Caret(9), history.Redo()!.Selections);
    }

    /**
    * <summary>
    * A cursor moved as part of the typing, such as over a closing bracket typed over, keeps
    * the run one step, and redo puts the cursor where it moved to; a move from elsewhere, or
    * after a break, changes nothing.
    * </summary>
    */
    [Fact]
    public void ACursorMovedWithinTypingKeepsItOneStep()
    {
        TextBuffer buffer = TextBuffer.FromText(")");
        using UndoHistory history = new(buffer);

        Type(history, 0, "ab");
        history.MoveSelectionsAfter(SelectionSet.Caret(2), SelectionSet.Caret(3));
        Type(history, 3, "c");
        Assert.Equal(("ab)c", 1), (buffer.Current.GetText(), history.UndoCount));
        history.Undo();
        Assert.Equal(SelectionSet.Caret(4), history.Redo()!.Selections);

        history.MoveSelectionsAfter(SelectionSet.Caret(0), SelectionSet.Caret(1));
        history.Undo();
        Assert.Equal(SelectionSet.Caret(4), history.Redo()!.Selections);
        history.Break();
        history.MoveSelectionsAfter(SelectionSet.Caret(4), SelectionSet.Caret(1));
        Type(history, 1, "d");
        Assert.Equal(2, history.UndoCount);
    }

    /**
    * <summary>
    * Typing stops merging when the cursor moved, after a break, a save, or an undo, and
    * between kinds of edit.
    * </summary>
    */
    [Fact]
    public void MergingStopsBetweenRuns()
    {
        TextBuffer buffer = TextBuffer.FromText("hello");
        using UndoHistory history = new(buffer);

        Type(history, 5, "ab");
        Type(history, 0, "c");
        Assert.Equal(2, history.UndoCount);

        Type(history, 1, "d");
        history.Break();
        Type(history, 2, "e");
        Assert.Equal(3, history.UndoCount);

        history.MarkSaved(buffer.Current);
        Type(history, 3, "f");
        Assert.Equal(4, history.UndoCount);

        history.Undo();
        Type(history, 3, "g");
        Assert.Equal(4, history.UndoCount);
        Type(history, 4, "h", "delete");
        Assert.Equal(5, history.UndoCount);
        Assert.Equal("cdeghhelloab", buffer.Current.GetText());
    }

    /**
    * <summary>
    * Typing after an undo or a redo starts a step of its own, even where the cursor is where
    * the step before ended, so the next undo does not take back more than was typed.
    * </summary>
    */
    [Fact]
    public void UndoAndRedoStopMerging()
    {
        TextBuffer buffer = TextBuffer.FromText("hello");
        using UndoHistory history = new(buffer);
        Type(history, 5, "ab");
        history.Break();
        Type(history, 7, "cd");

        history.Undo();
        Type(history, 7, "x");

        Assert.Equal(2, history.UndoCount);
        history.Undo();
        Assert.Equal("helloab", buffer.Current.GetText());

        history.Redo();
        Type(history, 8, "y");

        Assert.Equal(3, history.UndoCount);
        history.Undo();
        Assert.Equal("helloabx", buffer.Current.GetText());
    }

    /**
    * <summary>
    * A step that undoes the one it merges into leaves no step.
    * </summary>
    */
    [Fact]
    public void MergedStepsThatCancelOutLeaveNothing()
    {
        TextBuffer buffer = TextBuffer.FromText("hello");
        using UndoHistory history = new(buffer);

        Type(history, 5, "a", "edit");
        using (UndoTransaction transaction = history.Begin(SelectionSet.Caret(6), "edit"))
        {
            buffer.Delete(5, 1);
            transaction.Complete(SelectionSet.Caret(5));
        }

        Assert.False(history.CanUndo);
        Assert.False(history.IsModified);
    }

    /**
    * <summary>
    * Edits that leave the text as it was add no step.
    * </summary>
    */
    [Fact]
    public void EditsThatChangeNothingAddNoStep()
    {
        TextBuffer buffer = TextBuffer.FromText("hello");
        using UndoHistory history = new(buffer);

        buffer.Replace(0, 1, "h");
        using (history.Begin())
        {
            buffer.Insert(2, "xyz");
            buffer.Delete(2, 3);
        }

        using (history.Begin())
        {
        }

        Assert.False(history.CanUndo);
        Assert.False(history.IsModified);
    }

    /**
    * <summary>
    * The text is modified while it is not at the saved step.
    * </summary>
    */
    [Fact]
    public void ModifiedFollowsTheSavePoint()
    {
        TextBuffer buffer = TextBuffer.FromText("hello");
        using UndoHistory history = new(buffer);
        Assert.False(history.IsModified);

        buffer.Insert(0, "a");
        Assert.True(history.IsModified);
        history.Undo();
        Assert.False(history.IsModified);
        history.Redo();
        Assert.True(history.IsModified);

        history.MarkSaved(buffer.Current);
        Assert.False(history.IsModified);
        history.Undo();
        Assert.True(history.IsModified);
        history.Redo();
        Assert.False(history.IsModified);

        history.Undo();
        buffer.Insert(0, "b");
        Assert.True(history.IsModified);
        history.Undo();
        Assert.True(history.IsModified);
    }

    /**
    * <summary>
    * A save that finished after more edits marks the step it saved, not the current one.
    * </summary>
    */
    [Fact]
    public void SavesOfOlderSnapshotsMarkTheirStep()
    {
        TextBuffer buffer = TextBuffer.FromText("hello");
        using UndoHistory history = new(buffer);
        buffer.Insert(0, "a");
        TextSnapshot saving = buffer.Current;
        buffer.Insert(0, "b");

        history.MarkSaved(saving);

        Assert.True(history.IsModified);
        history.Undo();
        Assert.False(history.IsModified);
    }

    /**
    * <summary>
    * Clearing the save point leaves the text modified at every step, reported once, until
    * the next save.
    * </summary>
    */
    [Fact]
    public void ClearedSavePointsLeaveTheTextModified()
    {
        TextBuffer buffer = TextBuffer.FromText("hello");
        using UndoHistory history = new(buffer);
        int changes = 0;
        history.Changed += (_, _) => changes++;
        buffer.Insert(0, "a");
        history.Undo();
        changes = 0;

        history.ClearSavePoint();

        Assert.True(history.IsModified);
        Assert.Equal(1, changes);
        history.Redo();
        Assert.True(history.IsModified);
        history.Undo();
        Assert.True(history.IsModified);
        history.MarkSaved(buffer.Current);
        Assert.False(history.IsModified);
    }

    /**
    * <summary>
    * A text saved in the middle of a transaction stays modified, and the transaction's
    * edits make the text modified as they come.
    * </summary>
    */
    [Fact]
    public void TransactionsModifyAsTheyGo()
    {
        TextBuffer buffer = TextBuffer.FromText("hello");
        using UndoHistory history = new(buffer);
        int raised = 0;
        history.Changed += (_, _) => raised++;

        using (history.Begin())
        {
            Assert.False(history.IsModified);
            buffer.Insert(0, "a");
            Assert.True(history.IsModified);
            buffer.Insert(0, "b");
            history.MarkSaved(buffer.Current);
            Assert.True(history.IsModified);
        }

        Assert.True(history.IsModified);
        Assert.Equal(2, raised);
    }

    /**
    * <summary>
    * Edits recorded as saved are one step, reported once, and never modified on the way;
    * undo goes back to the text before them, modified. Recorded with no edits, only the save
    * point moves.
    * </summary>
    */
    [Fact]
    public void EditsRecordedAsSavedAreReportedOnce()
    {
        TextBuffer buffer = TextBuffer.FromText("one");
        using UndoHistory history = new(buffer);
        List<bool> reported = [];
        history.Changed += (_, _) => reported.Add(history.IsModified);

        history.RecordSaved(() =>
        {
            buffer.Delete(0, 3);
            buffer.Insert(0, "two");
        });

        Assert.Equal([false], reported);
        Assert.Equal("two", buffer.Current.GetText());
        Assert.Equal(1, history.UndoCount);
        Assert.False(history.IsModified);

        history.Undo();
        Assert.Equal("one", buffer.Current.GetText());
        Assert.True(history.IsModified);
        reported.Clear();

        history.RecordSaved(() => { });

        Assert.Equal([false], reported);
        Assert.False(history.IsModified);
        Assert.True(history.CanRedo);
    }

    /**
    * <summary>
    * Changes are reported only when what can be undone, redone, or saved changed.
    * </summary>
    */
    [Fact]
    public void ChangedReportsOnlyWhatChanged()
    {
        TextBuffer buffer = TextBuffer.FromText("hello");
        using UndoHistory history = new(buffer);
        int raised = 0;
        history.Changed += (_, _) => raised++;

        buffer.Insert(0, "a");
        buffer.Insert(0, "b");
        Assert.Equal(1, raised);
        history.Undo();
        Assert.Equal(2, raised);
        history.MarkSaved(buffer.Current);
        Assert.Equal(3, raised);
        history.MarkSaved(buffer.Current);
        Assert.Equal(3, raised);
    }

    /**
    * <summary>
    * The oldest steps beyond the limit are dropped, and undo stops at the text they led to.
    * </summary>
    */
    [Fact]
    public void TheLimitDropsTheOldestSteps()
    {
        TextBuffer buffer = TextBuffer.FromText("x");
        using UndoHistory history = new(buffer, limit: 2);

        buffer.Insert(1, "a");
        buffer.Insert(2, "b");
        buffer.Insert(3, "c");
        Assert.Equal(2, history.UndoCount);
        history.Undo();
        history.Undo();
        Assert.Equal("xa", buffer.Current.GetText());
        Assert.False(history.CanUndo);
        Assert.True(history.IsModified);

        history.Redo();
        history.Limit = 0;
        Assert.False(history.CanUndo);
        Assert.Throws<ArgumentOutOfRangeException>(() => history.Limit = -1);
        Assert.Throws<ArgumentOutOfRangeException>(() => new UndoHistory(buffer, -1));
    }

    /**
    * <summary>
    * Every editor of the buffer follows an undo, and the one that asked for it gets its
    * selections back.
    * </summary>
    */
    [Fact]
    public void EditorsFollowUndo()
    {
        TextBuffer buffer = TextBuffer.FromText("one two");
        using UndoHistory history = new(buffer);
        using SelectionTracker typing = new(buffer, SelectionSet.Caret(3));
        using SelectionTracker watching = new(buffer, SelectionSet.Caret(7));
        using (UndoTransaction transaction = history.Begin(typing.Selections))
        {
            buffer.Insert(3, " and");
            transaction.Complete(SelectionSet.Caret(7));
        }

        typing.Set(SelectionSet.Caret(0));
        UndoResult undo = history.Undo()!;
        typing.Set(undo.Selections!);

        Assert.Equal(SelectionSet.Caret(3), typing.Selections);
        Assert.Equal(SelectionSet.Caret(7), watching.Selections);
    }

    /**
    * <summary>
    * Undo and redo wait for open transactions, transactions end once, and a disposed history
    * stops recording.
    * </summary>
    */
    [Fact]
    public void HistoriesCheckHowTheyAreUsed()
    {
        TextBuffer buffer = TextBuffer.FromText("hello");
        UndoHistory history = new(buffer);
        UndoTransaction transaction = history.Begin();

        Assert.Throws<InvalidOperationException>(() => history.Undo());
        Assert.Throws<InvalidOperationException>(() => history.Redo());
        transaction.Complete(null);
        Assert.Throws<InvalidOperationException>(() => transaction.Complete(null));
        transaction.Dispose();
        Assert.False(history.InTransaction);

        history.Dispose();
        buffer.Insert(0, "a");
        Assert.False(history.CanUndo);
        Assert.Throws<ObjectDisposedException>(() => history.Undo());
        Assert.Throws<ObjectDisposedException>(() => history.Begin());
        Assert.Throws<ObjectDisposedException>(() => history.MarkSaved(buffer.Current));
    }

    /**
    * <summary>
    * Through thousands of random edits, transactions, undos, redos, and saves, the text is
    * always that of the step the model expects, the changes reported turn one text into the
    * other, and the text is modified exactly when it is not at the saved step.
    * </summary>
    * <param name="seed">The random seed.</param>
    */
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void RandomHistoriesMatchAModel(int seed)
    {
        Random random = new(seed);
        TextBuffer buffer = TextBuffer.FromText(RandomText(random, 200));
        using UndoHistory history = new(buffer, limit: 100_000);
        List<(int Id, string Text)> undo = [(0, buffer.Current.GetText())];
        List<(int Id, string Text)> redo = [];
        int nextId = 1;
        int saved = 0;
        for (int round = 0; round < 2000; round++)
        {
            string before = buffer.Current.GetText();
            int action = random.Next(10);
            if (action < 5)
            {
                int steps = history.UndoCount;
                if (random.Next(2) == 0)
                {
                    buffer.Edit(RandomEdits(random, buffer.Current.Length));
                }
                else
                {
                    using UndoTransaction transaction = history.Begin();
                    for (int edit = random.Next(1, 5); edit > 0; edit--)
                    {
                        buffer.Edit(RandomEdits(random, buffer.Current.Length));
                    }
                }

                if (history.UndoCount == steps + 1)
                {
                    redo.Clear();
                    undo.Add((nextId++, buffer.Current.GetText()));
                }
                else
                {
                    Assert.Equal(steps, history.UndoCount);
                    Assert.Equal(undo[^1].Text, buffer.Current.GetText());
                }
            }
            else if (action < 7)
            {
                UndoResult? result = history.Undo();
                Assert.Equal(undo.Count > 1, result is not null);
                if (result is not null)
                {
                    redo.Add(undo[^1]);
                    undo.RemoveAt(undo.Count - 1);
                    AssertChangesTurn(before, result.Changes, undo[^1].Text);
                }
            }
            else if (action < 9)
            {
                UndoResult? result = history.Redo();
                Assert.Equal(redo.Count > 0, result is not null);
                if (result is not null)
                {
                    undo.Add(redo[^1]);
                    redo.RemoveAt(redo.Count - 1);
                    AssertChangesTurn(before, result.Changes, undo[^1].Text);
                }
            }
            else
            {
                history.MarkSaved(buffer.Current);
                saved = undo[^1].Id;
            }

            Assert.Equal(undo[^1].Text, buffer.Current.GetText());
            Assert.Equal(undo.Count - 1, history.UndoCount);
            Assert.Equal(redo.Count, history.RedoCount);
            Assert.Equal(undo[^1].Id != saved, history.IsModified);
        }
    }

    /**
    * <summary>
    * Types text one character at a time, each a transaction that merges with the last.
    * </summary>
    * <param name="history">The history.</param>
    * <param name="offset">Where to type.</param>
    * <param name="text">What to type.</param>
    * <param name="mergeKey">The kind of edit.</param>
    */
    private static void Type(UndoHistory history, int offset, string text, string mergeKey = "type")
    {
        foreach (char character in text)
        {
            using UndoTransaction transaction = history.Begin(SelectionSet.Caret(offset), mergeKey);
            history.Buffer.Insert(offset, character.ToString());
            transaction.Complete(SelectionSet.Caret(++offset));
        }
    }

    /**
    * <summary>
    * Checks that changes, applied one after another as listed, turn one text into another,
    * with every offset, removed text, and position right.
    * </summary>
    * <param name="before">The text before.</param>
    * <param name="changes">The changes.</param>
    * <param name="after">The text after.</param>
    */
    private static void AssertChangesTurn(string before, TextChangeSet changes, string after)
    {
        Assert.Equal(before, changes.Before.GetText());
        Assert.Equal(after, changes.After.GetText());
        StringBuilder text = new(before);
        foreach (TextChange change in changes.Changes)
        {
            string current = text.ToString();
            Assert.Equal(change.RemovedText, current.Substring(change.Offset, change.RemovedText.Length));
            Assert.Equal(PositionIn(current, change.Offset), change.Start);
            Assert.Equal(PositionIn(current, change.Offset + change.RemovedText.Length), change.OldEnd);
            text.Remove(change.Offset, change.RemovedText.Length).Insert(change.Offset, change.InsertedText);
            Assert.Equal(PositionIn(text.ToString(), change.Offset + change.InsertedText.Length), change.NewEnd);
        }

        Assert.Equal(after, text.ToString());
    }

    /**
    * <summary>
    * Finds the line and column of an offset in a string.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="offset">The offset.</param>
    * <returns>The position.</returns>
    */
    private static TextPosition PositionIn(string text, int offset)
    {
        int line = text.AsSpan(0, offset).Count('\n');
        return new TextPosition(line, offset - (text.LastIndexOf('\n', Math.Max(offset - 1, 0), offset) + 1));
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
        const string Characters = "abcd \n";
        return new string([.. Enumerable.Range(0, length).Select(_ => Characters[random.Next(Characters.Length)])]);
    }

    /**
    * <summary>
    * Makes one to three random edits that do not overlap.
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
            edits[index] = new TextEdit(start, end - start, RandomText(random, random.Next(0, 5)));
        }

        return [.. edits.OrderBy(_ => random.Next())];
    }
}

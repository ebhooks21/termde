/**
* TextBufferTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the text buffer: lines and positions, line endings (detected,
* normalized, and written back byte for byte), edits and the changes they report, several
* edits at once, snapshots that never change, handlers that cannot edit, and the checks on
* arguments.
*/

using Termde.Core.Text;
using Termde.Sdk.Text;

namespace Termde.Core.Tests.Text;

/**
* <summary>
* Tests for <see cref="TextBuffer"/> and <see cref="TextSnapshot"/>.
* </summary>
*/
public sealed class TextBufferTests
{
    /**
    * <summary>
    * Empty text has one empty line.
    * </summary>
    */
    [Fact]
    public void EmptyTextHasOneEmptyLine()
    {
        TextSnapshot text = new TextBuffer().Current;

        Assert.Equal(0, text.Length);
        Assert.Equal(1, text.LineCount);
        Assert.Equal(string.Empty, text.GetLineText(0));
        Assert.Equal(new TextPosition(0, 0), text.GetPosition(0));
        Assert.Equal(0, text.GetOffset(new TextPosition(0, 0)));
        Assert.Empty(text.GetChunks(0, 0));
        Assert.Equal(0, text.Version);
    }

    /**
    * <summary>
    * Lines, their starts and lengths, and positions follow the line breaks; text ending in
    * a line break ends with an empty line.
    * </summary>
    */
    [Fact]
    public void LinesAndPositionsFollowTheLineBreaks()
    {
        TextSnapshot text = TextBuffer.FromText("first\n\nthird line\n").Current;

        Assert.Equal(4, text.LineCount);
        Assert.Equal(["first", "", "third line", ""], Enumerable.Range(0, 4).Select(text.GetLineText));
        Assert.Equal([0, 6, 7, 18], Enumerable.Range(0, 4).Select(text.GetLineStart));
        Assert.Equal([5, 0, 10, 0], Enumerable.Range(0, 4).Select(text.GetLineLength));
        Assert.Equal(new TextPosition(0, 5), text.GetPosition(5));
        Assert.Equal(new TextPosition(1, 0), text.GetPosition(6));
        Assert.Equal(new TextPosition(2, 3), text.GetPosition(10));
        Assert.Equal(new TextPosition(3, 0), text.GetPosition(18));
        Assert.Equal(10, text.GetOffset(new TextPosition(2, 3)));
        Assert.Equal(17, text.GetOffset(new TextPosition(2, 10)));
        Assert.Equal('t', text[7]);
        Assert.Equal("rd ", text.GetText(10, 3));
    }

    /**
    * <summary>
    * The line ending most lines use is detected, every ending becomes "\n" inside, and text
    * with no line break takes the fallback.
    * </summary>
    * <param name="input">The text, with escaped line endings.</param>
    * <param name="expected">The ending detected.</param>
    * <param name="mixed">Whether more than one kind was found.</param>
    */
    [Theory]
    [InlineData("a\nb\n", LineEnding.Lf, false)]
    [InlineData("a\r\nb\r\n", LineEnding.CrLf, false)]
    [InlineData("a\rb\r", LineEnding.Cr, false)]
    [InlineData("no line break", LineEnding.CrLf, false)]
    [InlineData("a\r\nb\r\nc\nd", LineEnding.CrLf, true)]
    [InlineData("a\nb\r\n", LineEnding.Lf, true)]
    [InlineData("a\r\rb\r\n", LineEnding.Cr, true)]
    public void TheLineEndingIsDetected(string input, LineEnding expected, bool mixed)
    {
        TextBuffer buffer = TextBuffer.FromText(input, LineEnding.CrLf);

        Assert.Equal(expected, buffer.LineEnding);
        Assert.Equal(mixed, buffer.MixedLineEndings);
        Assert.DoesNotContain('\r', buffer.Current.GetText());
        Assert.Equal(input.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n'), buffer.Current.GetText());
    }

    /**
    * <summary>
    * Text with one kind of line ending is written back exactly as it was read, with or
    * without a final line break.
    * </summary>
    * <param name="input">The text.</param>
    */
    [Theory]
    [InlineData("")]
    [InlineData("one line")]
    [InlineData("one\ntwo\n")]
    [InlineData("one\r\ntwo\r\n\r\nfour")]
    [InlineData("one\rtwo\r")]
    [InlineData("\r\n")]
    public void TextIsWrittenBackExactly(string input)
    {
        TextBuffer buffer = TextBuffer.Load(new StringReader(input));
        using StringWriter output = new();

        buffer.Current.WriteTo(output, buffer.LineEnding);

        Assert.Equal(input, output.ToString());
    }

    /**
    * <summary>
    * Loading reads text in parts, so a "\r\n" split between two reads is one line break,
    * and text longer than a chunk keeps its line breaks across the chunks.
    * </summary>
    */
    [Fact]
    public void LoadingJoinsLineEndingsSplitBetweenReads()
    {
        string line = new string('x', 999) + "\r\n";
        string input = string.Concat(Enumerable.Repeat(line, 200));

        TextBuffer buffer = TextBuffer.Load(new TrickleReader(input, 7));

        Assert.Equal(LineEnding.CrLf, buffer.LineEnding);
        Assert.False(buffer.MixedLineEndings);
        Assert.Equal(201, buffer.Current.LineCount);
        Assert.Equal(200 * 1000, buffer.Current.Length);
        Assert.True(buffer.Current.PieceCount > 1);
        Assert.All(Enumerable.Range(0, 200), number => Assert.Equal(999, buffer.Current.GetLineLength(number)));
        using StringWriter output = new();
        buffer.Current.WriteTo(output, buffer.LineEnding);
        Assert.Equal(input, output.ToString());
    }

    /**
    * <summary>
    * An insert reports where it went in offsets and positions, and the text it inserted
    * with its line endings made "\n".
    * </summary>
    */
    [Fact]
    public void AnInsertReportsItsChange()
    {
        TextBuffer buffer = TextBuffer.FromText("one\ntwo");
        TextChangeSet? raised = null;
        buffer.Changed += (_, changes) => raised = changes;

        TextChangeSet result = buffer.Insert(5, "X\r\nY\rZ");

        TextChange change = Assert.Single(result.Changes);
        Assert.Equal(new TextChange(5, "", "X\nY\nZ", new TextPosition(1, 1), new TextPosition(1, 1), new TextPosition(3, 1)), change);
        Assert.Equal(2, change.LineDelta);
        Assert.Equal("one\ntX\nY\nZwo", buffer.Current.GetText());
        Assert.Same(result, raised);
        Assert.Equal(0, result.Before.Version);
        Assert.Equal(1, result.After.Version);
        Assert.Same(buffer.Current, result.After);
        Assert.Equal("one\ntwo", result.Before.GetText());
    }

    /**
    * <summary>
    * Deletes and replaces report the text they removed and where it was.
    * </summary>
    */
    [Fact]
    public void DeletesAndReplacesReportWhatTheyRemoved()
    {
        TextBuffer buffer = TextBuffer.FromText("alpha\nbeta\ngamma");

        TextChange deleted = Assert.Single(buffer.Delete(3, 7).Changes);
        TextChange replaced = Assert.Single(buffer.Replace(0, 3, "AL\nPH").Changes);

        Assert.Equal(new TextChange(3, "ha\nbeta", "", new TextPosition(0, 3), new TextPosition(1, 4), new TextPosition(0, 3)), deleted);
        Assert.Equal(-1, deleted.LineDelta);
        Assert.Equal(new TextChange(0, "alp", "AL\nPH", new TextPosition(0, 0), new TextPosition(0, 3), new TextPosition(1, 2)), replaced);
        Assert.Equal("AL\nPH\ngamma", buffer.Current.GetText());
        Assert.Equal(2, buffer.Version);
    }

    /**
    * <summary>
    * Several edits at once refer to the text before them, are reported from the end of the
    * text back, and each change applies both to the text before and after the changes
    * listed before it.
    * </summary>
    */
    [Fact]
    public void SeveralEditsAreOneVersion()
    {
        TextBuffer buffer = TextBuffer.FromText("one two three");

        TextChangeSet result = buffer.Edit([TextEdit.Insert(0, "["), new TextEdit(4, 3, "2"), TextEdit.Delete(7, 6), TextEdit.Insert(13, "]")]);

        Assert.Equal("[one 2]", buffer.Current.GetText());
        Assert.Equal(1, buffer.Version);
        Assert.Equal([13, 7, 4, 0], result.Changes.Select(change => change.Offset));
        string replayed = result.Before.GetText();
        foreach (TextChange change in result.Changes)
        {
            Assert.Equal(change.RemovedText, result.Before.GetText(change.Offset, change.RemovedText.Length));
            replayed = replayed.Remove(change.Offset, change.RemovedText.Length).Insert(change.Offset, change.InsertedText);
        }

        Assert.Equal(result.After.GetText(), replayed);
    }

    /**
    * <summary>
    * Inserts at one offset keep their order, and an insert at the start of replaced text
    * goes before the replacement.
    * </summary>
    */
    [Fact]
    public void InsertsAtOneOffsetKeepTheirOrder()
    {
        TextBuffer buffer = TextBuffer.FromText("abc");

        buffer.Edit([TextEdit.Insert(1, "1"), new TextEdit(1, 1, "B"), TextEdit.Insert(1, "2"), TextEdit.Insert(1, "3")]);

        Assert.Equal("a123Bc", buffer.Current.GetText());
    }

    /**
    * <summary>
    * Overlapping edits are refused and change nothing.
    * </summary>
    */
    [Fact]
    public void OverlappingEditsAreRefused()
    {
        TextBuffer buffer = TextBuffer.FromText("abcdef");

        Assert.Throws<ArgumentException>(() => buffer.Edit([TextEdit.Delete(0, 3), new TextEdit(2, 2, "x")]));
        Assert.Throws<ArgumentException>(() => buffer.Edit([new TextEdit(1, 3, "x"), TextEdit.Insert(2, "y")]));

        Assert.Equal("abcdef", buffer.Current.GetText());
        Assert.Equal(0, buffer.Version);
    }

    /**
    * <summary>
    * Edits that change nothing make no version and raise nothing.
    * </summary>
    */
    [Fact]
    public void EditsThatChangeNothingMakeNoVersion()
    {
        TextBuffer buffer = TextBuffer.FromText("abc");
        int raised = 0;
        buffer.Changed += (_, _) => raised++;

        TextChangeSet result = buffer.Edit([TextEdit.Insert(1, ""), TextEdit.Delete(2, 0)]);

        Assert.Empty(result.Changes);
        Assert.Same(result.Before, result.After);
        Assert.Equal(0, buffer.Version);
        Assert.Equal(0, raised);
    }

    /**
    * <summary>
    * A snapshot keeps its text after edits, also while another thread reads it during them.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task SnapshotsNeverChange()
    {
        TextBuffer buffer = TextBuffer.FromText("line one\nline two\n");
        TextSnapshot original = buffer.Current;
        using CancellationTokenSource done = new();
        TaskCompletionSource reading = new(TaskCreationOptions.RunContinuationsAsynchronously);

        // On a thread of its own, and reading before the edits start: other tests may keep the thread pool busy until they end
        Task<int> reader = Task.Factory.StartNew(
            () =>
            {
                int reads = 0;
                while (!done.IsCancellationRequested)
                {
                    Assert.Equal("line one\nline two\n", original.GetText());
                    Assert.Equal("line two", original.GetLineText(1));
                    reads++;
                    reading.TrySetResult();
                }

                return reads;
            },
            TestContext.Current.CancellationToken,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);
        await Task.WhenAny(reading.Task, reader);

        Random random = new(7);
        for (int edit = 0; edit < 20_000; edit++)
        {
            int offset = random.Next(buffer.Current.Length + 1);
            if (random.Next(3) == 0 && offset < buffer.Current.Length)
            {
                buffer.Delete(offset, 1);
            }
            else
            {
                buffer.Insert(offset, random.Next(10) == 0 ? "\n" : "x");
            }
        }

        await done.CancelAsync();
        Assert.True(await reader > 0);
        Assert.Equal("line one\nline two\n", original.GetText());
        Assert.Equal(0, original.Version);
    }

    /**
    * <summary>
    * A buffer made from another's snapshot starts with its text, and the two edit apart:
    * typing in one never writes over text the other shows.
    * </summary>
    */
    [Fact]
    public void ABufferFromASnapshotEditsApart()
    {
        TextBuffer original = TextBuffer.FromText("shared");
        original.Insert(6, " typed");

        TextBuffer copy = TextBuffer.FromSnapshot(original.Current, LineEnding.CrLf);
        copy.Insert(12, " in copy");
        original.Insert(12, " in original");

        Assert.Equal("shared typed in copy", copy.Current.GetText());
        Assert.Equal("shared typed in original", original.Current.GetText());
        Assert.Equal(1, copy.Version);
        Assert.Equal(LineEnding.CrLf, copy.LineEnding);
    }

    /**
    * <summary>
    * Typing one character after another grows one piece instead of adding a piece per key.
    * </summary>
    */
    [Fact]
    public void TypingGrowsOnePiece()
    {
        TextBuffer buffer = TextBuffer.FromText("before after");

        for (int index = 0; index < 1000; index++)
        {
            buffer.Insert(7 + index, index % 50 == 49 ? "\n" : "t");
        }

        // The loaded text split in two, with the typed text between
        Assert.Equal(3, buffer.Current.PieceCount);
        Assert.Equal(21, buffer.Current.LineCount);
        PieceTree.Validate(buffer.Current.Root);
    }

    /**
    * <summary>
    * Long inserted text gets chunks of its own and keeps its lines.
    * </summary>
    */
    [Fact]
    public void LongInsertsAreStoredInChunks()
    {
        string pasted = string.Concat(Enumerable.Range(0, 20_000).Select(number => $"line {number}\r\n"));
        TextBuffer buffer = TextBuffer.FromText("[]");

        buffer.Insert(1, pasted);

        string expected = "[" + pasted.Replace("\r\n", "\n", StringComparison.Ordinal) + "]";
        Assert.Equal(expected, buffer.Current.GetText());
        Assert.Equal(20_001, buffer.Current.LineCount);
        Assert.Equal("line 12345", buffer.Current.GetLineText(12_345));
        Assert.Equal(string.Concat(buffer.Current.GetChunks(0, buffer.Current.Length).Select(chunk => chunk.ToString())), expected);
        PieceTree.Validate(buffer.Current.Root);
    }

    /**
    * <summary>
    * Offsets, lines, and columns outside the text are refused.
    * </summary>
    */
    [Fact]
    public void ArgumentsOutsideTheTextAreRefused()
    {
        TextBuffer buffer = TextBuffer.FromText("ab\ncd");
        TextSnapshot text = buffer.Current;

        Assert.Throws<ArgumentOutOfRangeException>(() => text[5]);
        Assert.Throws<ArgumentOutOfRangeException>(() => text.GetText(4, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => text.GetText(-1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => text.GetChunks(0, 6));
        Assert.Throws<ArgumentOutOfRangeException>(() => text.GetLineText(2));
        Assert.Throws<ArgumentOutOfRangeException>(() => text.GetLineStart(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => text.GetPosition(6));
        Assert.Throws<ArgumentOutOfRangeException>(() => text.GetOffset(new TextPosition(0, 3)));
        Assert.Throws<ArgumentOutOfRangeException>(() => text.GetOffset(new TextPosition(2, 0)));
        Assert.Throws<ArgumentOutOfRangeException>(() => buffer.Insert(6, "x"));
        Assert.Throws<ArgumentOutOfRangeException>(() => buffer.Delete(4, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => buffer.Replace(-1, 0, "x"));
        Assert.Equal(0, buffer.Version);
    }

    /**
    * <summary>
    * A reader that returns at most a few characters per read, as a slow stream might.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="most">The most characters per read.</param>
    */
    private sealed class TrickleReader(string text, int most) : TextReader
    {
        /** <summary>Where the next read starts.</summary> */
        private int _position;

        /** <inheritdoc/> */
        public override int Read(char[] buffer, int index, int count)
        {
            int read = Math.Min(Math.Min(count, most), text.Length - _position);
            text.CopyTo(_position, buffer, index, read);
            _position += read;
            return read;
        }
    }

    /**
    * <summary>
    * A handler of a change cannot edit the buffer, so every handler sees every edit in order;
    * the edit it reports stands.
    * </summary>
    */
    [Fact]
    public void HandlersCannotEditTheBuffer()
    {
        TextBuffer buffer = TextBuffer.FromText("hello");
        Exception? refused = null;
        buffer.Changed += (_, _) => refused = Record.Exception(() => buffer.Insert(0, "x"));

        buffer.Insert(5, "!");

        Assert.IsType<InvalidOperationException>(refused);
        Assert.Equal("hello!", buffer.Current.GetText());
        buffer.Insert(0, ">");
        Assert.Equal(">hello!", buffer.Current.GetText());
    }
}

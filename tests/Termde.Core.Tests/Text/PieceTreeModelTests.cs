/**
* PieceTreeModelTests.cs
* Author: Eric Hooks, 2026
* Purpose: Checks the text buffer against a plain string through thousands of random edits:
* after each one the text, its lines and positions, its chunks, and the piece tree's
* balance and totals must all agree.
*/

using System.Text;
using Termde.Core.Text;
using Termde.Sdk.Text;

namespace Termde.Core.Tests.Text;

/**
* <summary>
* Random edits of a <see cref="TextBuffer"/>, compared with the same edits of a string.
* The seeds are fixed, so a failure can be repeated.
* </summary>
*/
public sealed class PieceTreeModelTests
{
    /** <summary>Pieces of text the edits insert: plain, line breaks, every line ending, and long runs.</summary> */
    private static readonly string[] Fragments = ["a", "bc", "\n", "\r\n", "\r", "line\n", "日本", "x\ny\nz", "\n\n"];

    /**
    * <summary>
    * Random inserts, deletes, replaces, and several edits at once, from text of several
    * sizes, keep the buffer equal to the string.
    * </summary>
    * <param name="seed">The random seed.</param>
    * <param name="initialLength">The length of the starting text.</param>
    */
    [Theory]
    [InlineData(1, 0)]
    [InlineData(2, 100)]
    [InlineData(3, 200_000)]
    public void RandomEditsMatchAString(int seed, int initialLength)
    {
        Random random = new(seed);
        string initial = RandomText(random, initialLength);
        TextBuffer buffer = TextBuffer.FromText(initial);
        StringBuilder model = new(Normalize(initial));

        for (int step = 0; step < 3000; step++)
        {
            int choice = random.Next(10);
            if (choice < 7)
            {
                int offset = random.Next(model.Length + 1);
                int length = random.Next(4) == 0 ? random.Next(Math.Min(50, model.Length - offset) + 1) : 0;
                string text = random.Next(30) == 0 ? RandomText(random, 6000) : RandomText(random, random.Next(1, 4));
                buffer.Replace(offset, length, text);
                model.Remove(offset, length).Insert(offset, Normalize(text));
            }
            else if (choice < 9)
            {
                int offset = random.Next(model.Length + 1);
                int length = random.Next(Math.Min(200, model.Length - offset) + 1);
                buffer.Delete(offset, length);
                model.Remove(offset, length);
            }
            else
            {
                // Applied to the string from the last edit back, in the order the buffer promises
                List<TextEdit> edits = RandomEdits(random, model.Length);
                TextChangeSet result = buffer.Edit(edits);
                foreach ((TextEdit edit, _) in edits.Select((edit, index) => (edit, index)).OrderByDescending(entry => entry.edit.Offset).ThenByDescending(entry => entry.edit.End).ThenByDescending(entry => entry.index))
                {
                    model.Remove(edit.Offset, edit.Length).Insert(edit.Offset, Normalize(edit.Text));
                }

                Assert.All(result.Changes.Zip(result.Changes.Skip(1)), pair => Assert.True(pair.First.Offset >= pair.Second.Offset));
            }

            Check(buffer.Current, model.ToString(), random);
        }
    }

    /**
    * <summary>
    * Checks a snapshot against the string it should hold.
    * </summary>
    * <param name="snapshot">The snapshot.</param>
    * <param name="expected">The text.</param>
    * <param name="random">Picks the places checked.</param>
    */
    private static void Check(TextSnapshot snapshot, string expected, Random random)
    {
        PieceTree.Validate(snapshot.Root);
        Assert.Equal(expected.Length, snapshot.Length);
        Assert.Equal(expected.Count(character => character == '\n') + 1, snapshot.LineCount);
        if (random.Next(20) == 0)
        {
            Assert.Equal(expected, snapshot.GetText());
        }

        // A few offsets, lines, and ranges, compared with the string
        for (int probe = 0; probe < 3; probe++)
        {
            int offset = random.Next(expected.Length + 1);
            int line = expected.AsSpan(0, offset).Count('\n');
            int lineStart = expected.LastIndexOf('\n', Math.Max(0, offset - 1), offset) + 1;
            if (offset == 0)
            {
                lineStart = 0;
            }

            Assert.Equal(new TextPosition(line, offset - lineStart), snapshot.GetPosition(offset));
            Assert.Equal(offset, snapshot.GetOffset(new TextPosition(line, offset - lineStart)));
            Assert.Equal(lineStart, snapshot.GetLineStart(line));
            int lineEnd = expected.IndexOf('\n', lineStart);
            Assert.Equal(expected[lineStart..(lineEnd < 0 ? expected.Length : lineEnd)], snapshot.GetLineText(line));

            int length = random.Next(Math.Min(300, expected.Length - offset) + 1);
            Assert.Equal(expected.Substring(offset, length), snapshot.GetText(offset, length));
            Assert.Equal(expected.Substring(offset, length), string.Concat(snapshot.GetChunks(offset, length).Select(chunk => chunk.ToString())));
            char[] copy = new char[length];
            snapshot.CopyTo(offset, copy);
            Assert.Equal(expected.Substring(offset, length), new string(copy));
            if (offset < expected.Length)
            {
                Assert.Equal(expected[offset], snapshot[offset]);
            }
        }
    }

    /**
    * <summary>
    * Makes several edits that do not overlap, in random order.
    * </summary>
    * <param name="random">The randomness.</param>
    * <param name="length">The text's length.</param>
    * <returns>The edits.</returns>
    */
    private static List<TextEdit> RandomEdits(Random random, int length)
    {
        // Sorted cut points, paired into ranges, so the edits cannot overlap
        int[] cuts = [.. Enumerable.Range(0, 2 * random.Next(1, 5)).Select(_ => random.Next(length + 1)).Order()];
        List<TextEdit> edits = [];
        for (int index = 0; index < cuts.Length; index += 2)
        {
            int end = random.Next(3) == 0 ? cuts[index] : cuts[index + 1];
            edits.Add(new TextEdit(cuts[index], end - cuts[index], RandomText(random, random.Next(3))));
        }

        return [.. edits.OrderBy(_ => random.Next())];
    }

    /**
    * <summary>
    * Makes random text from the fragments.
    * </summary>
    * <param name="random">The randomness.</param>
    * <param name="length">About how long; at least this long.</param>
    * <returns>The text.</returns>
    */
    private static string RandomText(Random random, int length)
    {
        StringBuilder text = new();
        while (text.Length < length)
        {
            text.Append(Fragments[random.Next(Fragments.Length)]);
        }

        return text.ToString();
    }

    /**
    * <summary>
    * Makes every line ending "\n", as the buffer stores them.
    * </summary>
    * <param name="text">The text.</param>
    * <returns>The text with "\n" endings.</returns>
    */
    private static string Normalize(string text)
    {
        return text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
    }
}

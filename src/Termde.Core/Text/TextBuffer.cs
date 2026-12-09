/**
* TextBuffer.cs
* Author: Eric Hooks, 2026
* Purpose: Editable text: a piece table whose pieces are kept in a persistent balanced tree.
* Each edit makes a new snapshot and reports what it changed, for undo, highlighting,
* language servers, and later the client/server protocol.
*/

using Termde.Sdk.Text;

namespace Termde.Core.Text;

/**
* <summary>
* The text of one buffer and its edits. The text is stored once, in chunks that never
* change (loaded and pasted text, and typed text appended to a chunk of its own); a
* balanced tree of pieces says which runs of them make up the current text. An edit splits
* and joins the tree, so it costs O(log n) in the number of pieces whatever the size of the
* text, and makes a new <see cref="TextSnapshot"/> while older ones stay as they were.
* Typing at the end of what was just typed extends the last piece instead of adding one.
*
* Line endings are "\n" inside the buffer. Text from a file, or inserted, may use "\r\n",
* "\r", or "\n", the endings language servers recognize: each becomes "\n", and
* <see cref="LineEnding"/> remembers the one the file uses, so saving writes it back.
*
* The buffer belongs to the editor loop thread: edit it and subscribe to
* <see cref="Changed"/> there. <see cref="Current"/> and the snapshots may be read from any
* thread.
* </summary>
*/
public sealed class TextBuffer
{
    /** <summary>Inserted text up to this length is appended to the typing chunk; longer text gets chunks of its own.</summary> */
    internal const int AppendLimit = 4 * 1024;

    /** <summary>The current snapshot.</summary> */
    private volatile TextSnapshot _current;

    /** <summary>The chunk typed text is appended to, created on the first small insert.</summary> */
    private TextChunk? _appendChunk;

    /** <summary>The size of the next chunk for typed text: small for a buffer that is hardly edited, larger as typing goes on.</summary> */
    private int _nextAppendCapacity = TextChunk.FirstAppendCapacity;

    /**
    * <summary>
    * Creates an empty buffer.
    * </summary>
    * <param name="lineEnding">The line ending to write the text with.</param>
    */
    public TextBuffer(LineEnding lineEnding = LineEnding.Lf)
        : this(null, lineEnding, false)
    {
    }

    /**
    * <summary>
    * Creates a buffer over a piece tree.
    * </summary>
    * <param name="root">The tree.</param>
    * <param name="lineEnding">The line ending to write the text with.</param>
    * <param name="mixedLineEndings">Whether the text had more than one kind of line ending.</param>
    */
    private TextBuffer(PieceNode? root, LineEnding lineEnding, bool mixedLineEndings)
    {
        _current = new TextSnapshot(root, 0);
        LineEnding = lineEnding;
        MixedLineEndings = mixedLineEndings;
    }

    /**
    * <summary>
    * Raised after each edit that changed the text, on the thread that made it.
    * </summary>
    */
    public event EventHandler<TextChangeSet>? Changed;

    /** <summary>The text now. Readable from any thread.</summary> */
    public TextSnapshot Current => _current;

    /** <summary>The version of the text now: zero when created, one more after each edit.</summary> */
    public long Version => _current.Version;

    /** <summary>The line ending the text is written with: the one most of the loaded text's lines used, unless changed since.</summary> */
    public LineEnding LineEnding { get; set; }

    /**
    * <summary>
    * Whether the loaded text had more than one kind of line ending. All of them became
    * <see cref="LineEnding"/>, so saving changes the others; the user should be told.
    * </summary>
    */
    public bool MixedLineEndings { get; }

    /**
    * <summary>
    * Creates a buffer holding a text.
    * </summary>
    * <param name="text">The text, with any line endings.</param>
    * <param name="fallbackLineEnding">The line ending when the text has no line breaks.</param>
    * <returns>The buffer.</returns>
    */
    public static TextBuffer FromText(string text, LineEnding fallbackLineEnding = LineEnding.Lf)
    {
        ArgumentNullException.ThrowIfNull(text);
        TextLoader loader = new(text.Length);
        loader.Append(text);
        return FromLoader(loader, fallbackLineEnding);
    }

    /**
    * <summary>
    * Creates a buffer that starts with the text of a snapshot, from this buffer or another,
    * sharing its storage: it costs the same whatever the text's size. The new buffer's
    * version starts at zero, and its edits never reach the snapshot's buffer.
    * </summary>
    * <param name="snapshot">The text to start with.</param>
    * <param name="lineEnding">The line ending to write the text with.</param>
    * <returns>The buffer.</returns>
    */
    public static TextBuffer FromSnapshot(TextSnapshot snapshot, LineEnding lineEnding)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return new TextBuffer(snapshot.Root, lineEnding, false);
    }

    /**
    * <summary>
    * Creates a buffer from text read to its end, as from a file. Each line ending found is
    * counted, so <see cref="LineEnding"/> is the one most lines use.
    * </summary>
    * <param name="reader">The text.</param>
    * <param name="fallbackLineEnding">The line ending when the text has no line breaks.</param>
    * <returns>The buffer.</returns>
    * <exception cref="InvalidOperationException">The text is longer than <see cref="int.MaxValue"/> characters.</exception>
    * <exception cref="IOException">The text cannot be read.</exception>
    */
    public static TextBuffer Load(TextReader reader, LineEnding fallbackLineEnding = LineEnding.Lf)
    {
        ArgumentNullException.ThrowIfNull(reader);
        TextLoader loader = new();
        char[] block = new char[TextChunk.MaxLength];
        int read;
        while ((read = reader.Read(block, 0, block.Length)) > 0)
        {
            loader.Append(block.AsSpan(0, read));
        }

        return FromLoader(loader, fallbackLineEnding);
    }

    /**
    * <summary>
    * Inserts text.
    * </summary>
    * <param name="offset">Where.</param>
    * <param name="text">The text, with any line endings.</param>
    * <returns>What changed.</returns>
    * <exception cref="ArgumentOutOfRangeException">The offset is outside the text.</exception>
    */
    public TextChangeSet Insert(int offset, string text)
    {
        return Edit([TextEdit.Insert(offset, text)]);
    }

    /**
    * <summary>
    * Deletes text.
    * </summary>
    * <param name="offset">Where it starts.</param>
    * <param name="length">How many code units.</param>
    * <returns>What changed.</returns>
    * <exception cref="ArgumentOutOfRangeException">The text to delete is not inside the text.</exception>
    */
    public TextChangeSet Delete(int offset, int length)
    {
        return Edit([TextEdit.Delete(offset, length)]);
    }

    /**
    * <summary>
    * Replaces text.
    * </summary>
    * <param name="offset">Where the replaced text starts.</param>
    * <param name="length">How many code units it has.</param>
    * <param name="text">The new text, with any line endings.</param>
    * <returns>What changed.</returns>
    * <exception cref="ArgumentOutOfRangeException">The replaced text is not inside the text.</exception>
    */
    public TextChangeSet Replace(int offset, int length, string text)
    {
        return Edit([new TextEdit(offset, length, text)]);
    }

    /**
    * <summary>
    * Makes several edits as one, such as typing at several cursors or a language server's
    * formatting. Every edit's offsets refer to the text before any of them. Edits may touch
    * but not overlap; inserts at the same offset keep their order, and an insert at the
    * start of replaced text goes before the replacement. Edits that change nothing are
    * skipped; when none changes anything, the version stays and <see cref="Changed"/> is not
    * raised.
    * </summary>
    * <param name="edits">The edits.</param>
    * <returns>What changed: the changes from the end of the text to its start.</returns>
    * <exception cref="ArgumentOutOfRangeException">An edit is not inside the text.</exception>
    * <exception cref="ArgumentException">Edits overlap, or the text would grow past <see cref="int.MaxValue"/> characters.</exception>
    */
    public TextChangeSet Edit(IReadOnlyList<TextEdit> edits)
    {
        ArgumentNullException.ThrowIfNull(edits);
        TextSnapshot before = _current;
        TextEdit[] ordered = Order(edits, before.Length);

        // From the end of the text back, so each edit's offsets are still those of the text before
        PieceNode? root = before.Root;
        List<TextChange> changes = new(ordered.Length);
        for (int index = ordered.Length - 1; index >= 0; index--)
        {
            TextEdit edit = ordered[index];
            string inserted = TextLoader.NormalizeLineEndings(edit.Text);
            if (edit.Length == 0 && inserted.Length == 0)
            {
                continue;
            }

            TextSnapshot step = new(root, before.Version);
            TextPosition start = step.GetPosition(edit.Offset);
            string removed = step.GetText(edit.Offset, edit.Length);
            changes.Add(new TextChange(edit.Offset, removed, inserted, start, step.GetPosition(edit.End), EndOf(start, inserted)));
            root = Apply(root, edit.Offset, edit.Length, inserted);
        }

        if (changes.Count == 0)
        {
            return new TextChangeSet(before, before, []);
        }

        TextSnapshot after = new(root, before.Version + 1);
        _current = after;
        TextChangeSet changeSet = new(before, after, changes);
        Changed?.Invoke(this, changeSet);
        return changeSet;
    }

    /**
    * <summary>
    * Creates a buffer from loaded text.
    * </summary>
    * <param name="loader">The loader, with all the text appended.</param>
    * <param name="fallbackLineEnding">The line ending when the text has no line breaks.</param>
    * <returns>The buffer.</returns>
    */
    private static TextBuffer FromLoader(TextLoader loader, LineEnding fallbackLineEnding)
    {
        PieceNode? root = PieceTree.Build(loader.Finish());
        return new TextBuffer(root, loader.GetLineEnding(fallbackLineEnding), loader.MixedLineEndings);
    }

    /**
    * <summary>
    * Checks edits and sorts them by where they start, then by where they end, then by
    * their order in the list.
    * </summary>
    * <param name="edits">The edits.</param>
    * <param name="length">The text's length.</param>
    * <returns>The sorted edits.</returns>
    */
    private static TextEdit[] Order(IReadOnlyList<TextEdit> edits, int length)
    {
        long growth = 0;
        foreach (TextEdit edit in edits)
        {
            ArgumentNullException.ThrowIfNull(edit.Text, nameof(edits));
            ArgumentOutOfRangeException.ThrowIfNegative(edit.Offset, nameof(edits));
            ArgumentOutOfRangeException.ThrowIfNegative(edit.Length, nameof(edits));
            ArgumentOutOfRangeException.ThrowIfGreaterThan(edit.Offset, length - edit.Length, nameof(edits));
            growth += edit.Text.Length - edit.Length;
        }

        if (length + growth > int.MaxValue)
        {
            throw new ArgumentException($"The text would be longer than {int.MaxValue:N0} characters, the most a buffer holds.", nameof(edits));
        }

        TextEdit[] ordered = [.. edits.Select((edit, index) => (edit, index)).OrderBy(entry => entry.edit.Offset).ThenBy(entry => entry.edit.End).ThenBy(entry => entry.index).Select(entry => entry.edit)];
        for (int index = 1; index < ordered.Length; index++)
        {
            if (ordered[index].Offset < ordered[index - 1].End)
            {
                throw new ArgumentException($"Edits overlap: {ordered[index - 1].Offset}+{ordered[index - 1].Length} and {ordered[index].Offset}+{ordered[index].Length}.", nameof(edits));
            }
        }

        return ordered;
    }

    /**
    * <summary>
    * Works out where inserted text ends.
    * </summary>
    * <param name="start">Where it starts.</param>
    * <param name="text">The text, with "\n" line breaks.</param>
    * <returns>The position after it.</returns>
    */
    private static TextPosition EndOf(TextPosition start, string text)
    {
        int lastBreak = text.LastIndexOf('\n');
        if (lastBreak < 0)
        {
            return start with { Column = start.Column + text.Length };
        }

        return new TextPosition(start.Line + text.AsSpan().Count('\n'), text.Length - lastBreak - 1);
    }

    /**
    * <summary>
    * Replaces text in a tree.
    * </summary>
    * <param name="root">The tree.</param>
    * <param name="offset">Where the replaced text starts.</param>
    * <param name="length">How long it is.</param>
    * <param name="text">The new text, with "\n" line breaks.</param>
    * <returns>The new tree.</returns>
    */
    private PieceNode? Apply(PieceNode? root, int offset, int length, string text)
    {
        (PieceNode? left, PieceNode? rest) = PieceTree.Split(root, offset);
        PieceNode? right = length == 0 ? rest : PieceTree.Split(rest, length).Right;
        if (text.Length == 0)
        {
            return PieceTree.Concat(left, right);
        }

        if (text.Length > AppendLimit)
        {
            TextLoader loader = new(text.Length);
            loader.Append(text);
            return PieceTree.Concat(PieceTree.Concat(left, PieceTree.Build(loader.Finish())), right);
        }

        return PieceTree.Concat(AppendTyped(left, text), right);
    }

    /**
    * <summary>
    * Adds short text after a tree through the typing chunk. When the tree's last piece is
    * the text appended to the chunk just before, as when typing, the piece grows instead of
    * a new one being added.
    * </summary>
    * <param name="left">The text before the insert.</param>
    * <param name="text">The text, at most <see cref="AppendLimit"/> long.</param>
    * <returns>The text before with the new text after it.</returns>
    */
    private PieceNode AppendTyped(PieceNode? left, string text)
    {
        if (_appendChunk is null || _appendChunk.Free < text.Length)
        {
            int capacity = Math.Max(_nextAppendCapacity, text.Length);
            _appendChunk = TextChunk.ForAppending(capacity);
            _nextAppendCapacity = Math.Min(TextChunk.MaxAppendCapacity, capacity * 2);
        }

        int chunkEnd = _appendChunk.Length;
        Piece added = _appendChunk.Append(text);
        if (left is not null)
        {
            Piece last = PieceTree.Last(left);
            if (last.Chunk == _appendChunk && last.End == chunkEnd)
            {
                (PieceNode? rest, _) = PieceTree.SplitLast(left);
                return PieceTree.Join(rest, last.Extend(added), null);
            }
        }

        return PieceTree.Join(left, added, null);
    }
}

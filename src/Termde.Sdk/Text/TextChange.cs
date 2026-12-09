/**
* TextChange.cs
* Author: Eric Hooks, 2026
* Purpose: Edits asked of a text buffer, and the changes it reports for them: what was
* removed and inserted where, in offsets and in lines and columns, for undo, highlighting,
* language servers, and later the client/server protocol. Offsets kept elsewhere (cursors,
* marks, diagnostics) follow the text through a change with MapOffset.
*/

namespace Termde.Sdk.Text;

/**
* <summary>
* An edit to ask of a text buffer: replace <paramref name="Length"/> characters at
* <paramref name="Offset"/> with <paramref name="Text"/>. A length of zero inserts; empty
* text deletes. Line breaks in the text may be "\n", "\r\n", or "\r"; the buffer stores
* each as "\n".
* </summary>
* <param name="Offset">Where the edit starts, in UTF-16 code units from the start of the text.</param>
* <param name="Length">How many code units it replaces.</param>
* <param name="Text">What it puts there.</param>
*/
public readonly record struct TextEdit(int Offset, int Length, string Text)
{
    /** <summary>Where the replaced text ends.</summary> */
    public int End => Offset + Length;

    /**
    * <summary>
    * An edit that inserts text.
    * </summary>
    * <param name="offset">Where.</param>
    * <param name="text">The text.</param>
    * <returns>The edit.</returns>
    */
    public static TextEdit Insert(int offset, string text)
    {
        return new TextEdit(offset, 0, text);
    }

    /**
    * <summary>
    * An edit that deletes text.
    * </summary>
    * <param name="offset">Where the text starts.</param>
    * <param name="length">How many code units.</param>
    * <returns>The edit.</returns>
    */
    public static TextEdit Delete(int offset, int length)
    {
        return new TextEdit(offset, length, string.Empty);
    }
}

/**
* <summary>
* One change a buffer made: <paramref name="RemovedText"/> at <paramref name="Offset"/> was
* replaced by <paramref name="InsertedText"/>. The positions say the same in lines and
* columns: the removed text ran from <paramref name="Start"/> to <paramref name="OldEnd"/>
* in the text before the change, and the inserted text runs from <paramref name="Start"/>
* to <paramref name="NewEnd"/> after it. Line breaks in both texts are "\n".
* </summary>
* <param name="Offset">Where the change starts.</param>
* <param name="RemovedText">The text removed; empty for an insertion.</param>
* <param name="InsertedText">The text inserted; empty for a deletion.</param>
* <param name="Start">Where the change starts, as a line and column.</param>
* <param name="OldEnd">Where the removed text ended, before the change.</param>
* <param name="NewEnd">Where the inserted text ends, after the change.</param>
*/
public sealed record TextChange(int Offset, string RemovedText, string InsertedText, TextPosition Start, TextPosition OldEnd, TextPosition NewEnd)
{
    /** <summary>The range the removed text took before the change.</summary> */
    public TextRange OldRange => new(Start, OldEnd);

    /** <summary>The range the inserted text takes after the change.</summary> */
    public TextRange NewRange => new(Start, NewEnd);

    /** <summary>How many lines the text gained (negative when it lost some).</summary> */
    public int LineDelta => NewEnd.Line - OldEnd.Line;

    /**
    * <summary>
    * Finds where an offset in the text before the change is after it. Offsets before the
    * change, and at the start of removed text, stay; offsets after it, and at the end of
    * removed text, move with the text after it. Offsets inside removed text, and where text
    * was only inserted, go to the edge of the inserted text that <paramref name="bias"/> names.
    * </summary>
    * <param name="offset">The offset before the change.</param>
    * <param name="bias">Which edge of the inserted text an offset inside the change, or where text was only inserted, goes to.</param>
    * <returns>The offset after the change.</returns>
    */
    public int MapOffset(int offset, OffsetBias bias)
    {
        int removedEnd = Offset + RemovedText.Length;
        bool removed = RemovedText.Length > 0;
        if (offset < Offset || (offset == Offset && removed))
        {
            return offset;
        }

        if (offset > removedEnd || (offset == removedEnd && removed))
        {
            return offset - RemovedText.Length + InsertedText.Length;
        }

        return bias == OffsetBias.Before ? Offset : Offset + InsertedText.Length;
    }
}

/**
* <summary>
* Where an offset goes when text is inserted exactly there, or when the text around it is
* replaced.
* </summary>
*/
public enum OffsetBias
{
    /** <summary>Before the inserted text: the offset stays with the text before it.</summary> */
    Before,

    /** <summary>After the inserted text: the offset stays with the text after it, as a caret does when typing.</summary> */
    After,
}

/**
* <summary>
* What one edit of a buffer did: the text before and after, and the changes between them.
* When an edit made several changes, they are listed from the end of the text to its start,
* so each change's offsets and positions hold both in the text before the edit and after
* the changes listed before it: they can be applied one after another, as language servers
* expect, or each against <paramref name="Before"/>.
* </summary>
* <param name="Before">The text before the edit.</param>
* <param name="After">The text after it.</param>
* <param name="Changes">The changes, from the end of the text to its start; empty when the edit changed nothing.</param>
*/
public sealed record TextChangeSet(ITextSnapshot Before, ITextSnapshot After, IReadOnlyList<TextChange> Changes)
{
    /**
    * <summary>
    * Finds where an offset in <see cref="Before"/> is in <see cref="After"/>, through every
    * change in turn (see <see cref="TextChange.MapOffset"/>).
    * </summary>
    * <param name="offset">The offset in the text before.</param>
    * <param name="bias">Which edge of inserted text an offset inside a change, or where text was only inserted, goes to.</param>
    * <returns>The offset in the text after.</returns>
    */
    public int MapOffset(int offset, OffsetBias bias)
    {
        foreach (TextChange change in Changes)
        {
            offset = change.MapOffset(offset, bias);
        }

        return offset;
    }
}

/**
* <summary>
* A run of text by offsets: <paramref name="Length"/> code units from <paramref name="Offset"/>.
* </summary>
* <param name="Offset">Where it starts.</param>
* <param name="Length">How many code units; zero for a place between two characters.</param>
*/
public readonly record struct TextSpan(int Offset, int Length)
{
    /** <summary>Where it ends.</summary> */
    public int End => Offset + Length;

    /** <summary>Whether it holds no text.</summary> */
    public bool IsEmpty => Length == 0;

    /**
    * <summary>
    * Creates a span from its start and end.
    * </summary>
    * <param name="start">Where it starts.</param>
    * <param name="end">Where it ends; not before the start.</param>
    * <returns>The span.</returns>
    */
    public static TextSpan FromBounds(int start, int end)
    {
        return new TextSpan(start, end - start);
    }
}

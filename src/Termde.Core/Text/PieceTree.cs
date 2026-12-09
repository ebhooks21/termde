/**
* PieceTree.cs
* Author: Eric Hooks, 2026
* Purpose: The piece table's index: a persistent balanced tree of pieces that knows, for
* every subtree, how many characters and line breaks it holds. An edit makes a new tree
* that shares all but one path with the old one, so every version of the text stays
* readable and costs almost nothing to keep.
*/

namespace Termde.Core.Text;

/**
* <summary>
* A node of the piece tree: a piece, the subtrees before and after it, and the totals of the
* whole subtree. Nodes never change; edits make new ones.
* </summary>
*/
internal sealed class PieceNode
{
    /**
    * <summary>
    * Creates a node and computes its totals.
    * </summary>
    * <param name="left">The pieces before this one.</param>
    * <param name="piece">The piece.</param>
    * <param name="right">The pieces after it.</param>
    */
    public PieceNode(PieceNode? left, Piece piece, PieceNode? right)
    {
        Left = left;
        Piece = piece;
        Right = right;
        Length = PieceTree.LengthOf(left) + piece.Length + PieceTree.LengthOf(right);
        LineBreakCount = PieceTree.LineBreaksOf(left) + piece.LineBreakCount + PieceTree.LineBreaksOf(right);
        Height = Math.Max(PieceTree.HeightOf(left), PieceTree.HeightOf(right)) + 1;
        PieceCount = (left?.PieceCount ?? 0) + 1 + (right?.PieceCount ?? 0);
    }

    /** <summary>The pieces before this one, or null.</summary> */
    public PieceNode? Left { get; }

    /** <summary>The piece.</summary> */
    public Piece Piece { get; }

    /** <summary>The pieces after this one, or null.</summary> */
    public PieceNode? Right { get; }

    /** <summary>The characters in the subtree.</summary> */
    public int Length { get; }

    /** <summary>The line breaks in the subtree.</summary> */
    public int LineBreakCount { get; }

    /** <summary>The subtree's height: one for a node without children.</summary> */
    public int Height { get; }

    /** <summary>The pieces in the subtree.</summary> */
    public int PieceCount { get; }
}

/**
* <summary>
* Operations on piece trees: building, splitting, and joining them (an AVL tree kept
* balanced by joins, after Blelloch, Ferizovic, and Sun, "Just Join for Parallel Ordered
* Sets"), and finding characters, lines, and offsets. A null tree is empty text. Every
* operation is O(log n) in the number of pieces, except building (O(n)) and copying
* (O(log n) plus the text copied).
* </summary>
*/
internal static class PieceTree
{
    /**
    * <summary>
    * The characters in a tree.
    * </summary>
    * <param name="node">The tree.</param>
    * <returns>The count.</returns>
    */
    public static int LengthOf(PieceNode? node)
    {
        return node?.Length ?? 0;
    }

    /**
    * <summary>
    * The line breaks in a tree.
    * </summary>
    * <param name="node">The tree.</param>
    * <returns>The count.</returns>
    */
    public static int LineBreaksOf(PieceNode? node)
    {
        return node?.LineBreakCount ?? 0;
    }

    /**
    * <summary>
    * The height of a tree.
    * </summary>
    * <param name="node">The tree.</param>
    * <returns>Zero for an empty tree.</returns>
    */
    public static int HeightOf(PieceNode? node)
    {
        return node?.Height ?? 0;
    }

    /**
    * <summary>
    * Builds a balanced tree of pieces.
    * </summary>
    * <param name="pieces">The pieces, in text order, none empty.</param>
    * <returns>The tree.</returns>
    */
    public static PieceNode? Build(IReadOnlyList<Piece> pieces)
    {
        return Build(pieces, 0, pieces.Count);

        static PieceNode? Build(IReadOnlyList<Piece> pieces, int start, int count)
        {
            if (count == 0)
            {
                return null;
            }

            // The middle piece is the root, so the two halves differ by at most one piece
            int middle = start + (count / 2);
            return new PieceNode(Build(pieces, start, middle - start), pieces[middle], Build(pieces, middle + 1, start + count - middle - 1));
        }
    }

    /**
    * <summary>
    * Joins two trees and a piece between them into one balanced tree.
    * </summary>
    * <param name="left">The pieces before the piece.</param>
    * <param name="piece">The piece.</param>
    * <param name="right">The pieces after it.</param>
    * <returns>The joined tree.</returns>
    */
    public static PieceNode Join(PieceNode? left, Piece piece, PieceNode? right)
    {
        int leftHeight = HeightOf(left);
        int rightHeight = HeightOf(right);
        if (leftHeight > rightHeight + 1)
        {
            return JoinRight(left!, piece, right);
        }

        if (rightHeight > leftHeight + 1)
        {
            return JoinLeft(left, piece, right!);
        }

        return new PieceNode(left, piece, right);
    }

    /**
    * <summary>
    * Joins two trees into one.
    * </summary>
    * <param name="left">The pieces that come first.</param>
    * <param name="right">The pieces that come after them.</param>
    * <returns>The joined tree.</returns>
    */
    public static PieceNode? Concat(PieceNode? left, PieceNode? right)
    {
        if (left is null)
        {
            return right;
        }

        if (right is null)
        {
            return left;
        }

        (PieceNode? rest, Piece last) = SplitLast(left);
        return Join(rest, last, right);
    }

    /**
    * <summary>
    * Splits a tree at an offset, splitting the piece there when the offset falls inside it.
    * </summary>
    * <param name="node">The tree.</param>
    * <param name="offset">Where to split, from zero to the tree's length.</param>
    * <returns>The text before the offset and the text from it.</returns>
    */
    public static (PieceNode? Left, PieceNode? Right) Split(PieceNode? node, int offset)
    {
        if (node is null)
        {
            return (null, null);
        }

        int leftLength = LengthOf(node.Left);
        if (offset < leftLength)
        {
            (PieceNode? before, PieceNode? after) = Split(node.Left, offset);
            return (before, Join(after, node.Piece, node.Right));
        }

        if (offset == leftLength)
        {
            return (node.Left, Join(null, node.Piece, node.Right));
        }

        int pieceEnd = leftLength + node.Piece.Length;
        if (offset < pieceEnd)
        {
            (Piece first, Piece second) = node.Piece.Split(offset - leftLength);
            return (Join(node.Left, first, null), Join(null, second, node.Right));
        }

        if (offset == pieceEnd)
        {
            return (Join(node.Left, node.Piece, null), node.Right);
        }

        (PieceNode? rightBefore, PieceNode? rightAfter) = Split(node.Right, offset - pieceEnd);
        return (Join(node.Left, node.Piece, rightBefore), rightAfter);
    }

    /**
    * <summary>
    * Takes the last piece off a tree.
    * </summary>
    * <param name="node">The tree.</param>
    * <returns>The tree without its last piece, and the piece.</returns>
    */
    public static (PieceNode? Before, Piece Last) SplitLast(PieceNode node)
    {
        if (node.Right is null)
        {
            return (node.Left, node.Piece);
        }

        (PieceNode? rest, Piece last) = SplitLast(node.Right);
        return (Join(node.Left, node.Piece, rest), last);
    }

    /**
    * <summary>
    * Gets the last piece of a tree.
    * </summary>
    * <param name="node">The tree.</param>
    * <returns>The piece.</returns>
    */
    public static Piece Last(PieceNode node)
    {
        while (node.Right is not null)
        {
            node = node.Right;
        }

        return node.Piece;
    }

    /**
    * <summary>
    * Gets the character at an offset.
    * </summary>
    * <param name="node">The tree.</param>
    * <param name="offset">The offset, less than the tree's length.</param>
    * <returns>The character.</returns>
    */
    public static char CharAt(PieceNode node, int offset)
    {
        while (true)
        {
            int leftLength = LengthOf(node.Left);
            if (offset < leftLength)
            {
                node = node.Left!;
                continue;
            }

            offset -= leftLength;
            if (offset < node.Piece.Length)
            {
                return node.Piece.Chunk[node.Piece.Start + offset];
            }

            offset -= node.Piece.Length;
            node = node.Right!;
        }
    }

    /**
    * <summary>
    * Counts the line breaks before an offset: the line the offset is on.
    * </summary>
    * <param name="node">The tree.</param>
    * <param name="offset">The offset, up to the tree's length.</param>
    * <returns>The count.</returns>
    */
    public static int CountLineBreaksBefore(PieceNode? node, int offset)
    {
        int count = 0;
        while (node is not null)
        {
            int leftLength = LengthOf(node.Left);
            if (offset < leftLength)
            {
                node = node.Left;
                continue;
            }

            count += LineBreaksOf(node.Left);
            offset -= leftLength;
            if (offset <= node.Piece.Length)
            {
                return count + node.Piece.CountLineBreaksBefore(offset);
            }

            count += node.Piece.LineBreakCount;
            offset -= node.Piece.Length;
            node = node.Right;
        }

        return count;
    }

    /**
    * <summary>
    * Gets the offset where a line starts: just after the line break before it.
    * </summary>
    * <param name="node">The tree.</param>
    * <param name="line">The line, from zero to the tree's line break count.</param>
    * <returns>The offset.</returns>
    */
    public static int LineStart(PieceNode? node, int line)
    {
        if (line == 0)
        {
            return 0;
        }

        // Find the line-th line break (counted from one) and return the offset after it
        int offset = 0;
        int remaining = line;
        while (true)
        {
            int leftLineBreaks = LineBreaksOf(node!.Left);
            if (remaining <= leftLineBreaks)
            {
                node = node.Left;
                continue;
            }

            remaining -= leftLineBreaks;
            offset += LengthOf(node.Left);
            if (remaining <= node.Piece.LineBreakCount)
            {
                return offset + node.Piece.OffsetAfterLineBreak(remaining - 1);
            }

            remaining -= node.Piece.LineBreakCount;
            offset += node.Piece.Length;
            node = node.Right;
        }
    }

    /**
    * <summary>
    * Copies text out of a tree.
    * </summary>
    * <param name="node">The tree.</param>
    * <param name="offset">Where the text starts.</param>
    * <param name="destination">Where to copy it; its length is how much is copied, which the tree must hold.</param>
    */
    public static void CopyTo(PieceNode? node, int offset, Span<char> destination)
    {
        while (node is not null && !destination.IsEmpty)
        {
            // The part in the left subtree, then the piece, then continue to the right
            int leftLength = LengthOf(node.Left);
            if (offset < leftLength)
            {
                int fromLeft = Math.Min(destination.Length, leftLength - offset);
                CopyTo(node.Left, offset, destination[..fromLeft]);
                destination = destination[fromLeft..];
                offset = leftLength;
            }

            int inPiece = offset - leftLength;
            if (inPiece < node.Piece.Length && !destination.IsEmpty)
            {
                int fromPiece = Math.Min(destination.Length, node.Piece.Length - inPiece);
                node.Piece.Chunk.GetSpan(node.Piece.Start + inPiece, fromPiece).CopyTo(destination);
                destination = destination[fromPiece..];
                inPiece += fromPiece;
            }

            offset = inPiece - node.Piece.Length;
            node = node.Right;
        }
    }

    /**
    * <summary>
    * Lists the stored runs of text that make up part of a tree, without copying.
    * </summary>
    * <param name="root">The tree.</param>
    * <param name="offset">Where the part starts.</param>
    * <param name="length">Its length; the tree must hold it.</param>
    * <returns>The runs, in order, none empty.</returns>
    */
    public static IEnumerable<ReadOnlyMemory<char>> GetChunks(PieceNode? root, int offset, int length)
    {
        // The nodes whose piece (and right subtree) come next, the next one on top
        Stack<PieceNode> pending = new();
        PieceNode? node = root;
        int skip = offset;
        while (node is not null && length > 0)
        {
            int leftLength = LengthOf(node.Left);
            if (skip < leftLength)
            {
                pending.Push(node);
                node = node.Left;
            }
            else if (skip < leftLength + node.Piece.Length)
            {
                pending.Push(node);
                skip -= leftLength;
                break;
            }
            else
            {
                skip -= leftLength + node.Piece.Length;
                node = node.Right;
            }
        }

        // In order from the piece that holds the offset; only the first is entered part way
        while (length > 0 && pending.Count > 0)
        {
            PieceNode current = pending.Pop();
            int take = Math.Min(length, current.Piece.Length - skip);
            yield return current.Piece.Chunk.GetMemory(current.Piece.Start + skip, take);
            length -= take;
            skip = 0;
            for (PieceNode? next = current.Right; next is not null; next = next.Left)
            {
                pending.Push(next);
            }
        }
    }

    /**
    * <summary>
    * Checks a tree's invariants, for tests: totals, heights, balance, and pieces that are
    * not empty and agree with their chunk's line breaks.
    * </summary>
    * <param name="node">The tree.</param>
    * <exception cref="InvalidOperationException">An invariant does not hold.</exception>
    */
    public static void Validate(PieceNode? node)
    {
        if (node is null)
        {
            return;
        }

        Validate(node.Left);
        Validate(node.Right);
        Piece piece = node.Piece;
        Check(piece.Length > 0, "a piece is empty");
        Check(piece.FirstLineBreak == piece.Chunk.FindLineBreak(piece.Start, 0, piece.FirstLineBreak + piece.LineBreakCount), "a piece's first line break is wrong");
        Check(piece.Span.Count('\n') == piece.LineBreakCount, "a piece's line break count is wrong");
        Check(Math.Abs(HeightOf(node.Left) - HeightOf(node.Right)) <= 1, "the tree is not balanced");
        Check(node.Height == Math.Max(HeightOf(node.Left), HeightOf(node.Right)) + 1, "a height is wrong");
        Check(node.Length == LengthOf(node.Left) + piece.Length + LengthOf(node.Right), "a length is wrong");
        Check(node.LineBreakCount == LineBreaksOf(node.Left) + piece.LineBreakCount + LineBreaksOf(node.Right), "a line break total is wrong");

        static void Check(bool condition, string problem)
        {
            if (!condition)
            {
                throw new InvalidOperationException($"Invalid piece tree: {problem}.");
            }
        }
    }

    /**
    * <summary>
    * Joins when the left tree is taller by more than one: walks down its right side to a
    * subtree of about the right tree's height, joins there, and rebalances on the way up.
    * </summary>
    * <param name="left">The taller tree.</param>
    * <param name="piece">The piece between.</param>
    * <param name="right">The shorter tree.</param>
    * <returns>The joined tree.</returns>
    */
    private static PieceNode JoinRight(PieceNode left, Piece piece, PieceNode? right)
    {
        PieceNode? inner = left.Right;
        if (HeightOf(inner) <= HeightOf(right) + 1)
        {
            PieceNode joined = new(inner, piece, right);
            if (joined.Height <= HeightOf(left.Left) + 1)
            {
                return new PieceNode(left.Left, left.Piece, joined);
            }

            return RotateLeft(new PieceNode(left.Left, left.Piece, RotateRight(joined)));
        }

        PieceNode deeper = JoinRight(inner!, piece, right);
        PieceNode result = new(left.Left, left.Piece, deeper);
        return deeper.Height <= HeightOf(left.Left) + 1 ? result : RotateLeft(result);
    }

    /**
    * <summary>
    * Joins when the right tree is taller by more than one, the mirror of
    * <see cref="JoinRight"/>.
    * </summary>
    * <param name="left">The shorter tree.</param>
    * <param name="piece">The piece between.</param>
    * <param name="right">The taller tree.</param>
    * <returns>The joined tree.</returns>
    */
    private static PieceNode JoinLeft(PieceNode? left, Piece piece, PieceNode right)
    {
        PieceNode? inner = right.Left;
        if (HeightOf(inner) <= HeightOf(left) + 1)
        {
            PieceNode joined = new(left, piece, inner);
            if (joined.Height <= HeightOf(right.Right) + 1)
            {
                return new PieceNode(joined, right.Piece, right.Right);
            }

            return RotateRight(new PieceNode(RotateLeft(joined), right.Piece, right.Right));
        }

        PieceNode deeper = JoinLeft(left, piece, inner!);
        PieceNode result = new(deeper, right.Piece, right.Right);
        return deeper.Height <= HeightOf(right.Right) + 1 ? result : RotateRight(result);
    }

    /**
    * <summary>
    * Makes a node's right child the root of its subtree.
    * </summary>
    * <param name="node">The node; it has a right child.</param>
    * <returns>The rotated subtree.</returns>
    */
    private static PieceNode RotateLeft(PieceNode node)
    {
        PieceNode right = node.Right!;
        return new PieceNode(new PieceNode(node.Left, node.Piece, right.Left), right.Piece, right.Right);
    }

    /**
    * <summary>
    * Makes a node's left child the root of its subtree.
    * </summary>
    * <param name="node">The node; it has a left child.</param>
    * <returns>The rotated subtree.</returns>
    */
    private static PieceNode RotateRight(PieceNode node)
    {
        PieceNode left = node.Left!;
        return new PieceNode(left.Left, left.Piece, new PieceNode(left.Right, node.Piece, node.Right));
    }
}

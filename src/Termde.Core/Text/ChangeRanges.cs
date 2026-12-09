/**
* ChangeRanges.cs
* Author: Eric Hooks, 2026
* Purpose: What several edits did, as one list of ranges: where the text before them and the
* text after them differ. Undo keeps one list per step, however many edits the step made,
* and composes the next edit's changes into it as they come.
*/

using System.Buffers;
using Termde.Sdk.Text;

namespace Termde.Core.Text;

/**
* <summary>
* A range where two texts differ: <paramref name="OldStart"/> to <paramref name="OldEnd"/> in
* the earlier text became <paramref name="NewStart"/> to <paramref name="NewEnd"/> in the later one.
* </summary>
* <param name="OldStart">Where it starts in the earlier text.</param>
* <param name="OldEnd">Where it ends there.</param>
* <param name="NewStart">Where it starts in the later text.</param>
* <param name="NewEnd">Where it ends there.</param>
*/
internal readonly record struct ChangeRange(int OldStart, int OldEnd, int NewStart, int NewEnd)
{
    /** <summary>How much longer the later text is over this range.</summary> */
    public int Delta => (NewEnd - NewStart) - (OldEnd - OldStart);
}

/**
* <summary>
* Builds and composes lists of change ranges, always sorted from the text's start and apart
* (ranges that would touch are joined).
* </summary>
*/
internal static class ChangeRanges
{
    /** <summary>How many characters are compared at a time when looking for ranges that changed nothing.</summary> */
    private const int CompareBlock = 4096;

    /**
    * <summary>
    * Lists the ranges an edit's changes replaced.
    * </summary>
    * <param name="changes">The edit's changes.</param>
    * <returns>The ranges, from the text's start.</returns>
    */
    public static List<ChangeRange> FromChanges(TextChangeSet changes)
    {
        // Changes are listed from the end of the text, each at its offset in the text before
        List<ChangeRange> ranges = new(changes.Changes.Count);
        int delta = 0;
        for (int index = changes.Changes.Count - 1; index >= 0; index--)
        {
            TextChange change = changes.Changes[index];
            int newStart = change.Offset + delta;
            ranges.Add(new ChangeRange(change.Offset, change.Offset + change.RemovedText.Length, newStart, newStart + change.InsertedText.Length));
            delta += change.InsertedText.Length - change.RemovedText.Length;
        }

        return ranges;
    }

    /**
    * <summary>
    * Composes the ranges of two edits made one after the other into the ranges between the
    * text before the first and the text after the second. Ranges of the two that overlap or
    * touch in the text between them become one.
    * </summary>
    * <param name="first">The first edit's ranges, from the text before it to the text between.</param>
    * <param name="second">The second edit's ranges, from the text between to the text after it.</param>
    * <returns>The composed ranges.</returns>
    */
    public static List<ChangeRange> Compose(IReadOnlyList<ChangeRange> first, IReadOnlyList<ChangeRange> second)
    {
        List<ChangeRange> composed = new(first.Count + second.Count);
        int firstIndex = 0;
        int secondIndex = 0;
        int firstDelta = 0;
        int secondDelta = 0;
        while (firstIndex < first.Count || secondIndex < second.Count)
        {
            // A group starts at the earliest range left, in the text between, and takes in every range that reaches it
            int start = Math.Min(
                firstIndex < first.Count ? first[firstIndex].NewStart : int.MaxValue,
                secondIndex < second.Count ? second[secondIndex].OldStart : int.MaxValue);
            int end = start;
            int groupFirstDelta = 0;
            int groupSecondDelta = 0;
            while (true)
            {
                if (firstIndex < first.Count && first[firstIndex].NewStart <= end)
                {
                    end = Math.Max(end, first[firstIndex].NewEnd);
                    groupFirstDelta += first[firstIndex].Delta;
                    firstIndex++;
                }
                else if (secondIndex < second.Count && second[secondIndex].OldStart <= end)
                {
                    end = Math.Max(end, second[secondIndex].OldEnd);
                    groupSecondDelta += second[secondIndex].Delta;
                    secondIndex++;
                }
                else
                {
                    break;
                }
            }

            // Bounds outside every range map back through the first edit and on through the second
            ChangeRange range = new(start - firstDelta, end - firstDelta - groupFirstDelta, start + secondDelta, end + secondDelta + groupSecondDelta);
            if (range.OldStart != range.OldEnd || range.NewStart != range.NewEnd)
            {
                composed.Add(range);
            }

            firstDelta += groupFirstDelta;
            secondDelta += groupSecondDelta;
        }

        return composed;
    }

    /**
    * <summary>
    * Finds the one range two texts differ in after their common start and end, as when a
    * file changed on disk is read again: what lies between is reported as changed.
    * </summary>
    * <param name="before">The earlier text.</param>
    * <param name="after">The later text.</param>
    * <returns>The range, or none when the texts are the same.</returns>
    */
    public static List<ChangeRange> Between(ITextSnapshot before, ITextSnapshot after)
    {
        int shorter = Math.Min(before.Length, after.Length);
        int prefix = CommonLength(before, after, shorter, fromEnd: false);
        int suffix = CommonLength(before, after, shorter - prefix, fromEnd: true);
        if (prefix == before.Length && prefix == after.Length)
        {
            return [];
        }

        return [new ChangeRange(prefix, before.Length - suffix, prefix, after.Length - suffix)];
    }

    /**
    * <summary>
    * Leaves out ranges whose text is the same before and after, as when a character was
    * replaced by itself, or typed and deleted again.
    * </summary>
    * <param name="ranges">The ranges.</param>
    * <param name="before">The earlier text.</param>
    * <param name="after">The later text.</param>
    * <returns>The ranges that changed something.</returns>
    */
    public static List<ChangeRange> WithoutUnchanged(List<ChangeRange> ranges, ITextSnapshot before, ITextSnapshot after)
    {
        return ranges.FindAll(range => range.OldEnd - range.OldStart != range.NewEnd - range.NewStart || !SameText(before, range.OldStart, after, range.NewStart, range.OldEnd - range.OldStart));
    }

    /**
    * <summary>
    * Counts the characters two texts share at their start or their end, a block at a time.
    * </summary>
    * <param name="left">One text.</param>
    * <param name="right">The other.</param>
    * <param name="limit">The most to count.</param>
    * <param name="fromEnd">Whether to count from the end.</param>
    * <returns>How many characters they share.</returns>
    */
    private static int CommonLength(ITextSnapshot left, ITextSnapshot right, int limit, bool fromEnd)
    {
        char[] leftBlock = ArrayPool<char>.Shared.Rent(CompareBlock);
        char[] rightBlock = ArrayPool<char>.Shared.Rent(CompareBlock);
        try
        {
            int common = 0;
            while (common < limit)
            {
                int count = Math.Min(CompareBlock, limit - common);
                left.CopyTo(fromEnd ? left.Length - common - count : common, leftBlock.AsSpan(0, count));
                right.CopyTo(fromEnd ? right.Length - common - count : common, rightBlock.AsSpan(0, count));
                Span<char> leftPart = leftBlock.AsSpan(0, count);
                Span<char> rightPart = rightBlock.AsSpan(0, count);
                if (fromEnd)
                {
                    leftPart.Reverse();
                    rightPart.Reverse();
                }

                int same = leftPart.CommonPrefixLength(rightPart);
                common += same;
                if (same < count)
                {
                    break;
                }
            }

            return common;
        }
        finally
        {
            ArrayPool<char>.Shared.Return(leftBlock);
            ArrayPool<char>.Shared.Return(rightBlock);
        }
    }

    /**
    * <summary>
    * Compares text in two snapshots, a block at a time.
    * </summary>
    * <param name="left">One snapshot.</param>
    * <param name="leftStart">Where its text starts.</param>
    * <param name="right">The other snapshot.</param>
    * <param name="rightStart">Where its text starts.</param>
    * <param name="length">How many characters to compare.</param>
    * <returns>Whether the texts are the same.</returns>
    */
    private static bool SameText(ITextSnapshot left, int leftStart, ITextSnapshot right, int rightStart, int length)
    {
        char[] leftBlock = ArrayPool<char>.Shared.Rent(CompareBlock);
        char[] rightBlock = ArrayPool<char>.Shared.Rent(CompareBlock);
        try
        {
            for (int done = 0; done < length; done += CompareBlock)
            {
                int count = Math.Min(CompareBlock, length - done);
                left.CopyTo(leftStart + done, leftBlock.AsSpan(0, count));
                right.CopyTo(rightStart + done, rightBlock.AsSpan(0, count));
                if (!leftBlock.AsSpan(0, count).SequenceEqual(rightBlock.AsSpan(0, count)))
                {
                    return false;
                }
            }

            return true;
        }
        finally
        {
            ArrayPool<char>.Shared.Return(leftBlock);
            ArrayPool<char>.Shared.Return(rightBlock);
        }
    }
}

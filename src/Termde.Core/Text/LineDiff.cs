/**
* LineDiff.cs
* Author: Eric Hooks, 2026
* Purpose: Finds the lines in which two texts differ, with Myers' algorithm, as git does.
*/

namespace Termde.Core.Text;

/**
* <summary>
* Lines that differ: <paramref name="OldCount"/> lines of the earlier text, from
* <paramref name="OldStart"/>, became <paramref name="NewCount"/> lines of the later one.
* </summary>
* <param name="OldStart">The first line in the earlier text, from zero.</param>
* <param name="OldCount">How many; zero when lines were added.</param>
* <param name="NewStart">The first line in the later text, from zero.</param>
* <param name="NewCount">How many; zero when lines were deleted.</param>
*/
public readonly record struct LineHunk(int OldStart, int OldCount, int NewStart, int NewCount);

/**
* <summary>
* Compares texts by lines.
* </summary>
*/
public static class LineDiff
{
    /** <summary>How many lines may differ before the rest counts as one change: beyond it the search is slow, and its answer of little use.</summary> */
    private const int MaxDifferences = 2000;

    /**
    * <summary>
    * Compares two texts.
    * </summary>
    * <param name="before">The earlier text's lines.</param>
    * <param name="after">The later text's lines.</param>
    * <returns>Where they differ, in order; no two touch.</returns>
    */
    public static IReadOnlyList<LineHunk> Compare(IReadOnlyList<string> before, IReadOnlyList<string> after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        Dictionary<string, int> numbers = new(StringComparer.Ordinal);
        int[] old = Number(before);
        int[] now = Number(after);

        int start = 0;
        while (start < old.Length && start < now.Length && old[start] == now[start])
        {
            start++;
        }

        int end = 0;
        while (end < old.Length - start && end < now.Length - start && old[^(end + 1)] == now[^(end + 1)])
        {
            end++;
        }

        // Each line of the middle that is in both, by pairs of lines
        List<(int Old, int New)> kept = Match(old.AsSpan(start, old.Length - start - end), now.AsSpan(start, now.Length - start - end));
        List<LineHunk> hunks = [];
        int oldAt = start;
        int newAt = start;
        foreach ((int oldLine, int newLine) in kept.Select(pair => (pair.Old + start, pair.New + start)).Append((old.Length - end, now.Length - end)))
        {
            if (oldLine > oldAt || newLine > newAt)
            {
                hunks.Add(new LineHunk(oldAt, oldLine - oldAt, newAt, newLine - newAt));
            }

            oldAt = oldLine + 1;
            newAt = newLine + 1;
        }

        Slide(hunks, old, now);
        return hunks;

        // Lines compare faster as numbers
        int[] Number(IReadOnlyList<string> lines)
        {
            int[] numbered = new int[lines.Count];
            for (int index = 0; index < numbered.Length; index++)
            {
                if (!numbers.TryGetValue(lines[index], out numbered[index]))
                {
                    numbered[index] = numbers.Count;
                    numbers.Add(lines[index], numbers.Count);
                }
            }

            return numbered;
        }
    }

    /**
    * <summary>
    * Finds the longest list of lines two texts have in common.
    * </summary>
    * <param name="old">The earlier text's lines.</param>
    * <param name="now">The later text's lines.</param>
    * <returns>The lines' places in both, in order; none when too many differ.</returns>
    */
    private static List<(int Old, int New)> Match(ReadOnlySpan<int> old, ReadOnlySpan<int> now)
    {
        if (old.IsEmpty || now.IsEmpty)
        {
            return [];
        }

        // reach[k] is the furthest line of the earlier text got to on the diagonal k (old - new)
        int most = Math.Min(MaxDifferences, old.Length + now.Length);
        int[] reach = new int[(2 * most) + 2];
        List<int[]> steps = [];
        for (int differences = 0; differences <= most; differences++)
        {
            for (int diagonal = -differences; diagonal <= differences; diagonal += 2)
            {
                int at = IsDown(reach, most, differences, diagonal) ? reach[most + diagonal + 1] : reach[most + diagonal - 1] + 1;
                while (at < old.Length && at - diagonal < now.Length && at - diagonal >= 0 && old[at] == now[at - diagonal])
                {
                    at++;
                }

                reach[most + diagonal] = at;
                if (at >= old.Length && at - diagonal >= now.Length)
                {
                    return Trace(steps, old.Length, now.Length);
                }
            }

            steps.Add(reach[(most - differences)..(most + differences + 1)]);
        }

        return [];
    }

    /**
    * <summary>
    * Tells whether the way to a diagonal is a line added rather than one deleted.
    * </summary>
    * <param name="reach">How far each diagonal got.</param>
    * <param name="middle">The index of the diagonal 0.</param>
    * <param name="differences">How many lines differ so far.</param>
    * <param name="diagonal">The diagonal.</param>
    * <returns>True for a line added.</returns>
    */
    private static bool IsDown(int[] reach, int middle, int differences, int diagonal)
    {
        return diagonal == -differences || (diagonal != differences && reach[middle + diagonal - 1] < reach[middle + diagonal + 1]);
    }

    /**
    * <summary>
    * Goes the way found back from the end.
    * </summary>
    * <param name="steps">How far each diagonal got, for each number of differences before the last.</param>
    * <param name="oldCount">The earlier text's lines.</param>
    * <param name="newCount">The later text's lines.</param>
    * <returns>The lines both have, in order.</returns>
    */
    private static List<(int Old, int New)> Trace(List<int[]> steps, int oldCount, int newCount)
    {
        List<(int Old, int New)> kept = [];
        int old = oldCount;
        int now = newCount;
        for (int differences = steps.Count; differences > 0; differences--)
        {
            int[] reach = steps[differences - 1];
            int middle = differences - 1;
            int diagonal = old - now;

            // The step before has the diagonals up to one less either side
            bool down = diagonal == -differences || (diagonal != differences && At(diagonal - 1) < At(diagonal + 1));
            int from = down ? At(diagonal + 1) : At(diagonal - 1);
            int fromNew = from - (down ? diagonal + 1 : diagonal - 1);
            int afterStep = down ? from : from + 1;
            while (old > afterStep)
            {
                kept.Add((--old, --now));
            }

            (old, now) = (from, fromNew);

            int At(int wanted)
            {
                return wanted < -middle || wanted > middle ? -1 : reach[middle + wanted];
            }
        }

        while (old > 0)
        {
            kept.Add((--old, --now));
        }

        kept.Reverse();
        return kept;
    }

    /**
    * <summary>
    * Moves lines added or deleted among lines like them as far down as they go, as git does:
    * a method added after another then starts with its own first line, not with the brace
    * before it.
    * </summary>
    * <param name="hunks">The differences, changed in place.</param>
    * <param name="old">The earlier text's lines.</param>
    * <param name="now">The later text's lines.</param>
    */
    private static void Slide(List<LineHunk> hunks, int[] old, int[] now)
    {
        for (int index = hunks.Count - 1; index >= 0; index--)
        {
            LineHunk hunk = hunks[index];
            if (hunk.OldCount > 0 && hunk.NewCount > 0)
            {
                continue;
            }

            (int[] lines, int start, int count) = hunk.OldCount == 0 ? (now, hunk.NewStart, hunk.NewCount) : (old, hunk.OldStart, hunk.OldCount);

            // At least one line stays between it and the next
            int limit = index + 1 < hunks.Count ? hunks[index + 1].NewStart - hunk.NewStart - hunk.NewCount - 1 : int.MaxValue;
            int moved = 0;
            while (moved < limit && start + count + moved < lines.Length && lines[start + moved] == lines[start + count + moved])
            {
                moved++;
            }

            hunks[index] = hunk with { OldStart = hunk.OldStart + moved, NewStart = hunk.NewStart + moved };
        }
    }
}

/**
* FileDiff.cs
* Author: Eric Hooks, 2026
* Purpose: The differences between two versions of a file, and the rows that show them: in one
* column, the old lines above the new ones, or in two, side by side.
*/

using System.Globalization;
using Termde.Core.Text;
using Termde.Sdk.Views;

namespace Termde.Core.VersionControl;

/**
* <summary>
* The rows of a diff at a width.
* </summary>
* <param name="Rows">What each says.</param>
* <param name="Changes">The row each change starts at, in order.</param>
* <param name="Lines">The line of the new version each row shows, counted from zero, or the next one there is for a row without one.</param>
*/
internal sealed record DiffRows(IReadOnlyList<StyledLine> Rows, IReadOnlyList<int> Changes, IReadOnlyList<int> Lines);

/**
* <summary>
* The differences between two versions of a file. It does not change.
* </summary>
*/
internal sealed class FileDiff
{
    /** <summary>How many lines that did not change are shown before and after one that did, as git shows.</summary> */
    private const int Context = 3;

    /** <summary>The fewest cells a column of text gets, however narrow the view is.</summary> */
    private const int MinTextWidth = 8;

    /** <summary>The old version's lines.</summary> */
    private readonly IReadOnlyList<string> _old;

    /** <summary>The new version's lines.</summary> */
    private readonly IReadOnlyList<string> _new;

    /** <summary>What differs.</summary> */
    private readonly IReadOnlyList<LineHunk> _hunks;

    /**
    * <summary>Compares two versions of a file.</summary>
    * <param name="before">The old one's lines; none for a file that is new.</param>
    * <param name="after">The new one's lines; none for a file that is gone.</param>
    */
    public FileDiff(IReadOnlyList<string> before, IReadOnlyList<string> after)
    {
        _old = before;
        _new = after;
        _hunks = LineDiff.Compare(before, after);
    }

    /** <summary>How many places differ.</summary> */
    public int Count => _hunks.Count;

    /** <summary>How many lines are new.</summary> */
    public int Added => _hunks.Sum(hunk => hunk.NewCount);

    /** <summary>How many lines are gone.</summary> */
    public int Deleted => _hunks.Sum(hunk => hunk.OldCount);

    /**
    * <summary>
    * Lays the differences out.
    * </summary>
    * <param name="sideBySide">Whether the versions are beside each other.</param>
    * <param name="width">The cells each row has.</param>
    * <param name="tabSize">The cells between tab stops.</param>
    * <returns>The rows.</returns>
    */
    public DiffRows Lay(bool sideBySide, int width, int tabSize)
    {
        Layout layout = new(this, sideBySide, width, tabSize);
        int next = 0;
        while (next < _hunks.Count)
        {
            // Changes with few lines between them are shown together
            int last = next;
            while (last + 1 < _hunks.Count && _hunks[last + 1].OldStart - End(_hunks[last]) <= 2 * Context)
            {
                last++;
            }

            layout.AddPart(next, last);
            next = last + 1;
        }

        return layout.Result;
    }

    /**
    * <summary>Gives the line of the old version after a change.</summary>
    * <param name="hunk">The change.</param>
    * <returns>The line.</returns>
    */
    private static int End(LineHunk hunk)
    {
        return hunk.OldStart + hunk.OldCount;
    }

    /**
    * <summary>
    * Finds the part that differs between two lines: what is left without the start and the end
    * they share, by whole characters.
    * </summary>
    * <param name="old">The old line.</param>
    * <param name="now">The new one.</param>
    * <returns>Where it starts in both, and where it ends in each; null when they share too little for the rest to say anything.</returns>
    */
    private static (int Start, int OldEnd, int NewEnd)? Differing(string old, string now)
    {
        int start = 0;
        foreach (CellCluster cluster in TextCells.Enumerate(old, 1))
        {
            int end = cluster.Column + cluster.Length;
            if (end > now.Length || string.CompareOrdinal(old, cluster.Column, now, cluster.Column, cluster.Length) != 0)
            {
                break;
            }

            start = end;
        }

        int tail = 0;
        int most = Math.Min(old.Length, now.Length) - start;
        while (tail < most && old[^(tail + 1)] == now[^(tail + 1)])
        {
            tail++;
        }

        // Not in the middle of a character made of several
        while (tail > 0 && (!IsBoundary(old, old.Length - tail) || !IsBoundary(now, now.Length - tail)))
        {
            tail--;
        }

        int shared = old.AsSpan(0, start).Trim().Length + old.AsSpan(old.Length - tail).Trim().Length;
        return shared * 3 < Math.Max(old.AsSpan().Trim().Length, now.AsSpan().Trim().Length) ? null : (start, old.Length - tail, now.Length - tail);
    }

    /**
    * <summary>Tells whether a character starts at an offset of a line.</summary>
    * <param name="text">The line.</param>
    * <param name="offset">The offset.</param>
    * <returns>Whether one does, or the line ends there.</returns>
    */
    private static bool IsBoundary(string text, int offset)
    {
        foreach (CellCluster cluster in TextCells.Enumerate(text, 1))
        {
            if (cluster.Column >= offset)
            {
                return cluster.Column == offset;
            }
        }

        return offset == text.Length;
    }

    /** <summary>Lays rows out.</summary> */
    private sealed class Layout
    {
        /** <summary>What is laid out.</summary> */
        private readonly FileDiff _diff;

        /** <summary>Whether the versions are beside each other.</summary> */
        private readonly bool _sideBySide;

        /** <summary>The cells of a line's number.</summary> */
        private readonly int _digits;

        /** <summary>The cells of a line's text.</summary> */
        private readonly int _textWidth;

        /** <summary>The cells between tab stops.</summary> */
        private readonly int _tabSize;

        /** <summary>The rows.</summary> */
        private readonly List<StyledLine> _rows = [];

        /** <summary>The row of each change.</summary> */
        private readonly List<int> _changes = [];

        /** <summary>The new version's line of each row.</summary> */
        private readonly List<int> _lines = [];

        /**
        * <summary>Starts with no rows.</summary>
        * <param name="diff">What is laid out.</param>
        * <param name="sideBySide">Whether the versions are beside each other.</param>
        * <param name="width">The cells each row has.</param>
        * <param name="tabSize">The cells between tab stops.</param>
        */
        public Layout(FileDiff diff, bool sideBySide, int width, int tabSize)
        {
            _diff = diff;
            _sideBySide = sideBySide;
            _tabSize = tabSize;
            _digits = Math.Max(3, Math.Max(diff._old.Count, diff._new.Count).ToString(CultureInfo.InvariantCulture).Length);

            // One column has both numbers, each with a space after it, and the sign; each of two has a number and a sign, and a line is between them
            int text = sideBySide ? ((width - 1) / 2) - _digits - 3 : width - (2 * _digits) - 4;
            _textWidth = Math.Max(MinTextWidth, text);
        }

        /** <summary>The rows laid out.</summary> */
        public DiffRows Result => new(_rows, _changes, _lines);

        /**
        * <summary>Adds changes near each other, under a line that says where they are.</summary>
        * <param name="first">The first change.</param>
        * <param name="last">The last.</param>
        */
        public void AddPart(int first, int last)
        {
            LineHunk start = _diff._hunks[first];
            LineHunk end = _diff._hunks[last];
            int before = Math.Min(Context, start.OldStart);
            int after = Math.Min(Context, _diff._old.Count - End(end));
            int oldStart = start.OldStart - before;
            int newStart = start.NewStart - before;
            if (_rows.Count > 0)
            {
                Add(StyledLine.Empty, newStart);
            }

            Add(StyledLine.Plain($"@@ {Range("-", oldStart, End(end) + after - oldStart)} {Range("+", newStart, end.NewStart + end.NewCount + after - newStart)} @@", VersionControlThemeTokens.DiffPlaceToken), newStart);
            int old = oldStart;
            int now = newStart;
            for (int index = first; index <= last; index++)
            {
                LineHunk hunk = _diff._hunks[index];
                AddSame(old, now, hunk.OldStart - old);
                _changes.Add(_rows.Count);
                AddChange(hunk);
                old = End(hunk);
                now = hunk.NewStart + hunk.NewCount;
            }

            AddSame(old, now, after);
        }

        /**
        * <summary>Writes where lines are, as git does: from 1, and the line before for none.</summary>
        * <param name="sign">Which version they are in.</param>
        * <param name="start">The first, from zero.</param>
        * <param name="count">How many.</param>
        * <returns>The text.</returns>
        */
        private static string Range(string sign, int start, int count)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{sign}{(count == 0 ? start : start + 1)},{count}");
        }

        /**
        * <summary>Adds lines that are in both versions.</summary>
        * <param name="old">The first in the old one.</param>
        * <param name="now">The first in the new one.</param>
        * <param name="count">How many.</param>
        */
        private void AddSame(int old, int now, int count)
        {
            for (int index = 0; index < count; index++)
            {
                List<StyledLine> text = Wrap(_diff._old[old + index], StyleTokens.Default, null, 0, 0);
                if (_sideBySide)
                {
                    AddBeside(old + index, text, ' ', StyleTokens.Default, now + index, text, ' ', StyleTokens.Default, now + index);
                }
                else
                {
                    AddLine(old + index, now + index, ' ', StyleTokens.Default, text, now + index);
                }
            }
        }

        /**
        * <summary>Adds a change.</summary>
        * <param name="hunk">The change.</param>
        */
        private void AddChange(LineHunk hunk)
        {
            List<StyledLine>[] old = new List<StyledLine>[hunk.OldCount];
            List<StyledLine>[] now = new List<StyledLine>[hunk.NewCount];
            for (int index = 0; index < Math.Max(old.Length, now.Length); index++)
            {
                string? before = index < old.Length ? _diff._old[hunk.OldStart + index] : null;
                string? after = index < now.Length ? _diff._new[hunk.NewStart + index] : null;
                (int Start, int OldEnd, int NewEnd)? differing = before is null || after is null ? null : Differing(before, after);
                if (before is not null)
                {
                    old[index] = Wrap(before, VersionControlThemeTokens.DiffDeletedToken, VersionControlThemeTokens.DiffDeletedTextToken, differing?.Start ?? 0, differing?.OldEnd ?? 0);
                }

                if (after is not null)
                {
                    now[index] = Wrap(after, VersionControlThemeTokens.DiffAddedToken, VersionControlThemeTokens.DiffAddedTextToken, differing?.Start ?? 0, differing?.NewEnd ?? 0);
                }
            }

            if (_sideBySide)
            {
                for (int index = 0; index < Math.Max(old.Length, now.Length); index++)
                {
                    AddBeside(
                        index < old.Length ? hunk.OldStart + index : null,
                        old.ElementAtOrDefault(index) ?? [],
                        '-',
                        VersionControlThemeTokens.DiffDeletedToken,
                        index < now.Length ? hunk.NewStart + index : null,
                        now.ElementAtOrDefault(index) ?? [],
                        '+',
                        VersionControlThemeTokens.DiffAddedToken,
                        hunk.NewStart + Math.Min(index, now.Length));
                }

                return;
            }

            for (int index = 0; index < old.Length; index++)
            {
                AddLine(hunk.OldStart + index, null, '-', VersionControlThemeTokens.DiffDeletedToken, old[index], hunk.NewStart);
            }

            for (int index = 0; index < now.Length; index++)
            {
                AddLine(null, hunk.NewStart + index, '+', VersionControlThemeTokens.DiffAddedToken, now[index], hunk.NewStart + index);
            }
        }

        /**
        * <summary>Adds a line across the view.</summary>
        * <param name="old">Its number in the old version, from zero; null when it is not there.</param>
        * <param name="now">Its number in the new one.</param>
        * <param name="sign">Its sign.</param>
        * <param name="token">The sign's token.</param>
        * <param name="text">Its rows.</param>
        * <param name="line">The new version's line there.</param>
        */
        private void AddLine(int? old, int? now, char sign, string token, List<StyledLine> text, int line)
        {
            for (int row = 0; row < text.Count; row++)
            {
                string numbers = $"{Number(row == 0 ? old : null)} {Number(row == 0 ? now : null)} ";
                Add(new StyledLine([new StyledSpan(numbers, StyleTokens.EditorLineNumber), new StyledSpan($"{(row == 0 ? sign : ' ')} ", token), .. text[row].Spans]), line);
            }
        }

        /**
        * <summary>Adds a line of each version, beside each other.</summary>
        * <param name="old">The old one's number, from zero; null for none.</param>
        * <param name="left">Its rows.</param>
        * <param name="leftSign">Its sign.</param>
        * <param name="leftToken">The sign's token.</param>
        * <param name="now">The new one's number; null for none.</param>
        * <param name="right">Its rows.</param>
        * <param name="rightSign">Its sign.</param>
        * <param name="rightToken">The sign's token.</param>
        * <param name="line">The new version's line there.</param>
        */
        private void AddBeside(int? old, List<StyledLine> left, char leftSign, string leftToken, int? now, List<StyledLine> right, char rightSign, string rightToken, int line)
        {
            for (int row = 0; row < Math.Max(left.Count, right.Count); row++)
            {
                StyledLine? before = left.ElementAtOrDefault(row);
                StyledLine? after = right.ElementAtOrDefault(row);
                int used = before is null ? 0 : before.Spans.Sum(span => TextCells.GetLineWidth(span.Text, 1));
                Add(
                    new StyledLine(
                    [
                        new StyledSpan($"{Number(row == 0 ? old : null)} ", StyleTokens.EditorLineNumber),
                        new StyledSpan($"{(row == 0 && before is not null ? leftSign : ' ')} ", leftToken),
                        .. before?.Spans ?? [],
                        new StyledSpan(new string(' ', Math.Max(0, _textWidth - used))),
                        new StyledSpan("│", StyleTokens.Border),
                        new StyledSpan($"{Number(row == 0 ? now : null)} ", StyleTokens.EditorLineNumber),
                        new StyledSpan($"{(row == 0 && after is not null ? rightSign : ' ')} ", rightToken),
                        .. after?.Spans ?? [],
                    ]),
                    line);
            }
        }

        /**
        * <summary>Adds a row.</summary>
        * <param name="row">What it says.</param>
        * <param name="line">The new version's line there.</param>
        */
        private void Add(StyledLine row, int line)
        {
            _rows.Add(row);
            _lines.Add(line);
        }

        /**
        * <summary>Writes a line's number in its column.</summary>
        * <param name="line">The line, from zero; null for none.</param>
        * <returns>The cells.</returns>
        */
        private string Number(int? line)
        {
            return (line is { } number ? (number + 1).ToString(CultureInfo.InvariantCulture) : string.Empty).PadLeft(_digits);
        }

        /**
        * <summary>Cuts a line into rows as wide as its column, with tabs as spaces.</summary>
        * <param name="text">The line.</param>
        * <param name="token">The token of its text.</param>
        * <param name="differingToken">The token of the part that differs; null for a line that is in both versions.</param>
        * <param name="start">Where that part starts.</param>
        * <param name="end">Where it ends; the same when nothing is marked.</param>
        * <returns>The rows, at least one.</returns>
        */
        private List<StyledLine> Wrap(string text, string token, string? differingToken, int start, int end)
        {
            List<StyledLine> rows = [];
            List<StyledSpan> spans = [];
            System.Text.StringBuilder run = new();
            string runToken = token;
            int used = 0;
            foreach (CellCluster cluster in TextCells.Enumerate(text, _tabSize))
            {
                string shown = cluster.Kind switch
                {
                    CellClusterKind.Tab => new string(' ', cluster.Width),
                    CellClusterKind.Control => TextCells.GetControlNotation(text[cluster.Column]),
                    _ => text.Substring(cluster.Column, cluster.Length),
                };
                string now = differingToken is not null && cluster.Column >= start && cluster.Column < end ? differingToken : token;
                if (used > 0 && used + cluster.Width > _textWidth)
                {
                    EndRun();
                    rows.Add(new StyledLine([.. spans]));
                    spans.Clear();
                    used = 0;
                }

                if (now != runToken)
                {
                    EndRun();
                    runToken = now;
                }

                run.Append(shown);
                used += cluster.Width;
            }

            EndRun();
            rows.Add(new StyledLine([.. spans]));
            return rows;

            void EndRun()
            {
                if (run.Length > 0)
                {
                    spans.Add(new StyledSpan(run.ToString(), runToken));
                    run.Clear();
                }
            }
        }
    }
}

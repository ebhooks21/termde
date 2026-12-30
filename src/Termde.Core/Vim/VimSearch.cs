/**
* VimSearch.cs
* Author: Eric Hooks, 2026
* Purpose: Vim's search commands: what is typed after / and ?, with its offset and the
* searches that follow a semicolon, and where each goes from the cursor.
*/
using System.Globalization;
using System.Text;
using Termde.Core.Text;
using Termde.Sdk.Text;

namespace Termde.Core.Vim;

/**
* <summary>
* Where a search puts the cursor from the match, as typed after the pattern: <c>/pattern/e+1</c>.
* </summary>
* <param name="IsLine">Whether it counts lines from the match's, so an operator takes whole lines.</param>
* <param name="FromEnd">Whether it counts from the match's last character (e), not its first.</param>
* <param name="Amount">How many lines or characters on; negative for back.</param>
*/
internal readonly record struct VimSearchOffset(bool IsLine, bool FromEnd, int Amount)
{
    /** <summary>What an operator takes with a search that has it.</summary> */
    public VimMotionKind Kind => IsLine ? VimMotionKind.Linewise : FromEnd ? VimMotionKind.Inclusive : VimMotionKind.Exclusive;
}

/**
* <summary>
* One search.
* </summary>
* <param name="Pattern">The pattern; empty for the one last searched for.</param>
* <param name="Backward">Whether it goes to the text's start.</param>
* <param name="Offset">Where it puts the cursor; null for where the last one did.</param>
* <param name="IgnoresSmartCase">Whether a capital in the pattern does not make it match case, as for a word of the text.</param>
*/
internal sealed record VimSearch(string Pattern, bool Backward, VimSearchOffset? Offset = null, bool IgnoresSmartCase = false)
{
    /** <summary>The most lines or characters an offset counts.</summary> */
    private const int LargestAmount = 999_999_999;

    /**
    * <summary>
    * Reads what was typed after / or ?.
    * </summary>
    * <param name="typed">The text.</param>
    * <param name="backward">Whether it was typed after ?.</param>
    * <param name="error">What is wrong with it; null for nothing.</param>
    * <returns>The searches, each from where the one before it went; at least one.</returns>
    */
    public static List<VimSearch> Read(string typed, bool backward, out string? error)
    {
        List<VimSearch> searches = [];
        error = null;
        while (true)
        {
            if (typed.Length == 0)
            {
                searches.Add(new VimSearch(string.Empty, backward));
                return searches;
            }

            (string pattern, int at, _) = ReadPattern(typed, backward ? '?' : '/');
            searches.Add(new VimSearch(pattern, backward, ReadOffset(typed, ref at)));
            if (at >= typed.Length || typed[at] != ';')
            {
                return searches;
            }

            if (at + 1 >= typed.Length || typed[at + 1] is not ('/' or '?'))
            {
                error = "Expected / or ? after ;";
                return searches;
            }

            backward = typed[at + 1] == '?';
            typed = typed[(at + 2)..];
        }
    }

    /**
    * <summary>
    * Finds where the search goes.
    * </summary>
    * <param name="pattern">The pattern made ready.</param>
    * <param name="offset">Where to put the cursor from the match.</param>
    * <param name="snapshot">The text.</param>
    * <param name="text">The text, as a string.</param>
    * <param name="cursor">Where it starts.</param>
    * <param name="count">Which match to go to, from 1; 0 and less for those the other way.</param>
    * <param name="quick">Whether to give up soon, as while the pattern is typed.</param>
    * <returns>Where to, the match, and whether it went around the text's end; null when the text has no match.</returns>
    * <exception cref="System.Text.RegularExpressions.RegexMatchTimeoutException">It took too long.</exception>
    */
    public (int Offset, TextSpan Match, bool Wrapped)? Locate(VimPattern pattern, VimSearchOffset offset, ITextSnapshot snapshot, string text, int cursor, int count, bool quick)
    {
        // Back by what the offset adds, so the match it is from is not found again
        int origin = Step(snapshot, cursor, offset.IsLine ? 0 : -offset.Amount, out bool isOutside);
        int before = !isOutside ? origin : offset.Amount > 0 ? -1 : int.MaxValue;
        int lineStart = TextMotions.LineStart(snapshot, origin);
        bool IsAfter(TextSpan match)
        {
            return before != int.MaxValue && match.Offset >= lineStart && (offset.FromEnd ? BeforeEnd(snapshot, match) : Shown(snapshot, match.Offset)) > before;
        }

        bool IsBefore(TextSpan match)
        {
            return before >= 0 && (offset.FromEnd ? BeforeEnd(snapshot, match) : match.Offset) < before;
        }

        (TextSpan Match, bool Wrapped)? found = null;
        if (count == 1)
        {
            TextSpan? next = Backward ? pattern.Previous(text, lineStart, IsBefore, quick) : First(pattern.Matches(text, lineStart, quick).Where(IsAfter));
            TextSpan? around = next is not null ? null
                : Backward ? pattern.Previous(text, TextMotions.LineStart(snapshot, snapshot.Length), _ => true, quick)
                : First(pattern.Matches(text, 0, quick));
            found = next is { } near ? (near, false) : around is { } far ? (far, true) : null;
        }
        else
        {
            // The matches go around, so any count is one of them
            List<TextSpan> all = [.. pattern.Matches(text, 0, quick)];
            if (all.Count > 0)
            {
                int near = Backward ? all.FindLastIndex(IsBefore) : all.FindIndex(IsAfter);
                near = near < 0 && !Backward ? all.Count : near;
                long index = Backward ? near - ((long)count - 1) : near + ((long)count - 1);
                found = (all[(int)(((index % all.Count) + all.Count) % all.Count)], index < 0 || index >= all.Count);
            }
        }

        if (found is not { } result)
        {
            return null;
        }

        int at = offset.FromEnd ? LastOf(snapshot, result.Match) : result.Match.Offset;
        if (offset.IsLine)
        {
            long line = snapshot.GetPosition(at).Line + (long)offset.Amount;
            at = snapshot.GetLineStart((int)Math.Clamp(line, 0, snapshot.LineCount - 1));
        }
        else
        {
            at = Step(snapshot, at, offset.Amount, out _);
        }

        return (at, result.Match, result.Wrapped);
    }

    /**
    * <summary>
    * Reads a pattern up to what ends it, which in a collection it does not.
    * </summary>
    * <param name="typed">The text.</param>
    * <param name="delimiter">What ends it.</param>
    * <returns>The pattern, where what follows it starts, and whether something ended it.</returns>
    */
    public static (string Pattern, int End, bool IsClosed) ReadPattern(string typed, char delimiter)
    {
        StringBuilder pattern = new();
        bool isMagic = true;
        bool isNoMagic = false;
        for (int at = 0; at < typed.Length; at++)
        {
            char character = typed[at];
            if (character == delimiter)
            {
                return (pattern.ToString(), at + 1, true);
            }

            bool isEscaped = character == '\\' && at + 1 < typed.Length;
            char next = isEscaped ? typed[at + 1] : '\0';
            if ((character == '[' && isMagic) || (next == '[' && isNoMagic))
            {
                int start = isEscaped ? at + 2 : at + 1;
                int end = EndOfCollection(typed, start);
                pattern.Append(typed, at, end - at);
                at = end - 1;
                continue;
            }

            if (isEscaped)
            {
                // In a pattern, \? is a multi, so what is typed for a question mark is written without its backslash
                pattern.Append(delimiter == '?' && next == '?' ? "?" : typed.AsSpan(at, 2));
                at++;
                isMagic = next is 'v' or 'm' || (isMagic && next is not ('M' or 'V'));
                isNoMagic = next is 'M' or 'V' || (isNoMagic && next is not ('v' or 'm'));
                continue;
            }

            pattern.Append(character);
        }

        return (pattern.ToString(), typed.Length, false);
    }

    /**
    * <summary>
    * Where a collection ends.
    * </summary>
    * <param name="typed">The text.</param>
    * <param name="start">Where it starts, after its [.</param>
    * <returns>The offset after its ]; where it starts when nothing ends it, so the [ is one.</returns>
    */
    private static int EndOfCollection(string typed, int start)
    {
        int at = start;
        at += at < typed.Length && typed[at] == '^' ? 1 : 0;
        at += at < typed.Length && typed[at] == ']' ? 1 : 0;
        for (; at < typed.Length; at++)
        {
            if (typed[at] == ']')
            {
                return at + 1;
            }

            if (typed[at] == '\\' && at + 1 < typed.Length && typed[at + 1] is ']' or '^' or '-' or '\\')
            {
                at++;
            }
            else if (typed.AsSpan(at).StartsWith("[:", StringComparison.Ordinal) && typed.IndexOf(":]", at + 2, StringComparison.Ordinal) is var end and >= 0)
            {
                at = end + 1;
            }
        }

        return start;
    }

    /**
    * <summary>
    * Reads the offset after a pattern.
    * </summary>
    * <param name="typed">The text.</param>
    * <param name="at">Where the offset starts; then where it ends.</param>
    * <returns>The offset; none is the match's start.</returns>
    */
    public static VimSearchOffset ReadOffset(string typed, ref int at)
    {
        char first = at < typed.Length ? typed[at] : '\0';
        bool isLine = first is '+' or '-' || char.IsAsciiDigit(first);
        bool fromEnd = first == 'e';
        at += first is 'e' or 's' or 'b' ? 1 : 0;

        char sign = at < typed.Length && typed[at] is '+' or '-' ? typed[at++] : '\0';
        int digits = at;
        while (at < typed.Length && char.IsAsciiDigit(typed[at]))
        {
            at++;
        }

        int amount = digits == at ? (sign == '\0' ? 0 : 1)
            : int.TryParse(typed.AsSpan(digits, at - digits), NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? Math.Min(number, LargestAmount)
            : LargestAmount;
        return new VimSearchOffset(isLine, fromEnd, sign == '-' ? -amount : amount);
    }

    /**
    * <summary>
    * Steps from a place by characters, over line breaks, as far as there are any.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="offset">Where from.</param>
    * <param name="amount">How many; negative for back.</param>
    * <param name="isOutside">Whether there were fewer.</param>
    * <returns>Where to.</returns>
    */
    private static int Step(ITextSnapshot text, int offset, int amount, out bool isOutside)
    {
        VimSteps steps = new(text, offset);
        isOutside = false;
        for (int left = Math.Abs(amount); left > 0; left--)
        {
            int before = steps.Offset;
            if (!(amount > 0 ? steps.ForwardOverLineEnd() : steps.BackOverLineEnd()) || steps.Offset == before)
            {
                steps.Offset = before;
                isOutside = true;
                break;
            }
        }

        return steps.Offset;
    }

    /**
    * <summary>
    * The last character of a match; its start when it is empty.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="match">The match.</param>
    * <returns>The character's offset.</returns>
    */
    private static int LastOf(ITextSnapshot text, TextSpan match)
    {
        return match.IsEmpty ? match.Offset : TextMotions.PreviousClusterBoundary(text, match.End);
    }

    /**
    * <summary>
    * What a search for a match's end compares with the cursor: the character before the end,
    * for an empty match too, which so is before the place it is at.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="match">The match.</param>
    * <returns>The offset; one before the line at a line's start.</returns>
    */
    private static int BeforeEnd(ITextSnapshot text, TextSpan match)
    {
        return match.End == TextMotions.LineStart(text, match.End) ? match.End - 1 : TextMotions.PreviousClusterBoundary(text, match.End);
    }

    /**
    * <summary>
    * Where the cursor shows at a match: at a line's end, on its last character. The search
    * after it goes on from there, not to the same end again.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="offset">The match's start.</param>
    * <returns>The offset.</returns>
    */
    private static int Shown(ITextSnapshot text, int offset)
    {
        return Math.Min(offset, VimMotions.LastCharacter(text, offset));
    }

    /**
    * <summary>
    * The first of some matches.
    * </summary>
    * <param name="matches">The matches.</param>
    * <returns>The first; null for none.</returns>
    */
    public static TextSpan? First(IEnumerable<TextSpan> matches)
    {
        foreach (TextSpan match in matches)
        {
            return match;
        }

        return null;
    }
}

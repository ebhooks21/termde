/**
* VimPattern.cs
* Author: Eric Hooks, 2026
* Purpose: One of Vim's search patterns made ready to find: the matches of a text in Vim's
* order, the next and the previous one, and the ones an editor marks.
*/
using System.Diagnostics;
using System.Text.RegularExpressions;
using Termde.Core.Editors;
using Termde.Sdk.Text;

namespace Termde.Core.Vim;

/**
* <summary>
* A pattern made ready to find. As in Vim, the matches are those found going on from each
* line's start, none overlapping, so searching forward and back stops at the same ones.
* Not thread-safe.
* </summary>
*/
internal sealed class VimPattern
{
    /** <summary>The longest a search may take, so a pattern that backtracks without end cannot hang the editor.</summary> */
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);

    /** <summary>The longest it may take while it is typed, and to draw the matches.</summary> */
    public static readonly TimeSpan QuickTimeout = TimeSpan.FromMilliseconds(200);

    /** <summary>The lines above and below those drawn that a match over lines may reach from.</summary> */
    private const int LinesAround = 50;

    /** <summary>The most matches marked at once.</summary> */
    private const int MostMarked = 20_000;

    /** <summary>What a pattern has, besides those for line breaks, when it may look back over one or ask for the text's edges.</summary> */
    private static readonly string[] LooksFurther = ["@<", "%"];

    /** <summary>What going back looks through first, in UTF-16 code units; each time it finds nothing, four times as much.</summary> */
    private const int FirstBlock = 4096;

    /** <summary>The expression, with the time it may take; null when the pattern is not valid.</summary> */
    private readonly Regex? _regex;

    /** <summary>The same with less time; null when the pattern is not valid, or it once took too long to draw the matches.</summary> */
    private Regex? _quick;

    /** <summary>Whether the pattern asks for the text's start or end.</summary> */
    private readonly bool _hasTextEdges;

    /**
    * <summary>
    * Creates a pattern.
    * </summary>
    * <param name="text">The pattern, as typed.</param>
    * <param name="ignoresCase">Whether case does not matter, unless the pattern says otherwise with \c or \C.</param>
    */
    public VimPattern(string text, bool ignoresCase)
    {
        Text = text;
        IgnoresCase = ignoresCase;
        try
        {
            VimPatternReader reader = new(text);
            string expression = reader.Read();
            RegexOptions options = RegexOptions.Multiline | RegexOptions.CultureInvariant | (reader.MatchesCase ?? !ignoresCase ? RegexOptions.None : RegexOptions.IgnoreCase);
            _regex = new Regex(expression, options, Timeout);
            _quick = new Regex(expression, options, QuickTimeout);
            _hasTextEdges = reader.HasTextEdges;
        }
        catch (VimPatternException exception)
        {
            Error = exception.Message;
        }
        catch (ArgumentException)
        {
            // The reader writes what .NET takes, but for limits of its own, such as how deep groups go
            Error = "The pattern is not valid";
        }
    }

    /** <summary>The pattern, as typed.</summary> */
    public string Text { get; }

    /** <summary>Whether case does not matter, unless the pattern says otherwise.</summary> */
    public bool IgnoresCase { get; }

    /** <summary>What is wrong with the pattern; null when it is valid.</summary> */
    public string? Error { get; }

    /** <summary>Whether a match is sure to look at one line only, so a line's text is enough to find it.</summary> */
    public bool StaysInLine => !MatchesBreaks && !LooksFurther.Any(Text.Contains);

    /** <summary>Whether a match may have a line break in it.</summary> */
    public bool MatchesBreaks => Text.Contains(@"\n", StringComparison.Ordinal) || Text.Contains(@"\_", StringComparison.Ordinal);

    /**
    * <summary>
    * Finds the next match from a place on.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="from">The place.</param>
    * <returns>The match with its groups, and the text it is, from \zs to \ze; null for none.</returns>
    * <exception cref="RegexMatchTimeoutException">It took too long.</exception>
    */
    public (Match Match, TextSpan Span)? Find(string text, int from)
    {
        return _regex is { } regex && from <= text.Length && regex.Match(text, from) is { Success: true } match ? (match, SpanOf(match)) : null;
    }

    /**
    * <summary>
    * Finds matches from a line on.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="from">The line's start.</param>
    * <param name="quick">Whether to give up soon, as while the pattern is typed.</param>
    * <returns>The matches, in order.</returns>
    * <exception cref="RegexMatchTimeoutException">It took too long.</exception>
    */
    public IEnumerable<TextSpan> Matches(string text, int from, bool quick)
    {
        if ((quick ? _quick : _regex) is not { } regex)
        {
            yield break;
        }

        long started = Stopwatch.GetTimestamp();
        for (int at = from; at <= text.Length;)
        {
            Match match = regex.Match(text, at);
            if (!match.Success)
            {
                yield break;
            }

            TextSpan span = SpanOf(match);
            (int start, int end) = (span.Offset, span.End);
            yield return span;

            // Each may be fast, and all of them slow
            if (Stopwatch.GetElapsedTime(started) > regex.MatchTimeout)
            {
                throw new RegexMatchTimeoutException();
            }

            // On from its end, or on the next line when nothing of this one is left
            int lineEnd = text.IndexOf('\n', start);
            lineEnd = lineEnd < 0 ? text.Length : lineEnd;
            at = end > start ? end : end + 1;
            at = at >= lineEnd ? lineEnd + 1 : at;
        }
    }

    /**
    * <summary>
    * Finds the last match before a place, looking back through more and more of the text.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="lineStart">The start of the last line it may start in.</param>
    * <param name="isBefore">Whether a match is before the place; of the matches in order, those that are come first.</param>
    * <param name="quick">Whether to give up soon.</param>
    * <returns>The match; null for none.</returns>
    * <exception cref="RegexMatchTimeoutException">It took too long.</exception>
    */
    public TextSpan? Previous(string text, int lineStart, Func<TextSpan, bool> isBefore, bool quick)
    {
        // The block's end is the start of the block searched before it
        int limit = int.MaxValue;
        long block = FirstBlock;
        for (int from = lineStart; ; block *= 4)
        {
            TextSpan? last = null;
            foreach (TextSpan match in Matches(text, from, quick).TakeWhile(match => match.Offset < limit && isBefore(match)))
            {
                last = match;
            }

            if (last is not null || from == 0)
            {
                return last;
            }

            limit = from;
            from = (int)Math.Max(0, from - block);
            from = from == 0 ? 0 : text.LastIndexOf('\n', from - 1) + 1;
        }
    }

    /**
    * <summary>
    * Finds the matches in a part of a text, for drawing them. A pattern that takes too long
    * is not marked any more.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="from">The part's first offset, a line's start.</param>
    * <param name="to">The offset after its last.</param>
    * <returns>The matches, in order, none of them empty.</returns>
    */
    public IReadOnlyList<TextSpan> MatchesIn(ITextSnapshot text, int from, int to)
    {
        if (_quick is null)
        {
            return [];
        }

        // Lines stand for themselves in a pattern, so some around those drawn are enough; matches are found from each line on
        int first = _hasTextEdges ? 0 : text.GetLineStart(Math.Max(0, text.GetPosition(from).Line - LinesAround));
        int lastLine = Math.Min(text.LineCount - 1, text.GetPosition(Math.Min(to, text.Length)).Line + LinesAround);
        int end = _hasTextEdges ? text.Length : text.GetLineStart(lastLine) + text.GetLineLength(lastLine);
        string part = text.GetText(first, end - first);
        try
        {
            return
            [
                .. Matches(part, 0, quick: true)
                    .Select(match => new TextSpan(first + match.Offset, match.Length))
                    .TakeWhile(match => match.Offset < to)
                    .Where(match => match.End > from && !match.IsEmpty)
                    .Take(MostMarked),
            ];
        }
        catch (RegexMatchTimeoutException)
        {
            _quick = null;
            return [];
        }
    }

    /**
    * <summary>
    * The text a match is: without what comes before \zs and after \ze.
    * </summary>
    * <param name="match">The match.</param>
    * <returns>The text.</returns>
    */
    private static TextSpan SpanOf(Match match)
    {
        int start = Mark(match, VimPatternReader.StartGroup) ?? match.Index;
        return TextSpan.FromBounds(start, Math.Max(start, Mark(match, VimPatternReader.EndGroup) ?? match.Index + match.Length));
    }

    /**
    * <summary>
    * Where a group that marks a place matched last.
    * </summary>
    * <param name="match">The match.</param>
    * <param name="name">The group.</param>
    * <returns>The offset; null when the pattern has none, or it took no part.</returns>
    */
    private static int? Mark(Match match, string name)
    {
        return match.Groups[name] is { Success: true } group ? group.Index : null;
    }
}

/**
* <summary>
* The matches of a pattern, marked in an editor.
* </summary>
* <param name="Pattern">The pattern.</param>
* <param name="Current">The match found while the pattern is typed; null for none.</param>
*/
internal sealed record VimHighlight(VimPattern Pattern, TextSpan? Current = null) : IEditorHighlight
{
    /** <inheritdoc/> */
    public IReadOnlyList<TextSpan> Find(ITextSnapshot text, int from, int limit)
    {
        return Pattern.MatchesIn(text, from, limit);
    }
}

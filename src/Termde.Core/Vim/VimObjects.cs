/**
* VimObjects.cs
* Author: Eric Hooks, 2026
* Purpose: Vim's text objects as data: what follows i or a after an operator or in Visual
* mode, and how each finds its text: words, sentences, paragraphs, quoted text, brackets, and
* tags.
*/

using System.Text.RegularExpressions;
using Termde.Core.Editors;
using Termde.Core.Text;
using Termde.Sdk.Text;

namespace Termde.Core.Vim;

/**
* <summary>
* What a text object is asked.
* </summary>
* <param name="Editor">The editor.</param>
* <param name="Cursor">The cursor.</param>
* <param name="Anchor">The other end of the Visual selection; null for an operator.</param>
* <param name="Kind">What the Visual selection selects.</param>
* <param name="Count">How many.</param>
* <param name="Around">True for a, with what surrounds the object; false for i, only its inside.</param>
*/
public readonly record struct VimObjectQuery(Editor Editor, int Cursor, int? Anchor, SelectionKind Kind, int Count, bool Around)
{
    /** <summary>The text.</summary> */
    public ITextSnapshot Text { get; } = Editor.Text;

    /** <summary>Whether text is selected already, to take more into.</summary> */
    public bool IsExtending => Anchor is { } anchor && anchor != Cursor;
}

/**
* <summary>
* The text an object is.
* </summary>
* <param name="Start">Its start; for a Visual selection its anchor.</param>
* <param name="End">Its end, where the cursor of a Visual selection goes.</param>
* <param name="Kind">Whether the character at the end belongs to it, or it is whole lines.</param>
* <param name="Extends">Whether it takes more into a Visual selection, which then goes on selecting what it did.</param>
* <param name="TakesLineBreak">Whether an operator takes the line break before an end at a line's first column too.</param>
*/
public readonly record struct VimObjectMatch(int Start, int End, VimMotionKind Kind, bool Extends = false, bool TakesLineBreak = false);

/**
* <summary>
* A text object.
* </summary>
* <param name="Keys">The characters that name it, any one of them.</param>
* <param name="Find">Finds its text; null when there is none at the cursor.</param>
*/
public sealed record VimObject(string Keys, Func<VimObjectQuery, VimObjectMatch?> Find)
{
    /** <summary>Whether a block selected stays one; the others select characters or lines then.</summary> */
    public bool KeepsBlock { get; init; }

    /** <summary>Whether an operator with it is a jump, which Ctrl-O comes back from, as brackets and sentences are in Vim.</summary> */
    public bool IsJump { get; init; }

    /** <summary>Whether it fails in Visual mode, which ends a macro, when there is no more of it to select.</summary> */
    public bool MustExtend { get; init; }
}

/**
* <summary>
* The text objects there are.
* </summary>
*/
public static partial class VimObjects
{
    /** <summary>Every text object.</summary> */
    public static IReadOnlyList<VimObject> All { get; } =
    [
        new VimObject("w", query => FindWords(query, isBig: false)) { KeepsBlock = true },
        new VimObject("W", query => FindWords(query, isBig: true)) { KeepsBlock = true },
        new VimObject("s", query => new VimSentences(query.Text).Find(query)) { IsJump = true },
        new VimObject("p", FindParagraphs) { MustExtend = true },
        new VimObject("\"", query => FindQuoted(query, '"')) { KeepsBlock = true },
        new VimObject("'", query => FindQuoted(query, '\'')) { KeepsBlock = true },
        new VimObject("`", query => FindQuoted(query, '`')) { KeepsBlock = true },
        new VimObject("()b", query => FindBrackets(query, '(', ')')) { IsJump = true, MustExtend = true },
        new VimObject("{}B", query => FindBrackets(query, '{', '}')) { IsJump = true, MustExtend = true },
        new VimObject("[]", query => FindBrackets(query, '[', ']')) { IsJump = true, MustExtend = true },
        new VimObject("<>", query => FindBrackets(query, '<', '>')) { IsJump = true, MustExtend = true },
        new VimObject("t", FindTags) { MustExtend = true },
    ];

    /**
    * <summary>
    * The object a character names.
    * </summary>
    * <param name="character">The character.</param>
    * <returns>The object; null when it names none.</returns>
    */
    public static VimObject? Named(string character)
    {
        return character.Length == 1 ? All.FirstOrDefault(found => found.Keys.Contains(character, StringComparison.Ordinal)) : null;
    }

    /**
    * <summary>
    * Finds words. Around takes the blanks after them, or without any those before.
    * </summary>
    * <param name="query">Where, and what is asked for.</param>
    * <param name="isBig">True for WORDs.</param>
    * <returns>The text; null when there are not that many.</returns>
    */
    private static VimObjectMatch? FindWords(VimObjectQuery query, bool isBig)
    {
        ITextSnapshot text = query.Text;
        VimWords words = new(text, query.Cursor, isBig);
        int start = query.Anchor ?? query.Cursor;
        int left = query.Count;
        bool wantsBlanks = false;
        bool isInclusive = true;
        if (!query.IsExtending)
        {
            words.ToStartInLine();
            start = words.Position;
            if (words.IsOnBlank == query.Around)
            {
                if (!words.ToEnd(1, staysInWord: true, stopsOnEmptyLine: true))
                {
                    return null;
                }
            }
            else
            {
                words.ToNextStart(1, stopsAtLineEnd: true);
                words.StepBack();
                wantsBlanks = query.Around;
            }

            left--;
        }

        for (; left > 0; left--)
        {
            isInclusive = true;
            if (query.IsExtending && words.Position < start)
            {
                if (!words.StepBack() || !(words.IsOnBlank == query.Around ? words.ToStart() : words.ToEndBefore()))
                {
                    return null;
                }

                continue;
            }

            if (!words.StepOn())
            {
                return null;
            }

            if (words.IsOnBlank != query.Around)
            {
                if (!words.ToNextStart(1, stopsAtLineEnd: true) && left > 1)
                {
                    return null;
                }

                // Just after a line break, that is not taken
                isInclusive = words.StepBackInLine();
            }
            else if (!words.ToEnd(1, staysInWord: true, stopsOnEmptyLine: true))
            {
                return null;
            }
        }

        int end = words.Position;
        if (wantsBlanks && (!words.IsOnBlank || (end == TextMotions.LineStart(text, end) && !isInclusive)))
        {
            // Without blanks after it, those before are taken, but not indentation
            VimWords before = new(text, start, isBig);
            if (before.StepBackInLine())
            {
                before.ToStartInLine();
                if (before.IsOnBlank && before.Position > TextMotions.LineStart(text, before.Position))
                {
                    start = before.Position;
                }
            }
        }

        // In Visual mode the cursor covers the character it ends at in any case
        return new VimObjectMatch(start, end, isInclusive || query.Anchor is not null ? VimMotionKind.Inclusive : VimMotionKind.Exclusive);
    }

    /**
    * <summary>
    * Finds paragraphs, whole lines: those with text, or those that are blank. Around takes
    * the blank lines after them, or without any those before.
    * </summary>
    * <param name="query">Where, and what is asked for.</param>
    * <returns>The lines; null when there are not that many.</returns>
    */
    private static VimObjectMatch? FindParagraphs(VimObjectQuery query)
    {
        ITextSnapshot text = query.Text;
        int cursorLine = text.GetPosition(query.Cursor).Line;
        if (query.Anchor is { } anchor && text.GetPosition(anchor).Line != cursorLine)
        {
            return ExtendParagraphs(query, anchor, cursorLine);
        }

        int last = text.LineCount - 1;
        bool startsBlank = IsBlank(text, cursorLine);
        int start = cursorLine;
        while (start > 0 && IsBlank(text, start - 1) == startsBlank)
        {
            start--;
        }

        if (query is { Anchor: { } from, Kind: SelectionKind.Line } && EndOfRun(text, start, 1) == start)
        {
            // Its one line is selected already, so what comes after it is taken
            return ExtendParagraphs(query, from, cursorLine);
        }

        int end = start - 1;
        while (end < last && IsBlank(text, end + 1))
        {
            end++;
        }

        for (int left = query.Around || !startsBlank ? query.Count : query.Count - 1; left > 0; left--)
        {
            if (end == last)
            {
                return null;
            }

            bool takesBlank = !query.Around && IsBlank(text, end + 1);
            if (!takesBlank)
            {
                end = EndOfRun(text, end + 1, 1);
            }

            if (query.Around && startsBlank && left == 1)
            {
                break;
            }

            if ((query.Around || takesBlank) && end < last && IsBlank(text, end + 1))
            {
                end = EndOfRun(text, end + 1, 1);
            }
        }

        if (query.Around && !startsBlank && !IsBlank(text, end))
        {
            while (start > 0 && IsBlank(text, start - 1))
            {
                start--;
            }
        }

        return new VimObjectMatch(text.GetLineStart(start), text.GetLineStart(end), VimMotionKind.Linewise);
    }

    /**
    * <summary>
    * Takes more paragraphs into a Visual selection, on the side its cursor is.
    * </summary>
    * <param name="query">What is asked for.</param>
    * <param name="anchor">The selection's other end.</param>
    * <param name="line">The cursor's line.</param>
    * <returns>The lines, as far as there are any.</returns>
    */
    private static VimObjectMatch ExtendParagraphs(VimObjectQuery query, int anchor, int line)
    {
        ITextSnapshot text = query.Text;
        int direction = line < text.GetPosition(anchor).Line ? -1 : 1;
        int limit = direction < 0 ? 0 : text.LineCount - 1;
        for (int left = query.Around ? (long)query.Count * 2 > int.MaxValue ? int.MaxValue : query.Count * 2 : query.Count; left > 0 && line != limit; left--)
        {
            line = EndOfRun(text, line + direction, direction);
        }

        return new VimObjectMatch(anchor, text.GetLineStart(line), VimMotionKind.Linewise, Extends: true);
    }

    /**
    * <summary>
    * The last of the lines that are blank, or have text, as the first one.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="line">The first line.</param>
    * <param name="direction">1 to go down, -1 to go up.</param>
    * <returns>The line.</returns>
    */
    private static int EndOfRun(ITextSnapshot text, int line, int direction)
    {
        bool isBlank = IsBlank(text, line);
        while (line + direction >= 0 && line + direction < text.LineCount && IsBlank(text, line + direction) == isBlank)
        {
            line += direction;
        }

        return line;
    }

    /**
    * <summary>
    * Whether a line has only blanks.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="line">The line.</param>
    * <returns>True when it does.</returns>
    */
    private static bool IsBlank(ITextSnapshot text, int line)
    {
        int start = text.GetLineStart(line);
        return TextMotions.FirstNonBlank(text, start) == start + text.GetLineLength(line);
    }

    /**
    * <summary>
    * Finds text in quotes in the cursor's line, at the cursor or after it. A quote after a
    * backslash is text. Around takes the quotes, and the blanks after them, or without any
    * those before; a count of two takes only the quotes.
    * </summary>
    * <param name="query">Where, and what is asked for.</param>
    * <param name="quote">The quote.</param>
    * <returns>The text; null without two quotes.</returns>
    */
    private static VimObjectMatch? FindQuoted(VimObjectQuery query, char quote)
    {
        ITextSnapshot text = query.Text;
        int lineStart = TextMotions.LineStart(text, query.Cursor);
        string line = text.GetText(lineStart, TextMotions.LineEnd(text, query.Cursor) - lineStart);
        (int Open, int Close)? found = QuotesAt(line, query.Cursor - lineStart, quote);
        bool takesQuotes = query.Count > 1;
        if (query.Anchor is { } anchor && query.IsExtending)
        {
            // Inside quotes that are selected up to them already, they are taken too
            int start = Math.Min(anchor, query.Cursor) - lineStart;
            int end = Math.Max(anchor, query.Cursor) - lineStart + 1;
            if (start > 0 && end < line.Length && line[start - 1] == quote && line[end] == quote)
            {
                found = (start - 1, end);
                takesQuotes = true;
            }
        }

        if (found is not var (open, close))
        {
            return null;
        }

        if (!query.Around)
        {
            return takesQuotes ? new VimObjectMatch(lineStart + open, lineStart + close + 1, VimMotionKind.Exclusive)
                : new VimObjectMatch(lineStart + open + 1, lineStart + close, VimMotionKind.Exclusive);
        }

        int after = close + 1;
        while (after < line.Length && line[after] is ' ' or '\t')
        {
            after++;
        }

        while (after == close + 1 && open > 0 && line[open - 1] is ' ' or '\t')
        {
            open--;
        }

        return new VimObjectMatch(lineStart + open, lineStart + after, VimMotionKind.Exclusive);
    }

    /**
    * <summary>
    * The quotes around a column of a line, or the next ones after it. On a quote, those
    * from the line's start on tell whether it opens or closes.
    * </summary>
    * <param name="line">The line.</param>
    * <param name="column">The column.</param>
    * <param name="quote">The quote.</param>
    * <returns>The columns of the two quotes; null without them.</returns>
    */
    private static (int Open, int Close)? QuotesAt(string line, int column, char quote)
    {
        int open;
        int close;
        if (column < line.Length && line[column] == quote)
        {
            close = -1;
            do
            {
                open = line.IndexOf(quote, close + 1);
                close = open < 0 || open > column ? -1 : NextQuote(line, open + 1, quote);
                if (close < 0)
                {
                    return null;
                }
            }
            while (close < column);
            return (open, close);
        }

        open = PreviousQuote(line, column, quote);
        open = open >= 0 ? open : line.IndexOf(quote, column);
        close = open < 0 ? -1 : NextQuote(line, open + 1, quote);
        return close < 0 ? null : (open, close);
    }

    /**
    * <summary>
    * The next quote in a line that is not after a backslash.
    * </summary>
    * <param name="line">The line.</param>
    * <param name="column">Where to start.</param>
    * <param name="quote">The quote.</param>
    * <returns>Its column; -1 without one.</returns>
    */
    private static int NextQuote(string line, int column, char quote)
    {
        for (; column < line.Length; column++)
        {
            if (line[column] == '\\')
            {
                column++;
            }
            else if (line[column] == quote)
            {
                return column;
            }
        }

        return -1;
    }

    /**
    * <summary>
    * The quote before a column of a line that is not after a backslash.
    * </summary>
    * <param name="line">The line.</param>
    * <param name="column">The column.</param>
    * <param name="quote">The quote.</param>
    * <returns>Its column; -1 without one.</returns>
    */
    private static int PreviousQuote(string line, int column, char quote)
    {
        while (--column >= 0)
        {
            int escapes = 0;
            while (column - escapes > 0 && line[column - escapes - 1] == '\\')
            {
                escapes++;
            }

            if (escapes % 2 == 1)
            {
                column -= escapes;
            }
            else if (line[column] == quote)
            {
                return column;
            }
        }

        return -1;
    }

    /**
    * <summary>
    * Finds the text in brackets around the cursor, or without any in the next ones after it.
    * The inside leaves out the line break after the opening one and the
    * indentation of the closing one, so it is whole lines when they are on lines of their own.
    * </summary>
    * <param name="query">Where, and what is asked for.</param>
    * <param name="open">The opening bracket.</param>
    * <param name="close">The closing one.</param>
    * <returns>The text; null when the cursor is not in that many.</returns>
    */
    private static VimObjectMatch? FindBrackets(VimObjectQuery query, char open, char close)
    {
        ITextSnapshot text = query.Text;
        int from = query.Anchor is { } anchor ? Math.Min(anchor, query.Cursor) : query.Cursor;
        if (!query.IsExtending)
        {
            if (open == '{')
            {
                from = Math.Max(from, TextMotions.FirstNonBlank(text, from));
            }

            from += VimSteps.At(text, from) == open ? 1 : 0;
        }

        if (query.Count == 1 && query.Editor.FindEnclosingBrackets(from, open, close) is null)
        {
            if (query.Editor.FindNextBracket(from, open, close) is not { } next)
            {
                return null;
            }

            // What was selected before does not matter then
            from = next + 1;
            query = query with { Cursor = from, Anchor = query.Anchor is null ? null : from };
        }

        return Taking(query, Enclosing(query.Editor, from, open, close).Select(pair =>
        {
            if (query.Around)
            {
                return (pair.Open, pair.Close + 1);
            }

            int start = pair.Open + 1;
            start += VimSteps.At(text, start) == VimSteps.LineEnd ? 1 : 0;
            int lineStart = TextMotions.LineStart(text, pair.Close);
            int end = TextMotions.FirstNonBlank(text, pair.Close) == pair.Close ? lineStart : pair.Close;
            return (start, Math.Max(start, end));
        }), within: false);
    }

    /**
    * <summary>
    * The brackets around a place, the inner ones first.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="offset">The place.</param>
    * <param name="open">The opening bracket.</param>
    * <param name="close">The closing one.</param>
    * <returns>Where they are.</returns>
    */
    private static IEnumerable<(int Open, int Close)> Enclosing(Editor editor, int offset, char open, char close)
    {
        while (editor.FindEnclosingBrackets(offset, open, close) is { } pair)
        {
            yield return pair;
            offset = pair.Open;
        }
    }

    /**
    * <summary>
    * Finds the text in a tag of HTML or XML around the cursor.
    * </summary>
    * <param name="query">Where, and what is asked for.</param>
    * <returns>The text; null when the cursor is not in that many.</returns>
    */
    private static VimObjectMatch? FindTags(VimObjectQuery query)
    {
        ITextSnapshot text = query.Text;
        int from = query.IsExtending ? Math.Min(query.Anchor!.Value, query.Cursor) : Math.Max(query.Cursor, TextMotions.FirstNonBlank(text, query.Cursor));
        List<(int Start, int InnerStart, int InnerEnd, int End)> around = [];
        List<Match> open = [];
        foreach (Match tag in Tag().Matches(text.GetText()))
        {
            if (!tag.Groups["close"].Success)
            {
                open.Add(tag);
                continue;
            }

            // Tags left open in between, such as <br>, have no end
            int opener = open.FindLastIndex(other => other.Groups["name"].Value.Equals(tag.Groups["name"].Value, StringComparison.OrdinalIgnoreCase));
            if (opener >= 0)
            {
                Match first = open[opener];
                open.RemoveRange(opener, open.Count - opener);
                if (first.Index <= from && tag.Index + tag.Length > from)
                {
                    around.Add((first.Index, first.Index + first.Length, tag.Index, tag.Index + tag.Length));
                }
            }
        }

        // They end in order, so the inner ones are first. In Visual mode, a tag follows its inside
        VimObjectMatch? match = Taking(query, around.SelectMany<(int Start, int InnerStart, int InnerEnd, int End), (int, int)>(tag =>
            query.Around ? [(tag.Start, tag.End)]
            : query.IsExtending ? [(tag.InnerStart, tag.InnerEnd), (tag.Start, tag.End)]
            : [(tag.InnerStart, tag.InnerEnd)]), within: true);
        return match is { } found ? found with { TakesLineBreak = true } : null;
    }

    /**
    * <summary>
    * Takes as many of some spans, one around the other, as the count says; in Visual mode
    * from the first that is more than what is selected.
    * </summary>
    * <param name="query">What is asked for.</param>
    * <param name="spans">The spans, the inner ones first.</param>
    * <param name="within">Whether what is selected has to be within a span, rather than only start in it.</param>
    * <returns>The text; null when there are not that many, or for a Visual selection it is empty.</returns>
    */
    private static VimObjectMatch? Taking(VimObjectQuery query, IEnumerable<(int Start, int End)> spans, bool within)
    {
        if (query.Anchor is { } anchor && query.IsExtending)
        {
            int start = Math.Min(anchor, query.Cursor);
            int end = Math.Max(anchor, query.Cursor);
            end = end == query.Text.Length ? end : TextMotions.NextClusterBoundary(query.Text, end);
            spans = spans.Where(span => (span.Start <= start && span.End >= end && span != (start, end)) || (!within && span.Start < start));
        }

        foreach ((int start, int end) in spans.Skip(query.Count - 1))
        {
            return query.Anchor is not null && start == end ? null : new VimObjectMatch(start, end, VimMotionKind.Exclusive);
        }

        return null;
    }

    /**
    * <summary>
    * Matches a tag that opens or closes an element, not one that does both.
    * </summary>
    * <returns>The pattern.</returns>
    */
    [GeneratedRegex("""<(?<close>/)?(?<name>[^\s<>/!?"'=]+)(?:\s(?:"[^"]*"|'[^']*'|[^>"'])*)?(?<!/)>""", RegexOptions.CultureInvariant)]
    private static partial Regex Tag();
}

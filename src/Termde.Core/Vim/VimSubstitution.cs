/**
* VimSubstitution.cs
* Author: Eric Hooks, 2026
* Purpose: Goes through the matches :s replaces in Vim mode, in Vim's order: the first of each
* line or all of them, matches over lines, and empty ones.
*/
using System.Diagnostics;
using System.Text.RegularExpressions;
using Termde.Sdk.Text;

namespace Termde.Core.Vim;

/**
* <summary>
* The matches in some lines of a text, one after another, each with what takes its place. The
* text is the one before any was replaced. After <see cref="MoveNext"/>, each is either replaced
* (<see cref="Take"/>) or left (<see cref="Leave"/>), which says where the next one is looked for.
* </summary>
*/
internal sealed class VimSubstitution
{
    /** <summary>The longest all of it may take.</summary> */
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /** <summary>How much of the line before a place is looked at again, once lines were joined there.</summary> */
    private const int MostLookedBack = 64;

    /** <summary>How many lines after a place are looked at then.</summary> */
    private const int LinesAhead = 50;

    /** <summary>The pattern.</summary> */
    private readonly VimPattern _pattern;

    /** <summary>What takes the place of a match.</summary> */
    private readonly VimReplacement _replacement;

    /** <summary>The part of the text that is searched: the lines, or all when a match can go beyond them.</summary> */
    private readonly string _text;

    /** <summary>Where that part starts in the text.</summary> */
    private readonly int _base;

    /** <summary>How long it is without the line break put at its end for the pattern to find.</summary> */
    private readonly int _length;

    /** <summary>The end of the last line, in the part.</summary> */
    private readonly int _limit;

    /** <summary>Whether every match in a line is replaced.</summary> */
    private readonly bool _all;

    /** <summary>When it started.</summary> */
    private readonly long _started = Stopwatch.GetTimestamp();

    /** <summary>Where the next match is looked for; past the limit when there is no other.</summary> */
    private int _at;

    /** <summary>Where the last match in this line ended, at which an empty one does not count; -1 for none.</summary> */
    private int _previous = -1;

    /** <summary>What the line has before the place now, after lines were joined to it; null when that is as it was.</summary> */
    private string? _before;

    /** <summary>The match, in the part.</summary> */
    private TextSpan _span;

    /** <summary>The start of the line the last match counted was in.</summary> */
    private int _lineCounted = -1;

    /**
    * <summary>
    * Starts before the first match.
    * </summary>
    * <param name="pattern">The pattern.</param>
    * <param name="replacement">What takes the place of a match.</param>
    * <param name="text">The text.</param>
    * <param name="firstLine">The first line, from 0.</param>
    * <param name="lastLine">The last line.</param>
    * <param name="all">Whether every match in a line is replaced.</param>
    * <param name="read">Makes a string of the whole text, when that is needed.</param>
    */
    public VimSubstitution(VimPattern pattern, VimReplacement replacement, ITextSnapshot text, int firstLine, int lastLine, bool all, Func<ITextSnapshot, string> read)
    {
        _pattern = pattern;
        _replacement = replacement;
        _all = all;
        int first = text.GetLineStart(firstLine);
        int end = text.GetLineStart(lastLine) + text.GetLineLength(lastLine);
        if (pattern.StaysInLine)
        {
            _text = text.GetText(first, end - first);
            _base = first;
            _length = _text.Length;
        }
        else
        {
            // The last line has a break to find too, as every line in Vim does
            _text = read(text);
            _length = _text.Length;
            _text = _text.EndsWith('\n') ? _text : _text + "\n";
        }

        _at = first - _base;
        _limit = end - _base;
    }

    /** <summary>The match, in the text before any was replaced.</summary> */
    public TextSpan Span => TextSpan.FromBounds(_base + Math.Min(_span.Offset, _length), _base + Math.Min(_span.End, _length));

    /** <summary>What takes its place.</summary> */
    public string Replacement { get; private set; } = string.Empty;

    /** <summary>Whether any match was found.</summary> */
    public bool HasFound { get; private set; }

    /** <summary>Where the pattern started to match, which can be before the match when it has \zs.</summary> */
    public int FoundAt { get; private set; }

    /** <summary>How many matches the user was asked about.</summary> */
    public int Asked { get; set; }

    /** <summary>How many matches were taken.</summary> */
    public int Taken { get; private set; }

    /** <summary>How many lines they were in.</summary> */
    public int Lines { get; private set; }

    /**
    * <summary>
    * Goes to the next match.
    * </summary>
    * <returns>False when there is none.</returns>
    * <exception cref="RegexMatchTimeoutException">It took too long.</exception>
    */
    public bool MoveNext()
    {
        while (_at <= _limit)
        {
            if (Stopwatch.GetElapsedTime(_started) > Timeout)
            {
                throw new RegexMatchTimeoutException();
            }

            if (Find() is not { } found)
            {
                return false;
            }

            if (found.Index > _limit)
            {
                break;
            }

            // Past the last line's end there is no line, as after its break
            if (found.Span.Offset > _length)
            {
                break;
            }

            if (_at == _previous && found.Span.End == _at)
            {
                // An empty match right after another does not count
                if (_at == EndOfLine(_at))
                {
                    GoToLineAfter(_at);
                }
                else
                {
                    _at += char.IsSurrogatePair(_text, _at) ? 2 : 1;
                    EndLine();
                }

                continue;
            }

            HasFound = true;
            FoundAt = _base + found.Index;
            _span = found.Span;
            Replacement = found.Replacement;
            return true;
        }

        _at = _limit + 1;
        return false;
    }

    /**
    * <summary>
    * Replaces the match: the next one is looked for after it, in the same line when all are
    * replaced, or when it joined another line to it.
    * </summary>
    */
    public void Take()
    {
        Count();
        bool isOverLines = _text.IndexOf('\n', _span.Offset, _span.Length) >= 0;
        if (isOverLines && _span.End > _limit)
        {
            // What was joined is no line of those asked for
            _at = _limit + 1;
        }
        else if (_all || isOverLines)
        {
            string line = isOverLines || _before is not null ? LineBefore(_span.Offset) + Replacement : string.Empty;
            line = line[(line.LastIndexOf('\n') + 1)..];
            _before = line.Length == 0 ? null : line[Math.Max(0, line.Length - MostLookedBack)..];
            _at = _previous = _span.End;
            EndLine();
        }
        else
        {
            GoToLineAfter(_span.End);
        }
    }

    /**
    * <summary>
    * Counts the match, and leaves it.
    * </summary>
    */
    public void CountOnly()
    {
        Count();
        Leave();
    }

    /**
    * <summary>
    * Leaves the match as it is.
    * </summary>
    */
    public void Leave()
    {
        if (!_all || _text.IndexOf('\n', _span.Offset, _span.Length) >= 0)
        {
            GoToLineAfter(_span.Offset);
        }
        else
        {
            _before = _before is null ? null : LineBefore(_span.End);
            _at = _previous = _span.End;
            EndLine();
        }
    }

    /**
    * <summary>
    * Goes to the next line when nothing of this one is left. As in Vim, an empty match at its
    * end does not count then, unless the pattern can match the break there.
    * </summary>
    */
    private void EndLine()
    {
        if (!_pattern.MatchesBreaks && _at == EndOfLine(_at))
        {
            GoToLineAfter(_at);
        }
    }

    /**
    * <summary>
    * Leaves the match and all others in the line it was found in.
    * </summary>
    */
    public void LeaveLine()
    {
        GoToLineAfter(FoundAt - _base);
    }

    /**
    * <summary>
    * Counts the match, and its line when it is the first there.
    * </summary>
    */
    private void Count()
    {
        Taken++;
        int line = _text.LastIndexOf('\n', Math.Max(0, _span.Offset - 1), Math.Max(0, _span.Offset)) + 1;
        if (line != _lineCounted)
        {
            _lineCounted = line;
            Lines++;
        }
    }

    /**
    * <summary>
    * Finds the next match from the place on. Where lines were joined, it is looked for in the
    * line as it is now, so ^ does not match in the middle of it.
    * </summary>
    * <returns>Where the match starts for the pattern, its text, and what takes its place; null for none.</returns>
    */
    private (int Index, TextSpan Span, string Replacement)? Find()
    {
        if (_before is { } before)
        {
            int end = _at;
            for (int line = 0; line <= LinesAhead && end < _text.Length; line++)
            {
                end = EndOfLine(end) + 1;
            }

            string joined = before + _text[_at..Math.Min(end, _text.Length)];
            int moved = _at - before.Length;
            if (Find(joined, before.Length) is { } found && found.Index + moved <= EndOfLine(_at))
            {
                return (found.Index + moved, new TextSpan(found.Span.Offset + moved, found.Span.Length), found.Replacement);
            }

            GoToLineAfter(_at);
            if (_at > _limit)
            {
                return null;
            }
        }

        return Find(_text, _at);
    }

    /**
    * <summary>
    * Finds the next match in a text.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="from">Where from.</param>
    * <returns>Where the match starts for the pattern, its text, and what takes its place; null for none.</returns>
    */
    private (int Index, TextSpan Span, string Replacement)? Find(string text, int from)
    {
        return _pattern.Find(text, from) is (Match match, TextSpan span) ? (match.Index, span, _replacement.For(text.Substring(span.Offset, span.Length), match)) : null;
    }

    /**
    * <summary>
    * What the line has before a place, joined lines included.
    * </summary>
    * <param name="offset">The place, after the one the last match ended at.</param>
    * <returns>The text.</returns>
    */
    private string LineBefore(int offset)
    {
        int start = _before is null ? _text.LastIndexOf('\n', Math.Max(0, offset - 1), Math.Max(0, offset)) + 1 : _at;
        return _before + _text[start..offset];
    }

    /**
    * <summary>
    * Looks for the next match in the line after a place.
    * </summary>
    * <param name="offset">The place.</param>
    */
    private void GoToLineAfter(int offset)
    {
        _at = EndOfLine(offset) + 1;
        _previous = -1;
        _before = null;
    }

    /**
    * <summary>
    * The end of the line a place is on.
    * </summary>
    * <param name="offset">The place.</param>
    * <returns>The offset of its break, or the text's end.</returns>
    */
    private int EndOfLine(int offset)
    {
        int end = offset < _text.Length ? _text.IndexOf('\n', offset) : -1;
        return end < 0 ? _text.Length : end;
    }
}

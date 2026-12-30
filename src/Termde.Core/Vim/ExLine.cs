/**
* ExLine.cs
* Author: Eric Hooks, 2026
* Purpose: Reads what is typed in the command line of Vim mode: the lines a command is for,
* its name, whether ! follows it, its argument, and where the command after a | starts.
*/
using System.Globalization;

namespace Termde.Core.Vim;

/** <summary>What a part of an address says.</summary> */
internal enum ExAddressKind
{
    /** <summary>A line by its number.</summary> */
    Number,

    /** <summary>The cursor's line (.).</summary> */
    Current,

    /** <summary>The last line ($).</summary> */
    Last,

    /** <summary>The line of a mark ('a).</summary> */
    Mark,

    /** <summary>The next line with a match (/pattern/).</summary> */
    Next,

    /** <summary>The previous line with a match (?pattern?).</summary> */
    Previous,

    /** <summary>So many lines on from the line before it (+2).</summary> */
    Offset,
}

/**
* <summary>
* A part of an address; each goes on from the line the parts before it say.
* </summary>
* <param name="Kind">What it says.</param>
* <param name="Amount">The line's number, or how many lines on; negative for back.</param>
* <param name="Mark">The mark's name.</param>
* <param name="Search">The search typed; null for the last one's pattern (\/), which leaves that search as it is.</param>
*/
internal readonly record struct ExAddressPart(ExAddressKind Kind, int Amount = 0, char Mark = '\0', VimSearch? Search = null);

/**
* <summary>
* One of the lines typed before a command, such as <c>/end/+1</c>.
* </summary>
* <param name="Parts">Its parts; empty for the cursor's line.</param>
* <param name="MovesCursor">Whether the address after it takes its line for the cursor's, as after a semicolon.</param>
*/
internal sealed record ExAddress(IReadOnlyList<ExAddressPart> Parts, bool MovesCursor);

/**
* <summary>
* One command of what is typed in the command line. Places are offsets in the whole text.
* </summary>
*/
internal sealed class ExLine
{
    /** <summary>The largest number an address holds; a larger one means this.</summary> */
    private const int LargestNumber = 999_999_999;

    /** <summary>The whole text.</summary> */
    private readonly string _text;

    /**
    * <summary>
    * Reads a command.
    * </summary>
    * <param name="text">The whole text, without the colon before it.</param>
    * <param name="from">Where the command starts.</param>
    */
    private ExLine(string text, int from)
    {
        _text = text;
        int at = SkipBlanks(from, colons: true);
        Addresses = ReadAddresses(ref at);
        Start = at = SkipBlanks(at, colons: true);

        // The name ends at the first character that is no letter, so :b2 is :b 2
        while (at < text.Length && char.IsAsciiLetter(text[at]))
        {
            at++;
        }

        Name = text[Start..at];
        HasBang = Name.Length > 0 && at < text.Length && text[at] == '!';
        Argument = SkipBlanks(HasBang ? at + 1 : at, colons: false);
        bool isComment = Name.Length == 0 && Start < text.Length && text[Start] == '"';
        End = isComment ? text.Length : EndFrom(Argument);
        IsEmpty = isComment || Start == End;
    }

    /** <summary>The lines before the command, in order; empty when none were typed.</summary> */
    public IReadOnlyList<ExAddress> Addresses { get; }

    /** <summary>What is wrong with the lines before the command; null for nothing.</summary> */
    public string? Error { get; private set; }

    /** <summary>Whether a pattern is still open at the text's end, so what is typed next belongs to it.</summary> */
    public bool IsInPattern { get; private set; }

    /** <summary>Where the name starts.</summary> */
    public int Start { get; }

    /** <summary>The name typed; empty for none.</summary> */
    public string Name { get; }

    /** <summary>Whether ! is after the name.</summary> */
    public bool HasBang { get; }

    /** <summary>Where the argument starts.</summary> */
    public int Argument { get; }

    /** <summary>Where the command ends: at a |, or the text's end.</summary> */
    public int End { get; }

    /** <summary>Whether there is no command, but at most lines and a comment.</summary> */
    public bool IsEmpty { get; }

    /** <summary>The command as typed, without the lines before it.</summary> */
    public string Command => _text[Start..End].TrimEnd();

    /** <summary>The argument, as the command takes it.</summary> */
    public string ArgumentText => Unescape(_text[Argument..End].TrimEnd());

    /**
    * <summary>
    * Reads the first command of a text.
    * </summary>
    * <param name="text">The text, without the colon before it.</param>
    * <returns>The command.</returns>
    */
    public static ExLine Read(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new ExLine(text, 0);
    }

    /**
    * <summary>
    * Reads the command after this one.
    * </summary>
    * <returns>The command; null when no | ends this one.</returns>
    */
    public ExLine? ReadNext()
    {
        return End < _text.Length ? new ExLine(_text, End + 1) : null;
    }

    /**
    * <summary>
    * Takes the backslashes away that keep a | from ending the command.
    * </summary>
    * <param name="text">The text as typed.</param>
    * <returns>The text meant.</returns>
    */
    public static string Unescape(string text)
    {
        return text.Replace("\\|", "|", StringComparison.Ordinal);
    }

    /**
    * <summary>
    * Puts a backslash before each |, so it does not end the command.
    * </summary>
    * <param name="text">The text meant.</param>
    * <returns>The text to type.</returns>
    */
    public static string Escape(string text)
    {
        return text.Replace("|", "\\|", StringComparison.Ordinal);
    }

    /**
    * <summary>
    * Finds the | that ends the command.
    * </summary>
    * <param name="at">Where to look from.</param>
    * <returns>Its offset; the text's end when there is none.</returns>
    */
    private int EndFrom(int at)
    {
        while (at < _text.Length && _text[at] != '|')
        {
            at += _text.AsSpan(at).StartsWith("\\|", StringComparison.Ordinal) ? 2 : 1;
        }

        return at;
    }

    /**
    * <summary>
    * Skips blanks.
    * </summary>
    * <param name="at">Where they start.</param>
    * <param name="colons">Whether to skip colons too, which do nothing before a command.</param>
    * <returns>Where they end.</returns>
    */
    private int SkipBlanks(int at, bool colons)
    {
        while (at < _text.Length && (char.IsWhiteSpace(_text[at]) || (colons && _text[at] == ':')))
        {
            at++;
        }

        return at;
    }

    /**
    * <summary>
    * Reads the lines before the command.
    * </summary>
    * <param name="at">Where they start; then where they end.</param>
    * <returns>The addresses; those read so far when one is wrong.</returns>
    */
    private List<ExAddress> ReadAddresses(ref int at)
    {
        List<ExAddress> addresses = [];
        while (true)
        {
            at = SkipBlanks(at, colons: false);
            List<ExAddressPart> parts = ReadParts(ref at);
            char next = at < _text.Length ? _text[at] : '\0';
            if (parts.Count == 0 && next is '%' or '*' && Error is null)
            {
                // All lines, or those last selected: two addresses in one
                addresses.Add(new ExAddress([next == '%' ? new ExAddressPart(ExAddressKind.Number, 1) : new ExAddressPart(ExAddressKind.Mark, Mark: '<')], MovesCursor: false));
                parts.Add(next == '%' ? new ExAddressPart(ExAddressKind.Last) : new ExAddressPart(ExAddressKind.Mark, Mark: '>'));
                at = SkipBlanks(at + 1, colons: false);
                next = at < _text.Length ? _text[at] : '\0';
            }

            bool goesOn = next is ',' or ';' && Error is null;
            if (goesOn || parts.Count > 0 || addresses.Count > 0)
            {
                addresses.Add(new ExAddress(parts, next == ';'));
            }

            if (!goesOn)
            {
                return addresses;
            }

            at++;
        }
    }

    /**
    * <summary>
    * Reads the parts of an address.
    * </summary>
    * <param name="at">Where it starts; then where it ends, after any blanks.</param>
    * <returns>The parts; empty when there is no address.</returns>
    */
    private List<ExAddressPart> ReadParts(ref int at)
    {
        List<ExAddressPart> parts = [];
        while (at < _text.Length && Error is null)
        {
            char first = _text[at];
            if (first is '+' or '-' || char.IsAsciiDigit(first))
            {
                // A number after another part is as many lines on
                bool isNumber = char.IsAsciiDigit(first);
                at += isNumber ? 0 : 1;
                int amount = at < _text.Length && char.IsAsciiDigit(_text[at]) ? ReadNumber(ref at) : 1;
                parts.Add(new ExAddressPart(isNumber && parts.Count == 0 ? ExAddressKind.Number : ExAddressKind.Offset, first == '-' ? -amount : amount));
            }
            else if (first is '/' or '?')
            {
                parts.Add(ReadPattern(ref at, first));
            }
            else if (parts.Count > 0)
            {
                break;
            }
            else if (first is '.' or '$')
            {
                at++;
                parts.Add(new ExAddressPart(first == '.' ? ExAddressKind.Current : ExAddressKind.Last));
            }
            else if (first == '\'')
            {
                at++;
                if (at == _text.Length)
                {
                    Error = "Expected the name of a mark after '";
                    break;
                }

                parts.Add(new ExAddressPart(ExAddressKind.Mark, Mark: _text[at++]));
            }
            else if (first == '\\')
            {
                char last = at + 1 < _text.Length ? _text[at + 1] : '\0';
                if (last is not ('/' or '?'))
                {
                    Error = last == '&' ? "No previous substitute pattern" : "Expected /, ? or & after \\";
                    break;
                }

                at += 2;
                parts.Add(new ExAddressPart(last == '/' ? ExAddressKind.Next : ExAddressKind.Previous));
            }
            else
            {
                break;
            }

            at = SkipBlanks(at, colons: false);
        }

        return parts;
    }

    /**
    * <summary>
    * Reads a pattern that finds a line. Lines to go on right after it belong to the search,
    * whose repeats go on as many.
    * </summary>
    * <param name="at">Where its first / or ? is; then after its last.</param>
    * <param name="delimiter">Which of them.</param>
    * <returns>The part.</returns>
    */
    private ExAddressPart ReadPattern(ref int at, char delimiter)
    {
        (string pattern, int length, bool isClosed) = VimSearch.ReadPattern(_text[(at + 1)..], delimiter);
        IsInPattern = !isClosed;
        at += 1 + length;

        // Without its last / an empty pattern is the whole last search, with where that puts the cursor
        VimSearchOffset? offset = isClosed || pattern.Length > 0 ? default(VimSearchOffset) : null;
        if (at < _text.Length && (_text[at] is '+' or '-' || char.IsAsciiDigit(_text[at])))
        {
            offset = VimSearch.ReadOffset(_text, ref at);
        }

        bool backward = delimiter == '?';
        return new ExAddressPart(backward ? ExAddressKind.Previous : ExAddressKind.Next, Search: new VimSearch(pattern, backward, offset));
    }

    /**
    * <summary>
    * Reads a number.
    * </summary>
    * <param name="at">Where its first digit is; then after its last.</param>
    * <returns>The number, or the largest one held.</returns>
    */
    private int ReadNumber(ref int at)
    {
        int start = at;
        while (at < _text.Length && char.IsAsciiDigit(_text[at]))
        {
            at++;
        }

        return int.TryParse(_text.AsSpan(start, at - start), NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? Math.Min(number, LargestNumber) : LargestNumber;
    }
}

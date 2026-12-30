/**
* VimPatternReader.cs
* Author: Eric Hooks, 2026
* Purpose: Reads Vim's search patterns and writes them as .NET regular expressions: the
* magic modes, multis, groups, look-arounds, character classes, and collections. What only
* makes sense inside Vim, such as \%V and \%#, is refused with a message.
*/
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Termde.Core.Vim;

/**
* <summary>
* What is wrong with a pattern.
* </summary>
* <param name="message">What to tell the user.</param>
*/
internal sealed class VimPatternException(string message) : Exception(message);

/**
* <summary>
* Reads one of Vim's patterns.
* </summary>
* <param name="pattern">The pattern, as typed after <c>/</c>.</param>
*/
internal sealed class VimPatternReader(string pattern)
{
    /** <summary>The group that marks where the match starts to count (\zs).</summary> */
    public const string StartGroup = "zs";

    /** <summary>The group that marks where the match ends (\ze).</summary> */
    public const string EndGroup = "ze";

    /** <summary>A character that takes two UTF-16 code units, which an atom for any character takes whole.</summary> */
    private const string Pair = @"[\uD800-\uDBFF][\uDC00-\uDFFF]";

    /** <summary>What is in a word (Vim's 'iskeyword'), as motions have it.</summary> */
    private const string Keyword = @"\p{L}\p{Nd}\p{Mn}\p{Mc}\p{Pc}";

    /** <summary>The class letters, with what a collection of each holds; a letter's capital is the opposite, unless it is here too. \l and \u are apart (<see cref="ClassOf"/>).</summary> */
    private static readonly Dictionary<char, string> Classes = new()
    {
        ['i'] = @"0-9A-Za-z_\u00B5\u00C0-\u00FF",
        ['I'] = @"A-Za-z_\u00B5\u00C0-\u00FF",
        ['k'] = Keyword,
        ['K'] = @"\p{L}\p{Mn}\p{Mc}\p{Pc}",
        ['f'] = @"0-9A-Za-z/.\-_+,#$%~=\u00A0-\uFFFF",
        ['F'] = @"A-Za-z/.\-_+,#$%~=\u00A0-\uFFFF",
        ['p'] = @"\u0020-\u007E\u00A0-\uFFFF",
        ['P'] = @"\u0020-\u002F\u003A-\u007E\u00A0-\uFFFF",
        ['s'] = @" \t",
        ['d'] = "0-9",
        ['x'] = "0-9A-Fa-f",
        ['o'] = "0-7",
        ['w'] = "0-9A-Za-z_",
        ['h'] = "A-Za-z_",
        ['a'] = "A-Za-z",
    };

    /** <summary>The named classes of a collection, such as [:alpha:], with what they hold.</summary> */
    private static readonly Dictionary<string, string> NamedClasses = new(StringComparer.Ordinal)
    {
        ["alpha"] = "A-Za-z",
        ["digit"] = "0-9",
        ["alnum"] = "0-9A-Za-z",
        ["lower"] = @"\p{Ll}",
        ["upper"] = @"\p{Lu}",
        ["punct"] = @"!-/:-@\[-`{-~",
        ["space"] = @" \t-\r",
        ["blank"] = @" \t",
        ["xdigit"] = "0-9A-Fa-f",
        ["cntrl"] = @"\u0000-\u001F\u007F",
        ["print"] = @"\u0020-\u007E\u00A0-\uFFFF",
        ["graph"] = "!-~",
        ["return"] = @"\r",
        ["tab"] = @"\t",
        ["escape"] = @"\u001B",
        ["backspace"] = @"\u0008",
        ["ident"] = @"0-9A-Za-z_\u00B5\u00C0-\u00FF",
        ["keyword"] = Keyword,
        ["fname"] = @"0-9A-Za-z/.\-_+,#$%~=\u00A0-\uFFFF",
    };

    /** <summary>How many characters are special without a backslash.</summary> */
    private enum Magic
    {
        /** <summary>None (\V).</summary> */
        None,

        /** <summary>Only ^ and $ (\M).</summary> */
        Off,

        /** <summary>Also . * [ and ~ (\m), as it starts.</summary> */
        On,

        /** <summary>All but letters, digits, and the underscore (\v).</summary> */
        All,
    }

    /**
    * <summary>
    * A piece of a pattern.
    * </summary>
    * <param name="Text">It as an expression.</param>
    * <param name="Repeated">It as an expression to repeat without end, when a simpler one does for that.</param>
    * <param name="IsWhole">Whether a multi after it applies to all of it.</param>
    */
    private readonly record struct Atom(string Text, string? Repeated = null, bool IsWhole = false);

    /** <summary>Where it reads.</summary> */
    private int _at;

    /** <summary>What is special now.</summary> */
    private Magic _magic = Magic.On;

    /** <summary>Whether what it reads is at the start of a branch, where ^ is the line's start and * is a star.</summary> */
    private bool _isAtStart = true;

    /** <summary>The groups opened so far.</summary> */
    private int _opened;

    /** <summary>The groups that are closed, which \1 and the like can name.</summary> */
    private readonly HashSet<int> _closed = [];

    /** <summary>Whether the pattern itself says to match case (\C) or not to (\c); null when it says neither.</summary> */
    public bool? MatchesCase { get; private set; }

    /** <summary>Whether it asks for the text's start or end (\%^, \%$), so a part of the text will not do to match in.</summary> */
    public bool HasTextEdges { get; private set; }

    /** <summary>Whether the reader is at the pattern's end.</summary> */
    private bool IsAtEnd => _at >= pattern.Length;

    /**
    * <summary>
    * Whether a pattern has a capital letter, which with 'smartcase' makes it match case; the
    * letters of \S and the like do not count.
    * </summary>
    * <param name="pattern">The pattern.</param>
    * <returns>True when it has.</returns>
    */
    public static bool HasCapital(string pattern)
    {
        for (int index = 0; index < pattern.Length; index++)
        {
            if (pattern[index] == '\\')
            {
                index += index + 1 < pattern.Length && pattern[index + 1] is '_' or '%' ? 2 : 1;
            }
            else if (char.IsUpper(pattern[index]))
            {
                return true;
            }
        }

        return false;
    }

    /**
    * <summary>
    * Writes text as a pattern that finds it.
    * </summary>
    * <param name="text">The text, within a line.</param>
    * <param name="delimiter">The character that ends a pattern where it is typed: / or ?.</param>
    * <returns>The pattern.</returns>
    */
    public static string Escape(string text, char delimiter)
    {
        StringBuilder escaped = new();
        foreach (char character in text)
        {
            if (character == delimiter || character is '.' or '*' or '~' or '[' or '^' or '$' or '\\')
            {
                escaped.Append('\\');
            }

            escaped.Append(character);
        }

        return escaped.ToString();
    }

    /**
    * <summary>
    * Reads the pattern.
    * </summary>
    * <returns>The regular expression, for <see cref="RegexOptions.Multiline"/>.</returns>
    * <exception cref="VimPatternException">The pattern is not valid, or has what is not supported.</exception>
    */
    public string Read()
    {
        string expression = ReadBranches();
        return IsAtEnd ? expression : throw new VimPatternException(@"Unmatched \)");
    }

    /**
    * <summary>
    * Reads branches between \|, up to the end of the group or the pattern.
    * </summary>
    * <returns>The expression.</returns>
    */
    private string ReadBranches()
    {
        StringBuilder expression = new();
        StringBuilder concat = new();
        _isAtStart = true;
        while (!IsAtEnd)
        {
            int before = _at;
            (char character, bool isSpecial) = Next();
            if (isSpecial && character == ')')
            {
                _at = before;
                break;
            }

            if (isSpecial && character == '|')
            {
                expression.Append(concat).Append('|');
                concat.Clear();
                _isAtStart = true;
                continue;
            }

            if (isSpecial && character == '&')
            {
                // The text must match what is before it too, from the same place
                string also = $"(?={concat})";
                concat.Clear().Append(also);
                _isAtStart = true;
                continue;
            }

            if (ReadAtom(character, isSpecial) is { } atom)
            {
                _isAtStart = false;
                concat.Append(ReadMulti(atom));
                _isAtStart = character == 'n' && isSpecial;
            }
        }

        return expression.Append(concat).ToString();
    }

    /**
    * <summary>
    * Reads the next character, and says whether it is special where it is.
    * </summary>
    * <returns>The character, without the backslash before it, and whether it is special; the two halves of a pair come one by one.</returns>
    */
    private (char Character, bool IsSpecial) Next()
    {
        char character = pattern[_at++];
        if (character != '\\')
        {
            return (character, IsSpecial(character, _isAtStart));
        }

        if (IsAtEnd)
        {
            return ('\\', false);
        }

        // A backslash turns it around: \* is a star where * is special, and the multi where it is not
        character = pattern[_at++];
        return char.IsAsciiLetterOrDigit(character) || character == '_' ? (character, true) : (character, !IsSpecial(character, atStart: true) && character is not ('/' or '\\'));
    }

    /**
    * <summary>
    * Whether a character is special without a backslash.
    * </summary>
    * <param name="character">The character.</param>
    * <param name="atStart">Whether it starts a branch.</param>
    * <returns>True when it is.</returns>
    */
    private bool IsSpecial(char character, bool atStart)
    {
        return character switch
        {
            '^' => _magic == Magic.All || (_magic >= Magic.Off && atStart),
            '$' => _magic == Magic.All || (_magic >= Magic.Off && IsBeforeEnd()),
            '.' or '*' or '[' or '~' => _magic >= Magic.On,
            '(' or ')' or '|' or '&' or '+' or '=' or '?' or '{' or '@' or '<' or '>' or '%' => _magic == Magic.All,
            _ => false,
        };
    }

    /**
    * <summary>
    * Whether a branch or the pattern ends where the reader is, so $ there is the line's end.
    * </summary>
    * <returns>True when it does.</returns>
    */
    private bool IsBeforeEnd()
    {
        ReadOnlySpan<char> rest = pattern.AsSpan(_at);

        // Only what says how to read the pattern may be between
        while (rest is ['\\', 'c' or 'C' or 'm' or 'M' or 'v' or 'V' or 'Z', ..])
        {
            rest = rest[2..];
        }

        return rest is [] or ['\\', '|' or ')' or '&' or 'n', ..];
    }

    /**
    * <summary>
    * Reads one atom.
    * </summary>
    * <param name="character">Its first character.</param>
    * <param name="isSpecial">Whether that is special.</param>
    * <returns>The atom; null for what says how to read the rest.</returns>
    */
    private Atom? ReadAtom(char character, bool isSpecial)
    {
        if (!isSpecial)
        {
            return Literal(character);
        }

        switch (character)
        {
            case 'c':
                MatchesCase = false;
                return null;
            case 'C':
                MatchesCase = true;
                return null;
            case 'v':
                _magic = Magic.All;
                return null;
            case 'm':
                _magic = Magic.On;
                return null;
            case 'M':
                _magic = Magic.Off;
                return null;
            case 'V':
                _magic = Magic.None;
                return null;
            case 'Z':
                return null;
            case '^':
                return new Atom("^");
            case '$':
                return new Atom("$");
            case '<':
                return new Atom($"(?<![{Keyword}])(?=[{Keyword}])");
            case '>':
                return new Atom($"(?<=[{Keyword}])(?![{Keyword}])");
            case '.':
                return Any(@"[^\n]");
            case '[':
                return ReadCollection(withLineBreak: false) ?? Literal('[');
            case '(':
                int number = ++_opened;
                string inside = ReadGroup();
                _closed.Add(number);
                return new Atom($"(?<g{number}>{inside})", IsWhole: true);
            case '_':
                return ReadWithLineBreak();
            case '%':
                return ReadPercent();
            case 'z':
                return ReadMark();
            case 'e':
                return Literal('\u001b');
            case 't':
                return Literal('\t');
            case 'r':
                return Literal('\r');
            case 'b':
                return Literal('\b');
            case 'n':
                return new Atom(@"\n", IsWhole: true);
            case '*' when _isAtStart:
                return Literal('*');
            case >= '1' and <= '9':
                // A group that took no part matches nothing, rather than nowhere
                int named = character - '0';
                return _closed.Contains(named) ? new Atom($@"(?(g{named})\k<g{named}>|)") : throw new VimPatternException($@"\{character} names no group before it");
            case '~':
                throw new VimPatternException("~ is not supported");
            case '*' or '+' or '=' or '?' or '{' or '@':
                throw new VimPatternException($"Nothing to repeat before {character}");
            default:
                return char.IsAsciiLetter(character) ? ClassOf(character, withLineBreak: false) ?? throw NotSupported(character.ToString()) : Literal(character);
        }
    }

    /**
    * <summary>
    * What to say of something Vim has and this does not.
    * </summary>
    * <param name="what">It, without the backslash.</param>
    * <returns>The exception.</returns>
    */
    private static VimPatternException NotSupported(string what)
    {
        return new VimPatternException($@"\{what} is not supported");
    }

    /**
    * <summary>
    * An atom of a character, with the second half of it when it is one of a pair.
    * </summary>
    * <param name="character">The character read.</param>
    * <returns>The atom.</returns>
    */
    private Atom Literal(char character)
    {
        if (char.IsHighSurrogate(character) && !IsAtEnd && char.IsLowSurrogate(pattern[_at]))
        {
            return new Atom($"(?:{character}{pattern[_at++]})", IsWhole: true);
        }

        return new Atom(InClass(character), IsWhole: true);
    }

    /**
    * <summary>
    * An atom of any character of a class that takes both halves of a pair, and the marks that
    * combine with it.
    * </summary>
    * <param name="single">The class.</param>
    * <returns>The atom.</returns>
    */
    private static Atom Any(string single)
    {
        return new Atom($@"(?:(?:{Pair}|{single})\p{{Mn}}*)", single, IsWhole: true);
    }

    /**
    * <summary>
    * An atom of a class letter, such as \d, or \D for its opposite.
    * </summary>
    * <param name="letter">The letter.</param>
    * <param name="withLineBreak">Whether a line break matches too.</param>
    * <returns>The atom; null when it is no class.</returns>
    */
    private static Atom? ClassOf(char letter, bool withLineBreak)
    {
        if (letter is 'l' or 'u' or 'L' or 'U')
        {
            // These are about case itself, so they match it even when nothing else does
            string cased = letter switch { 'l' => "a-z", 'u' => "A-Z", 'L' => "^a-z", _ => "^A-Z" };
            string end = withLineBreak == char.IsAsciiLetterLower(letter) ? @"\n" : string.Empty;
            return new Atom(char.IsAsciiLetterLower(letter) ? $"(?-i:[{cased}{end}])" : $"(?-i:{Any($"[{cased}{end}]").Text})", IsWhole: true);
        }

        if (Classes.TryGetValue(letter, out string? held))
        {
            return new Atom(withLineBreak ? $@"[{held}\n]" : $"[{held}]", IsWhole: true);
        }

        return Classes.TryGetValue(char.ToLowerInvariant(letter), out string? excluded) ? Any(withLineBreak ? $"[^{excluded}]" : $@"[^{excluded}\n]") : null;
    }

    /**
    * <summary>
    * Reads the inside of a group, and its end.
    * </summary>
    * <returns>The expression.</returns>
    */
    private string ReadGroup()
    {
        string inside = ReadBranches();
        if (IsAtEnd)
        {
            throw new VimPatternException(@"Unmatched \(");
        }

        Next();
        _isAtStart = false;
        return inside;
    }

    /**
    * <summary>
    * Reads what follows \_: an atom that matches a line break too, or ^ or $ anywhere.
    * </summary>
    * <returns>The atom.</returns>
    */
    private Atom ReadWithLineBreak()
    {
        if (IsAtEnd)
        {
            throw NotSupported("_");
        }

        char character = pattern[_at++];
        return character switch
        {
            '^' => new Atom("^"),
            '$' => new Atom("$"),
            '.' => Any(@"[\s\S]"),
            '[' => ReadCollection(withLineBreak: true) ?? throw new VimPatternException(@"Missing ] after \_["),
            _ => ClassOf(character, withLineBreak: true) ?? throw NotSupported($"_{character}"),
        };
    }

    /**
    * <summary>
    * Reads what follows \%: a group that is not kept, an optional tail, a character by its
    * number, or the text's start or end.
    * </summary>
    * <returns>The atom; null for the choice of an engine, which means nothing here.</returns>
    */
    private Atom? ReadPercent()
    {
        char character = IsAtEnd ? '\0' : pattern[_at++];
        switch (character)
        {
            case '(':
                return new Atom($"(?:{ReadGroup()})", IsWhole: true);
            case '^':
                HasTextEdges = true;
                return new Atom(@"\A");
            case '$':
                HasTextEdges = true;
                return new Atom(@"\z");
            case '[':
                return ReadOptionalTail();
            case 'd' or 'x' or 'o' or 'u' or 'U':
                return new Atom($"(?:{Escaped(ReadNumber(character) ?? throw NotSupported($"%{character}"))})", IsWhole: true);
            case '#' when _at < pattern.Length && pattern[_at] == '=':
                _at++;
                while (!IsAtEnd && char.IsAsciiDigit(pattern[_at]))
                {
                    _at++;
                }

                return null;
            default:
                throw NotSupported($"%{character}".TrimEnd('\0'));
        }
    }

    /**
    * <summary>
    * Reads the atoms of \%[], of which as many match as can, from the first.
    * </summary>
    * <returns>The atom.</returns>
    */
    private Atom ReadOptionalTail()
    {
        StringBuilder tail = new();
        int count = 0;
        while (!IsAtEnd)
        {
            if (pattern[_at] == ']')
            {
                _at++;
                return count > 0
                    ? new Atom($"(?:{tail}{string.Concat(Enumerable.Repeat(")?", count))})", IsWhole: true)
                    : throw new VimPatternException(@"Empty \%[]");
            }

            (char character, bool isSpecial) = Next();
            _isAtStart = false;
            if (ReadAtom(character, isSpecial) is { } atom)
            {
                tail.Append("(?:").Append(atom.Text);
                count++;
            }
        }

        throw new VimPatternException(@"Missing ] after \%[");
    }

    /**
    * <summary>
    * Reads what follows \z: s or e, which say what part of the match counts.
    * </summary>
    * <returns>The atom.</returns>
    */
    private Atom ReadMark()
    {
        char character = IsAtEnd ? '\0' : pattern[_at++];
        return character switch
        {
            's' => new Atom($"(?<{StartGroup}>)"),
            'e' => new Atom($"(?<{EndGroup}>)"),
            _ => throw NotSupported($"z{character}".TrimEnd('\0')),
        };
    }

    /**
    * <summary>
    * Reads a character's number in one of the ways there are: decimal, hexadecimal, or octal.
    * </summary>
    * <param name="kind">The letter that says which: d, x, u, U, or o.</param>
    * <returns>The number; null when no digits follow, or they name no character.</returns>
    */
    private int? ReadNumber(char kind)
    {
        (int radix, int most) = kind switch
        {
            'd' => (10, 7),
            'o' => (8, 4),
            'x' => (16, 2),
            'u' => (16, 4),
            _ => (16, 8),
        };
        long number = 0;
        int count = 0;
        for (; count < most && !IsAtEnd && char.IsAsciiHexDigit(pattern[_at]) && Convert.ToInt32(pattern[_at].ToString(), 16) < radix; count++)
        {
            number = (number * radix) + Convert.ToInt32(pattern[_at++].ToString(), 16);
        }

        return count > 0 && number <= int.MaxValue && Rune.IsValid((int)number) ? (int)number : null;
    }

    /**
    * <summary>
    * Reads a collection after its [.
    * </summary>
    * <param name="withLineBreak">Whether a line break matches too.</param>
    * <returns>The atom; null, with nothing read, when no ] ends it, so the [ is one.</returns>
    */
    private Atom? ReadCollection(bool withLineBreak)
    {
        int start = _at;
        bool isNegated = !IsAtEnd && pattern[_at] == '^';
        _at += isNegated ? 1 : 0;
        StringBuilder held = new();
        List<string> apart = [];
        for (bool isFirst = true; ; isFirst = false)
        {
            if (IsAtEnd)
            {
                _at = start;
                return null;
            }

            if (pattern[_at] == ']' && !isFirst)
            {
                _at++;
                break;
            }

            if (ReadNamedClass() is { } named)
            {
                if (named is @"\p{Ll}" or @"\p{Lu}")
                {
                    // About case itself, as \l and \u are
                    apart.Add($"(?-i:{named})");
                }
                else
                {
                    held.Append(named);
                }

                continue;
            }

            int first = ReadCollected(held);
            if (first < 0)
            {
                continue;
            }

            int last = first;
            if (_at + 1 < pattern.Length && pattern[_at] == '-' && pattern[_at + 1] != ']')
            {
                _at++;
                last = ReadCollected(held);
                if (last < first)
                {
                    throw new VimPatternException("A range in [] goes backward");
                }
            }

            if (last <= char.MaxValue)
            {
                held.Append(InClass((char)first)).Append(last > first ? $"-{InClass((char)last)}" : string.Empty);
            }
            else if (first == last)
            {
                apart.Add(char.ConvertFromUtf32(first));
            }
            else
            {
                throw new VimPatternException("A range in [] goes past U+FFFF, which is not supported");
            }
        }

        if (isNegated)
        {
            Atom others = held.Length > 0 || !withLineBreak ? Any($"[^{held}{(withLineBreak ? string.Empty : @"\n")}]") : Any(@"[\s\S]");
            return apart.Count == 0 ? others : new Atom($"(?:(?!{string.Join('|', apart)}){others.Text})", IsWhole: true);
        }

        held.Append(withLineBreak ? @"\n" : string.Empty);
        string[] choices = held.Length > 0 ? [$"[{held}]", .. apart] : [.. apart];
        return new Atom($"(?:{string.Join('|', choices)})", IsWhole: true);
    }

    /**
    * <summary>
    * Reads a named class in a collection, such as [:alpha:].
    * </summary>
    * <returns>What it holds; null when there is none here.</returns>
    */
    private string? ReadNamedClass()
    {
        if (!pattern.AsSpan(_at).StartsWith("[:", StringComparison.Ordinal))
        {
            return null;
        }

        int end = pattern.IndexOf(":]", _at + 2, StringComparison.Ordinal);
        if (end < 0 || !NamedClasses.TryGetValue(pattern[(_at + 2)..end], out string? held))
        {
            return null;
        }

        _at = end + 2;
        return held;
    }

    /**
    * <summary>
    * Reads a character of a collection.
    * </summary>
    * <param name="held">What the collection holds, for a line break, which is no character of a range.</param>
    * <returns>The character; -1 when it was a line break.</returns>
    */
    private int ReadCollected(StringBuilder held)
    {
        char character = pattern[_at++];
        if (character == '\\' && !IsAtEnd)
        {
            char escaped = pattern[_at];
            switch (escaped)
            {
                case ']' or '^' or '-' or '\\':
                    _at++;
                    return escaped;
                case 'e' or 't' or 'r' or 'b':
                    _at++;
                    return escaped switch { 'e' => '\u001b', 't' => '\t', 'r' => '\r', _ => '\b' };
                case 'n':
                    _at++;
                    held.Append(@"\n");
                    return -1;
                case 'd' or 'o' or 'x' or 'u' or 'U':
                    int letter = _at++;
                    if (ReadNumber(escaped) is { } number)
                    {
                        return number;
                    }

                    _at = letter;
                    break;
            }
        }

        return char.IsHighSurrogate(character) && !IsAtEnd && char.IsLowSurrogate(pattern[_at]) ? char.ConvertToUtf32(character, pattern[_at++]) : character;
    }

    /**
    * <summary>
    * Reads how often an atom matches, if anything says so.
    * </summary>
    * <param name="atom">The atom.</param>
    * <returns>The expression.</returns>
    */
    private string ReadMulti(Atom atom)
    {
        string? multi = TakeMulti(atom);
        if (multi is null)
        {
            return atom.Text;
        }

        if (TakeMulti(atom) is not null)
        {
            throw new VimPatternException("A repetition cannot be repeated");
        }

        return multi;
    }

    /**
    * <summary>
    * Reads one multi after an atom.
    * </summary>
    * <param name="atom">The atom.</param>
    * <returns>The atom with it; null, with nothing read, when there is none.</returns>
    */
    private string? TakeMulti(Atom atom)
    {
        if (IsAtEnd)
        {
            return null;
        }

        int before = _at;
        (char character, bool isSpecial) = Next();
        string whole = atom.IsWhole ? atom.Text : $"(?:{atom.Text})";
        if (isSpecial)
        {
            switch (character)
            {
                // After ^ a star is one too
                case '*' when !(_isAtStart || atom.Text == "^"):
                    return $"{atom.Repeated ?? whole}*";
                case '+':
                    return $"{atom.Repeated ?? whole}+";
                case '=' or '?':
                    return $"{whole}?";
                case '{':
                    return $"{whole}{ReadBounds()}";
                case '@':
                    return ReadLook(atom.Text);
            }
        }

        _at = before;
        return null;
    }

    /**
    * <summary>
    * Reads the bounds of \{n,m}, or \{-n,m} for as few as will do.
    * </summary>
    * <returns>The quantifier.</returns>
    */
    private string ReadBounds()
    {
        int end = pattern.IndexOf('}', _at);
        string bounds = end < 0 ? string.Empty : pattern[_at..end].TrimEnd('\\');
        Match match = Regex.Match(bounds, @"^(-?)(\d*)(,?)(\d*)$", RegexOptions.CultureInvariant);
        if (end < 0 || !match.Success)
        {
            throw new VimPatternException(@"What follows \{ is not n,m}");
        }

        _at = end + 1;
        long least = Bound(match.Groups[2].Value) ?? 0;
        long? most = match.Groups[3].Length > 0 ? Bound(match.Groups[4].Value) : Bound(match.Groups[2].Value);
        if (most < least)
        {
            (least, most) = (most.Value, least);
        }

        return string.Create(CultureInfo.InvariantCulture, $"{{{least},{most}}}{(match.Groups[1].Length > 0 ? "?" : string.Empty)}");
    }

    /**
    * <summary>
    * Reads one bound.
    * </summary>
    * <param name="digits">Its digits.</param>
    * <returns>The bound, not more than a regular expression takes; null for none.</returns>
    */
    private static long? Bound(string digits)
    {
        return digits.Length == 0 ? null : long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out long bound) ? Math.Min(bound, int.MaxValue) : int.MaxValue;
    }

    /**
    * <summary>
    * Reads what follows \@ after an atom: whether it must, or must not, be here or before,
    * or keeps what it took.
    * </summary>
    * <param name="atom">The atom's expression.</param>
    * <returns>The expression.</returns>
    */
    private string ReadLook(string atom)
    {
        // How far back to look for one before is only for speed
        while (!IsAtEnd && char.IsAsciiDigit(pattern[_at]))
        {
            _at++;
        }

        foreach ((string sign, string opening) in (ReadOnlySpan<(string, string)>)[("<=", "?<="), ("<!", "?<!"), ("=", "?="), ("!", "?!"), (">", "?>")])
        {
            if (pattern.AsSpan(_at).StartsWith(sign, StringComparison.Ordinal))
            {
                _at += sign.Length;
                return $"({opening}{atom})";
            }
        }

        throw new VimPatternException(@"What follows \@ is not > = ! <= or <!");
    }

    /**
    * <summary>
    * Writes a character by its number.
    * </summary>
    * <param name="number">The number.</param>
    * <returns>The expression.</returns>
    */
    private static string Escaped(int number)
    {
        return string.Concat(char.ConvertFromUtf32(number).Select(InClass));
    }

    /**
    * <summary>
    * Writes a character so that it stands for itself, in a class or outside.
    * </summary>
    * <param name="character">The character.</param>
    * <returns>The expression.</returns>
    */
    private static string InClass(char character)
    {
        return char.IsAsciiLetterOrDigit(character) ? character.ToString() : string.Create(CultureInfo.InvariantCulture, $@"\u{(int)character:X4}");
    }
}

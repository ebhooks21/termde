/**
* ExSubstitute.cs
* Author: Eric Hooks, 2026
* Purpose: Reads the arguments of the commands of Vim mode's command line that have a pattern:
* :s with its replacement, flags, and count, and :g with its command.
*/
using System.Globalization;

namespace Termde.Core.Vim;

/**
* <summary>
* What the flags after :s say.
* </summary>
* <param name="All">Whether it replaces every match in a line (g), not only the first.</param>
* <param name="Asks">Whether it asks for each (c).</param>
* <param name="Counts">Whether it only counts them (n).</param>
* <param name="MayFindNone">Whether finding none is no error (e).</param>
* <param name="IgnoresCase">Whether case does not matter (i) or does (I); null for what the settings say.</param>
*/
internal readonly record struct ExSubstituteFlags(bool All, bool Asks, bool Counts, bool MayFindNone, bool? IgnoresCase);

/**
* <summary>
* The argument of :s, and of its repeats.
* </summary>
* <param name="Pattern">The pattern; null when none was typed, to replace the last one again, and empty for the last one searched for.</param>
* <param name="Replacement">The text that takes its place, as typed.</param>
* <param name="Flags">The flags.</param>
* <param name="UsesSearch">Whether, without a pattern, the last one searched for is replaced (r).</param>
* <param name="Count">How many lines it is for, from the last one typed before it; null when not typed.</param>
* <param name="Error">What is wrong with it; null for nothing.</param>
*/
internal sealed record ExSubstitute(string? Pattern, string Replacement, ExSubstituteFlags Flags, bool UsesSearch, int? Count, string? Error = null)
{
    /** <summary>What cannot be around a pattern, since it is a flag, a count, a comment, or the next command.</summary> */
    private const string NoDelimiters = "0123456789&cegriInp|\"";

    /**
    * <summary>
    * Finds where the argument ends: at the first | after the pattern and the replacement.
    * </summary>
    * <param name="text">The text it is in.</param>
    * <param name="at">Where it starts.</param>
    * <returns>Where it ends.</returns>
    */
    public static int FindEnd(string text, int at)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (IsDelimiter(text, at))
        {
            (_, _, at) = ReadParts(text, at);
        }

        int end = text.IndexOf('|', at);
        return end < 0 ? text.Length : end;
    }

    /**
    * <summary>
    * Reads the argument.
    * </summary>
    * <param name="argument">The argument.</param>
    * <param name="last">The flags of the one before it, which &amp; as the first flag keeps.</param>
    * <returns>What it says.</returns>
    */
    public static ExSubstitute Read(string argument, ExSubstituteFlags last)
    {
        ArgumentNullException.ThrowIfNull(argument);
        string? pattern = null;
        string replacement = string.Empty;
        int at = 0;
        if (IsDelimiter(argument, 0))
        {
            if (char.IsAsciiLetter(argument[0]))
            {
                return Wrong("Regular expressions can't be delimited by letters");
            }

            if (argument[0] == '\\')
            {
                return Wrong($"Trailing characters: {argument}");
            }

            (pattern, replacement, at) = ReadParts(argument, 0);
        }

        ExSubstituteFlags flags = default;
        if (at < argument.Length && argument[at] == '&')
        {
            flags = last;
            at++;
        }

        bool usesSearch = false;
        for (; at < argument.Length; at++)
        {
            switch (argument[at])
            {
                case 'g':
                    flags = flags with { All = !flags.All };
                    continue;
                case 'c':
                    flags = flags with { Asks = !flags.Asks };
                    continue;
                case 'n':
                    flags = flags with { Counts = true };
                    continue;
                case 'e':
                    flags = flags with { MayFindNone = !flags.MayFindNone };
                    continue;
                case 'r':
                    usesSearch = true;
                    continue;
                case 'i' or 'I':
                    flags = flags with { IgnoresCase = argument[at] == 'i' };
                    continue;
            }

            break;
        }

        // What is only counted is not asked about
        flags = flags.Counts ? flags with { Asks = false } : flags;
        string rest = argument[at..].Trim();
        int digits = rest.TakeWhile(char.IsAsciiDigit).Count();
        int? count = null;
        if (digits > 0)
        {
            count = int.TryParse(rest.AsSpan(0, digits), NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : int.MaxValue;
            if (count == 0)
            {
                return Wrong("Positive count required");
            }

            rest = rest[digits..].TrimStart();
        }

        return rest.Length > 0 && rest[0] != '"' ? Wrong($"Trailing characters: {rest}") : new ExSubstitute(pattern, replacement, flags, usesSearch, count);
    }

    /**
    * <summary>
    * Reads the argument of :g: a pattern and a command.
    * </summary>
    * <param name="argument">The argument.</param>
    * <returns>The pattern and the command, or what is wrong.</returns>
    */
    public static (string Pattern, string Command, string? Error) ReadGlobal(string argument)
    {
        ArgumentNullException.ThrowIfNull(argument);
        if (argument.Length == 0)
        {
            return (string.Empty, string.Empty, "Regular expression missing from :global");
        }

        if (char.IsAsciiLetter(argument[0]) || argument[0] is '\\' or '"' or '|')
        {
            return (string.Empty, string.Empty, "Regular expressions can't be delimited by letters");
        }

        (string pattern, int length, _) = VimSearch.ReadPattern(argument[1..], argument[0]);
        return (pattern, argument[(1 + length)..], null);
    }

    /**
    * <summary>
    * An argument that cannot be done.
    * </summary>
    * <param name="error">Why.</param>
    * <returns>The argument.</returns>
    */
    private static ExSubstitute Wrong(string error)
    {
        return new ExSubstitute(null, string.Empty, default, UsesSearch: false, Count: null, error);
    }

    /**
    * <summary>
    * Whether a pattern starts at a place.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="at">The place.</param>
    * <returns>True when one does.</returns>
    */
    private static bool IsDelimiter(string text, int at)
    {
        return at < text.Length && !char.IsWhiteSpace(text[at]) && !NoDelimiters.Contains(text[at], StringComparison.Ordinal);
    }

    /**
    * <summary>
    * Reads the pattern and the replacement, each up to the character before the pattern.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="at">Where that character is.</param>
    * <returns>Them, and where what follows them starts.</returns>
    */
    private static (string Pattern, string Replacement, int End) ReadParts(string text, int at)
    {
        char delimiter = text[at];
        (string pattern, int length, _) = VimSearch.ReadPattern(text[(at + 1)..], delimiter);
        int start = at + 1 + length;
        int end = start;
        while (end < text.Length && text[end] != delimiter)
        {
            end += text[end] == '\\' && end + 1 < text.Length ? 2 : 1;
        }

        return (pattern, text[start..end], Math.Min(end + 1, text.Length));
    }
}

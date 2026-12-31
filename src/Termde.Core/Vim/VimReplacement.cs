/**
* VimReplacement.cs
* Author: Eric Hooks, 2026
* Purpose: What :s puts in the place of a match in Vim mode: reads the text typed, with its
* signs for the match, its groups, line breaks, and the case of letters.
*/
using System.Text;
using System.Text.RegularExpressions;

namespace Termde.Core.Vim;

/**
* <summary>
* The text that takes the place of matches, made ready.
* </summary>
*/
internal sealed class VimReplacement
{
    /** <summary>What a part of it does.</summary> */
    private enum PartKind
    {
        /** <summary>Puts a character.</summary> */
        Character,

        /** <summary>Puts a group of the match; group 0 is the whole match.</summary> */
        Group,

        /** <summary>Says the case of the next character (\u, \l).</summary> */
        CaseOfNext,

        /** <summary>Says the case of all that follows (\U, \L), or ends that (\E).</summary> */
        CaseOfRest,
    }

    /**
    * <summary>
    * A part of it.
    * </summary>
    * <param name="Kind">What it does.</param>
    * <param name="Value">The character or the group.</param>
    * <param name="Case">The case; null for as it is.</param>
    */
    private readonly record struct Part(PartKind Kind, char Value = '\0', VimCase? Case = null);

    /** <summary>Its parts.</summary> */
    private readonly List<Part> _parts = [];

    /**
    * <summary>
    * Reads a replacement.
    * </summary>
    * <param name="typed">The text typed, in which ~ was already replaced.</param>
    */
    public VimReplacement(string typed)
    {
        ArgumentNullException.ThrowIfNull(typed);
        if (typed.StartsWith("\\=", StringComparison.Ordinal))
        {
            Error = "An expression (\\=) is not supported";
            return;
        }

        for (int at = 0; at < typed.Length; at++)
        {
            char character = typed[at];
            if (character == '&')
            {
                _parts.Add(new Part(PartKind.Group));
            }
            else if (character != '\\' || at + 1 == typed.Length)
            {
                // A carriage return is how Vim types a line break
                _parts.Add(new Part(PartKind.Character, character == '\r' ? '\n' : character));
            }
            else
            {
                _parts.Add(ReadEscape(typed[++at]));
            }
        }
    }

    /** <summary>What is wrong with it; null for nothing.</summary> */
    public string? Error { get; }

    /**
    * <summary>
    * Puts the last replacement in the place of each ~ that has no backslash before it, whose
    * backslash goes otherwise.
    * </summary>
    * <param name="typed">The text typed.</param>
    * <param name="last">The last replacement, as typed; null when there was none.</param>
    * <returns>The text.</returns>
    */
    public static string Complete(string typed, string? last)
    {
        ArgumentNullException.ThrowIfNull(typed);
        StringBuilder text = new(typed.Length);
        for (int at = 0; at < typed.Length; at++)
        {
            if (typed[at] == '\\' && at + 1 < typed.Length)
            {
                at++;
                text.Append(typed[at] == '~' ? "~" : typed.AsSpan(at - 1, 2));
            }
            else if (typed[at] == '~')
            {
                text.Append(last);
            }
            else
            {
                text.Append(typed[at]);
            }
        }

        return text.ToString();
    }

    /**
    * <summary>
    * The text for a match.
    * </summary>
    * <param name="matched">The text matched, from \zs to \ze.</param>
    * <param name="match">The match, for its groups.</param>
    * <returns>What takes its place.</returns>
    */
    public string For(string matched, Match match)
    {
        ArgumentNullException.ThrowIfNull(matched);
        ArgumentNullException.ThrowIfNull(match);
        StringBuilder text = new();
        VimCase? next = null;
        VimCase? rest = null;
        foreach (Part part in _parts)
        {
            switch (part.Kind)
            {
                case PartKind.CaseOfNext:
                    next = part.Case;
                    continue;
                case PartKind.CaseOfRest:
                    rest = part.Case;

                    // \E ends \u too, which \U leaves for the next character
                    next = part.Case is null ? null : next;
                    continue;
            }

            string put = part.Kind == PartKind.Character ? part.Value.ToString() : part.Value == '\0' ? matched : match.Groups[$"g{part.Value}"].Value;
            if (put.Length == 0)
            {
                continue;
            }

            if (next is { } first)
            {
                int length = char.IsSurrogatePair(put, 0) ? 2 : 1;
                text.Append(VimCases.Convert(put[..length], first));
                put = put[length..];
                next = null;
            }

            text.Append(rest is { } all ? VimCases.Convert(put, all) : put);
        }

        return text.ToString();
    }

    /**
    * <summary>
    * Reads what follows a backslash.
    * </summary>
    * <param name="character">The character after it.</param>
    * <returns>The part.</returns>
    */
    private static Part ReadEscape(char character)
    {
        return character switch
        {
            '0' => new Part(PartKind.Group),
            >= '1' and <= '9' => new Part(PartKind.Group, character),

            // Vim makes a NUL of \n, which is of no use in a text
            'r' or 'n' or '\r' => new Part(PartKind.Character, '\n'),
            't' => new Part(PartKind.Character, '\t'),
            'b' => new Part(PartKind.Character, '\b'),
            'u' => new Part(PartKind.CaseOfNext, Case: VimCase.Upper),
            'l' => new Part(PartKind.CaseOfNext, Case: VimCase.Lower),
            'U' => new Part(PartKind.CaseOfRest, Case: VimCase.Upper),
            'L' => new Part(PartKind.CaseOfRest, Case: VimCase.Lower),
            'e' or 'E' => new Part(PartKind.CaseOfRest),
            _ => new Part(PartKind.Character, character),
        };
    }
}

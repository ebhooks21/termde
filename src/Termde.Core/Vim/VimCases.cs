/**
* VimCases.cs
* Author: Eric Hooks, 2026
* Purpose: Changing the case of text for ~, g~, gu, and gU.
*/

using System.Text;

namespace Termde.Core.Vim;

/**
* <summary>
* What to do to the case of text.
* </summary>
*/
internal enum VimCase
{
    /** <summary>Make letters lowercase.</summary> */
    Lower,

    /** <summary>Make letters uppercase.</summary> */
    Upper,

    /** <summary>Make uppercase letters lowercase, and the others uppercase.</summary> */
    Swapped,
}

/**
* <summary>
* Changes the case of text, the same in every culture.
* </summary>
*/
internal static class VimCases
{
    /** <summary>German's sharp s, which .NET leaves as it is in uppercase.</summary> */
    private static readonly Rune SharpS = new('ß');

    /** <summary>Its capital, which Vim makes of it.</summary> */
    private static readonly Rune CapitalSharpS = new('ẞ');

    /**
    * <summary>
    * Changes the case of text.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="to">The case.</param>
    * <returns>The changed text.</returns>
    */
    public static string Convert(string text, VimCase to)
    {
        StringBuilder converted = new(text.Length);
        ReadOnlySpan<char> rest = text;
        while (!rest.IsEmpty)
        {
            // Half a surrogate pair stays as it is
            if (Rune.DecodeFromUtf16(rest, out Rune rune, out int length) == System.Buffers.OperationStatus.Done)
            {
                bool lowers = to == VimCase.Lower || (to == VimCase.Swapped && Rune.IsUpper(rune));
                converted.Append((lowers ? Rune.ToLowerInvariant(rune) : rune == SharpS ? CapitalSharpS : Rune.ToUpperInvariant(rune)).ToString());
            }
            else
            {
                converted.Append(rest[..length]);
            }

            rest = rest[length..];
        }

        return converted.ToString();
    }
}

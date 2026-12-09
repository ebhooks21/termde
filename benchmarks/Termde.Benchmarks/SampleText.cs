/**
* SampleText.cs
* Author: Eric Hooks, 2026
* Purpose: Makes large text that looks like source code, the same every run, for the
* benchmarks.
*/

using System.Text;

namespace Termde.Benchmarks;

/**
* <summary>
* Source-like sample text.
* </summary>
*/
internal static class SampleText
{
    /** <summary>The words lines are made of.</summary> */
    private static readonly string[] Words = ["public", "static", "int", "return", "value", "=", "+", "(", ")", "{", "}", ";", "if", "else", "var", "string", "count", "index", "// a comment", "\"text\"", "0", "1"];

    /**
    * <summary>
    * Makes text of about a length: lines of 0 to about 120 characters, indented, ending in "\n".
    * </summary>
    * <param name="length">The length, in characters.</param>
    * <returns>The text.</returns>
    */
    public static string Create(int length)
    {
        Random random = new(20261209);
        StringBuilder text = new(length + 200);
        while (text.Length < length)
        {
            int words = random.Next(0, 16);
            if (words > 0)
            {
                text.Append(' ', 4 * random.Next(0, 4));
            }

            for (int word = 0; word < words; word++)
            {
                text.Append(Words[random.Next(Words.Length)]).Append(' ');
            }

            text.Append('\n');
        }

        return text.ToString(0, length);
    }
}

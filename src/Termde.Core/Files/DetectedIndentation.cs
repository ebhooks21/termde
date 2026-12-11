/**
* DetectedIndentation.cs
* Author: Eric Hooks, 2026
* Purpose: Finds how a file is already indented, as VS Code's detectIndentation does: whether
* most of its indented lines start with tabs or with spaces, and, for spaces, the step between
* neighboring lines that comes up most, so editing it keeps to its own indentation.
*/

using Termde.Sdk.Text;

namespace Termde.Core.Files;

/**
* <summary>
* How a file's text is indented, as far as its lines tell.
* </summary>
* <param name="Style">Tabs or spaces; null when as many lines use each.</param>
* <param name="Size">The columns of one level of spaces; null when no step between lines tells.</param>
*/
public sealed record DetectedIndentation(IndentStyle? Style, int? Size)
{
    /** <summary>How many lines from the start of the text are read, so a large file is read quickly.</summary> */
    public const int LinesRead = 10_000;

    /** <summary>The level sizes considered, in the order a tie goes to, as VS Code orders them.</summary> */
    private static readonly int[] Sizes = [2, 4, 6, 8, 3, 5, 7];

    /**
    * <summary>
    * Finds the indentation of a text from its first <see cref="LinesRead"/> lines. Each line
    * with text counts for tabs when its indentation has one, and for spaces when it starts
    * with two or more (a single space, as in the middle lines of a /** comment, says
    * nothing). For spaces, the difference between each line's indentation and the one of
    * the line with text before it is counted, and the size with the most such steps is the
    * level; 4 gives way to 2 when steps of 2 are at least half as many, as in VS Code.
    * </summary>
    * <param name="text">The text.</param>
    * <returns>The indentation; null when no line is indented.</returns>
    */
    public static DetectedIndentation? Detect(ITextSnapshot text)
    {
        ArgumentNullException.ThrowIfNull(text);
        int tabLines = 0;
        int spaceLines = 0;
        int[] steps = new int[9];
        int previousSpaces = 0;
        bool previousSpacesOnly = true;
        int lines = Math.Min(text.LineCount, LinesRead);
        for (int line = 0; line < lines; line++)
        {
            int start = text.GetLineStart(line);
            int length = text.GetLineLength(line);
            int tabs = 0;
            int spaces = 0;
            int index = 0;
            for (; index < length; index++)
            {
                char character = text[start + index];
                if (character == '\t')
                {
                    tabs++;
                }
                else if (character == ' ')
                {
                    spaces++;
                }
                else
                {
                    break;
                }
            }

            // A line of only spaces and tabs has no text to be indented
            if (index == length)
            {
                continue;
            }

            if (tabs > 0)
            {
                tabLines++;
            }
            else if (spaces > 1)
            {
                spaceLines++;
            }

            bool spacesOnly = tabs == 0;
            int step = Math.Abs(spaces - previousSpaces);
            if (spacesOnly && previousSpacesOnly && step is >= 2 and <= 8)
            {
                steps[step]++;
            }

            previousSpaces = spaces;
            previousSpacesOnly = spacesOnly;
        }

        if (tabLines == 0 && spaceLines == 0)
        {
            return null;
        }

        IndentStyle? style = tabLines > spaceLines ? IndentStyle.Tab : spaceLines > tabLines ? IndentStyle.Space : null;
        int? size = null;
        int most = 0;
        foreach (int candidate in Sizes)
        {
            if (steps[candidate] > most)
            {
                most = steps[candidate];
                size = candidate;
            }
        }

        if (size == 4 && steps[2] > 0 && steps[2] * 2 >= steps[4])
        {
            size = 2;
        }

        return new DetectedIndentation(style, size);
    }
}

/**
* VimSteps.cs
* Author: Eric Hooks, 2026
* Purpose: Steps through text as Vim takes them, for the text objects defined by how it walks:
* a line's end is a place of its own after the last character, passed over or not.
*/

using Termde.Core.Text;
using Termde.Sdk.Text;

namespace Termde.Core.Vim;

/**
* <summary>
* A place in a text that steps on and back.
* </summary>
* <param name="text">The text.</param>
* <param name="offset">Where it starts.</param>
*/
internal sealed class VimSteps(ITextSnapshot text, int offset)
{
    /** <summary>What a line's end reads as.</summary> */
    public const char LineEnd = '\0';

    /** <summary>Where it is.</summary> */
    public int Offset { get; set; } = offset;

    /** <summary>The character there; <see cref="LineEnd"/> after a line's last one.</summary> */
    public char Character => At(text, Offset);

    /** <summary>Whether a space or a tab is there.</summary> */
    public bool IsOnBlank => Character is ' ' or '\t';

    /** <summary>Whether it is at a line's start.</summary> */
    public bool IsAtLineStart => Offset == 0 || text[Offset - 1] == '\n';

    /** <summary>Whether it is on an empty line, where a paragraph starts too.</summary> */
    public bool IsOnEmptyLine => IsAtLineStart && Character == LineEnd;

    /**
    * <summary>
    * The character at an offset.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="offset">The offset.</param>
    * <returns>The character; <see cref="LineEnd"/> after a line's last one.</returns>
    */
    public static char At(ITextSnapshot text, int offset)
    {
        return offset == text.Length || text[offset] == '\n' ? LineEnd : text[offset];
    }

    /**
    * <summary>
    * Steps on, to a line's end too.
    * </summary>
    * <returns>False at the text's end.</returns>
    */
    public bool Forward()
    {
        if (Offset == text.Length)
        {
            return false;
        }

        Offset = TextMotions.NextClusterBoundary(text, Offset);
        return true;
    }

    /**
    * <summary>
    * Steps on to the next character, passing over the end of a line that is not empty.
    * </summary>
    * <returns>False at the text's end.</returns>
    */
    public bool ForwardOverLineEnd()
    {
        return Forward() && (Character != LineEnd || IsAtLineStart || Forward());
    }

    /**
    * <summary>
    * Steps back to the character before, passing over the end of a line that is not empty.
    * </summary>
    * <returns>False at the text's start.</returns>
    */
    public bool BackOverLineEnd()
    {
        if (Offset == 0)
        {
            return false;
        }

        bool leavesLine = IsAtLineStart;
        Offset = TextMotions.PreviousClusterBoundary(text, Offset);
        if (leavesLine && !IsAtLineStart)
        {
            Offset = TextMotions.PreviousClusterBoundary(text, Offset);
        }

        return true;
    }
}

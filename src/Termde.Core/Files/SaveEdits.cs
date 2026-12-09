/**
* SaveEdits.cs
* Author: Eric Hooks, 2026
* Purpose: The edits a save can make before writing, as .editorconfig asks: removing spaces
* and tabs at the ends of lines, and ending the text with a line break. They are made as edits
* of the buffer, so they can be undone and the buffer is what the file holds.
*/

using Termde.Sdk.Text;

namespace Termde.Core.Files;

/**
* <summary>
* Finds the edits a save makes.
* </summary>
*/
public static class SaveEdits
{
    /**
    * <summary>
    * Finds the edits that remove trailing whitespace and add a final line break.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="trimTrailingWhitespace">Whether to remove spaces and tabs before each line break and at the end.</param>
    * <param name="insertFinalNewline">Whether to end text that is not empty with a line break.</param>
    * <returns>The edits, from the start of the text; none when there is nothing to change.</returns>
    */
    public static List<TextEdit> Get(ITextSnapshot text, bool trimTrailingWhitespace, bool insertFinalNewline)
    {
        ArgumentNullException.ThrowIfNull(text);
        List<TextEdit> edits = trimTrailingWhitespace ? TrimTrailingWhitespace(text) : [];
        if (insertFinalNewline && text.Length > 0 && text[text.Length - 1] != '\n')
        {
            edits.Add(TextEdit.Insert(text.Length, "\n"));
        }

        return edits;
    }

    /**
    * <summary>
    * Finds the runs of spaces and tabs that end lines.
    * </summary>
    * <param name="text">The text.</param>
    * <returns>An edit deleting each run.</returns>
    */
    private static List<TextEdit> TrimTrailingWhitespace(ITextSnapshot text)
    {
        List<TextEdit> edits = [];
        int run = -1;
        int offset = 0;
        foreach (ReadOnlyMemory<char> chunk in text.GetChunks(0, text.Length))
        {
            foreach (char character in chunk.Span)
            {
                if (character is ' ' or '\t')
                {
                    run = run < 0 ? offset : run;
                }
                else
                {
                    if (character == '\n' && run >= 0)
                    {
                        edits.Add(TextEdit.Delete(run, offset - run));
                    }

                    run = -1;
                }

                offset++;
            }
        }

        if (run >= 0)
        {
            edits.Add(TextEdit.Delete(run, offset - run));
        }

        return edits;
    }
}

/**
* Workbench.CommandLine.cs
* Author: Eric Hooks, 2026
* Purpose: The command line part of the workbench: the row under the status bar, where a way
* of editing, such as Vim mode, asks for a line of text and says what came of a command.
*/
using Termde.Sdk.Views;

namespace Termde.Core.Views;

/**
* <summary>
* The command line part of the <see cref="Workbench"/>. What it shows is the editor input's.
* </summary>
*/
public sealed partial class Workbench
{
    /** <summary>The cell of the text cursor in the command line, as of the last snapshot; null while no line is typed there.</summary> */
    private int? _commandLineCursor;

    /**
    * <summary>
    * Lays the command line out: the line being typed, with the part around the cursor when it
    * is longer than the window is wide, or else the message.
    * </summary>
    * <returns>What it shows; null while the command line is hidden or has nothing to show.</returns>
    */
    private StyledLine? BuildCommandLine()
    {
        _commandLineCursor = null;
        CellRectangle bounds = _layout.CommandLine.Bounds;
        if (bounds.IsEmpty || _editorInput?.View is not { } input || ActiveEditor is null)
        {
            return null;
        }

        if (input.Line is not { } line)
        {
            return input.Message;
        }

        (string text, int cursor) = line.Field.Show(Math.Max(1, bounds.Width - line.Prompt.Length));
        _commandLineCursor = bounds.X + line.Prompt.Length + cursor;
        return StyledLine.Plain(line.Prompt + text);
    }
}

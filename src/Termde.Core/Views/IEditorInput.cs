/**
* IEditorInput.cs
* Author: Eric Hooks, 2026
* Purpose: The contract of a way of editing that takes the keys the editor would type, such
* as Vim's modes, and what it shows: its mode and unfinished input in the status bar, and the
* cursor's shape.
*/

using Termde.Core.Editors;
using Termde.Sdk.Keys;
using Termde.Sdk.Views;

namespace Termde.Core.Views;

/**
* <summary>
* How a way of editing shows the mode it is in.
* </summary>
* <param name="Text">The mode, in the status bar, such as NORMAL.</param>
* <param name="Style">The mode's style token.</param>
* <param name="Pending">What is typed of a command that is not complete, such as 2d; empty for none.</param>
* <param name="CursorShape">The cursor's shape; null for the one the settings choose.</param>
*/
public sealed record EditorInputView(string Text, string Style, string Pending, CursorShape? CursorShape)
{
    /** <summary>What else it says beside the mode, such as that keys are recorded; empty for nothing.</summary> */
    public string Note { get; init; } = string.Empty;

    /** <summary>Whether keys type text now, so what is typed can be completed.</summary> */
    public bool IsTyping { get; init; }

    /** <summary>The line it asks for in the command line, such as what to search for; null for none.</summary> */
    public EditorInputLine? Line { get; init; }

    /** <summary>What the command line says while no line is typed there, such as that a search found nothing; null for nothing.</summary> */
    public StyledLine? Message { get; init; }

    /** <summary>What the editor marks, such as a search's matches; null for nothing. The find bar's matches show instead while it is open and no line is typed.</summary> */
    public IEditorHighlight? Highlight { get; init; }
}

/**
* <summary>
* A line of text a way of editing asks for in the command line.
* </summary>
* <param name="Prompt">What shows before it, such as /.</param>
* <param name="Field">The text and its cursor. After changing it, the way of editing tells the workbench (<see cref="Workbench.RefreshEditorInput"/>).</param>
*/
public sealed record EditorInputLine(string Prompt, TextField Field)
{
    /** <summary>What can complete the text, shown in the status bar's row while it is chosen; empty for nothing.</summary> */
    public IReadOnlyList<string> Choices { get; init; } = [];

    /** <summary>Which of them is in the text; -1 for what was typed.</summary> */
    public int Selected { get; init; } = -1;
}

/**
* <summary>
* A way of editing that takes keys before the editor types them. The workbench offers it the
* keys without a binding that arrive while an editor, or the editor area without one, has the
* focus, and pasted text. All of it
* runs on the editor's loop.
* </summary>
*/
public interface IEditorInput
{
    /** <summary>What to show of it.</summary> */
    EditorInputView View { get; }

    /**
    * <summary>
    * Handles a key without a binding.
    * </summary>
    * <param name="editor">The editor with the focus; null while the editor area has it and shows none.</param>
    * <param name="chord">The key.</param>
    * <returns>True when it took the key; false for the editor to type it.</returns>
    */
    bool Press(Editor? editor, KeyChord chord);

    /**
    * <summary>
    * Handles pasted text.
    * </summary>
    * <param name="editor">The editor with the focus; null while the editor area has it and shows none.</param>
    * <param name="text">The text.</param>
    * <returns>True when it took the text; false for the editor to insert it.</returns>
    */
    bool Paste(Editor? editor, string text);
}

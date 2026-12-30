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
}

/**
* <summary>
* A way of editing that takes keys before the editor types them. The workbench offers it the
* keys without a binding that arrive while an editor has the focus, and pasted text. All of it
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
    * <param name="editor">The editor with the focus.</param>
    * <param name="chord">The key.</param>
    * <returns>True when it took the key; false for the editor to type it.</returns>
    */
    bool Press(Editor editor, KeyChord chord);

    /**
    * <summary>
    * Handles pasted text.
    * </summary>
    * <param name="editor">The editor with the focus.</param>
    * <param name="text">The text.</param>
    * <returns>True when it took the text; false for the editor to insert it.</returns>
    */
    bool Paste(Editor editor, string text);
}

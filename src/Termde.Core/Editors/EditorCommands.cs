/**
* EditorCommands.cs
* Author: Eric Hooks, 2026
* Purpose: The commands that move the cursor in the editor the editor area shows, and their
* default keys (the arrows, Home, End, Page Up, Page Down, Ctrl+Home, and Ctrl+End), which
* apply while an editor has the focus. Each move takes a select argument that extends the
* selections instead; Phase 4's standard keymap binds Shift with the same keys to it.
*/

using Termde.Core.Views;
using Termde.Sdk.Commands;
using Termde.Sdk.Keymaps;

namespace Termde.Core.Editors;

/**
* <summary>
* Contributes the editor's cursor commands and their default key bindings.
* </summary>
* <param name="workbench">The workbench whose editor they move in.</param>
*/
public sealed class EditorCommands(Workbench workbench) : ICommandContributor, IKeyBindingContributor
{
    /** <summary>The name of the argument that extends the selections instead of moving the cursors.</summary> */
    public const string SelectParameter = "select";

    /** <summary>The commands' category.</summary> */
    private const string Category = "Editor";

    /** <summary>When the commands apply and their bindings hold.</summary> */
    private const string EditorTextFocus = Workbench.EditorTextFocusKey;

    /** <summary>The cursor commands: id, title, move, and default keys.</summary> */
    private static readonly (string Id, string Title, CursorMove Move, string[] Keys)[] MoveCommands =
    [
        ("editor.cursorLeft", "Cursor Left", CursorMove.Left, ["left"]),
        ("editor.cursorRight", "Cursor Right", CursorMove.Right, ["right"]),
        ("editor.cursorUp", "Cursor Up", CursorMove.Up, ["up"]),
        ("editor.cursorDown", "Cursor Down", CursorMove.Down, ["down"]),
        ("editor.cursorHome", "Cursor Home", CursorMove.LineStart, ["home"]),
        ("editor.cursorEnd", "Cursor End", CursorMove.LineEnd, ["end"]),
        ("editor.cursorPageUp", "Cursor Page Up", CursorMove.PageUp, ["pageup"]),
        ("editor.cursorPageDown", "Cursor Page Down", CursorMove.PageDown, ["pagedown"]),
        ("editor.cursorTop", "Cursor to Top", CursorMove.DocumentStart, ["ctrl+home"]),
        ("editor.cursorBottom", "Cursor to Bottom", CursorMove.DocumentEnd, ["ctrl+end"]),
    ];

    /** <inheritdoc/> */
    public IEnumerable<CommandDefinition> GetCommands()
    {
        foreach ((string id, string title, CursorMove move, string[] _) in MoveCommands)
        {
            yield return new CommandDefinition
            {
                Id = id,
                Title = title,
                Category = Category,
                Enablement = EditorTextFocus,
                Parameters = [new CommandParameter(SelectParameter, CommandParameterKind.Boolean, "True to extend the selections instead of moving the cursors alone.")],
                Handler = CommandDefinition.Run(invocation => workbench.ActiveEditor?.MoveCursor(move, invocation.Arguments.GetBoolean(SelectParameter) ?? false)),
            };
        }
    }

    /** <inheritdoc/> */
    public IEnumerable<KeyBindingDefinition> GetKeyBindings()
    {
        foreach ((string id, string _, CursorMove _, string[] keys) in MoveCommands)
        {
            foreach (string key in keys)
            {
                yield return new KeyBindingDefinition { Keys = key, Command = id, When = EditorTextFocus };
            }
        }
    }
}

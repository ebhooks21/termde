/**
* EditorCommands.cs
* Author: Eric Hooks, 2026
* Purpose: The commands that move the cursor in the editor the editor area shows, and their
* default keys (the arrows, Home, End, Page Up, Page Down, Ctrl+Home, and Ctrl+End), which
* apply while an editor has the focus. Each move takes a select argument that extends the
* selections instead, which the standard preset binds Shift with the same keys to. Moving by
* word is the standard preset's: Ctrl+Up and Ctrl+Down, since Ctrl+Left and Ctrl+Right cycle
* the tabs, with the usual chords of other editors as alternatives where the terminal and the
* window manager pass them on. Selecting by word with Shift would need Ctrl+Shift or Alt,
* which terminals and window managers keep, so selection mode (Ctrl+6, as in nano) makes
* every move select instead; Escape cancels the selection.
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
public sealed class EditorCommands(Workbench workbench) : ICommandContributor, IKeyBindingContributor, IPresetKeyBindingContributor
{
    /** <summary>The name of the argument that extends the selections instead of moving the cursors.</summary> */
    public const string SelectParameter = "select";

    /** <summary>The command that starts or stops selection mode.</summary> */
    public const string ToggleSelectionModeId = "editor.toggleSelectionMode";

    /** <summary>The command that stops selection mode and collapses the selections.</summary> */
    public const string CancelSelectionId = "editor.cancelSelection";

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
        ("editor.cursorWordLeft", "Cursor Word Left", CursorMove.WordLeft, []),
        ("editor.cursorWordRight", "Cursor Word Right", CursorMove.WordRight, []),
    ];

    /** <summary>The standard preset's bindings of the moves: keys, command, and whether they extend the selections.</summary> */
    private static readonly (string Keys, string Id, bool Select)[] StandardBindings =
    [
        ("shift+left", "editor.cursorLeft", true),
        ("shift+right", "editor.cursorRight", true),
        ("shift+up", "editor.cursorUp", true),
        ("shift+down", "editor.cursorDown", true),
        ("shift+home", "editor.cursorHome", true),
        ("shift+end", "editor.cursorEnd", true),
        ("shift+pageup", "editor.cursorPageUp", true),
        ("shift+pagedown", "editor.cursorPageDown", true),
        ("ctrl+shift+home", "editor.cursorTop", true),
        ("ctrl+shift+end", "editor.cursorBottom", true),

        // Ctrl+Left and Ctrl+Right cycle the tabs, and Shift on Ctrl+Up and Ctrl+Down is a chord terminals take
        ("ctrl+up", "editor.cursorWordLeft", false),
        ("ctrl+down", "editor.cursorWordRight", false),
        ("alt+left", "editor.cursorWordLeft", false),
        ("alt+right", "editor.cursorWordRight", false),
        ("ctrl+shift+up", "editor.cursorWordLeft", true),
        ("ctrl+shift+down", "editor.cursorWordRight", true),
        ("ctrl+shift+left", "editor.cursorWordLeft", true),
        ("ctrl+shift+right", "editor.cursorWordRight", true),
        ("alt+shift+left", "editor.cursorWordLeft", true),
        ("alt+shift+right", "editor.cursorWordRight", true),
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

        yield return new CommandDefinition
        {
            Id = ToggleSelectionModeId,
            Title = "Toggle Selection Mode",
            Category = Category,
            Enablement = EditorTextFocus,
            Handler = CommandDefinition.Run(_ => workbench.ActiveEditor?.ToggleSelecting()),
        };
        yield return new CommandDefinition
        {
            Id = CancelSelectionId,
            Title = "Cancel Selection",
            Category = Category,
            Enablement = EditorTextFocus,
            Handler = CommandDefinition.Run(_ => workbench.ActiveEditor?.CancelSelection()),
        };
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

    /** <inheritdoc/> */
    public IEnumerable<KeyBindingDefinition> GetKeyBindings(string preset)
    {
        if (preset != KeymapPresets.Standard)
        {
            yield break;
        }

        foreach ((string keys, string id, bool select) in StandardBindings)
        {
            CommandArguments arguments = select ? CommandArguments.Empty.With(SelectParameter, true) : CommandArguments.Empty;
            yield return new KeyBindingDefinition { Keys = keys, Command = id, When = EditorTextFocus, Arguments = arguments };
        }

        // Ctrl+6 arrives as ctrl+^ in most terminals, and as itself with the kitty keyboard protocol
        yield return new KeyBindingDefinition { Keys = "ctrl+^", Command = ToggleSelectionModeId, When = EditorTextFocus };
        yield return new KeyBindingDefinition { Keys = "ctrl+6", Command = ToggleSelectionModeId, When = EditorTextFocus };
        yield return new KeyBindingDefinition { Keys = "escape", Command = CancelSelectionId, When = EditorTextFocus };
    }
}

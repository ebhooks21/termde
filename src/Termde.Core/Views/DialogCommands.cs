/**
* DialogCommands.cs
* Author: Eric Hooks, 2026
* Purpose: The commands that work the open dialog (answering it, closing it, moving its
* selection, completing a pick list's filter from its selected item, as a path, and moving
* the cursor in and deleting from its text field) and their default keys. They are the only
* commands the user can run while a dialog is open.
*/

using Termde.Sdk.Commands;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Views;

namespace Termde.Core.Views;

/**
* <summary>
* The dialog commands and their default key bindings. Each applies only while a dialog is
* open, and is available in dialogs (<see cref="CommandDefinition.AvailableInDialogs"/>).
* </summary>
* <param name="workbench">The workbench whose dialog they work.</param>
*/
public sealed class DialogCommands(IWorkbench workbench) : ICommandContributor, IKeyBindingContributor
{
    /** <summary>Answers the dialog: presses the selected button, enters the text, or chooses the selected item.</summary> */
    public const string AcceptId = "dialog.accept";

    /** <summary>Closes the dialog without an answer.</summary> */
    public const string CancelId = "dialog.cancel";

    /** <summary>Selects the next button or item.</summary> */
    public const string SelectNextId = "dialog.selectNext";

    /** <summary>Selects the previous button or item.</summary> */
    public const string SelectPreviousId = "dialog.selectPrevious";

    /** <summary>Moves a pick list's selection down a page.</summary> */
    public const string SelectNextPageId = "dialog.selectNextPage";

    /** <summary>Moves a pick list's selection up a page.</summary> */
    public const string SelectPreviousPageId = "dialog.selectPreviousPage";

    /** <summary>Moves the text field's cursor left.</summary> */
    public const string CursorLeftId = "dialog.cursorLeft";

    /** <summary>Moves the text field's cursor right.</summary> */
    public const string CursorRightId = "dialog.cursorRight";

    /** <summary>Moves the text field's cursor to the start.</summary> */
    public const string CursorStartId = "dialog.cursorStart";

    /** <summary>Moves the text field's cursor to the end.</summary> */
    public const string CursorEndId = "dialog.cursorEnd";

    /** <summary>Deletes the character before the text field's cursor.</summary> */
    public const string DeleteLeftId = "dialog.deleteLeft";

    /** <summary>Deletes the character after the text field's cursor.</summary> */
    public const string DeleteRightId = "dialog.deleteRight";

    /** <summary>The id of the command that puts the selected item's completion in a pick list's filter.</summary> */
    public const string CompleteId = "dialog.complete";

    /** <summary>Moves a form's cursor down a row, or to the next field.</summary> */
    public const string CursorDownId = "dialog.cursorDown";

    /** <summary>Moves a form's cursor up a row, or to the previous field.</summary> */
    public const string CursorUpId = "dialog.cursorUp";

    /** <summary>Answers with a form's text, from any of its fields.</summary> */
    public const string SubmitId = "dialog.submit";

    /** <summary>The commands' category.</summary> */
    private const string Category = "Dialog";

    /** <summary>The condition of a dialog open.</summary> */
    private const string DialogOpen = Workbench.DialogOpenKey;

    /** <summary>The condition of a dialog with a text field open.</summary> */
    private const string HasInput = Workbench.DialogHasInputKey;

    /** <summary>The condition of a pick list open.</summary> */
    private const string HasList = Workbench.DialogHasListKey;

    /** <summary>The condition of a form open.</summary> */
    private const string HasForm = Workbench.DialogHasFormKey;

    /** <summary>The condition of a button with the keyboard.</summary> */
    private const string HasButtons = Workbench.DialogHasButtonsKey;

    /** <inheritdoc/> */
    public IEnumerable<CommandDefinition> GetCommands()
    {
        yield return Command(AcceptId, "Accept", DialogOpen, () => workbench.AcceptDialog());
        yield return Command(CancelId, "Cancel", DialogOpen, () => workbench.CancelDialog());
        yield return Command(SelectNextId, "Select Next", DialogOpen, () => workbench.MoveDialogSelection(1));
        yield return Command(SelectPreviousId, "Select Previous", DialogOpen, () => workbench.MoveDialogSelection(-1));
        yield return Command(SelectNextPageId, "Select Next Page", HasList, () => workbench.MoveDialogSelection(1, byPage: true));
        yield return Command(SelectPreviousPageId, "Select Previous Page", HasList, () => workbench.MoveDialogSelection(-1, byPage: true));
        yield return Command(CursorLeftId, "Cursor Left", HasInput, () => workbench.EditDialogText(TextFieldEdit.CursorLeft));
        yield return Command(CursorRightId, "Cursor Right", HasInput, () => workbench.EditDialogText(TextFieldEdit.CursorRight));
        yield return Command(CursorStartId, "Cursor to Start", HasInput, () => workbench.EditDialogText(TextFieldEdit.CursorStart));
        yield return Command(CursorEndId, "Cursor to End", HasInput, () => workbench.EditDialogText(TextFieldEdit.CursorEnd));
        yield return Command(DeleteLeftId, "Delete Left", HasInput, () => workbench.EditDialogText(TextFieldEdit.DeleteLeft));
        yield return Command(DeleteRightId, "Delete Right", HasInput, () => workbench.EditDialogText(TextFieldEdit.DeleteRight));
        yield return Command(CompleteId, "Complete", Workbench.DialogCanCompleteKey, () => workbench.CompleteDialogText());
        yield return Command(CursorDownId, "Cursor Down", HasForm, () => workbench.MoveDialogCursor(1));
        yield return Command(CursorUpId, "Cursor Up", HasForm, () => workbench.MoveDialogCursor(-1));
        yield return Command(SubmitId, "Submit", HasForm, workbench.SubmitDialog);
    }

    /** <inheritdoc/> */
    public IEnumerable<KeyBindingDefinition> GetKeyBindings()
    {
        yield return Binding("enter", AcceptId, DialogOpen);
        yield return Binding("escape", CancelId, DialogOpen);
        yield return Binding("down", SelectNextId, DialogOpen);
        yield return Binding("up", SelectPreviousId, DialogOpen);
        yield return Binding("tab", SelectNextId, DialogOpen);
        yield return Binding("shift+tab", SelectPreviousId, DialogOpen);
        yield return Binding("pagedown", SelectNextPageId, HasList);
        yield return Binding("pageup", SelectPreviousPageId, HasList);

        // A confirmation's buttons are in a row, and it has no text for Space to type
        yield return Binding("right", SelectNextId, HasButtons);
        yield return Binding("left", SelectPreviousId, HasButtons);
        yield return Binding("space", AcceptId, HasButtons);

        // In a text field the arrows move the cursor; the characters typed have no bindings, and go in the field
        yield return Binding("left", CursorLeftId, HasInput);
        yield return Binding("right", CursorRightId, HasInput);
        yield return Binding("home", CursorStartId, HasInput);
        yield return Binding("end", CursorEndId, HasInput);
        yield return Binding("backspace", DeleteLeftId, HasInput);
        yield return Binding("delete", DeleteRightId, HasInput);

        // Tab completes a path in a pick list that offers it, before moving the selection, as a shell does
        yield return Binding("tab", CompleteId, HasList);

        // In a form Enter makes a line, or goes to the next field. Most terminals send Ctrl+Enter as Enter
        yield return Binding("down", CursorDownId, HasForm);
        yield return Binding("up", CursorUpId, HasForm);
        yield return Binding("ctrl+s", SubmitId, HasForm);
    }

    /**
    * <summary>
    * Makes a dialog command.
    * </summary>
    * <param name="id">Its id.</param>
    * <param name="title">Its title.</param>
    * <param name="enablement">When it applies.</param>
    * <param name="run">What it does.</param>
    * <returns>The command.</returns>
    */
    private static CommandDefinition Command(string id, string title, string enablement, Func<bool> run)
    {
        return new CommandDefinition
        {
            Id = id,
            Title = title,
            Category = Category,
            Enablement = enablement,
            AvailableInDialogs = true,
            Handler = CommandDefinition.Run(_ => run()),
        };
    }

    /**
    * <summary>
    * Makes a default key binding.
    * </summary>
    * <param name="keys">The keys.</param>
    * <param name="command">The command's id.</param>
    * <param name="when">When it applies.</param>
    * <returns>The binding.</returns>
    */
    private static KeyBindingDefinition Binding(string keys, string command, string when)
    {
        return new KeyBindingDefinition { Keys = keys, Command = command, When = when };
    }
}

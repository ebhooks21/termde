/**
* Dialogs.cs
* Author: Eric Hooks, 2026
* Purpose: The dialogs' contracts: what a feature asks with (a confirmation with buttons, a
* text prompt, a form of several texts, and a pick list filtered as the user types, whose items can follow the text
* and complete it, as paths do, show the keys that run them, be found by their descriptions,
* open with one selected, and be previewed beside the list, which can take more of the width
* than the preview), the service that shows them one
* at a time and returns the answers, and what a snapshot of the open dialog holds, laid out in
* cells.
*/

namespace Termde.Sdk.Views;

/**
* <summary>
* A button of a <see cref="Confirmation"/>.
* </summary>
* <param name="Id">What <see cref="IDialogService.ConfirmAsync"/> returns when it is pressed, such as "reload".</param>
* <param name="Title">What it says, such as "Reload".</param>
*/
public sealed record DialogButton(string Id, string Title);

/**
* <summary>
* A question answered with one of a few buttons, such as Save, Don't Save, or Cancel.
* Escape answers none of them.
* </summary>
*/
public sealed record Confirmation
{
    /** <summary>The title, in the dialog's top border, such as "File Changed on Disk".</summary> */
    public required string Title { get; init; }

    /** <summary>The question, as one or more complete sentences; wrapped to the dialog's width.</summary> */
    public required string Message { get; init; }

    /** <summary>The buttons, in order from left to right; at least one.</summary> */
    public required IReadOnlyList<DialogButton> Buttons { get; init; }

    /** <summary>The index of the button selected when the dialog opens, which Enter presses.</summary> */
    public int DefaultButton { get; init; }
}

/**
* <summary>
* A request for a line of text, such as a file name.
* </summary>
*/
public sealed record TextPrompt
{
    /** <summary>The title, in the dialog's top border, such as "Save As".</summary> */
    public required string Title { get; init; }

    /** <summary>What to enter, above the text, such as "The file's name, from the workspace folder:"; none when null.</summary> */
    public string? Message { get; init; }

    /** <summary>The text the dialog opens with, the cursor at its end.</summary> */
    public string Text { get; init; } = string.Empty;

    /** <summary>Shown in place of the text while it is empty, such as "untitled.txt"; none when null.</summary> */
    public string? Placeholder { get; init; }

    /** <summary>Whether the text is a secret, such as a password: each character is shown as *.</summary> */
    public bool IsSecret { get; init; }

    /**
    * <summary>
    * Checks the text as it changes: returns what is wrong with it, shown below it, or null
    * (or empty) when it is fine. Enter does nothing while something is wrong. Runs on the editor's
    * loop thread. Every text is accepted when null.
    * </summary>
    */
    public Func<string, string?>? Validate { get; init; }
}

/**
* <summary>
* A text a <see cref="Form"/> asks for.
* </summary>
* <param name="Label">What it is, above the text, such as "Title".</param>
*/
public sealed record FormField(string Label)
{
    /** <summary>The text it opens with.</summary> */
    public string Text { get; init; } = string.Empty;

    /** <summary>Shown in place of the text while it is empty; none when null.</summary> */
    public string? Placeholder { get; init; }

    /** <summary>Whether the text can have several lines, separated by line feeds.</summary> */
    public bool IsMultiline { get; init; }
}

/**
* <summary>
* A request for several texts at once, such as a commit's title and message. Ctrl+S answers
* from any field, as the button does.
* </summary>
*/
public sealed record Form
{
    /** <summary>The title, in the dialog's top border, such as "Commit to main".</summary> */
    public required string Title { get; init; }

    /** <summary>What the form is for, above the fields; none when null.</summary> */
    public string? Message { get; init; }

    /** <summary>The fields, from the top; at least one. The first has the keyboard when the form opens.</summary> */
    public required IReadOnlyList<FormField> Fields { get; init; }

    /** <summary>What the button that answers says, such as "Commit".</summary> */
    public required string AcceptTitle { get; init; }

    /**
    * <summary>
    * Checks the texts, in the fields' order, when the user answers: returns what is wrong, and
    * the form says so and stays, or null (or empty) when they are fine. Runs on the editor's
    * loop thread. Every text is accepted when null.
    * </summary>
    */
    public Func<IReadOnlyList<string>, string?>? Validate { get; init; }

    /**
    * <summary>
    * Told of the texts after each change, in the fields' order, so they can be kept when the
    * form is closed without an answer. Runs on the editor's loop thread. Nobody is told when null.
    * </summary>
    */
    public Action<IReadOnlyList<string>>? TextChanged { get; init; }
}

/**
* <summary>
* An item of a <see cref="PickList{T}"/>.
* </summary>
* <typeparam name="T">The type of the value it stands for.</typeparam>
* <param name="Value">The value it stands for, such as a file's path.</param>
* <param name="Title">What it says, which the filter matches, such as "Program.cs".</param>
*/
public sealed record PickListItem<T>(T Value, string Title)
{
    /** <summary>Shown after the title, dimmer, such as the folder a file is in; none when null.</summary> */
    public string? Description { get; init; }

    /**
    * <summary>
    * Keys shown at the right of the item's row, as a menu shows its items', such as the
    * keys that run a command in the command palette; none when null. A row too narrow for
    * them and a few cells of the title leaves them out.
    * </summary>
    */
    public string? Keys { get; init; }

    /**
    * <summary>
    * The text Tab puts in the filter for this item, to go on from it, such as a folder's
    * path with a slash after it; Tab moves the selection instead when null.
    * </summary>
    */
    public string? Completion { get; init; }

    /**
    * <summary>
    * Whether Enter puts <see cref="Completion"/> in the filter rather than choosing the item,
    * for an item that is a step on the way to an answer, such as a folder.
    * </summary>
    */
    public bool CompletesOnAccept { get; init; }
}

/**
* <summary>
* The items of a <see cref="PickList{T}"/> for the text typed, and the part of the text that
* filters them, as <see cref="PickList{T}.ItemsFor"/> gives them.
* </summary>
* <typeparam name="T">The type of the items' values.</typeparam>
* <param name="Items">The items. Return the same list again for text that does not change them, and the dialog keeps them.</param>
* <param name="Filter">The part of the text the items are filtered by, such as a file name after the folder typed.</param>
*/
public sealed record PickListItems<T>(IReadOnlyList<PickListItem<T>> Items, string Filter);

/**
* <summary>
* A list to choose one item from, filtered as the user types: an item stays when every word
* typed matches its title, in order but not necessarily together (fuzzy), and the best
* matches come first. With nothing typed, the items keep their order, so put the likeliest
* first, such as the most recently used.
* </summary>
* <typeparam name="T">The type of the items' values.</typeparam>
*/
public sealed record PickList<T>
{
    /** <summary>The title, in the dialog's top border, such as "Open File".</summary> */
    public required string Title { get; init; }

    /** <summary>The items, in the order shown while nothing is typed.</summary> */
    public required IReadOnlyList<PickListItem<T>> Items { get; init; }

    /** <summary>Shown in place of the filter while it is empty, such as "Type to search files"; none when null.</summary> */
    public string? Placeholder { get; init; }

    /** <summary>The text the filter opens with, the cursor at its end.</summary> */
    public string Text { get; init; } = string.Empty;

    /**
    * <summary>
    * The index, among the items for the text it opens with, of the item selected when the
    * list opens, as when a list opens again where it was left; the list scrolls to show it
    * in its middle. The best match is selected when null, or when the text leaves the item
    * out.
    * </summary>
    */
    public int? SelectedIndex { get; init; }

    /**
    * <summary>
    * Whether the filter also finds items by their descriptions
    * (<see cref="PickListItem{T}.Description"/>), as settings are found by what they do: an
    * item whose title does not match stays when each word typed matches its title or is part
    * of its description, case ignored, after those whose titles match, in their order.
    * </summary>
    */
    public bool SearchesDescriptions { get; init; }

    /**
    * <summary>
    * Gives the items for the text typed, for a list whose items depend on it, such as the
    * files of the folder a path names: asked when the dialog opens and after each change of
    * the text, on the editor's loop thread; its items replace <see cref="Items"/>, and are
    * filtered by the part of the text it says. When null, <see cref="Items"/> are filtered
    * by the whole text.
    * </summary>
    */
    public Func<string, PickListItems<T>>? ItemsFor { get; init; }

    /**
    * <summary>
    * Told of each change of the selected item as the user moves through the list or types,
    * and of the item selected when the dialog opens: the item, or null when nothing
    * matches. For a preview, such as a colorscheme shown while its item is selected. Runs
    * on the editor's loop thread. Nobody is told when null.
    * </summary>
    */
    public Action<PickListItem<T>?>? SelectionChanged { get; init; }

    /**
    * <summary>
    * Names the list for key bindings: while it is open, the context key
    * <see cref="PickListContextKeys.Id"/> holds it, so a binding with
    * <c>when = "pickList == fileFinder"</c> and a command available in dialogs act only in
    * it, as by calling <see cref="IWorkbench.AcceptDialog"/> after noting how the item is to
    * be used. Empty while a list without one is open.
    * </summary>
    */
    public string? Id { get; init; }

    /**
    * <summary>
    * Gives the lines that preview an item, such as the start of a file, shown beside the list
    * while the item is selected. A list with a preview is large: it takes most of the window,
    * the list at the left with as many rows as fit, and the preview at the right where the
    * window is 92 columns or wider and 7 rows or higher, the list alone otherwise. Asked on
    * the editor's loop thread each time the selection changes, with a token canceled when it changes again
    * or the list closes, so slow work belongs off the loop; the previous preview stays until
    * the next one is ready. Lines are cut to the preview's width, and those below it are not
    * shown; control characters show as their notation (<c>^I</c> for a tab), so expand tabs
    * first. A preview that fails shows nothing. No preview when null.
    * </summary>
    */
    public Func<PickListItem<T>, CancellationToken, Task<IReadOnlyList<StyledLine>>>? Preview { get; init; }

    /**
    * <summary>
    * Whether the preview's lines wrap at its width, at spaces, rather than being cut there,
    * for a preview of sentences, such as a setting's description; the lines below the
    * preview's last row are not shown either way.
    * </summary>
    */
    public bool WrapsPreview { get; init; }

    /**
    * <summary>
    * The share of the box's width, in percent, that the list's rows take beside the
    * preview: half by default, more for a list whose rows matter more than its preview, such
    * as settings with their values. Kept between 20 and 80; the preview shows only while it
    * and the list both have room.
    * </summary>
    */
    public int ListWidthPercent { get; init; } = 50;
}

/**
* <summary>
* The context keys of the open pick list.
* </summary>
*/
public static class PickListContextKeys
{
    /** <summary>The open pick list's <see cref="PickList{T}.Id"/>; empty while none is open, or the one open has none.</summary> */
    public const string Id = "pickList";
}

/**
* <summary>
* Shows dialogs and returns their answers. A dialog is modal: while it is open it has the
* keyboard and the mouse, and the user can run only its commands. One dialog shows at a time;
* one asked for while another is open waits for it to close, in the order asked. Safe to
* use from any thread: the dialogs open on the editor's loop thread, and the answers
* arrive there when the caller awaits on it.
* </summary>
*/
public interface IDialogService
{
    /**
    * <summary>
    * Asks a question answered with a button.
    * </summary>
    * <param name="confirmation">The question and its buttons.</param>
    * <param name="cancellationToken">Takes the question back: it closes, or never opens, and the task is canceled.</param>
    * <returns>The id of the button pressed; null when the user closed the dialog with Escape.</returns>
    */
    Task<string?> ConfirmAsync(Confirmation confirmation, CancellationToken cancellationToken = default);

    /**
    * <summary>
    * Asks for a line of text.
    * </summary>
    * <param name="prompt">What to ask.</param>
    * <param name="cancellationToken">Takes the question back: it closes, or never opens, and the task is canceled.</param>
    * <returns>The text entered; null when the user closed the dialog with Escape.</returns>
    */
    Task<string?> PromptAsync(TextPrompt prompt, CancellationToken cancellationToken = default);

    /**
    * <summary>
    * Asks for one item of a list.
    * </summary>
    * <typeparam name="T">The type of the items' values.</typeparam>
    * <param name="list">The list.</param>
    * <param name="cancellationToken">Takes the question back: it closes, or never opens, and the task is canceled.</param>
    * <returns>The item chosen; null when the user closed the dialog with Escape.</returns>
    */
    Task<PickListItem<T>?> PickAsync<T>(PickList<T> list, CancellationToken cancellationToken = default);

    /**
    * <summary>
    * Asks for several texts at once.
    * </summary>
    * <param name="form">What to ask.</param>
    * <param name="cancellationToken">Takes the question back: it closes, or never opens, and the task is canceled.</param>
    * <returns>The texts, in the order of the fields; null when the user closed the dialog.</returns>
    */
    Task<IReadOnlyList<string>?> FillAsync(Form form, CancellationToken cancellationToken = default);
}

/**
* <summary>
* A change to a dialog's text field that a key makes.
* </summary>
*/
public enum TextFieldEdit
{
    /** <summary>Moves the cursor one character left.</summary> */
    CursorLeft,

    /** <summary>Moves the cursor one character right.</summary> */
    CursorRight,

    /** <summary>Moves the cursor to the start of the text.</summary> */
    CursorStart,

    /** <summary>Moves the cursor to the end of the text.</summary> */
    CursorEnd,

    /** <summary>Deletes the character before the cursor (Backspace).</summary> */
    DeleteLeft,

    /** <summary>Deletes the character after the cursor (Delete).</summary> */
    DeleteRight,
}

/**
* <summary>
* The kinds of dialog.
* </summary>
*/
public enum DialogKind
{
    /** <summary>A question with buttons (<see cref="Confirmation"/>).</summary> */
    Confirmation,

    /** <summary>A line of text to enter (<see cref="TextPrompt"/>).</summary> */
    TextPrompt,

    /** <summary>A list filtered as the user types (<see cref="PickList{T}"/>).</summary> */
    PickList,

    /** <summary>Several texts to enter (<see cref="Form"/>).</summary> */
    Form,
}

/**
* <summary>
* A line of text in a dialog, where the core laid it out.
* </summary>
* <param name="Row">Its row in the window.</param>
* <param name="Text">What it says, with its styles, cut to fit the dialog.</param>
*/
public sealed record DialogLineView(int Row, StyledLine Text);

/**
* <summary>
* The text field of a prompt or a pick list, where the core laid it out. The window's text
* cursor shows in it (<see cref="WorkbenchView.Cursor"/>).
* </summary>
* <param name="Column">The column of its first cell.</param>
* <param name="Row">Its row.</param>
* <param name="Width">Its width in cells.</param>
* <param name="Text">The part of the text that fits, around the cursor; or the placeholder.</param>
* <param name="IsPlaceholder">True when the text is empty and <paramref name="Text"/> is the placeholder.</param>
*/
public sealed record DialogFieldView(int Column, int Row, int Width, string Text, bool IsPlaceholder);

/**
* <summary>
* A row of a pick list, where the core laid it out.
* </summary>
* <param name="Row">Its row in the window.</param>
* <param name="Text">The item's title, the characters the filter matched in <see cref="StyleTokens.DialogMatch"/>, and its description in <see cref="StyleTokens.Muted"/>, cut to fit, then its keys at the row's right end in <see cref="StyleTokens.Keys"/>.</param>
* <param name="IsSelected">True for the selected item.</param>
*/
public sealed record DialogItemView(int Row, StyledLine Text, bool IsSelected);

/**
* <summary>
* A button of a confirmation, where the core laid it out.
* </summary>
* <param name="Id">The button's id.</param>
* <param name="Text">What it shows, such as "[ Reload ]".</param>
* <param name="Column">The column of its first cell.</param>
* <param name="Row">Its row.</param>
* <param name="Width">Its width in cells.</param>
* <param name="IsSelected">True for the button Enter presses.</param>
*/
public sealed record DialogButtonView(string Id, string Text, int Column, int Row, int Width, bool IsSelected)
{
    /** <summary>The column after its last cell.</summary> */
    public int Right => Column + Width;
}

/**
* <summary>
* The open dialog, laid out in cells: a box with its title in the top border, its lines, a
* text field, a pick list's rows, and a confirmation's buttons, each where it goes. The
* frontend draws it over everything else.
* </summary>
* <param name="Kind">What kind of dialog it is.</param>
* <param name="Bounds">The box, border included.</param>
* <param name="Title">The title, cut to fit the top border.</param>
* <param name="Lines">The lines of text, from <see cref="ContentColumn"/>: the message, the mark before a text field in <see cref="StyleTokens.DialogBorder"/>, and what is wrong with a prompt's text in <see cref="StyleTokens.Error"/>.</param>
* <param name="Field">The text field of a prompt or a pick list; null for a confirmation, and for a form, whose fields are among the lines.</param>
* <param name="Items">The pick list's rows that fit, around the selection; one muted row when nothing matches.</param>
* <param name="Buttons">The buttons of a confirmation or a form.</param>
* <param name="Separators">The rows with a line across the box, as between a pick list's filter and its items.</param>
* <param name="Preview">A pick list's preview of its selected item, beside its rows; null for none.</param>
*/
public sealed record DialogView(
    DialogKind Kind,
    CellRectangle Bounds,
    string Title,
    IReadOnlyList<DialogLineView> Lines,
    DialogFieldView? Field,
    IReadOnlyList<DialogItemView> Items,
    IReadOnlyList<DialogButtonView> Buttons,
    IReadOnlyList<int> Separators,
    DialogPreviewView? Preview = null)
{
    /** <summary>The first column inside the border, with a space before it.</summary> */
    public int ContentColumn => Bounds.X + 2;

    /** <summary>The cells inside the border, less a space either side.</summary> */
    public int ContentWidth => Math.Max(0, Bounds.Width - 4);

    /**
    * <summary>
    * The column after a pick list's rows: the line before its preview, or the right border.
    * A selected row is drawn from the left border up to it.
    * </summary>
    */
    public int ListRight => Preview?.Divider ?? (Bounds.Right - 1);
}

/**
* <summary>
* A pick list's preview, where the core laid it out: a line down the box between the rows
* and the preview, from the line under the filter to the bottom border, and the preview's
* lines beside it.
* </summary>
* <param name="Divider">The column of the line down the box.</param>
* <param name="Bounds">The cells of the preview's text, a space in from the line and the border.</param>
* <param name="Lines">What it shows from its top row, each cut to its width, and no more than it has rows for.</param>
*/
public sealed record DialogPreviewView(int Divider, CellRectangle Bounds, IReadOnlyList<StyledLine> Lines);

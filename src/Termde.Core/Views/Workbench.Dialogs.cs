/**
* Workbench.Dialogs.cs
* Author: Eric Hooks, 2026
* Purpose: The workbench's dialogs: the dialogs asked for, shown one at a time in the order
* asked, the open one's selection and text field, typing and pasting into it (or into the
* find bar, or the editor, while no dialog is open), a pick list's items following its text
* and completing it (as Open File's paths do), found by their descriptions, opened on one,
* and filled again in place, its rows with their keys at the right, the preview of its
* selected item, cut or wrapped, the mouse on it, answering it, and laying it out in cells in
* the middle of the window, or over most of it for a list with a preview, the rows taking
* their share of its width.
*/

using System.Text;
using Termde.Core.Commands;
using Termde.Core.Text;
using Termde.Sdk.Input;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Keys;
using Termde.Sdk.Views;

namespace Termde.Core.Views;

/**
* <summary>
* The dialogs part of the <see cref="Workbench"/>, and its <see cref="IDialogService"/>.
* </summary>
*/
public sealed partial class Workbench : IDialogService
{
    /** <summary>Context key: true while a dialog is open, when the context keys of the focus are all false.</summary> */
    public const string DialogOpenKey = CommandDispatcher.DialogOpenKey;

    /** <summary>Context key: true while the open dialog has a text field: a prompt or a pick list.</summary> */
    public const string DialogHasInputKey = "dialogHasInput";

    /** <summary>Context key: true while the open dialog is a pick list.</summary> */
    public const string DialogHasListKey = "dialogHasList";

    /** <summary>Context key: true while the open pick list's selected item has a completion for Tab to put in its filter.</summary> */
    public const string DialogCanCompleteKey = "dialogCanComplete";

    /** <summary>Context key: true while the open dialog has buttons: a confirmation.</summary> */
    public const string DialogHasButtonsKey = "dialogHasButtons";

    /** <summary>The context key that is true while the open dialog's text field has text in it.</summary> */
    public const string DialogHasTextKey = "dialogHasText";

    /** <summary>The widest a dialog gets, border included, in cells.</summary> */
    public const int MaxDialogWidth = 60;

    /** <summary>The most items a pick list shows at once.</summary> */
    public const int MaxPickListRows = 10;

    /** <summary>What a pick list says when nothing matches what was typed.</summary> */
    public const string NoMatchesText = "No matching items";

    /** <summary>What a pick list with no items says.</summary> */
    public const string NoItemsText = "No items";

    /** <summary>Shown before a text field.</summary> */
    public const string FieldMark = "> ";

    /** <summary>The fewest cells a large pick list's rows keep beside a preview; a narrower list shows no preview.</summary> */
    public const int MinListWidthBesidePreview = 36;

    /** <summary>The fewest cells a large pick list's preview takes, its line down included; with less room it is left out.</summary> */
    public const int MinPreviewWidth = 24;

    /** <summary>The cells between two buttons.</summary> */
    private const int ButtonGap = 2;

    /** <summary>The cells between an item's title and its description.</summary> */
    private const int DescriptionGap = 2;

    /** <summary>The fewest cells a pick list row keeps for its title before it gives room to keys at its right.</summary> */
    private const int TitleRoomBeforeKeys = 12;

    /** <summary>Ends text cut short.</summary> */
    private const string Ellipsis = "…";

    /** <summary>The dialogs asked for while another was open, in the order asked.</summary> */
    private readonly List<OpenDialog> _waitingDialogs = [];

    /** <summary>The open dialog; null when none is.</summary> */
    private OpenDialog? _dialog;

    /** <summary>Whether a dialog is open.</summary> */
    public bool IsDialogOpen => _dialog is not null;

    /** <inheritdoc/> */
    public Task<string?> ConfirmAsync(Confirmation confirmation, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(confirmation);
        if (confirmation.Buttons is not { Count: > 0 })
        {
            throw new ArgumentException("A confirmation needs at least one button.", nameof(confirmation));
        }

        if (confirmation.DefaultButton < 0 || confirmation.DefaultButton >= confirmation.Buttons.Count)
        {
            throw new ArgumentException($"The default button {confirmation.DefaultButton} is not one of the {confirmation.Buttons.Count} buttons.", nameof(confirmation));
        }

        return AskAsync<string?>(new ConfirmationDialog(confirmation), cancellationToken);
    }

    /** <inheritdoc/> */
    public Task<string?> PromptAsync(TextPrompt prompt, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        return AskAsync<string?>(new PromptDialog(prompt), cancellationToken);
    }

    /** <inheritdoc/> */
    public Task<PickListItem<T>?> PickAsync<T>(PickList<T> list, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(list.Items);
        Action<object?>? changed = list.SelectionChanged is { } report ? item => report(item as PickListItem<T>) : null;
        Func<string, PickSource>? source = list.ItemsFor is { } itemsFor
            ? text =>
            {
                PickListItems<T> found = itemsFor(text) ?? throw new InvalidOperationException("ItemsFor gave no items.");
                return new PickSource(found.Items, () => Entries(found.Items), found.Filter ?? string.Empty);
            }
            : null;
        Func<object, CancellationToken, Task<IReadOnlyList<StyledLine>>>? preview = list.Preview is { } lines
            ? (item, token) => lines((PickListItem<T>)item, token)
            : null;
        PickDialog dialog = new(list.Title, list.Placeholder, list.Text, Entries(list.Items), changed, source)
        {
            Items = list.Items,
            Id = list.Id ?? string.Empty,
            Preview = preview,
            InitialIndex = list.SelectedIndex,
            SearchesDescriptions = list.SearchesDescriptions,
            WrapsPreview = list.WrapsPreview,
            ListWidthPercent = Math.Clamp(list.ListWidthPercent, 20, 80),
        };
        return AskAsync<PickListItem<T>?>(dialog, cancellationToken);
    }

    /** <inheritdoc/> */
    public bool AcceptDialog()
    {
        switch (_dialog)
        {
            case PickDialog pick when pick.Selected >= 0 && pick.SelectedEntry is { CompletesOnAccept: true, Completion: not null }:
                return CompleteDialogText();
            case FormDialog form:
                return AcceptForm(form);
            case ConfirmationDialog confirmation:
                Answer(confirmation.Confirmation.Buttons[confirmation.Selected].Id);
                return true;
            case PromptDialog prompt when prompt.Error is null:
                Answer(prompt.Field.Text);
                return true;
            case PickDialog pick when pick.Selected >= 0:
                Answer(pick.SelectedItem);
                return true;
            default:
                return false;
        }
    }

    /** <inheritdoc/> */
    public bool CancelDialog()
    {
        if (_dialog is null)
        {
            return false;
        }

        Answer(null);
        return true;
    }

    /** <inheritdoc/> */
    public bool MoveDialogSelection(int delta, bool byPage = false)
    {
        return byPage
            ? StepDialogSelection(delta * Math.Max(1, (_dialog as PickDialog)?.Shown ?? 1), wrap: false)
            : StepDialogSelection(delta, wrap: true);
    }

    /** <inheritdoc/> */
    public bool EditDialogText(TextFieldEdit edit)
    {
        if (FieldOf(_dialog) is not { } field)
        {
            return false;
        }

        bool changed = edit switch
        {
            TextFieldEdit.CursorLeft => field.Move(right: false),
            TextFieldEdit.CursorRight => field.Move(right: true),
            TextFieldEdit.CursorStart => field.MoveToEdge(end: false),
            TextFieldEdit.CursorEnd => field.MoveToEdge(end: true),
            TextFieldEdit.DeleteLeft => field.Delete(after: false),
            TextFieldEdit.DeleteRight => field.Delete(after: true),
            _ => false,
        };
        if (changed)
        {
            AfterEdit(edit is TextFieldEdit.DeleteLeft or TextFieldEdit.DeleteRight);
        }

        return changed;
    }

    /** <inheritdoc/> */
    public bool RefreshPickList(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        if (_dialog is not PickDialog pick || pick.Id != id)
        {
            return false;
        }

        // The item at the same index stays selected, the list scrolled as it was
        int? selected = pick.Selected >= 0 ? pick.Matches[pick.Selected].Index : null;
        int top = pick.Top;
        Filter(pick);
        Select(pick, selected);
        pick.Top = top;
        pick.HasRequestedPreview = false;
        RequestPreview(pick);
        Publish();
        ReportSelection(pick);
        return true;
    }

    /** <inheritdoc/> */
    public bool CompleteDialogText()
    {
        if (_dialog is not PickDialog { Selected: >= 0, SelectedEntry.Completion: { } completion } pick || completion == pick.Field.Text)
        {
            return false;
        }

        pick.Field.SetText(completion);
        AfterEdit(textChanged: true);
        return true;
    }

    /**
    * <summary>
    * Makes a pick list's items into the entries the dialog keeps.
    * </summary>
    * <typeparam name="T">The type of the items' values.</typeparam>
    * <param name="items">The items.</param>
    * <returns>The entries.</returns>
    */
    private static PickEntry[] Entries<T>(IReadOnlyList<PickListItem<T>> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        return [.. items.Select(item => new PickEntry(Printable(item.Title), item.Description is null ? null : Printable(item.Description), item.Keys is null ? null : Printable(item.Keys), item, item.Completion, item.CompletesOnAccept))];
    }

    /**
    * <summary>
    * Queues a dialog to open on the loop, and waits for its answer; canceling the token
    * takes it back.
    * </summary>
    * <typeparam name="TResult">The type of the answer.</typeparam>
    * <param name="dialog">The dialog.</param>
    * <param name="cancellationToken">Takes the dialog back.</param>
    * <returns>The answer.</returns>
    */
    private async Task<TResult> AskAsync<TResult>(OpenDialog dialog, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _loop.Post(() => Enqueue(dialog));

        // Posted after the dialog, so it is taken back after it was queued
        using CancellationTokenRegistration registration = cancellationToken.Register(() => _loop.Post(() => Withdraw(dialog, cancellationToken)));
        object? answer = await dialog.Answer.Task;
        return answer is TResult result ? result : default!;
    }

    /**
    * <summary>
    * Opens a dialog asked for, or queues it while another is open.
    * </summary>
    * <param name="dialog">The dialog.</param>
    */
    private void Enqueue(OpenDialog dialog)
    {
        if (dialog.Answer.Task.IsCompleted)
        {
            return;
        }

        if (_dialog is null)
        {
            Open(dialog);
        }
        else
        {
            _waitingDialogs.Add(dialog);
        }
    }

    /**
    * <summary>
    * Takes a dialog back: it leaves the queue, or closes, and its task is canceled.
    * </summary>
    * <param name="dialog">The dialog.</param>
    * <param name="cancellationToken">The token that took it back.</param>
    */
    private void Withdraw(OpenDialog dialog, CancellationToken cancellationToken)
    {
        if (_waitingDialogs.Remove(dialog))
        {
            dialog.Answer.TrySetCanceled(cancellationToken);
        }
        else if (ReferenceEquals(_dialog, dialog))
        {
            CloseDialog();
            dialog.Answer.TrySetCanceled(cancellationToken);
        }
    }

    /**
    * <summary>
    * Opens a dialog: it takes the keyboard and the mouse from an open menu and from a drag
    * under way, checks a prompt's text, filters a pick list, and tells a pick list's caller
    * of the item selected.
    * </summary>
    * <param name="dialog">The dialog.</param>
    */
    private void Open(OpenDialog dialog)
    {
        if (IsMenuOpen)
        {
            ForgetMenu();
            Relayout();
        }

        _resizing = null;
        _selecting = null;
        _dialog = dialog;
        switch (dialog)
        {
            case PromptDialog prompt:
                Validate(prompt);
                break;
            case PickDialog pick:
                Filter(pick);
                if (pick.InitialIndex is { } index && Select(pick, index))
                {
                    pick.CentersSelection = true;
                }

                break;
        }

        RequestPreview(dialog);
        Publish();
        ReportSelection(dialog);
    }

    /**
    * <summary>
    * Selects a pick list's item by its index among its items, when the filter keeps it.
    * </summary>
    * <param name="pick">The pick list.</param>
    * <param name="index">The item's index in its entries; null for none.</param>
    * <returns>False when the filter leaves it out: the selection stays.</returns>
    */
    private static bool Select(PickDialog pick, int? index)
    {
        for (int match = 0; index is not null && match < pick.Matches.Count; match++)
        {
            if (pick.Matches[match].Index == index)
            {
                pick.Selected = match;
                return true;
            }
        }

        return false;
    }

    /**
    * <summary>
    * Closes the open dialog with an answer for the one who asked.
    * </summary>
    * <param name="answer">The answer; null for none.</param>
    */
    private void Answer(object? answer)
    {
        OpenDialog dialog = _dialog!;
        CloseDialog();
        dialog.Answer.TrySetResult(answer);
    }

    /**
    * <summary>
    * Closes the open dialog, and opens the next one waiting.
    * </summary>
    */
    private void CloseDialog()
    {
        StopPreview(_dialog);
        _dialog = null;
        if (_waitingDialogs.Count > 0)
        {
            OpenDialog next = _waitingDialogs[0];
            _waitingDialogs.RemoveAt(0);
            Open(next);
        }
        else
        {
            Publish();
        }
    }

    /**
    * <summary>
    * Cancels the open dialog and those waiting, so nobody waits for an answer forever.
    * </summary>
    */
    private void CancelDialogs()
    {
        foreach (OpenDialog dialog in _waitingDialogs.Prepend(_dialog).OfType<OpenDialog>())
        {
            StopPreview(dialog);
            dialog.Answer.TrySetCanceled();
        }

        _waitingDialogs.Clear();
        _dialog = null;
    }

    /**
    * <summary>
    * Moves the open dialog's selection.
    * </summary>
    * <param name="delta">How many buttons right or items down; negative for left or up.</param>
    * <param name="wrap">True to wrap around past either end, false to stop at the end.</param>
    * <returns>False when no dialog is open, or it has nothing to select.</returns>
    */
    private bool StepDialogSelection(int delta, bool wrap)
    {
        int count = _dialog switch
        {
            ConfirmationDialog confirmation => confirmation.Confirmation.Buttons.Count,
            PickDialog pick => pick.Matches.Count,
            FormDialog form => form.Fields.Count + 2,
            _ => 0,
        };
        if (count == 0)
        {
            return false;
        }

        if (_dialog is FormDialog open)
        {
            return FocusInForm(open, (((open.Focus + delta) % count) + count) % count);
        }

        int selected = _dialog is ConfirmationDialog buttons ? buttons.Selected : ((PickDialog)_dialog!).Selected;
        int next = wrap ? ((((selected + delta) % count) + count) % count) : Math.Clamp(selected + delta, 0, count - 1);
        if (next != selected)
        {
            if (_dialog is ConfirmationDialog confirmation)
            {
                confirmation.Selected = next;
            }
            else
            {
                ((PickDialog)_dialog!).Selected = next;
            }

            RequestPreview(_dialog!);
            Publish();
            ReportSelection(_dialog!);
        }

        return true;
    }

    /**
    * <summary>
    * Puts typed or pasted text in the open dialog's text field.
    * </summary>
    * <param name="text">The text.</param>
    */
    private void TypeInDialog(string text)
    {
        if (FieldOf(_dialog)?.Insert(text) is true)
        {
            AfterEdit(textChanged: true);
        }
    }

    /**
    * <summary>
    * Types the text of a key without a binding, at once, into the open dialog's text field,
    * the find bar's field the keyboard is in, or else the editor that has the focus, unless
    * its way of editing takes the key (<see cref="EditorInput"/>), so it stays in order with the keys that run commands (<see cref="KeysNotBound"/> is published
    * on the loop as the key is pressed).
    * </summary>
    * <param name="notBound">The keys.</param>
    */
    private void TypeKeys(KeysNotBound notBound)
    {
        if (notBound.Keys.Count != 1)
        {
            return;
        }

        KeyChord chord = notBound.Keys.Chords[0];
        if (EditorAreaTakesKeys && _editorInput?.Press(ActiveEditor, chord) is true)
        {
            return;
        }

        if (chord.Text is not { } text)
        {
            return;
        }

        if (_dialog is not null)
        {
            TypeInDialog(text);
            return;
        }

        if (IsFindFocused)
        {
            TypeInFind(text);
            return;
        }

        TypeInEditor(text);
    }

    /**
    * <summary>
    * Puts text in the open dialog's text field, as a paste: without the line break it ends
    * with, and with the others made spaces.
    * </summary>
    * <param name="text">The text.</param>
    * <returns>True when a dialog with a text field is open.</returns>
    */
    public bool PasteIntoDialog(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (FieldOf(_dialog) is null)
        {
            return false;
        }

        TypeInDialog(text.TrimEnd('\r', '\n'));
        return true;
    }

    /**
    * <summary>
    * Puts pasted text in the open dialog's text field (<see cref="PasteIntoDialog"/>), the
    * find bar's field the keyboard is in (<see cref="PasteIntoFind"/>), or else in the editor
    * that has the focus, exactly as pasted.
    * </summary>
    * <param name="pasted">The paste.</param>
    */
    private void Paste(TextPasted pasted)
    {
        if (_dialog is not null)
        {
            PasteIntoDialog(pasted.Text);
            return;
        }

        if (PasteIntoFind(pasted.Text))
        {
            return;
        }

        PasteInEditor(pasted.Text);
    }

    /**
    * <summary>
    * Follows an edit of the open dialog's text field: checks a prompt's text again, or
    * filters a pick list again, then publishes.
    * </summary>
    * <param name="textChanged">True when the text changed, not just the cursor.</param>
    */
    private void AfterEdit(bool textChanged)
    {
        if (textChanged)
        {
            switch (_dialog)
            {
                case PromptDialog prompt:
                    Validate(prompt);
                    break;
                case PickDialog pick:
                    Filter(pick);
                    break;
                case FormDialog form:
                    form.Error = null;
                    form.Form.TextChanged?.Invoke(form.Values);
                    break;
            }

            if (_dialog is { } changed)
            {
                RequestPreview(changed);
            }
        }

        Publish();
        if (textChanged && _dialog is { } dialog)
        {
            ReportSelection(dialog);
        }
    }

    /**
    * <summary>
    * Checks a prompt's text with its caller's check.
    * </summary>
    * <param name="prompt">The prompt.</param>
    */
    private static void Validate(PromptDialog prompt)
    {
        string? error = prompt.Prompt.Validate?.Invoke(prompt.Field.Text);
        prompt.Error = string.IsNullOrEmpty(error) ? null : error;
    }

    /**
    * <summary>
    * Filters a pick list's items by its text, with the selection on the best match; a list
    * whose items follow the text gets them first, and is filtered by the part it says.
    * </summary>
    * <param name="pick">The pick list.</param>
    */
    private static void Filter(PickDialog pick)
    {
        string filter = pick.Field.Text;
        if (pick.Source is { } source)
        {
            PickSource found = source(pick.Field.Text);
            if (!ReferenceEquals(found.Items, pick.Items))
            {
                pick.Items = found.Items;
                pick.Entries = found.Entries();
            }

            filter = found.Filter;
        }

        pick.Filter = filter;
        pick.Matches = FuzzyMatcher.Filter(filter, pick.Titles);
        if (pick.SearchesDescriptions)
        {
            pick.Matches = WithDescriptions(pick, filter, pick.Matches);
        }

        pick.Selected = pick.Matches.Count > 0 ? 0 : -1;
        pick.Top = 0;
    }

    /**
    * <summary>
    * Adds the items found by their descriptions to those whose titles match: each word of
    * the filter matches the title or is part of the description, case ignored. They come
    * after the others, in their order.
    * </summary>
    * <param name="pick">The pick list.</param>
    * <param name="filter">The filter.</param>
    * <param name="matches">The items whose titles match.</param>
    * <returns>Those items, then the others found.</returns>
    */
    private static IReadOnlyList<(int Index, int Score)> WithDescriptions(PickDialog pick, string filter, IReadOnlyList<(int Index, int Score)> matches)
    {
        string[] words = filter.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return matches;
        }

        HashSet<int> found = [.. matches.Select(match => match.Index)];
        List<(int Index, int Score)> all = [.. matches];
        for (int index = 0; index < pick.Entries.Length; index++)
        {
            if (!found.Contains(index)
                && pick.Entries[index].Description is { } description
                && words.All(word => description.Contains(word, StringComparison.OrdinalIgnoreCase) || FuzzyMatcher.Match(word, pick.Titles[index]) is not null))
            {
                all.Add((index, 0));
            }
        }

        return all;
    }

    /**
    * <summary>
    * Asks a pick list's caller for the preview of its selected item when it changed: the
    * request before is canceled, and the lines replace the preview shown once they arrive,
    * if the item is still selected. With nothing selected, the preview is empty.
    * </summary>
    * <param name="dialog">The open dialog.</param>
    */
    private void RequestPreview(OpenDialog dialog)
    {
        if (dialog is not PickDialog { Preview: { } preview } pick)
        {
            return;
        }

        object? item = pick.Selected >= 0 ? pick.SelectedItem : null;
        if (pick.HasRequestedPreview && ReferenceEquals(item, pick.PreviewItem))
        {
            return;
        }

        StopPreview(pick);
        pick.HasRequestedPreview = true;
        pick.PreviewItem = item;
        if (item is null)
        {
            pick.PreviewLines = [];
            return;
        }

        CancellationTokenSource cancellation = new();
        pick.PreviewCancellation = cancellation;
        _ = ShowPreviewAsync(pick, item, preview, cancellation.Token);
    }

    /**
    * <summary>
    * Waits for an item's preview, and shows it on the loop while the item is still the one
    * selected; a preview that fails shows nothing.
    * </summary>
    * <param name="pick">The pick list.</param>
    * <param name="item">The item.</param>
    * <param name="preview">The caller's preview.</param>
    * <param name="cancellationToken">Canceled when the selection changes or the list closes.</param>
    * <returns>A task that completes when the preview is shown, or not wanted.</returns>
    */
    private async Task ShowPreviewAsync(PickDialog pick, object item, Func<object, CancellationToken, Task<IReadOnlyList<StyledLine>>> preview, CancellationToken cancellationToken)
    {
        IReadOnlyList<StyledLine> lines;
        try
        {
            lines = await preview(item, cancellationToken).ConfigureAwait(false) ?? [];
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            lines = [];
        }

        _loop.Post(() =>
        {
            if (!cancellationToken.IsCancellationRequested && ReferenceEquals(_dialog, pick) && ReferenceEquals(pick.PreviewItem, item))
            {
                pick.PreviewLines = lines;
                Publish();
            }
        });
    }

    /**
    * <summary>
    * Cancels a pick list's preview under way, as when its selection changes or it closes.
    * </summary>
    * <param name="dialog">The dialog; anything but a pick list has none.</param>
    */
    private static void StopPreview(OpenDialog? dialog)
    {
        if (dialog is PickDialog { PreviewCancellation: { } cancellation } pick)
        {
            cancellation.Cancel();
            cancellation.Dispose();
            pick.PreviewCancellation = null;
        }
    }

    /**
    * <summary>
    * Tells a pick list's caller of its selected item when it changed.
    * </summary>
    * <param name="dialog">The open dialog.</param>
    */
    private static void ReportSelection(OpenDialog dialog)
    {
        if (dialog is not PickDialog { SelectionChanged: { } report } pick)
        {
            return;
        }

        object? item = pick.Selected >= 0 ? pick.SelectedItem : null;
        if (!pick.HasReported || !ReferenceEquals(item, pick.Reported))
        {
            pick.HasReported = true;
            pick.Reported = item;
            report(item);
        }
    }

    /**
    * <summary>
    * The text field of a dialog.
    * </summary>
    * <param name="dialog">The dialog, or null.</param>
    * <returns>Its field; null for a confirmation, or no dialog.</returns>
    */
    private static IDialogInput? FieldOf(OpenDialog? dialog)
    {
        return dialog switch
        {
            PromptDialog prompt => prompt.Field,
            PickDialog pick => pick.Field,
            FormDialog form => form.Focused?.Input,
            _ => null,
        };
    }

    /**
    * <summary>
    * Handles the mouse while a dialog is open, which has it all: a click on a button presses
    * it, a click on a pick list's item chooses it, a click in the text field moves the
    * cursor there, and the wheel over a pick list moves its selection; anything else does
    * nothing.
    * </summary>
    * <param name="mouse">What the mouse did.</param>
    */
    private void HandleDialogMouse(MouseEvent mouse)
    {
        if (mouse.Action == MouseAction.Release)
        {
            _resizing = null;
            _selecting = null;
            return;
        }

        if (mouse.Action != MouseAction.Press || _current.Dialog is not { } view || !view.Bounds.Contains(mouse.Column, mouse.Row))
        {
            return;
        }

        if (mouse.Button is MouseButton.WheelUp or MouseButton.WheelDown)
        {
            if (_dialog is PickDialog)
            {
                StepDialogSelection(mouse.Button == MouseButton.WheelUp ? -1 : 1, wrap: false);
            }

            return;
        }

        if (mouse.Button != MouseButton.Left)
        {
            return;
        }

        if (_dialog is FormDialog form)
        {
            PressForm(form, view, mouse);
            return;
        }

        if (view.Buttons.FirstOrDefault(button => button.Row == mouse.Row && mouse.Column >= button.Column && mouse.Column < button.Right) is { } pressed
            && _dialog is ConfirmationDialog confirmation)
        {
            confirmation.Selected = view.Buttons.ToList().IndexOf(pressed);
            AcceptDialog();
            return;
        }

        bool inside = mouse.Column > view.Bounds.X && mouse.Column < view.ListRight;
        int item = view.Items.ToList().FindIndex(row => row.Row == mouse.Row);
        if (inside && item >= 0 && _dialog is PickDialog { Matches.Count: > 0 } pick)
        {
            pick.Selected = pick.Top + item;
            AcceptDialog();
            return;
        }

        if (view.Field is { } field && mouse.Row == field.Row && mouse.Column >= field.Column && mouse.Column < field.Column + field.Width
            && ((TextField)FieldOf(_dialog)!).MoveToCell(mouse.Column - field.Column))
        {
            Publish();
        }
    }

    /**
    * <summary>
    * Lays the open dialog out in the middle of the window, and puts the cursor in its text
    * field.
    * </summary>
    * <returns>The dialog and the cursor; nulls when no dialog is open or the window has no size yet.</returns>
    */
    private (DialogView? View, CursorView? Cursor) BuildDialog()
    {
        if (_dialog is null || _windowColumns <= 0 || _windowRows <= 0)
        {
            return (null, null);
        }

        return _dialog switch
        {
            ConfirmationDialog confirmation => (BuildConfirmation(confirmation), null),
            PromptDialog prompt => BuildPrompt(prompt),
            PickDialog pick => BuildPickList(pick),
            FormDialog form => BuildForm(form),
            _ => (null, null),
        };
    }

    /**
    * <summary>
    * Lays a confirmation out: as wide as its message, buttons, and title need, up to
    * <see cref="MaxDialogWidth"/>, the message wrapped, a blank row, and the buttons
    * centered on the last row; centered in the window. A short window shows the message's
    * first lines.
    * </summary>
    * <param name="dialog">The confirmation.</param>
    * <returns>The dialog.</returns>
    */
    private DialogView BuildConfirmation(ConfirmationDialog dialog)
    {
        Confirmation confirmation = dialog.Confirmation;
        string[] texts = [.. confirmation.Buttons.Select(button => $"[ {Printable(button.Title)} ]")];
        int[] widths = [.. texts.Select(Measure)];
        int buttonsWidth = widths.Sum() + (ButtonGap * (texts.Length - 1));
        int longest = confirmation.Message.Split('\n').Max(line => Measure(Printable(line.TrimEnd('\r'))));
        int content = Math.Min(MaxContentWidth(), Math.Max(buttonsWidth, Math.Max(Measure(Printable(confirmation.Title)) + 2, longest)));
        List<string> lines = Wrap(confirmation.Message, content);
        int shown = Math.Clamp(_windowRows - 4, 0, lines.Count);
        CellRectangle bounds = Center(content + 4, shown + 4);

        DialogLineView[] message = [.. lines.Take(shown).Select((line, index) => new DialogLineView(bounds.Y + 1 + index, StyledLine.Plain(line)))];
        int row = bounds.Bottom - 2;
        int column = bounds.X + 2 + Math.Max(0, (content - buttonsWidth) / 2);
        List<DialogButtonView> buttons = [];
        for (int index = 0; index < texts.Length; index++)
        {
            buttons.Add(new DialogButtonView(confirmation.Buttons[index].Id, texts[index], column, row, widths[index], index == dialog.Selected));
            column += widths[index] + ButtonGap;
        }

        return new DialogView(DialogKind.Confirmation, bounds, DialogTitle(confirmation.Title, bounds.Width), message, null, [], buttons, []);
    }

    /**
    * <summary>
    * Lays a prompt out: <see cref="MaxDialogWidth"/> wide, its message wrapped, its text
    * field, and, when its text is checked, a row for what is wrong with it; centered in the
    * window.
    * </summary>
    * <param name="dialog">The prompt.</param>
    * <returns>The dialog and the cursor.</returns>
    */
    private (DialogView View, CursorView Cursor) BuildPrompt(PromptDialog dialog)
    {
        TextPrompt prompt = dialog.Prompt;
        int content = MaxContentWidth();
        List<string> lines = prompt.Message is { } text ? Wrap(text, content) : [];
        int fixedRows = prompt.Validate is null ? 3 : 4;
        int shown = Math.Clamp(_windowRows - fixedRows, 0, lines.Count);
        CellRectangle bounds = Center(content + 4, shown + fixedRows);

        List<DialogLineView> texts = [.. lines.Take(shown).Select((line, index) => new DialogLineView(bounds.Y + 1 + index, StyledLine.Plain(line)))];
        int row = bounds.Y + 1 + shown;
        texts.Add(new DialogLineView(row, StyledLine.Plain(FieldMark, StyleTokens.DialogBorder)));
        (DialogFieldView field, CursorView cursor) = BuildField(dialog.Field, prompt.Placeholder, bounds.X + 2 + Measure(FieldMark), row, content - Measure(FieldMark));
        if (dialog.Error is { } error)
        {
            texts.Add(new DialogLineView(row + 1, StyledLine.Plain(Cut(Printable(error), content), StyleTokens.Error)));
        }

        return (new DialogView(DialogKind.TextPrompt, bounds, DialogTitle(prompt.Title, bounds.Width), texts, field, [], [], []), cursor);
    }

    /**
    * <summary>
    * Lays a pick list out: <see cref="MaxDialogWidth"/> wide, its filter, a line, and the
    * matching items around the selection, up to <see cref="MaxPickListRows"/> or as many as
    * the window has room for. Its top stays where the tallest list would put it centered,
    * so it does not move as the items are filtered.
    * </summary>
    * <param name="dialog">The pick list.</param>
    * <returns>The dialog and the cursor.</returns>
    */
    private (DialogView View, CursorView Cursor) BuildPickList(PickDialog dialog)
    {
        if (dialog.Preview is not null)
        {
            return BuildLargePickList(dialog);
        }

        int content = MaxContentWidth();
        int most = Math.Max(1, Math.Min(MaxPickListRows, _windowRows - 4));
        int count = dialog.Matches.Count;
        int shown = Math.Max(1, Math.Min(count, most));
        dialog.Shown = Math.Min(count, most);

        // The selection stays in view, the list scrolling as little as it must, or to its middle when the list opens on it
        CenterSelection(dialog, shown);
        if (dialog.Selected >= 0)
        {
            dialog.Top = Math.Clamp(dialog.Top, dialog.Selected - shown + 1, dialog.Selected);
        }

        dialog.Top = Math.Clamp(dialog.Top, 0, Math.Max(0, count - shown));
        CellRectangle tallest = Center(content + 4, most + 4);
        CellRectangle bounds = tallest with { Height = Math.Min(shown + 4, _windowRows - tallest.Y) };

        int row = bounds.Y + 1;
        (DialogFieldView field, CursorView cursor) = BuildField(dialog.Field, dialog.Placeholder, bounds.X + 2 + Measure(FieldMark), row, content - Measure(FieldMark));
        List<DialogItemView> items = [];
        if (count == 0)
        {
            items.Add(new DialogItemView(row + 2, StyledLine.Plain(Cut(dialog.Entries.Length == 0 ? NoItemsText : NoMatchesText, content), StyleTokens.Muted), false));
        }

        items.AddRange(ItemRows(dialog, row + 2, content));
        DialogLineView[] mark = [new DialogLineView(row, StyledLine.Plain(FieldMark, StyleTokens.DialogBorder))];
        return (new DialogView(DialogKind.PickList, bounds, DialogTitle(dialog.Title, bounds.Width), mark, field, items, [], [row + 1]), cursor);
    }

    /**
    * <summary>
    * Lays a pick list with a preview out over most of the window, a tenth of it left free on
    * each side: its filter across the top, a line, then the matching items at the left, as
    * many as fit, in the list's share of the width, and, when the list keeps
    * <see cref="MinListWidthBesidePreview"/> cells beside it, the preview keeps
    * <see cref="MinPreviewWidth"/>, and the box has rows for them, a line down and the preview
    * of the selected item at the right.
    * </summary>
    * <param name="dialog">The pick list.</param>
    * <returns>The dialog and the cursor.</returns>
    */
    private (DialogView View, CursorView Cursor) BuildLargePickList(PickDialog dialog)
    {
        int marginColumns = Math.Max(1, _windowColumns / 10);
        int marginRows = Math.Max(1, _windowRows / 10);
        CellRectangle bounds = new(
            Math.Min(marginColumns, _windowColumns / 2),
            Math.Min(marginRows, _windowRows / 2),
            Math.Max(0, _windowColumns - (2 * marginColumns)),
            Math.Max(0, _windowRows - (2 * marginRows)));
        int inner = Math.Max(0, bounds.Width - 2);
        int share = inner * dialog.ListWidthPercent / 100;
        int listWidth = share >= MinListWidthBesidePreview && inner - share >= MinPreviewWidth ? share : inner;
        int rows = Math.Max(0, bounds.Height - 4);
        int count = dialog.Matches.Count;
        dialog.Shown = Math.Min(count, rows);
        CenterSelection(dialog, rows);
        if (dialog.Selected >= 0)
        {
            dialog.Top = Math.Clamp(dialog.Top, dialog.Selected - Math.Max(1, rows) + 1, dialog.Selected);
        }

        dialog.Top = Math.Clamp(dialog.Top, 0, Math.Max(0, count - rows));
        int row = bounds.Y + 1;
        int content = Math.Max(0, bounds.Width - 4);
        (DialogFieldView field, CursorView cursor) = BuildField(dialog.Field, dialog.Placeholder, bounds.X + 2 + Measure(FieldMark), row, content - Measure(FieldMark));

        // A row's text leaves a space before the line down the box, as before the border
        int itemWidth = Math.Max(0, listWidth - 2);
        List<DialogItemView> items = [];
        if (count == 0 && rows > 0)
        {
            items.Add(new DialogItemView(row + 2, StyledLine.Plain(Cut(dialog.Entries.Length == 0 ? NoItemsText : NoMatchesText, itemWidth), StyleTokens.Muted), false));
        }

        items.AddRange(ItemRows(dialog, row + 2, itemWidth));
        DialogPreviewView? preview = null;
        // A window too short for any row has no room for the line down the box either
        if (listWidth < inner && rows > 0)
        {
            int divider = bounds.X + 1 + listWidth;
            CellRectangle text = new(divider + 2, row + 2, Math.Max(0, bounds.Right - 2 - (divider + 2)), rows);
            IEnumerable<StyledLine> lines = dialog.WrapsPreview
                ? dialog.PreviewLines.SelectMany(line => WrapLine(line, text.Width))
                : dialog.PreviewLines.Select(line => CutLine(line, text.Width));
            preview = new DialogPreviewView(divider, text, [.. lines.Take(rows)]);
        }

        DialogLineView[] mark = [new DialogLineView(row, StyledLine.Plain(FieldMark, StyleTokens.DialogBorder))];
        return (new DialogView(DialogKind.PickList, bounds, DialogTitle(dialog.Title, bounds.Width), mark, field, items, [], [row + 1], preview), cursor);
    }

    /**
    * <summary>
    * Scrolls a pick list that opened on an item so the item is in the middle of its rows,
    * once, when it is first laid out.
    * </summary>
    * <param name="dialog">The pick list.</param>
    * <param name="rows">The rows for its items.</param>
    */
    private static void CenterSelection(PickDialog dialog, int rows)
    {
        if (dialog.CentersSelection && dialog.Selected >= 0 && rows > 0)
        {
            dialog.CentersSelection = false;
            dialog.Top = dialog.Selected - ((rows - 1) / 2);
        }
    }

    /**
    * <summary>
    * Makes the rows of a pick list's items in view, from <see cref="PickDialog.Top"/>, each
    * with the characters its title matched, found now for just the rows shown.
    * </summary>
    * <param name="dialog">The pick list.</param>
    * <param name="row">The row of the first.</param>
    * <param name="width">The cells for each.</param>
    * <returns>The rows.</returns>
    */
    private static IEnumerable<DialogItemView> ItemRows(PickDialog dialog, int row, int width)
    {
        for (int index = 0; index < dialog.Shown; index++)
        {
            PickEntry entry = dialog.Entries[dialog.Matches[dialog.Top + index].Index];
            IReadOnlyList<int> positions = FuzzyMatcher.Match(dialog.Filter, entry.Title)?.Positions ?? [];
            yield return new DialogItemView(row + index, ItemLine(entry, positions, width), dialog.Top + index == dialog.Selected);
        }
    }

    /**
    * <summary>
    * Cuts a preview's line to a width, its control characters shown as their notation
    * (<c>^I</c> for a tab), with no mark where it was cut.
    * </summary>
    * <param name="line">The line.</param>
    * <param name="width">The cells for it.</param>
    * <returns>The line that fits.</returns>
    */
    private static StyledLine CutLine(StyledLine line, int width)
    {
        List<StyledSpan> spans = [];
        int used = 0;
        foreach (StyledSpan span in line.Spans)
        {
            string text = Printable(span.Text);
            int end = 0;
            foreach (CellCluster cluster in TextCells.Enumerate(text, 1))
            {
                if (used + cluster.Width > width)
                {
                    break;
                }

                used += cluster.Width;
                end = cluster.Column + cluster.Length;
            }

            if (end > 0)
            {
                spans.Add(span with { Text = text[..end] });
            }

            if (end < text.Length)
            {
                break;
            }
        }

        return new StyledLine(spans);
    }

    /**
    * <summary>
    * Wraps a preview's line at a width: at spaces where it can, the spaces at a break left
    * out, and within a word longer than the width; its control characters shown as their
    * notation, and its styles kept. An empty line stays one empty line.
    * </summary>
    * <param name="line">The line.</param>
    * <param name="width">The cells for it.</param>
    * <returns>The lines it makes.</returns>
    */
    private static IEnumerable<StyledLine> WrapLine(StyledLine line, int width)
    {
        List<(string Text, string Style, int Width)> cells = [];
        foreach (StyledSpan span in line.Spans)
        {
            string text = Printable(span.Text);
            foreach (CellCluster cluster in TextCells.Enumerate(text, 1))
            {
                cells.Add((text.Substring(cluster.Column, cluster.Length), span.Style, cluster.Width));
            }
        }

        if (cells.Count == 0 || width <= 0)
        {
            yield return new StyledLine([]);
            yield break;
        }

        int start = 0;
        while (start < cells.Count)
        {
            // As many cells as fit, at least one, then back to the last space when a word goes on past them
            int end = start;
            int used = 0;
            while (end < cells.Count && used + cells[end].Width <= width)
            {
                used += cells[end].Width;
                end++;
            }

            end = Math.Max(end, start + 1);
            int next = end;
            for (int index = end; end < cells.Count && index > start; index--)
            {
                if (cells[index].Text == " ")
                {
                    end = index;
                    next = index + 1;
                    break;
                }
            }

            int last = end;
            while (last > start && cells[last - 1].Text == " ")
            {
                last--;
            }

            yield return Spans(cells, start, last);
            start = next;
            while (start < cells.Count && cells[start].Text == " ")
            {
                start++;
            }
        }
    }

    /**
    * <summary>
    * Joins cells into a line, a span for each run of one style.
    * </summary>
    * <param name="cells">The cells.</param>
    * <param name="start">The first.</param>
    * <param name="end">The one after the last.</param>
    * <returns>The line.</returns>
    */
    private static StyledLine Spans(List<(string Text, string Style, int Width)> cells, int start, int end)
    {
        List<StyledSpan> spans = [];
        StringBuilder run = new();
        string style = StyleTokens.Default;
        for (int index = start; index < end; index++)
        {
            if (run.Length > 0 && cells[index].Style != style)
            {
                spans.Add(new StyledSpan(run.ToString(), style));
                run.Clear();
            }

            style = cells[index].Style;
            run.Append(cells[index].Text);
        }

        if (run.Length > 0)
        {
            spans.Add(new StyledSpan(run.ToString(), style));
        }

        return new StyledLine(spans);
    }

    /**
    * <summary>
    * Lays a text field out: the part of its text around the cursor, or its placeholder while
    * it is empty, and the cursor in it.
    * </summary>
    * <param name="field">The field.</param>
    * <param name="placeholder">Shown while it is empty; null for none.</param>
    * <param name="column">Its first column.</param>
    * <param name="row">Its row.</param>
    * <param name="width">Its width in cells.</param>
    * <returns>The field and the cursor.</returns>
    */
    private static (DialogFieldView Field, CursorView Cursor) BuildField(TextField field, string? placeholder, int column, int row, int width)
    {
        width = Math.Max(0, width);
        (string text, int cell) = field.Show(width);
        CursorView cursor = new(column + cell, row, CursorShape.Bar, Blinking: true);
        return field.Text.Length == 0 && placeholder is { Length: > 0 }
            ? (new DialogFieldView(column, row, width, Cut(Printable(placeholder), width), IsPlaceholder: true), cursor)
            : (new DialogFieldView(column, row, width, text, IsPlaceholder: false), cursor);
    }

    /**
    * <summary>
    * Makes a pick list item's row: its title, the characters the filter matched in their
    * token, cut to fit, then its description, dimmer, in the cells left, and its keys at the
    * row's right end, when the row has room for them and a few cells of the title.
    * </summary>
    * <param name="entry">The item.</param>
    * <param name="positions">The indexes of its title's characters that matched.</param>
    * <param name="width">The cells for the row.</param>
    * <returns>The row's text.</returns>
    */
    private static StyledLine ItemLine(PickEntry entry, IReadOnlyList<int> positions, int width)
    {
        int keysWidth = entry.Keys is { Length: > 0 } keys ? Measure(keys) : 0;
        if (keysWidth == 0 || width - keysWidth - DescriptionGap < TitleRoomBeforeKeys)
        {
            return TitleLine(entry, positions, width);
        }

        StyledLine title = TitleLine(entry, positions, width - keysWidth - DescriptionGap);
        int used = Measure(title.Text);
        return new StyledLine([.. title.Spans, new StyledSpan(new string(' ', width - keysWidth - used)), new StyledSpan(entry.Keys!, StyleTokens.Keys)]);
    }

    /**
    * <summary>
    * Makes the part of a pick list item's row before its keys: its title, the characters the
    * filter matched in their token, cut to fit, then its description, dimmer, in the cells
    * left.
    * </summary>
    * <param name="entry">The item.</param>
    * <param name="positions">The indexes of its title's characters that matched.</param>
    * <param name="width">The cells for it.</param>
    * <returns>Its text.</returns>
    */
    private static StyledLine TitleLine(PickEntry entry, IReadOnlyList<int> positions, int width)
    {
        List<StyledSpan> spans = [];
        string title = entry.Title;
        bool cut = Measure(title) > width;
        int room = cut ? Math.Max(0, width - Measure(Ellipsis)) : width;
        HashSet<int> matched = [.. positions];
        StringBuilder run = new();
        bool runMatched = false;
        int used = 0;
        foreach (CellCluster cluster in TextCells.Enumerate(title, 1))
        {
            if (cluster.Cell + cluster.Width > room)
            {
                break;
            }

            bool isMatch = Enumerable.Range(cluster.Column, cluster.Length).Any(matched.Contains);
            if (run.Length > 0 && isMatch != runMatched)
            {
                spans.Add(new StyledSpan(run.ToString(), runMatched ? StyleTokens.DialogMatch : StyleTokens.Default));
                run.Clear();
            }

            runMatched = isMatch;
            run.Append(title, cluster.Column, cluster.Length);
            used = cluster.Cell + cluster.Width;
        }

        if (run.Length > 0)
        {
            spans.Add(new StyledSpan(run.ToString(), runMatched ? StyleTokens.DialogMatch : StyleTokens.Default));
        }

        if (cut)
        {
            spans.Add(new StyledSpan(Ellipsis));
        }
        else if (entry.Description is { Length: > 0 } description && width - used - DescriptionGap >= 2)
        {
            spans.Add(new StyledSpan(new string(' ', DescriptionGap) + Cut(description, width - used - DescriptionGap), StyleTokens.Muted));
        }

        return new StyledLine(spans);
    }

    /**
    * <summary>
    * A box of a size centered in the window, as much of it as fits.
    * </summary>
    * <param name="width">Its width, border included.</param>
    * <param name="height">Its height, border included.</param>
    * <returns>The box.</returns>
    */
    private CellRectangle Center(int width, int height)
    {
        width = Math.Min(width, _windowColumns);
        height = Math.Min(height, _windowRows);
        return new CellRectangle((_windowColumns - width) / 2, (_windowRows - height) / 2, width, height);
    }

    /**
    * <summary>
    * The cells inside the widest dialog the window has room for, less a space either side.
    * </summary>
    * <returns>The cells.</returns>
    */
    private int MaxContentWidth()
    {
        return Math.Max(0, Math.Min(MaxDialogWidth, _windowColumns) - 4);
    }

    /**
    * <summary>
    * A dialog's title, cut to fit in its top border with a space either side and a line
    * before and after it.
    * </summary>
    * <param name="title">The title.</param>
    * <param name="width">The dialog's width.</param>
    * <returns>The title to show.</returns>
    */
    private static string DialogTitle(string title, int width)
    {
        return Cut(Printable(title), width - 6);
    }

    /**
    * <summary>
    * Cuts text to a number of cells, ending it with an ellipsis, after its last word rather
    * than a space, when it is too long.
    * </summary>
    * <param name="text">Text without control characters.</param>
    * <param name="width">The cells.</param>
    * <returns>The text, whole when it fits.</returns>
    */
    private static string Cut(string text, int width)
    {
        if (width <= 0)
        {
            return string.Empty;
        }

        if (Measure(text) <= width)
        {
            return text;
        }

        int room = width - Measure(Ellipsis);
        int end = 0;
        foreach (CellCluster cluster in TextCells.Enumerate(text, 1))
        {
            if (cluster.Cell + cluster.Width > room)
            {
                break;
            }

            end = cluster.Column + cluster.Length;
        }

        return text[..end].TrimEnd() + Ellipsis;
    }

    /**
    * <summary>
    * Wraps text to a width at its spaces, keeping its line breaks; a word wider than the
    * width is broken between characters.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="width">The cells of a line.</param>
    * <returns>The lines; none when the width is not positive.</returns>
    */
    private static List<string> Wrap(string text, int width)
    {
        List<string> lines = [];
        if (width <= 0)
        {
            return lines;
        }

        foreach (string paragraph in text.Split('\n'))
        {
            StringBuilder line = new();
            int used = 0;
            foreach (string word in Printable(paragraph.TrimEnd('\r')).Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                int wordWidth = Measure(word);
                if (used > 0 && used + 1 + wordWidth > width)
                {
                    lines.Add(line.ToString());
                    line.Clear();
                    used = 0;
                }

                if (used > 0)
                {
                    line.Append(' ');
                    used++;
                }

                if (wordWidth <= width)
                {
                    line.Append(word);
                    used += wordWidth;
                    continue;
                }

                foreach (CellCluster cluster in TextCells.Enumerate(word, 1))
                {
                    if (used > 0 && used + cluster.Width > width)
                    {
                        lines.Add(line.ToString());
                        line.Clear();
                        used = 0;
                    }

                    line.Append(word, cluster.Column, cluster.Length);
                    used += cluster.Width;
                }
            }

            lines.Add(line.ToString());
        }

        return lines;
    }

    /**
    * <summary>
    * A pick list item as the dialog keeps it.
    * </summary>
    * <param name="Title">Its title, without control characters.</param>
    * <param name="Description">Its description, without control characters; null for none.</param>
    * <param name="Keys">The keys shown at its row's right end, without control characters; null for none.</param>
    * <param name="Item">The caller's item, returned when it is chosen.</param>
    * <param name="Completion">What Tab puts in the filter for it; null for nothing.</param>
    * <param name="CompletesOnAccept">Whether Enter puts <paramref name="Completion"/> in the filter rather than choosing it.</param>
    */
    private sealed record PickEntry(string Title, string? Description, string? Keys, object Item, string? Completion, bool CompletesOnAccept);

    /**
    * <summary>
    * The items of a pick list whose items follow its text, for one text.
    * </summary>
    * <param name="Items">The caller's list of items, compared by reference to tell whether they changed.</param>
    * <param name="Entries">Makes the entries for the items, when they changed.</param>
    * <param name="Filter">The part of the text that filters them.</param>
    */
    private sealed record PickSource(object Items, Func<PickEntry[]> Entries, string Filter);

    /**
    * <summary>
    * A dialog asked for: open, or waiting to open.
    * </summary>
    * <param name="title">Its title.</param>
    */
    private abstract class OpenDialog(string title)
    {
        /** <summary>Its title.</summary> */
        public string Title { get; } = title;

        /** <summary>Completed with the answer, or canceled when the dialog is taken back.</summary> */
        public TaskCompletionSource<object?> Answer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    /**
    * <summary>
    * A confirmation and its selected button.
    * </summary>
    * <param name="confirmation">The confirmation.</param>
    */
    private sealed class ConfirmationDialog(Confirmation confirmation) : OpenDialog(confirmation.Title)
    {
        /** <summary>The confirmation.</summary> */
        public Confirmation Confirmation { get; } = confirmation;

        /** <summary>The index of the selected button.</summary> */
        public int Selected { get; set; } = confirmation.DefaultButton;
    }

    /**
    * <summary>
    * A prompt, its text field, and what is wrong with its text.
    * </summary>
    * <param name="prompt">The prompt.</param>
    */
    private sealed class PromptDialog(TextPrompt prompt) : OpenDialog(prompt.Title)
    {
        /** <summary>The prompt.</summary> */
        public TextPrompt Prompt { get; } = prompt;

        /** <summary>The text field.</summary> */
        public TextField Field { get; } = new(prompt.Text) { IsSecret = prompt.IsSecret };

        /** <summary>What is wrong with the text; null when it is fine.</summary> */
        public string? Error { get; set; }
    }

    /**
    * <summary>
    * A pick list, its filter, the items matching it, and the selection.
    * </summary>
    * <param name="title">Its title.</param>
    * <param name="placeholder">Shown while the filter is empty; null for none.</param>
    * <param name="text">The text the filter opens with.</param>
    * <param name="entries">The items.</param>
    * <param name="selectionChanged">Told of each change of the selected item; null for nobody.</param>
    * <param name="source">Gives the items for the text, for a list whose items follow it; null for a list of fixed items.</param>
    */
    private sealed class PickDialog(string title, string? placeholder, string text, PickEntry[] entries, Action<object?>? selectionChanged, Func<string, PickSource>? source) : OpenDialog(title)
    {
        /** <summary>Shown while the filter is empty; null for none.</summary> */
        public string? Placeholder { get; } = placeholder;

        /** <summary>The items, in the order given.</summary> */
        public PickEntry[] Entries
        {
            get;
            set
            {
                field = value;
                Titles = [.. value.Select(entry => entry.Title)];
            }
        } = entries;

        /** <summary>The items' titles, which the filter matches.</summary> */
        public string[] Titles { get; private set; } = [.. entries.Select(entry => entry.Title)];

        /** <summary>The caller's list the entries were made from, to tell when <see cref="Source"/> gives others.</summary> */
        public object? Items { get; set; }

        /** <summary>Gives the items for the text, for a list whose items follow it; null for a list of fixed items.</summary> */
        public Func<string, PickSource>? Source { get; } = source;

        /** <summary>Told of each change of the selected item; null for nobody.</summary> */
        public Action<object?>? SelectionChanged { get; } = selectionChanged;

        /** <summary>The filter.</summary> */
        public TextField Field { get; } = new(text);

        /** <summary>The items matching the filter, best first, by their index in <see cref="Entries"/>, with their scores.</summary> */
        public IReadOnlyList<(int Index, int Score)> Matches { get; set; } = [];

        /** <summary>The text the items were last filtered by: the filter, or the part of it a list whose items follow it says.</summary> */
        public string Filter { get; set; } = string.Empty;

        /** <summary>Names the list for key bindings (<see cref="PickListContextKeys.Id"/>); empty for none.</summary> */
        public string Id { get; init; } = string.Empty;

        /** <summary>The index among the entries of the item to select when the list opens; null for the best match.</summary> */
        public int? InitialIndex { get; init; }

        /** <summary>Whether the filter also finds items by their descriptions.</summary> */
        public bool SearchesDescriptions { get; init; }

        /** <summary>Whether the preview's lines wrap rather than being cut.</summary> */
        public bool WrapsPreview { get; init; }

        /** <summary>The share of the box's width, in percent, that the rows take beside the preview.</summary> */
        public int ListWidthPercent { get; init; } = 50;

        /** <summary>Whether the next layout scrolls the selected item to the middle of the rows, as when the list opens on it.</summary> */
        public bool CentersSelection { get; set; }

        /** <summary>Gives the preview of an item; null for a list without one.</summary> */
        public Func<object, CancellationToken, Task<IReadOnlyList<StyledLine>>>? Preview { get; init; }

        /** <summary>Whether a preview has been asked for yet.</summary> */
        public bool HasRequestedPreview { get; set; }

        /** <summary>The item whose preview was last asked for; null for none.</summary> */
        public object? PreviewItem { get; set; }

        /** <summary>The preview shown: the last one that arrived.</summary> */
        public IReadOnlyList<StyledLine> PreviewLines { get; set; } = [];

        /** <summary>Cancels the preview under way; null when none is.</summary> */
        public CancellationTokenSource? PreviewCancellation { get; set; }

        /** <summary>The index in <see cref="Matches"/> of the selected item; -1 when nothing matches.</summary> */
        public int Selected { get; set; } = -1;

        /** <summary>The index in <see cref="Matches"/> of the first item shown.</summary> */
        public int Top { get; set; }

        /** <summary>How many items the list showed when it was last laid out.</summary> */
        public int Shown { get; set; }

        /** <summary>Whether the caller has been told of a selected item yet.</summary> */
        public bool HasReported { get; set; }

        /** <summary>The item the caller was last told of; null for none.</summary> */
        public object? Reported { get; set; }

        /** <summary>The caller's selected item.</summary> */
        public object SelectedItem => SelectedEntry.Item;

        /** <summary>The selected entry.</summary> */
        public PickEntry SelectedEntry => Entries[Matches[Selected].Index];
    }
}

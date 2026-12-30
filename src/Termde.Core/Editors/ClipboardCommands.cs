/**
* ClipboardCommands.cs
* Author: Eric Hooks, 2026
* Purpose: The commands that copy, cut, and paste in the editor the editor area shows, through
* the clipboard the session uses, and paste into an open dialog's text field or the find bar's
* field. The standard
* preset binds Ctrl+C, Ctrl+X, and Ctrl+V, and every preset Ctrl+V in those fields; Cut, Copy, and Paste are in the Edit menu. A copy
* of whole lines, made without a selection, pastes back as lines, as in VS Code.
*/

using Termde.Core.Platform.Clipboard;
using Termde.Core.Views;
using Termde.Sdk.Commands;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Views;

namespace Termde.Core.Editors;

/**
* <summary>
* Contributes the clipboard commands, their keys in the standard preset, and their menu items.
* </summary>
* <param name="workbench">The workbench whose editor and dialogs they work in.</param>
* <param name="clipboards">The session's clipboards.</param>
*/
public sealed class ClipboardCommands(Workbench workbench, Clipboards clipboards) : ICommandContributor, IPresetKeyBindingContributor, IMenuContributor
{
    /** <summary>The command that copies the selected text, or the cursor's line.</summary> */
    public const string CopyId = "editor.copy";

    /** <summary>The command that cuts the selected text, or the cursor's line.</summary> */
    public const string CutId = "editor.cut";

    /** <summary>The command that pastes the clipboard's text at every cursor.</summary> */
    public const string PasteId = "editor.paste";

    /** <summary>The command that pastes the clipboard's text into the open dialog's text field.</summary> */
    public const string DialogPasteId = "dialog.paste";

    /** <summary>The command that pastes the clipboard's text into the find bar's field the keyboard is in.</summary> */
    public const string FindPasteId = "find.paste";

    /** <summary>When the editor commands and their keys apply: an editor has the focus.</summary> */
    private const string EditorTextFocus = Workbench.EditorTextFocusKey;

    /**
    * <summary>
    * The text last copied or cut as whole lines, so pasting it goes in as lines; null when
    * the last copy was of selected text. Compared with the clipboard's text when pasting,
    * since another program may have copied since.
    * </summary>
    */
    private string? _wholeLines;

    /** <inheritdoc/> */
    public IEnumerable<CommandDefinition> GetCommands()
    {
        yield return EditorCommand(CutId, "Cut", CutAsync);
        yield return EditorCommand(CopyId, "Copy", CopyAsync);
        yield return EditorCommand(PasteId, "Paste", PasteAsync);
        yield return new CommandDefinition
        {
            Id = DialogPasteId,
            Title = "Paste",
            Category = "Dialog",
            Enablement = Workbench.DialogHasInputKey,
            AvailableInDialogs = true,
            Handler = PasteIntoDialogAsync,
        };
        yield return new CommandDefinition
        {
            Id = FindPasteId,
            Title = "Paste",
            Category = "Find",
            Enablement = Workbench.FindFieldFocusKey,
            Handler = PasteIntoFindAsync,
        };
    }

    /** <inheritdoc/> */
    public IEnumerable<KeyBindingDefinition> GetKeyBindings(string preset)
    {
        if (preset == KeymapPresets.Standard)
        {
            yield return new KeyBindingDefinition { Keys = "ctrl+x", Command = CutId, When = EditorTextFocus };
            yield return new KeyBindingDefinition { Keys = "ctrl+c", Command = CopyId, When = EditorTextFocus };
            yield return new KeyBindingDefinition { Keys = "ctrl+v", Command = PasteId, When = EditorTextFocus };
        }

        // Dialogs and the find bar are typed in the same way in every preset
        yield return new KeyBindingDefinition { Keys = "ctrl+v", Command = DialogPasteId, When = Workbench.DialogHasInputKey };
        yield return new KeyBindingDefinition { Keys = "ctrl+v", Command = FindPasteId, When = Workbench.FindFieldFocusKey };
    }

    /** <inheritdoc/> */
    public IEnumerable<MenuItemDefinition> GetMenuItems()
    {
        yield return new MenuItemDefinition { Menu = Menus.Edit, Command = CutId, Group = 20, Order = 100 };
        yield return new MenuItemDefinition { Menu = Menus.Edit, Command = CopyId, Group = 20, Order = 200 };
        yield return new MenuItemDefinition { Menu = Menus.Edit, Command = PasteId, Group = 20, Order = 300 };
    }

    /**
    * <summary>
    * Defines a command that applies while an editor has the focus.
    * </summary>
    * <param name="id">The command's id.</param>
    * <param name="title">Its title.</param>
    * <param name="handler">What it does.</param>
    * <returns>The command.</returns>
    */
    private static CommandDefinition EditorCommand(string id, string title, CommandHandler handler)
    {
        return new CommandDefinition
        {
            Id = id,
            Title = title,
            Category = "Editor",
            Enablement = EditorTextFocus,
            Handler = handler,
        };
    }

    /**
    * <summary>
    * Copies the selected text, or the cursor's line, to the clipboard.
    * </summary>
    * <param name="invocation">The invocation.</param>
    * <param name="cancellationToken">Stops waiting for the clipboard.</param>
    * <returns>A task that completes when the text is on the clipboard.</returns>
    * <exception cref="CommandException">The clipboard could not be written.</exception>
    */
    private async ValueTask CopyAsync(CommandInvocation invocation, CancellationToken cancellationToken)
    {
        if (workbench.ActiveEditor is { } editor)
        {
            string text = editor.Copy(out bool wholeLines);
            await SetClipboardAsync(text, wholeLines, why => $"Cannot copy: {why}", cancellationToken);
        }
    }

    /**
    * <summary>
    * Cuts the selected text, or the cursor's line, to the clipboard. The text is deleted at
    * once; when the clipboard cannot be written, Undo brings it back.
    * </summary>
    * <param name="invocation">The invocation.</param>
    * <param name="cancellationToken">Stops waiting for the clipboard.</param>
    * <returns>A task that completes when the text is on the clipboard.</returns>
    * <exception cref="CommandException">The clipboard could not be written.</exception>
    */
    private async ValueTask CutAsync(CommandInvocation invocation, CancellationToken cancellationToken)
    {
        if (workbench.ActiveEditor is { } editor)
        {
            string text = editor.Cut(out bool wholeLines);
            await SetClipboardAsync(text, wholeLines, why => $"The text was cut, but not copied: {why} Undo brings it back.", cancellationToken);
        }
    }

    /**
    * <summary>
    * Pastes the clipboard's text in the editor that had the focus, if it is still open: as
    * lines above the cursor's when it is a copy of whole lines.
    * </summary>
    * <param name="invocation">The invocation.</param>
    * <param name="cancellationToken">Stops waiting for the clipboard.</param>
    * <returns>A task that completes when the text is pasted.</returns>
    * <exception cref="CommandException">The clipboard could not be read.</exception>
    */
    private async ValueTask PasteAsync(CommandInvocation invocation, CancellationToken cancellationToken)
    {
        if (workbench.ActiveEditor is not { } editor)
        {
            return;
        }

        string text = await GetClipboardAsync(cancellationToken);
        if (workbench.Editors.Contains(editor))
        {
            editor.Paste(text, wholeLines: text.Length > 0 && text == _wholeLines);
        }
    }

    /**
    * <summary>
    * Pastes the clipboard's text into the open dialog's text field, if one is still open.
    * </summary>
    * <param name="invocation">The invocation.</param>
    * <param name="cancellationToken">Stops waiting for the clipboard.</param>
    * <returns>A task that completes when the text is pasted.</returns>
    * <exception cref="CommandException">The clipboard could not be read.</exception>
    */
    private async ValueTask PasteIntoDialogAsync(CommandInvocation invocation, CancellationToken cancellationToken)
    {
        string text = await GetClipboardAsync(cancellationToken);
        workbench.PasteIntoDialog(text);
    }

    /**
    * <summary>
    * Pastes the clipboard's text into the find bar's field the keyboard is in, if it is
    * still there.
    * </summary>
    * <param name="invocation">The invocation.</param>
    * <param name="cancellationToken">Stops waiting for the clipboard.</param>
    * <returns>A task that completes when the text is pasted.</returns>
    * <exception cref="CommandException">The clipboard could not be read.</exception>
    */
    private async ValueTask PasteIntoFindAsync(CommandInvocation invocation, CancellationToken cancellationToken)
    {
        string text = await GetClipboardAsync(cancellationToken);
        workbench.PasteIntoFind(text);
    }

    /**
    * <summary>
    * Puts copied text on the clipboard, remembering whether it is whole lines.
    * </summary>
    * <param name="text">The text; empty copies nothing.</param>
    * <param name="wholeLines">True when it is the cursors' whole lines.</param>
    * <param name="failure">The message for a clipboard that cannot be written, given why.</param>
    * <param name="cancellationToken">Stops waiting for the clipboard.</param>
    * <returns>A task that completes when the text is on the clipboard.</returns>
    * <exception cref="CommandException">The clipboard could not be written.</exception>
    */
    private async Task SetClipboardAsync(string text, bool wholeLines, Func<string, string> failure, CancellationToken cancellationToken)
    {
        if (text.Length == 0)
        {
            return;
        }

        _wholeLines = wholeLines ? text : null;
        try
        {
            await clipboards.Clipboard.SetTextAsync(text, cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or TimeoutException)
        {
            throw new CommandException(failure(exception.Message), exception);
        }
    }

    /**
    * <summary>
    * Reads the clipboard's text.
    * </summary>
    * <param name="cancellationToken">Stops waiting for the clipboard.</param>
    * <returns>The text; empty when the clipboard holds none.</returns>
    * <exception cref="CommandException">The clipboard could not be read.</exception>
    */
    private async Task<string> GetClipboardAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await clipboards.Clipboard.GetTextAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or TimeoutException)
        {
            throw new CommandException($"Cannot paste: {exception.Message}", exception);
        }
    }
}

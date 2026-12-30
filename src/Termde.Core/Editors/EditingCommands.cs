/**
* EditingCommands.cs
* Author: Eric Hooks, 2026
* Purpose: The commands that edit the text of the editor the editor area shows: typing, new
* lines, deleting, indenting, undo and redo, selecting all, and going to a line or a
* bracket's match. Enter,
* Backspace, and Delete are bound by default, as the arrows are, since every way of editing
* has them; Vim's adds Tab and Shift+Tab in Insert mode, and the standard preset Tab and Shift+Tab, Ctrl+Z and Ctrl+Y, Ctrl+A, and
* Ctrl+G, and Ctrl+\ (VS Code's Ctrl+Shift+\, which most terminals send without Shift). Undo, Redo, Select All, Toggle
* Selection Mode (from EditorCommands), Go to Line, and Go to Bracket are in the Edit menu.
*/

using System.Globalization;
using Termde.Core.Text;
using Termde.Core.Views;
using Termde.Core.Vim;
using Termde.Sdk.Commands;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Text;
using Termde.Sdk.Views;

namespace Termde.Core.Editors;

/**
* <summary>
* Contributes the editing commands, which apply while an editor has the focus.
* </summary>
* <param name="workbench">The workbench whose editor they edit.</param>
*/
public sealed class EditingCommands(Workbench workbench) : ICommandContributor, IKeyBindingContributor, IPresetKeyBindingContributor, IMenuContributor
{
    /** <summary>The command that types text at every cursor.</summary> */
    public const string TypeId = "editor.type";

    /** <summary>The command that breaks the line at every cursor.</summary> */
    public const string NewLineId = "editor.newLine";

    /** <summary>The command that deletes the selections, or the character before each cursor.</summary> */
    public const string DeleteLeftId = "editor.deleteLeft";

    /** <summary>The command that deletes the selections, or the character after each cursor.</summary> */
    public const string DeleteRightId = "editor.deleteRight";

    /** <summary>The command that indents the selected lines, or inserts indentation at each cursor.</summary> */
    public const string IndentId = "editor.indent";

    /** <summary>The command that outdents the selected lines.</summary> */
    public const string OutdentId = "editor.outdent";

    /** <summary>The command that undoes the buffer's last step.</summary> */
    public const string UndoId = "editor.undo";

    /** <summary>The command that redoes the last step undone.</summary> */
    public const string RedoId = "editor.redo";

    /** <summary>The command that selects the whole text.</summary> */
    public const string SelectAllId = "editor.selectAll";

    /** <summary>The command that puts the cursor on a line.</summary> */
    public const string GoToLineId = "editor.goToLine";

    /** <summary>The parameter of <see cref="TypeId"/>: the text to type.</summary> */
    public const string TextParameter = "text";

    /** <summary>The parameter of <see cref="GoToLineId"/>: the line, from 1.</summary> */
    public const string LineParameter = "line";

    /** <summary>The parameter of <see cref="GoToLineId"/>: the column, from 1, in cells.</summary> */
    public const string ColumnParameter = "column";

    /** <summary>The command that moves between matching brackets.</summary> */
    public const string GoToBracketId = "editor.goToBracket";

    /** <summary>The title of Go to Line's prompt.</summary> */
    public const string GoToLineTitle = "Go to Line";

    /** <summary>The category the commands are listed under.</summary> */
    private const string Category = "Editor";

    /** <summary>When the commands and their keys apply: an editor has the focus.</summary> */
    private const string EditorTextFocus = Workbench.EditorTextFocusKey;

    /** <summary>When Vim's preset indents with Tab: while keys type text.</summary> */
    private const string TypingInVim = $"{Workbench.EditorTextFocusKey} && ({VimContextKeys.State} == insert || {VimContextKeys.State} == replace)";

    /** <inheritdoc/> */
    public IEnumerable<CommandDefinition> GetCommands()
    {
        yield return new CommandDefinition
        {
            Id = TypeId,
            Title = "Type",
            Category = Category,
            Enablement = EditorTextFocus,
            Parameters = [new CommandParameter(TextParameter, CommandParameterKind.Text, "The text to type at every cursor, replacing the selected text.", IsRequired: true)],
            Handler = CommandDefinition.Run(invocation => workbench.ActiveEditor?.Type(invocation.Arguments.GetText(TextParameter) ?? string.Empty)),
        };
        yield return Command(NewLineId, "New Line", editor => editor.NewLine());
        yield return Command(DeleteLeftId, "Delete Left", editor => editor.DeleteLeft());
        yield return Command(DeleteRightId, "Delete Right", editor => editor.DeleteRight());
        yield return Command(IndentId, "Indent", editor => editor.Indent());
        yield return Command(OutdentId, "Outdent", editor => editor.Outdent());
        yield return Command(UndoId, "Undo", editor => editor.Undo());
        yield return Command(RedoId, "Redo", editor => editor.Redo());
        yield return Command(SelectAllId, "Select All", editor => editor.SelectAll());
        yield return Command(GoToBracketId, "Go to Bracket", editor => editor.GoToBracket());
        yield return new CommandDefinition
        {
            Id = GoToLineId,
            Title = "Go to Line",
            Category = Category,
            Enablement = EditorTextFocus,
            Parameters =
            [
                new CommandParameter(LineParameter, CommandParameterKind.WholeNumber, "The line, from 1; past the last line goes to the last. Asked for when left out."),
                new CommandParameter(ColumnParameter, CommandParameterKind.WholeNumber, "The column, from 1, counting cells as the status bar does; the line's start when left out."),
            ],
            Handler = GoToLineAsync,
        };
    }

    /** <inheritdoc/> */
    public IEnumerable<KeyBindingDefinition> GetKeyBindings()
    {
        yield return new KeyBindingDefinition { Keys = "enter", Command = NewLineId, When = EditorTextFocus };
        yield return new KeyBindingDefinition { Keys = "backspace", Command = DeleteLeftId, When = EditorTextFocus };
        yield return new KeyBindingDefinition { Keys = "delete", Command = DeleteRightId, When = EditorTextFocus };
    }

    /** <inheritdoc/> */
    public IEnumerable<KeyBindingDefinition> GetKeyBindings(string preset)
    {
        if (preset == KeymapPresets.Vim)
        {
            yield return new KeyBindingDefinition { Keys = "tab", Command = IndentId, When = TypingInVim };
            yield return new KeyBindingDefinition { Keys = "shift+tab", Command = OutdentId, When = TypingInVim };
        }

        if (preset != KeymapPresets.Standard)
        {
            yield break;
        }

        yield return new KeyBindingDefinition { Keys = "tab", Command = IndentId, When = EditorTextFocus };
        yield return new KeyBindingDefinition { Keys = "shift+tab", Command = OutdentId, When = EditorTextFocus };
        yield return new KeyBindingDefinition { Keys = "ctrl+z", Command = UndoId, When = EditorTextFocus };
        yield return new KeyBindingDefinition { Keys = "ctrl+y", Command = RedoId, When = EditorTextFocus };
        yield return new KeyBindingDefinition { Keys = "ctrl+a", Command = SelectAllId, When = EditorTextFocus };
        yield return new KeyBindingDefinition { Keys = "ctrl+g", Command = GoToLineId, When = EditorTextFocus };
        yield return new KeyBindingDefinition { Keys = "ctrl+\\", Command = GoToBracketId, When = EditorTextFocus };
    }

    /** <inheritdoc/> */
    public IEnumerable<MenuItemDefinition> GetMenuItems()
    {
        yield return new MenuItemDefinition { Menu = Menus.Edit, Command = UndoId, Group = 10, Order = 100 };
        yield return new MenuItemDefinition { Menu = Menus.Edit, Command = RedoId, Group = 10, Order = 200 };
        yield return new MenuItemDefinition { Menu = Menus.Edit, Command = SelectAllId, Group = 40, Order = 100 };
        yield return new MenuItemDefinition { Menu = Menus.Edit, Command = EditorCommands.ToggleSelectionModeId, Group = 40, Order = 200 };
        yield return new MenuItemDefinition { Menu = Menus.Edit, Command = GoToLineId, Group = 60, Order = 100 };
        yield return new MenuItemDefinition { Menu = Menus.Edit, Command = GoToBracketId, Group = 60, Order = 200 };
    }

    /**
    * <summary>
    * Reads the answer to Go to Line's prompt: a line, then optionally a column after a colon
    * or a comma, as in 42 or 42:8.
    * </summary>
    * <param name="text">The answer.</param>
    * <param name="lineCount">The lines of the text.</param>
    * <param name="line">The line, from 1, when the answer is one.</param>
    * <param name="column">The column, from 1, when the answer has one.</param>
    * <returns>What is wrong with the answer; null when it is a place, or empty.</returns>
    */
    internal static string? ParseLocation(string text, int lineCount, out int? line, out int? column)
    {
        line = null;
        column = null;
        string trimmed = text.Trim();
        if (trimmed.Length == 0)
        {
            return null;
        }

        string[] parts = trimmed.Split([':', ','], 2);
        if (!int.TryParse(parts[0].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int number) || number < 1)
        {
            return "Type a line number, such as 42, or a line and column, such as 42:8.";
        }

        if (number > lineCount)
        {
            return lineCount == 1 ? "There is only 1 line." : $"There are only {lineCount} lines.";
        }

        if (parts.Length == 2)
        {
            if (!int.TryParse(parts[1].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int cell) || cell < 1)
            {
                return "Type a column number after the colon, such as 42:8.";
            }

            column = cell;
        }

        line = number;
        return null;
    }

    /**
    * <summary>
    * Makes a command that edits the editor the editor area shows.
    * </summary>
    * <param name="id">The command's id.</param>
    * <param name="title">Its title.</param>
    * <param name="run">What it does to the editor.</param>
    * <returns>The command.</returns>
    */
    private CommandDefinition Command(string id, string title, Action<Editor> run)
    {
        return new CommandDefinition
        {
            Id = id,
            Title = title,
            Category = Category,
            Enablement = EditorTextFocus,
            Handler = CommandDefinition.Run(_ =>
            {
                if (workbench.ActiveEditor is { } editor)
                {
                    run(editor);
                }
            }),
        };
    }

    /**
    * <summary>
    * Puts the cursor on the line the arguments give, or asks for one: a line, and a column
    * after a colon. The prompt shows the cursor's line and column and how many lines there
    * are; an empty answer, like Escape, goes nowhere.
    * </summary>
    * <param name="invocation">The arguments.</param>
    * <param name="cancellationToken">Closes the prompt.</param>
    * <returns>A task that completes when the cursor has moved, or the prompt was closed.</returns>
    */
    private async ValueTask GoToLineAsync(CommandInvocation invocation, CancellationToken cancellationToken)
    {
        if (workbench.ActiveEditor is not { } editor)
        {
            return;
        }

        long? line = invocation.Arguments.GetWholeNumber(LineParameter);
        long? column = invocation.Arguments.GetWholeNumber(ColumnParameter);
        if (line is null)
        {
            ITextSnapshot text = editor.Text;
            int lineCount = text.LineCount;
            int active = editor.Selections.Primary.Active;
            int current = text.GetPosition(active).Line + 1;
            int cell = TextMotions.GetCell(text, active, editor.Options.TabSize) + 1;
            string? answer = await workbench.PromptAsync(
                new TextPrompt
                {
                    Title = GoToLineTitle,
                    Message = string.Create(CultureInfo.InvariantCulture, $"Type a line from 1 to {lineCount}, and a column after a colon if you want one. The cursor is at {current}:{cell}."),
                    Placeholder = string.Create(CultureInfo.InvariantCulture, $"{current}:{cell}"),
                    Validate = typed => ParseLocation(typed, lineCount, out _, out _),
                },
                cancellationToken);

            // The editor may have closed while the prompt was open, and the text changed under it
            if (answer is null || !workbench.Editors.Contains(editor) || ParseLocation(answer, editor.Text.LineCount, out int? typedLine, out int? typedColumn) is not null || typedLine is null)
            {
                return;
            }

            line = typedLine;
            column = typedColumn;
        }

        editor.GoTo((int)Math.Clamp(line.Value - 1, 0, int.MaxValue), column is long cells ? (int)Math.Clamp(cells - 1, 0, int.MaxValue) : null);
    }
}

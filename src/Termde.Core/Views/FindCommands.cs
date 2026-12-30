/**
* FindCommands.cs
* Author: Eric Hooks, 2026
* Purpose: The find bar's commands (open it to find or to replace, find the next and previous
* match, close it, turn its toggles on and off, replace, move the keyboard through its parts,
* and edit its fields), their keys (the bar's own by default; Ctrl+F, Ctrl+H, F3, Shift+F3, and
* Escape from the editor in the standard preset), and their items in the Edit menu.
*/

using Termde.Core.Vim;
using Termde.Sdk.Commands;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Views;

namespace Termde.Core.Views;

/**
* <summary>
* Contributes the find bar's commands, their default and standard preset key bindings, and
* their menu items. The default bindings apply while the keyboard is in the bar
* (<see cref="Workbench.FindFocusKey"/>), so they come before the editor's own; their
* contributor is registered after the menus', so Alt+W and Alt+R toggle there rather than open
* the Workspace and Run menus.
* </summary>
* <param name="workbench">The workbench whose find bar they work.</param>
*/
public sealed class FindCommands(Workbench workbench) : ICommandContributor, IKeyBindingContributor, IPresetKeyBindingContributor, IMenuContributor
{
    /** <summary>Opens the find bar with the keyboard in it.</summary> */
    public const string OpenId = "find.open";

    /** <summary>Opens the find bar with the replacement's row.</summary> */
    public const string OpenReplaceId = "find.openReplace";

    /** <summary>Selects the next match.</summary> */
    public const string NextId = "find.next";

    /** <summary>Selects the previous match.</summary> */
    public const string PreviousId = "find.previous";

    /** <summary>Closes the find bar.</summary> */
    public const string CloseId = "find.close";

    /** <summary>Moves the keyboard to the next part of the find bar.</summary> */
    public const string FocusNextId = "find.focusNext";

    /** <summary>Moves the keyboard to the previous part of the find bar.</summary> */
    public const string FocusPreviousId = "find.focusPrevious";

    /** <summary>Turns Match Case on or off.</summary> */
    public const string ToggleMatchCaseId = "find.toggleMatchCase";

    /** <summary>Turns Whole Word on or off.</summary> */
    public const string ToggleWholeWordId = "find.toggleWholeWord";

    /** <summary>Turns Regular Expression on or off.</summary> */
    public const string ToggleRegexId = "find.toggleRegex";

    /** <summary>Replaces the selected match and selects the next.</summary> */
    public const string ReplaceId = "find.replace";

    /** <summary>Replaces every match.</summary> */
    public const string ReplaceAllId = "find.replaceAll";

    /** <summary>Moves the cursor in a find bar field one character left.</summary> */
    public const string CursorLeftId = "find.cursorLeft";

    /** <summary>Moves the cursor in a find bar field one character right.</summary> */
    public const string CursorRightId = "find.cursorRight";

    /** <summary>Moves the cursor in a find bar field to its start.</summary> */
    public const string CursorStartId = "find.cursorStart";

    /** <summary>Moves the cursor in a find bar field to its end.</summary> */
    public const string CursorEndId = "find.cursorEnd";

    /** <summary>Deletes the character before the cursor in a find bar field.</summary> */
    public const string DeleteLeftId = "find.deleteLeft";

    /** <summary>Deletes the character after the cursor in a find bar field.</summary> */
    public const string DeleteRightId = "find.deleteRight";

    /** <summary>The category the commands show under.</summary> */
    private const string Category = "Find";

    /** <summary>The keyboard is in the find bar.</summary> */
    private const string FindFocus = Workbench.FindFocusKey;

    /** <summary>The keyboard is in one of the find bar's fields.</summary> */
    private const string FieldFocus = Workbench.FindFieldFocusKey;

    /** <summary>The find bar shows.</summary> */
    private const string FindOpen = Workbench.FindOpenKey;

    /** <summary>The keyboard is in the editor's text or in the find bar: where finding applies.</summary> */
    private const string Finding = $"{Workbench.EditorTextFocusKey} || {FindFocus}";

    /** <summary>The toggles, with their titles, parts, and the Alt keys VS Code gives them.</summary> */
    private static readonly (string Id, string Title, FindBarPart Part, string AltKeys)[] Toggles =
    [
        (ToggleMatchCaseId, "Toggle Match Case", FindBarPart.MatchCase, "alt+c"),
        (ToggleWholeWordId, "Toggle Whole Word", FindBarPart.WholeWord, "alt+w"),
        (ToggleRegexId, "Toggle Regular Expression", FindBarPart.Regex, "alt+r"),
    ];

    /** <inheritdoc/> */
    public IEnumerable<CommandDefinition> GetCommands()
    {
        yield return Command(OpenId, "Find", Finding, () => workbench.OpenFind(replace: false));
        yield return Command(OpenReplaceId, "Replace", Finding, () => workbench.OpenFind(replace: true));
        yield return Command(NextId, "Find Next", Finding, () => workbench.FindNextMatch());
        yield return Command(PreviousId, "Find Previous", Finding, () => workbench.FindNextMatch(backward: true));
        yield return Command(CloseId, "Close Find", FindOpen, () => workbench.CloseFind());
        yield return Command(FocusNextId, "Focus Next Part", FindFocus, () => workbench.MoveFindFocus(1));
        yield return Command(FocusPreviousId, "Focus Previous Part", FindFocus, () => workbench.MoveFindFocus(-1));
        foreach ((string id, string title, FindBarPart part, string _) in Toggles)
        {
            yield return Command(id, title, FindOpen, () => workbench.ToggleFind(part));
        }

        yield return Command(ReplaceId, "Replace Match", FindOpen, () => workbench.ReplaceMatch());
        yield return Command(ReplaceAllId, "Replace All", FindOpen, () => workbench.ReplaceAllMatches() > 0);
        yield return Command(CursorLeftId, "Cursor Left", FieldFocus, () => workbench.EditFindText(TextFieldEdit.CursorLeft));
        yield return Command(CursorRightId, "Cursor Right", FieldFocus, () => workbench.EditFindText(TextFieldEdit.CursorRight));
        yield return Command(CursorStartId, "Cursor to Start", FieldFocus, () => workbench.EditFindText(TextFieldEdit.CursorStart));
        yield return Command(CursorEndId, "Cursor to End", FieldFocus, () => workbench.EditFindText(TextFieldEdit.CursorEnd));
        yield return Command(DeleteLeftId, "Delete Left", FieldFocus, () => workbench.EditFindText(TextFieldEdit.DeleteLeft));
        yield return Command(DeleteRightId, "Delete Right", FieldFocus, () => workbench.EditFindText(TextFieldEdit.DeleteRight));
    }

    /** <inheritdoc/> */
    public IEnumerable<KeyBindingDefinition> GetKeyBindings()
    {
        yield return Binding("escape", CloseId, FindFocus);
        yield return Binding("tab", FocusNextId, FindFocus);
        yield return Binding("shift+tab", FocusPreviousId, FindFocus);

        // Enter in the query finds the next match, and in the replacement replaces, as in VS Code
        yield return Binding("enter", NextId, PartIs(FindBarPart.Query));
        yield return Binding("enter", ReplaceId, PartIs(FindBarPart.Replacement));

        // Enter and Space press the toggle or button the keyboard is on
        foreach ((string id, string _, FindBarPart part, string altKeys) in Toggles)
        {
            yield return Binding("enter", id, PartIs(part));
            yield return Binding("space", id, PartIs(part));
            yield return Binding(altKeys, id, FindFocus);
        }

        yield return Binding("enter", ReplaceId, PartIs(FindBarPart.Replace));
        yield return Binding("space", ReplaceId, PartIs(FindBarPart.Replace));
        yield return Binding("enter", ReplaceAllId, PartIs(FindBarPart.ReplaceAll));
        yield return Binding("space", ReplaceAllId, PartIs(FindBarPart.ReplaceAll));

        // In a field the arrows move the cursor; the characters typed have no bindings, and go in the field
        yield return Binding("left", CursorLeftId, FieldFocus);
        yield return Binding("right", CursorRightId, FieldFocus);
        yield return Binding("home", CursorStartId, FieldFocus);
        yield return Binding("end", CursorEndId, FieldFocus);
        yield return Binding("backspace", DeleteLeftId, FieldFocus);
        yield return Binding("delete", DeleteRightId, FieldFocus);
    }

    /** <inheritdoc/> */
    public IEnumerable<KeyBindingDefinition> GetKeyBindings(string preset)
    {
        yield return Binding("f3", NextId, Finding);
        yield return Binding("shift+f3", PreviousId, Finding);
        if (preset == KeymapPresets.Vim)
        {
            // Only from Normal mode: in the others Escape goes back to it first
            yield return Binding("escape", CloseId, $"{Workbench.EditorTextFocusKey} && {FindOpen} && {VimContextKeys.State} == normal");
            yield break;
        }

        yield return Binding("ctrl+f", OpenId, Finding);
        yield return Binding("ctrl+h", OpenReplaceId, Finding);

        // Escape in the editor closes the bar before it cancels the selection: this contributor's bindings come after the editor's
        yield return Binding("escape", CloseId, $"{Workbench.EditorTextFocusKey} && {FindOpen}");
    }

    /** <inheritdoc/> */
    public IEnumerable<MenuItemDefinition> GetMenuItems()
    {
        yield return new MenuItemDefinition { Menu = Menus.Edit, Command = OpenId, Group = 50, Order = 100 };
        yield return new MenuItemDefinition { Menu = Menus.Edit, Command = OpenReplaceId, Group = 50, Order = 200 };
        yield return new MenuItemDefinition { Menu = Menus.Edit, Command = NextId, Group = 50, Order = 300 };
        yield return new MenuItemDefinition { Menu = Menus.Edit, Command = PreviousId, Group = 50, Order = 400 };
    }

    /**
    * <summary>
    * The condition that the keyboard is on a part of the find bar.
    * </summary>
    * <param name="part">The part.</param>
    * <returns>The condition.</returns>
    */
    private static string PartIs(FindBarPart part)
    {
        return $"{FindFocus} && {Workbench.FindPartKey} == {FindBar.PartIds[part]}";
    }

    /**
    * <summary>
    * Makes a find command.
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
            Handler = CommandDefinition.Run(_ => run()),
        };
    }

    /**
    * <summary>
    * Makes a key binding.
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

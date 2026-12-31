/**
* CodeCommands.cs
* Author: Eric Hooks, 2026
* Purpose: The commands that find a way around code and change it, with their keys and menu.
*/

using Termde.Core.Views;
using Termde.Core.Vim;
using Termde.Sdk.Commands;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Navigation;
using Termde.Sdk.Views;

namespace Termde.Core.Navigation;

/**
* <summary>
* The commands for the code at the cursor.
* </summary>
* <param name="navigation">Goes to places, and changes code.</param>
* <param name="notes">Shows notes on it.</param>
* <param name="workbench">Shows the notes' box.</param>
*/
public sealed class CodeCommands(CodeNavigation navigation, CodeNotes notes, Workbench workbench) : ICommandContributor, IKeyBindingContributor, IPresetKeyBindingContributor, IMenuContributor
{
    /** <summary>The id of the command that shows what a name means.</summary> */
    public const string HoverId = "code.showInfo";

    /** <summary>The id of the command that shows how a call is written.</summary> */
    public const string SignaturesId = "code.showParameters";

    /** <summary>The id of the command that goes to a definition.</summary> */
    public const string DefinitionId = "code.goToDefinition";

    /** <summary>The id of the command that goes to a declaration.</summary> */
    public const string DeclarationId = "code.goToDeclaration";

    /** <summary>The id of the command that goes to the definition of a type.</summary> */
    public const string TypeDefinitionId = "code.goToTypeDefinition";

    /** <summary>The id of the command that goes to an implementation.</summary> */
    public const string ImplementationId = "code.goToImplementation";

    /** <summary>The id of the command that lists where a name is used.</summary> */
    public const string ReferencesId = "code.findReferences";

    /** <summary>The id of the command that goes back.</summary> */
    public const string BackId = "code.goBack";

    /** <summary>The id of the command that goes forward again.</summary> */
    public const string ForwardId = "code.goForward";

    /** <summary>The id of the command that renames.</summary> */
    public const string RenameId = "code.rename";

    /** <summary>The id of the command that lays a file out.</summary> */
    public const string FormatId = "code.format";

    /** <summary>The id of the command that lists fixes and refactorings.</summary> */
    public const string ActionsId = "code.showActions";

    /** <summary>The id of the command that lists what a file declares.</summary> */
    public const string OutlineId = "code.showOutline";

    /** <summary>The id of the command that closes the note.</summary> */
    public const string CloseNoteId = "code.closeInfo";

    /** <summary>The id of the command that scrolls the note down.</summary> */
    public const string NoteDownId = "code.infoPageDown";

    /** <summary>The id of the command that scrolls the note up.</summary> */
    public const string NoteUpId = "code.infoPageUp";

    /** <summary>The commands' category.</summary> */
    private const string Category = "Code";

    /** <summary>While text is edited.</summary> */
    private const string InText = Workbench.EditorTextFocusKey;

    /** <summary>In Vim's Normal mode.</summary> */
    private const string InNormal = $"{InText} && {VimContextKeys.State} == normal";

    /** <inheritdoc/> */
    public IEnumerable<CommandDefinition> GetCommands()
    {
        yield return Command(HoverId, "Show Info", InText, notes.ShowHoverAsync);
        yield return Command(SignaturesId, "Show Parameters, or Next Overload", InText, _ => Run(notes.ShowSignatures));
        yield return Command(DefinitionId, "Go to Definition", InText, token => navigation.GoToAsync(CodeFeature.Definition, token));
        yield return Command(DeclarationId, "Go to Declaration", InText, token => navigation.GoToAsync(CodeFeature.Declaration, token));
        yield return Command(TypeDefinitionId, "Go to Type Definition", InText, token => navigation.GoToAsync(CodeFeature.TypeDefinition, token));
        yield return Command(ImplementationId, "Go to Implementation", InText, token => navigation.GoToAsync(CodeFeature.Implementation, token));
        yield return Command(ReferencesId, "Find References", InText, navigation.FindReferencesAsync);
        yield return Command(BackId, "Go Back", null, _ => Run(() => navigation.Step(back: true)));
        yield return Command(ForwardId, "Go Forward", null, _ => Run(() => navigation.Step(back: false)));
        yield return Command(RenameId, "Rename...", InText, navigation.RenameAsync);
        yield return Command(FormatId, "Format File or Selection", InText, navigation.FormatAsync);
        yield return Command(ActionsId, "Code Actions...", InText, navigation.ShowActionsAsync);
        yield return Command(OutlineId, "Outline...", InText, navigation.ShowOutlineAsync);
        yield return Command(CloseNoteId, "Close Info", CodeNotes.OpenKey, _ => Run(notes.Close));
        yield return Command(NoteDownId, "Info: Page Down", CodeNotes.OpenKey, _ => Run(() => Scroll(1)));
        yield return Command(NoteUpId, "Info: Page Up", CodeNotes.OpenKey, _ => Run(() => Scroll(-1)));
    }

    /** <inheritdoc/> */
    public IEnumerable<KeyBindingDefinition> GetKeyBindings()
    {
        yield return Binding("ctrl+k h", HoverId, InText);
        yield return Binding("ctrl+k s", SignaturesId, InText);
        yield return Binding("f12", DefinitionId, InText);
        yield return Binding("ctrl+f12", ImplementationId, InText);
        yield return Binding("shift+f12", ReferencesId, InText);
        yield return Binding("ctrl+k b", BackId, null);
        yield return Binding("ctrl+k n", ForwardId, null);
        yield return Binding("f2", RenameId, InText);
        yield return Binding("ctrl+k f", FormatId, InText);
        yield return Binding("ctrl+k a", ActionsId, InText);
        yield return Binding("ctrl+k o", OutlineId, InText);
    }

    /** <inheritdoc/> */
    public IEnumerable<KeyBindingDefinition> GetKeyBindings(string preset)
    {
        if (preset is not (KeymapPresets.Standard or KeymapPresets.Vim))
        {
            yield break;
        }

        if (preset == KeymapPresets.Vim)
        {
            yield return Binding("K", HoverId, InNormal);
            yield return Binding("g d", DefinitionId, InNormal);
            yield return Binding("g D", DeclarationId, InNormal);
            yield return Binding("g y", TypeDefinitionId, InNormal);
            yield return Binding("g r", ReferencesId, InNormal);
            yield return Binding("g O", OutlineId, InNormal);
            yield return Binding("ctrl+f", NoteDownId, CodeNotes.HoverKey);
            yield return Binding("ctrl+b", NoteUpId, CodeNotes.HoverKey);
        }

        yield return Binding("pagedown", NoteDownId, CodeNotes.HoverKey);
        yield return Binding("pageup", NoteUpId, CodeNotes.HoverKey);

        // Vim's Escape also leaves Insert mode, which closes how a call is written
        yield return Binding("escape", CloseNoteId, preset == KeymapPresets.Vim ? CodeNotes.HoverKey : CodeNotes.OpenKey);
    }

    /** <inheritdoc/> */
    public IEnumerable<MenuItemDefinition> GetMenuItems()
    {
        string[][] groups = [[DefinitionId, DeclarationId, TypeDefinitionId, ImplementationId, ReferencesId, OutlineId], [BackId, ForwardId], [HoverId, SignaturesId], [RenameId, ActionsId, FormatId]];
        for (int group = 0; group < groups.Length; group++)
        {
            for (int order = 0; order < groups[group].Length; order++)
            {
                string id = groups[group][order];
                yield return new MenuItemDefinition { Menu = Menus.Code, Command = id, Title = id == SignaturesId ? "Show Parameters" : null, Group = (group + 1) * 10, Order = (order + 1) * 100 };
            }
        }
    }

    /**
    * <summary>
    * Scrolls the note by what is in view.
    * </summary>
    * <param name="pages">How many times, back when negative.</param>
    */
    private void Scroll(int pages)
    {
        workbench.ScrollNote(pages * Math.Max(1, (workbench.Current.Note?.Lines.Count ?? 1) - 1));
    }

    /**
    * <summary>
    * Does something at once.
    * </summary>
    * <param name="action">What.</param>
    * <returns>A completed task.</returns>
    */
    private static Task Run(Action action)
    {
        action();
        return Task.CompletedTask;
    }

    /**
    * <summary>
    * Makes a command.
    * </summary>
    * <param name="id">Its id.</param>
    * <param name="title">Its title.</param>
    * <param name="when">When it applies; null for always.</param>
    * <param name="run">What it does.</param>
    * <returns>The command.</returns>
    */
    private static CommandDefinition Command(string id, string title, string? when, Func<CancellationToken, Task> run)
    {
        return new CommandDefinition { Id = id, Title = title, Category = Category, Enablement = when, Handler = (_, cancellationToken) => new ValueTask(run(cancellationToken)) };
    }

    /**
    * <summary>
    * Makes a key binding.
    * </summary>
    * <param name="keys">The keys.</param>
    * <param name="command">The command.</param>
    * <param name="when">When it applies; null for always.</param>
    * <returns>The binding.</returns>
    */
    private static KeyBindingDefinition Binding(string keys, string command, string? when)
    {
        return new KeyBindingDefinition { Keys = keys, Command = command, When = when };
    }
}

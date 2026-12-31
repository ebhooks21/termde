/**
* VimCommands.cs
* Author: Eric Hooks, 2026
* Purpose: Vim mode as commands: turning it on and off (also in the View menu), its motions,
* operators, text objects, and scrolling, the ways into its other modes and back, the changes
* that are not operators, undo, redo, and ., with the keys the preset vim binds them to.
*/

using Termde.Core.Configuration;
using Termde.Core.Editors;
using Termde.Core.Keymaps;
using Termde.Core.Views;
using Termde.Sdk.Commands;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Text;
using Termde.Sdk.Views;

namespace Termde.Core.Vim;

/**
* <summary>
* Contributes Vim mode's commands, their keys in the preset <see cref="KeymapPresets.Vim"/>,
* and View > Vim Mode.
* </summary>
* <param name="engine">Does what the commands say.</param>
* <param name="workbench">Shows that Vim mode was turned on or off.</param>
* <param name="settings">Writes the preset.</param>
*/
public sealed class VimCommands(VimEngine engine, IWorkbench workbench, SettingChanger settings) : ICommandContributor, IPresetKeyBindingContributor, IMenuContributor
{
    /** <summary>The command that turns Vim mode on or off.</summary> */
    public const string ToggleId = "view.toggleVimMode";

    /** <summary>The command that goes back to Normal mode.</summary> */
    public const string EscapeId = "vim.escape";

    /** <summary>What the messages about Vim mode come from, and the category of its commands.</summary> */
    private const string Category = "Vim";

    /** <summary>The command that runs or searches for what is typed in the command line.</summary> */
    public const string AcceptLineId = "vim.lineAccept";

    /** <summary>When the command line can take keys: an editor has the focus, or the editor area without one, where files are opened from too.</summary> */
    private const string Focus = $"({Workbench.EditorTextFocusKey} || ({Workbench.EditorFocusKey} && !{Workbench.ActiveEditorKey}))";

    /** <summary>When Escape is Vim's: an editor has the focus, and Vim mode is on, or a line is typed.</summary> */
    private const string InEditor = $"({Workbench.EditorTextFocusKey} && {VimContextKeys.IsOn}) || {InLine} || {AwaitsCharacter}";

    /** <summary>When motions and operators apply.</summary> */
    private const string TakesCommands = $"{Workbench.EditorTextFocusKey} && {VimContextKeys.TakesCommands}";

    /** <summary>When the commands only of Normal mode apply.</summary> */
    private const string InNormal = $"{Workbench.EditorTextFocusKey} && {VimContextKeys.State} == normal";

    /** <summary>When the commands on a Visual selection apply.</summary> */
    private const string InVisual = $"{Workbench.EditorTextFocusKey} && {VimContextKeys.IsVisual}";

    /** <summary>When the commands of Normal mode that also work from a Visual one apply.</summary> */
    private const string InNormalOrVisual = $"{Workbench.EditorTextFocusKey} && ({VimContextKeys.State} == normal || {VimContextKeys.IsVisual})";

    /** <summary>When Backspace goes back in Replace mode.</summary> */
    private const string InReplace = $"{Workbench.EditorTextFocusKey} && {VimContextKeys.State} == replace";

    /** <summary>When keys type text.</summary> */
    private const string InTyping = $"{Workbench.EditorTextFocusKey} && ({VimContextKeys.State} == insert || {VimContextKeys.State} == replace)";

    /** <summary>When a command waits for a character.</summary> */
    private const string AwaitsCharacter = $"{Focus} && {VimContextKeys.State} == {VimModes.WaitingForCharacter}";

    /** <summary>When a search is typed.</summary> */
    private const string InSearch = $"{Workbench.EditorTextFocusKey} && {VimContextKeys.State} == {VimModes.TypingSearch}";

    /** <summary>When a command is typed.</summary> */
    private const string InCommand = $"{Focus} && {VimContextKeys.State} == {VimModes.TypingCommand}";

    /** <summary>When either is typed.</summary> */
    private const string InLine = $"{Focus} && ({VimContextKeys.State} == {VimModes.TypingSearch} || {VimContextKeys.State} == {VimModes.TypingCommand})";

    /** <summary>When a command can be typed: where the commands of Normal mode that also work from a Visual one apply, or with no editor open.</summary> */
    private const string OpensLine = $"{Focus} && ({VimContextKeys.State} == normal || {VimContextKeys.IsVisual})";

    /** <summary>When an operator waits for the text it acts on.</summary> */
    private const string OperatorWaits = $"{Workbench.EditorTextFocusKey} && {VimContextKeys.State} == operatorPending";

    /** <summary>When a text object can be named.</summary> */
    private const string TakesObjects = $"{Workbench.EditorTextFocusKey} && ({VimContextKeys.State} == operatorPending || {VimContextKeys.IsVisual})";

    /** <summary>When 0 is the motion, not a digit of a count.</summary> */
    private const string WithoutCount = $"{TakesCommands} && !{VimContextKeys.HasCount}";

    /** <summary>The keys that are bound in every preset, or edit, and are no character to find.</summary> */
    private static readonly string[] NotCharacters = ["backspace", "delete", "shift+tab", "left", "right", "up", "down", "home", "end", "pageup", "pagedown", "ctrl+home", "ctrl+end"];

    /** <summary>How long the status bar says that Vim mode was turned on or off.</summary> */
    private static readonly TimeSpan MessageDuration = TimeSpan.FromSeconds(5);

    /** <summary>The commands besides the motions and operators: id, title, when they apply, keys, and what they do.</summary> */
    private readonly (string Id, string Title, string When, string[] Keys, Action Run)[] _commands =
    [
        (EscapeId, "Normal Mode", InEditor, ["escape", "ctrl+c"], engine.Escape),
        ("vim.insertBefore", "Insert Before Cursor", InNormal, ["i", "insert"], () => engine.Insert(VimInsertPlace.Before)),
        ("vim.insertAfter", "Insert After Cursor", InNormal, ["a"], () => engine.Insert(VimInsertPlace.After)),
        ("vim.insertAtLineStart", "Insert at Line Start", InNormal, ["I"], () => engine.Insert(VimInsertPlace.LineStart)),
        ("vim.insertAtLineEnd", "Insert at Line End", InNormal, ["A"], () => engine.Insert(VimInsertPlace.LineEnd)),
        ("vim.openLineBelow", "Insert on New Line Below", InNormal, ["o"], () => engine.Insert(VimInsertPlace.LineBelow)),
        ("vim.openLineAbove", "Insert on New Line Above", InNormal, ["O"], () => engine.Insert(VimInsertPlace.LineAbove)),
        ("vim.insertBeforeSelection", "Insert Before Selection", InVisual, ["I"], () => engine.InsertAtSelection(after: false)),
        ("vim.insertAfterSelection", "Insert After Selection", InVisual, ["A"], () => engine.InsertAtSelection(after: true)),
        ("vim.replaceMode", "Replace Mode", InNormal, ["R"], engine.Replace),
        ("vim.backInReplace", "Put Back Replaced Character", InReplace, ["backspace"], engine.BackInReplace),
        ("vim.deleteWordBefore", "Delete Word Before Cursor While Typing", InTyping, ["ctrl+w"], () => engine.EraseBack(toLineStart: false)),
        ("vim.deleteTyped", "Delete What Was Typed in Line", InTyping, ["ctrl+u"], () => engine.EraseBack(toLineStart: true)),
        ("vim.insertRegister", "Insert Register While Typing", InTyping, ["ctrl+r"], engine.InsertRegister),
        ("vim.runOneCommand", "Run One Command While Typing", InTyping, ["ctrl+o"], engine.RunOneCommand),
        ("vim.completeNext", "Complete Word From Those After", InTyping, ["ctrl+n"], () => engine.Complete(backward: false)),
        ("vim.completePrevious", "Complete Word From Those Before", InTyping, ["ctrl+p"], () => engine.Complete(backward: true)),
        ("vim.insertFromBelow", "Insert Character From Line Below, or Undo Completion", InTyping, ["ctrl+e"], () => engine.InsertFromLine(above: false)),
        ("vim.insertFromAbove", "Insert Character From Line Above, or Accept Completion", InTyping, ["ctrl+y"], () => engine.InsertFromLine(above: true)),
        ("vim.visual", "Visual Mode", InNormalOrVisual, ["v"], () => engine.Select(SelectionKind.Character)),
        ("vim.visualLine", "Visual Line Mode", InNormalOrVisual, ["V"], () => engine.Select(SelectionKind.Line)),
        ("vim.visualBlock", "Visual Block Mode", InNormalOrVisual, ["ctrl+v"], () => engine.Select(SelectionKind.Block)),
        ("vim.otherEnd", "Other End of Selection", InVisual, ["o"], () => engine.SwapEnds(sameLine: false)),
        ("vim.otherSide", "Other Side of Block", InVisual, ["O"], () => engine.SwapEnds(sameLine: true)),
        ("vim.deleteCharacter", "Delete Character", TakesCommands, ["x", "delete"], engine.DeleteCharacters),
        ("vim.findCharacter", "Find Character in Line", TakesCommands, ["f"], () => engine.Find(new VimFind(Backward: false, Till: false))),
        ("vim.findCharacterBack", "Find Character Back in Line", TakesCommands, ["F"], () => engine.Find(new VimFind(Backward: true, Till: false))),
        ("vim.tillCharacter", "Till Character in Line", TakesCommands, ["t"], () => engine.Find(new VimFind(Backward: false, Till: true))),
        ("vim.tillCharacterBack", "Till Character Back in Line", TakesCommands, ["T"], () => engine.Find(new VimFind(Backward: true, Till: true))),
        ("vim.findAgain", "Find Character Again", TakesCommands, [";"], () => engine.FindAgain(opposite: false)),
        ("vim.findAgainBack", "Find Character Again, Other Way", TakesCommands, [","], () => engine.FindAgain(opposite: true)),
        ("vim.commandLine", "Command Line", OpensLine, [":"], engine.OpenCommandLine),
        ("vim.searchForward", "Search", TakesCommands, ["/"], () => engine.Search(backward: false)),
        ("vim.searchBackward", "Search Back", TakesCommands, ["?"], () => engine.Search(backward: true)),
        ("vim.searchAgain", "Search Again", TakesCommands, ["n"], () => engine.SearchAgain(opposite: false)),
        ("vim.searchAgainBack", "Search Again, Other Way", TakesCommands, ["N"], () => engine.SearchAgain(opposite: true)),
        ("vim.searchWord", "Search for Word at Cursor", TakesCommands, ["*"], () => engine.SearchWord(backward: false, whole: true)),
        ("vim.searchWordBack", "Search Back for Word at Cursor", TakesCommands, ["#"], () => engine.SearchWord(backward: true, whole: true)),
        ("vim.searchPart", "Search for Word at Cursor, Also in Words", TakesCommands, ["g *"], () => engine.SearchWord(backward: false, whole: false)),
        ("vim.searchPartBack", "Search Back for Word at Cursor, Also in Words", TakesCommands, ["g #"], () => engine.SearchWord(backward: true, whole: false)),
        ("vim.searchNextFound", "Show Next Match", InSearch, ["tab", "ctrl+g"], () => engine.StepFound(back: false)),
        ("vim.searchPreviousFound", "Show Previous Match", InSearch, ["shift+tab", "ctrl+t"], () => engine.StepFound(back: true)),
        ("vim.completeLine", "Command Line: Complete, or Next Completion", InCommand, ["tab"], () => engine.CompleteLine(back: false)),
        ("vim.completeLineBack", "Command Line: Complete, or Previous Completion", InCommand, ["shift+tab"], () => engine.CompleteLine(back: true)),
        ("vim.lineOlder", "Command Line: Older Entry", InLine, ["up", "pageup", "ctrl+p"], () => engine.StepHistory(older: true)),
        ("vim.lineNewer", "Command Line: Newer Entry", InLine, ["down", "pagedown", "ctrl+n"], () => engine.StepHistory(older: false)),
        ("vim.lineCursorLeft", "Command Line: Cursor Left", InLine, ["left"], () => engine.EditTyped(VimLineEdit.Left)),
        ("vim.lineCursorRight", "Command Line: Cursor Right", InLine, ["right"], () => engine.EditTyped(VimLineEdit.Right)),
        ("vim.lineCursorStart", "Command Line: Cursor to Start", InLine, ["home", "ctrl+home", "ctrl+b"], () => engine.EditTyped(VimLineEdit.Start)),
        ("vim.lineCursorEnd", "Command Line: Cursor to End", InLine, ["end", "ctrl+end", "ctrl+e"], () => engine.EditTyped(VimLineEdit.End)),
        ("vim.lineDeleteLeft", "Command Line: Delete Left", InLine, ["backspace"], engine.BackInLine),
        ("vim.lineDeleteRight", "Command Line: Delete Right", InLine, ["delete"], () => engine.EditTyped(VimLineEdit.DeleteRight)),
        ("vim.lineDeleteWord", "Command Line: Delete Word Left", InLine, ["ctrl+w"], () => engine.EditTyped(VimLineEdit.DeleteWord)),
        ("vim.lineDeleteToStart", "Command Line: Delete to Start", InLine, ["ctrl+u"], () => engine.EditTyped(VimLineEdit.DeleteToStart)),
        ("vim.lineInsertRegister", "Command Line: Insert Register", InLine, ["ctrl+r"], engine.AwaitRegisterInLine),
        ("vim.takeTab", "Take Tab as Character", AwaitsCharacter, ["tab"], () => engine.TakeCharacter("\t")),
        ("vim.takeEnter", "Take Enter as Character", AwaitsCharacter, ["enter"], () => engine.TakeCharacter("\n")),
        ("vim.innerObject", "Inside Text Object", TakesObjects, ["i"], () => engine.SelectObject(around: false)),
        ("vim.aroundObject", "Around Text Object", TakesObjects, ["a"], () => engine.SelectObject(around: true)),
        ("vim.putAfter", "Put After Cursor", InNormalOrVisual, ["p"], () => engine.Put(after: true)),
        ("vim.putBefore", "Put Before Cursor", InNormalOrVisual, ["P"], () => engine.Put(after: false)),
        ("vim.recordMacro", "Record Macro, or Stop", InNormalOrVisual, ["q"], engine.Record),
        ("vim.playMacro", "Play Macro", InNormalOrVisual, ["@"], engine.PlayRegister),
        ("vim.setMark", "Set Mark", InNormalOrVisual, ["m"], engine.SetMark),
        ("vim.goToMarkLine", "To Line of Mark", TakesCommands, ["'"], () => engine.GoToMark(byLine: true)),
        ("vim.goToMark", "To Mark", TakesCommands, ["`"], () => engine.GoToMark(byLine: false)),
        ("vim.jumpBack", "Jump Back", InNormal, ["ctrl+o"], () => engine.Jump(back: true)),
        ("vim.jumpForward", "Jump Forward", InNormal, ["tab", "ctrl+i"], () => engine.Jump(back: false)),
        ("vim.selectAgain", "Select Again", InNormalOrVisual, ["g v"], engine.SelectAgain),
        ("vim.replaceCharacter", "Replace Character", InNormalOrVisual, ["r"], engine.ReplaceCharacter),
        ("vim.swapCharacterCase", "Swap Case of Character", InNormal, ["~"], engine.SwapCase),
        ("vim.joinLines", "Join Lines", InNormalOrVisual, ["J"], () => engine.JoinLines(spaces: true)),
        ("vim.joinLinesAsTheyAre", "Join Lines Without Spaces", InNormalOrVisual, ["g J"], () => engine.JoinLines(spaces: false)),
        ("vim.deleteCharacterBefore", "Delete Character Before Cursor", InNormal, ["X"], () => engine.Operate(VimOperators.Delete, VimMotions.Left)),
        ("vim.deleteToLineEnd", "Delete to Line End", InNormal, ["D"], () => engine.Operate(VimOperators.Delete, VimMotions.LineEnd)),
        ("vim.changeToLineEnd", "Change to Line End", InNormal, ["C"], () => engine.Operate(VimOperators.Change, VimMotions.LineEnd)),
        ("vim.yankLine", "Yank Line", InNormal, ["Y"], () => engine.Operate(VimOperators.Yank, null)),
        ("vim.changeCharacter", "Change Character", InNormal, ["s"], () => engine.Operate(VimOperators.Change, VimMotions.Right)),
        ("vim.changeLine", "Change Line", InNormal, ["S"], () => engine.Operate(VimOperators.Change, null)),
        ("vim.changeSelection", "Change Selection", InVisual, ["s"], () => engine.Operate(VimOperators.Change)),
        ("vim.deleteSelectedLines", "Delete Selected Lines", InVisual, ["X"], () => engine.OperateOnSelectedLines(VimOperators.Delete, takesBlock: true, toLineEnd: false)),
        ("vim.deleteSelectionToLineEnd", "Delete Selected Lines or Block to Line End", InVisual, ["D"], () => engine.OperateOnSelectedLines(VimOperators.Delete, takesBlock: true, toLineEnd: true)),
        ("vim.changeSelectionToLineEnd", "Change Selected Lines or Block to Line End", InVisual, ["C"], () => engine.OperateOnSelectedLines(VimOperators.Change, takesBlock: true, toLineEnd: true)),
        ("vim.changeSelectedLines", "Change Selected Lines", InVisual, ["S", "R"], () => engine.OperateOnSelectedLines(VimOperators.Change, takesBlock: false, toLineEnd: false)),
        ("vim.yankSelectedLines", "Yank Selected Lines", InVisual, ["Y"], () => engine.OperateOnSelectedLines(VimOperators.Yank, takesBlock: true, toLineEnd: false)),
        ("vim.cancelCharacter", "Cancel Waiting for Character", AwaitsCharacter, NotCharacters, engine.CancelCharacter),
        ("vim.scrollHalfPageDown", "Scroll Down Half a Page", TakesCommands, ["ctrl+d"], () => engine.ScrollHalfPage(up: false)),
        ("vim.scrollHalfPageUp", "Scroll Up Half a Page", TakesCommands, ["ctrl+u"], () => engine.ScrollHalfPage(up: true)),
        ("vim.scrollPageDown", "Scroll Down a Page", TakesCommands, ["ctrl+f", "pagedown"], () => engine.ScrollPage(up: false)),
        ("vim.scrollPageUp", "Scroll Up a Page", TakesCommands, ["ctrl+b", "pageup"], () => engine.ScrollPage(up: true)),
        ("vim.scrollCursorToTop", "Scroll Cursor's Line to Top", TakesCommands, ["z t"], () => engine.ScrollCursorTo(ViewPlace.Top)),
        ("vim.scrollCursorToMiddle", "Scroll Cursor's Line to Middle", TakesCommands, ["z z"], () => engine.ScrollCursorTo(ViewPlace.Middle)),
        ("vim.scrollCursorToBottom", "Scroll Cursor's Line to Bottom", TakesCommands, ["z b"], () => engine.ScrollCursorTo(ViewPlace.Bottom)),
        ("vim.undo", "Undo", InNormal, ["u"], () => engine.Undo(redo: false)),
        ("vim.redo", "Redo", InNormal, ["ctrl+r"], () => engine.Undo(redo: true)),
        ("vim.repeat", "Repeat Last Change", InNormal, ["."], engine.Repeat),
        ("vim.substituteAgain", "Repeat Last Substitution", InNormal, ["&"], () => _ = engine.SubstituteAgainAsync(everywhere: false)),
        ("vim.substituteAgainEverywhere", "Repeat Last Substitution in Whole File", InNormal, ["g &"], () => _ = engine.SubstituteAgainAsync(everywhere: true)),
        ("vim.saveAndClose", "Save and Close", InNormal, ["Z Z"], () => _ = engine.RunLineAsync(_ => "x")),
        ("vim.closeWithoutSaving", "Close Without Saving", InNormal, ["Z Q"], () => _ = engine.RunLineAsync(_ => "q!")),
    ];

    /** <inheritdoc/> */
    public IEnumerable<CommandDefinition> GetCommands()
    {
        yield return new CommandDefinition
        {
            Id = ToggleId,
            Title = "Toggle Vim Mode",
            Category = "View",
            Handler = (_, cancellationToken) => new ValueTask(ToggleAsync(cancellationToken)),
        };

        yield return new CommandDefinition
        {
            Id = AcceptLineId,
            Title = "Command Line: Run or Search",
            Category = Category,
            Enablement = InLine,
            Handler = (_, _) => new ValueTask(engine.AcceptLineAsync()),
        };

        foreach (VimMotion motion in VimMotions.All)
        {
            yield return Command(motion.Id, motion.Title, TakesCommands, () => engine.Move(motion));
        }

        foreach (VimOperator action in VimOperators.All)
        {
            yield return Command(action.Id, action.Title, TakesCommands, () => engine.Operate(action));
            if (action.Keys.Length > 1)
            {
                yield return Command(OnLines(action), $"{action.Title} of Line", OperatorWaits, () => engine.OperateOnLines(action));
            }
        }

        foreach ((string id, string title, string when, string[] _, Action run) in _commands)
        {
            yield return Command(id, title, when, run);
        }
    }

    /** <inheritdoc/> */
    public IEnumerable<KeyBindingDefinition> GetKeyBindings(string preset)
    {
        if (preset != KeymapPresets.Vim)
        {
            return [];
        }

        return
        [
            .. VimMotions.All.SelectMany(motion => Bind(motion.Id, motion == VimMotions.LineStart ? WithoutCount : TakesCommands, motion.Keys)),
            .. VimOperators.All.SelectMany(action => Bind(action.Id, TakesCommands, action.Keys)),
            .. VimOperators.All.SelectMany(action => Bind(action.Id, InVisual, action.VisualKeys)),
            .. VimOperators.All.Where(action => action.Keys.Length > 1).SelectMany(action => Bind(OnLines(action), OperatorWaits, action.LastKey)),
            .. Bind(AcceptLineId, InLine, "enter"),
            .. _commands.SelectMany(command => Bind(command.Id, command.When, command.Keys)),
        ];
    }

    /** <inheritdoc/> */
    public IEnumerable<MenuItemDefinition> GetMenuItems()
    {
        // After what the window shows
        yield return new MenuItemDefinition { Menu = Menus.View, Command = ToggleId, Title = "Vim Mode", Group = 20, Order = 500 };
    }

    /**
    * <summary>
    * The command that gives an operator of two keys the cursor's line by its second one, as
    * the u after gu does.
    * </summary>
    * <param name="action">The operator.</param>
    * <returns>The command's id.</returns>
    */
    private static string OnLines(VimOperator action)
    {
        return $"{action.Id}Line";
    }

    /**
    * <summary>
    * Makes one of Vim mode's commands.
    * </summary>
    * <param name="id">Its id.</param>
    * <param name="title">Its title.</param>
    * <param name="when">When it applies.</param>
    * <param name="run">What it does.</param>
    * <returns>The command.</returns>
    */
    private static CommandDefinition Command(string id, string title, string when, Action run)
    {
        return new CommandDefinition
        {
            Id = id,
            Title = title,
            Category = Category,
            Enablement = when,
            Handler = CommandDefinition.Run(_ => run()),
        };
    }

    /**
    * <summary>
    * Binds keys to a command.
    * </summary>
    * <param name="id">The command.</param>
    * <param name="when">When the bindings hold.</param>
    * <param name="keys">The keys.</param>
    * <returns>The bindings.</returns>
    */
    private static IEnumerable<KeyBindingDefinition> Bind(string id, string when, params string[] keys)
    {
        return keys.Select(key => new KeyBindingDefinition { Keys = key, Command = id, When = when });
    }

    /**
    * <summary>
    * Turns Vim mode on, or off again, by writing the preset in the settings, and says so.
    * </summary>
    * <param name="cancellationToken">Cancels the wait for settings written before.</param>
    * <returns>A task that completes when it is done.</returns>
    */
    private async Task ToggleAsync(CancellationToken cancellationToken)
    {
        bool on = !engine.IsOn;
        if (await settings.ChangeAsync(KeymapSettings.Preset, on ? KeymapPresets.Vim : KeymapPresets.Standard, Category, cancellationToken))
        {
            workbench.ShowStatusMessage(on ? "Vim mode is on" : "Vim mode is off", MessageDuration);
        }
    }
}

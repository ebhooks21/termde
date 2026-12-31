/**
* VimMode.cs
* Author: Eric Hooks, 2026
* Purpose: The modes of Vim mode, how the status bar and the cursor show each, and the
* context keys that tell key bindings which one an editor is in.
*/

using Termde.Core.Views;
using Termde.Sdk.Text;
using Termde.Sdk.Views;

namespace Termde.Core.Vim;

/**
* <summary>
* What the keys do in Vim mode.
* </summary>
*/
public enum VimMode
{
    /** <summary>Keys are commands.</summary> */
    Normal,

    /** <summary>An operator, such as d, waits for the motion it acts on.</summary> */
    OperatorPending,

    /** <summary>Keys type text.</summary> */
    Insert,

    /** <summary>Keys type text over the text there is.</summary> */
    Replace,

    /** <summary>Motions select text, by characters.</summary> */
    Visual,

    /** <summary>Motions select whole lines.</summary> */
    VisualLine,

    /** <summary>Motions select a block of cells.</summary> */
    VisualBlock,
}

/**
* <summary>
* The context keys Vim mode keeps up to date, for the conditions of key bindings.
* </summary>
*/
public static class VimContextKeys
{
    /** <summary>Whether Vim mode is on.</summary> */
    public const string IsOn = "vimMode";

    /** <summary>The mode, by the names of <see cref="VimModes.NameOf"/>; "character" while a command waits for a character, such as a register's name; "search" while a search is typed; "commandLine" while a command is; not set while Vim mode is off.</summary> */
    public const string State = "vimState";

    /** <summary>Whether keys are commands: in Normal mode, the Visual modes, and after an operator, unless a command waits for a character or a line is typed in the command line.</summary> */
    public const string TakesCommands = "vimCommands";

    /** <summary>Whether the mode is one of the Visual ones, and keys are commands.</summary> */
    public const string IsVisual = "vimVisual";

    /** <summary>Whether a count is being typed, so 0 is a digit of it.</summary> */
    public const string HasCount = "vimCount";
}

/**
* <summary>
* What the modes are called and how they show.
* </summary>
*/
internal static class VimModes
{
    /** <summary>What the state context key says while a command waits for a character.</summary> */
    public const string WaitingForCharacter = "character";

    /** <summary>What the state context key says while a search is typed.</summary> */
    public const string TypingSearch = "search";

    /** <summary>The state while a command is typed in the command line, which is no mode of its own either.</summary> */
    public const string TypingCommand = "commandLine";

    /**
    * <summary>
    * A mode's name in the state context key.
    * </summary>
    * <param name="mode">The mode.</param>
    * <returns>The name, such as visualLine.</returns>
    */
    public static string NameOf(VimMode mode)
    {
        return mode switch
        {
            VimMode.Normal => "normal",
            VimMode.OperatorPending => "operatorPending",
            VimMode.Insert => "insert",
            VimMode.Replace => "replace",
            VimMode.Visual => "visual",
            VimMode.VisualLine => "visualLine",
            _ => "visualBlock",
        };
    }

    /**
    * <summary>
    * Whether a mode is one of the Visual ones.
    * </summary>
    * <param name="mode">The mode.</param>
    * <returns>True when it is.</returns>
    */
    public static bool IsVisual(VimMode mode)
    {
        return mode is VimMode.Visual or VimMode.VisualLine or VimMode.VisualBlock;
    }

    /**
    * <summary>
    * Whether a mode types text.
    * </summary>
    * <param name="mode">The mode.</param>
    * <returns>True for Insert and Replace mode.</returns>
    */
    public static bool IsTyping(VimMode mode)
    {
        return mode is VimMode.Insert or VimMode.Replace;
    }

    /**
    * <summary>
    * The Visual mode that selects a kind of selection.
    * </summary>
    * <param name="kind">The kind.</param>
    * <returns>The mode.</returns>
    */
    public static VimMode For(SelectionKind kind)
    {
        return kind switch
        {
            SelectionKind.Line => VimMode.VisualLine,
            SelectionKind.Block => VimMode.VisualBlock,
            _ => VimMode.Visual,
        };
    }

    /**
    * <summary>
    * How a mode shows. An operator waiting shows as Normal mode, as in Vim: the status bar
    * has the operator itself, and the cursor changes its shape.
    * </summary>
    * <param name="mode">The mode.</param>
    * <param name="pending">What is typed of a command that is not complete.</param>
    * <param name="returnsTo">The mode it goes back to after one command; null for none.</param>
    * <returns>What the workbench shows.</returns>
    */
    public static EditorInputView Show(VimMode mode, string pending, VimMode? returnsTo)
    {
        if (returnsTo is { } typing)
        {
            EditorInputView shown = Show(mode, pending, returnsTo: null);
            string name = $"({Show(typing, pending, returnsTo: null).Text})";
            return shown with { Text = IsVisual(mode) ? $"{name} {shown.Text}" : name };
        }

        return mode switch
        {
            VimMode.Normal => new EditorInputView("NORMAL", StyleTokens.StatusBarModeNormal, pending, CursorShape.Block),
            VimMode.OperatorPending => new EditorInputView("NORMAL", StyleTokens.StatusBarModeNormal, pending, CursorShape.Underline),
            VimMode.Insert => new EditorInputView("INSERT", StyleTokens.StatusBarModeInsert, pending, null) { IsTyping = true },
            VimMode.Replace => new EditorInputView("REPLACE", StyleTokens.StatusBarModeReplace, pending, CursorShape.Underline),
            VimMode.Visual => new EditorInputView("VISUAL", StyleTokens.StatusBarModeVisual, pending, CursorShape.Block),
            VimMode.VisualLine => new EditorInputView("V-LINE", StyleTokens.StatusBarModeVisual, pending, CursorShape.Block),
            _ => new EditorInputView("V-BLOCK", StyleTokens.StatusBarModeVisual, pending, CursorShape.Block),
        };
    }
}

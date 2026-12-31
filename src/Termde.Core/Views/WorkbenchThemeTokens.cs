/**
* WorkbenchThemeTokens.cs
* Author: Eric Hooks, 2026
* Purpose: The theme tokens of the workbench (its regions and the borders between them, the
* menus, the icon bar's entries, the editor area, its tabs, and its editors' gutter, current
* line, selections, and search matches, the find bar, styled text, the status bar,
* notifications, dialogs, and the selection in tree views) and how the default theme draws
* them: in the terminal's own colors, so termde matches the user's terminal theme until they
* choose a colorscheme.
*/

using Termde.Sdk.Themes;
using Termde.Sdk.Views;

namespace Termde.Core.Views;

/**
* <summary>
* Defines and contributes the workbench's theme tokens.
* </summary>
*/
public sealed class WorkbenchThemeTokens : IThemeTokenContributor
{
    /** <summary>The editor area.</summary> */
    public static readonly ThemeToken Editor = new(
        StyleTokens.Editor,
        "The editor area: its text and background, under the hints, views, and text drawn in it.",
        ThemeStyle.Empty);

    /** <summary>The tab strip.</summary> */
    public static readonly ThemeToken Tabs = new(
        StyleTokens.Tabs,
        "The tab strip across the top of the editor area, and the tabs not shown, under them.",
        ThemeStyle.Empty);

    /** <summary>The tab shown.</summary> */
    public static readonly ThemeToken TabsActive = new(
        StyleTokens.TabsActive,
        "The tab of the view the editor area shows, over the strip.",
        new ThemeStyle { Foreground = ThemeColor.Default, Bold = true, Reverse = true });

    /** <summary>The modified marker.</summary> */
    public static readonly ThemeToken TabsModified = new(
        StyleTokens.TabsModified,
        "The modified marker of a buffer with unsaved changes, in place of its tab's close button, over the tab.",
        ThemeStyle.Empty);

    /** <summary>A file changed or deleted on disk.</summary> */
    public static readonly ThemeToken TabsDiskChanged = new(
        StyleTokens.TabsDiskChanged,
        "A tab's mark for a file that changed or was deleted on disk (\"(deleted)\"), over the tab.",
        new ThemeStyle { Foreground = ThemeColor.Yellow });

    /** <summary>An editor's gutter.</summary> */
    public static readonly ThemeToken EditorGutter = new(
        StyleTokens.EditorGutter,
        "An editor's gutter, left of its text: the sign column and the line numbers, under them.",
        ThemeStyle.Empty);

    /** <summary>The line numbers.</summary> */
    public static readonly ThemeToken EditorLineNumber = new(
        StyleTokens.EditorLineNumber,
        "The line numbers in an editor's gutter, over the gutter.",
        new ThemeStyle { Foreground = ThemeColor.BrightBlack });

    /** <summary>The cursor's line number.</summary> */
    public static readonly ThemeToken EditorLineNumberCurrent = new(
        StyleTokens.EditorLineNumberCurrent,
        "The number of the line the cursor is on, over the gutter.",
        new ThemeStyle { Foreground = ThemeColor.Default });

    /**
    * <summary>
    * The cursor's line. The default theme leaves it as the editor is: the terminal's palette
    * has no color sure to be only a little lighter or darker than its background, so the
    * line number marks the line instead.
    * </summary>
    */
    public static readonly ThemeToken EditorCurrentLine = new(
        StyleTokens.EditorCurrentLine,
        "The line the cursor is on, under its text, across the editor's width.",
        ThemeStyle.Empty);

    /** <summary>Selected text.</summary> */
    public static readonly ThemeToken EditorSelection = new(
        StyleTokens.EditorSelection,
        "Selected text in an editor, over the current line.",
        new ThemeStyle { Reverse = true });

    /** <summary>Control characters.</summary> */
    public static readonly ThemeToken EditorControlCharacter = new(
        StyleTokens.EditorControlCharacter,
        "A control character in an editor, shown in caret or hexadecimal notation, such as ^A or <85>.",
        new ThemeStyle { Foreground = ThemeColor.Cyan });

    /** <summary>A search's matches, as Vim's search highlight has them.</summary> */
    public static readonly ThemeToken EditorFindMatch = new(
        StyleTokens.EditorFindMatch,
        "Text matched by the find bar's query while the bar is open, or by Vim mode's last search, over the current line; the match selected is drawn as a selection.",
        new ThemeStyle { Foreground = ThemeColor.Black, Background = ThemeColor.Yellow });

    /** <summary>Matching brackets.</summary> */
    public static readonly ThemeToken EditorBracketMatch = new(
        StyleTokens.EditorBracketMatch,
        "The bracket next to the cursor in an editor, and the one it goes with, over the current line.",
        new ThemeStyle { Bold = true, Underline = true });

    /** <summary>The find bar.</summary> */
    public static readonly ThemeToken Find = new(
        StyleTokens.Find,
        "The find bar at the bottom of the editor area, over the editor: under its line, labels, fields, toggles, and buttons.",
        ThemeStyle.Empty);

    /** <summary>The find bar's fields.</summary> */
    public static readonly ThemeToken FindField = new(
        StyleTokens.FindField,
        "A text field of the find bar, across its width, over the bar; its text, when all selected, is in editor.selection over it.",
        new ThemeStyle { Underline = true });

    /** <summary>A find bar toggle that is on.</summary> */
    public static readonly ThemeToken FindToggle = new(
        StyleTokens.FindToggle,
        "A toggle of the find bar that is on (Aa, ab, .*), over the bar; toggles that are off are in text.muted.",
        new ThemeStyle { Reverse = true });

    /** <summary>The find bar part the keyboard is on.</summary> */
    public static readonly ThemeToken FindSelected = new(
        StyleTokens.FindSelected,
        "The toggle or button of the find bar the keyboard is on, over its own style.",
        new ThemeStyle { Bold = true, Underline = true });

    /** <summary>The menu bar.</summary> */
    public static readonly ThemeToken MenuBar = new(
        StyleTokens.MenuBar,
        "The menu bar, across the top of the window.",
        new ThemeStyle { Reverse = true });

    /** <summary>A menu title's mnemonic.</summary> */
    public static readonly ThemeToken MenuBarMnemonic = new(
        StyleTokens.MenuBarMnemonic,
        "The letter of a menu's title that opens the menu with Alt, over the menu bar.",
        new ThemeStyle { Underline = true });

    /** <summary>An open menu.</summary> */
    public static readonly ThemeToken Menu = new(
        StyleTokens.Menu,
        "An open menu: its box and its items, under the border (in the border's style) and the rows drawn in it, and its title in the menu bar.",
        ThemeStyle.Empty);

    /** <summary>The selected item of an open menu.</summary> */
    public static readonly ThemeToken MenuSelected = new(
        StyleTokens.MenuSelected,
        "The item the selection is on in an open menu, the whole row.",
        new ThemeStyle { Reverse = true });

    /** <summary>A disabled menu item.</summary> */
    public static readonly ThemeToken MenuDisabled = new(
        StyleTokens.MenuDisabled,
        "A menu item whose command does not apply where the focus is, its title and its keys.",
        new ThemeStyle { Foreground = ThemeColor.BrightBlack });

    /** <summary>A menu item's keys.</summary> */
    public static readonly ThemeToken MenuKeys = new(
        StyleTokens.MenuKeys,
        "The keys bound to a menu item's command, such as \"ctrl+q\".",
        new ThemeStyle { Bold = true });

    /** <summary>An open dialog.</summary> */
    public static readonly ThemeToken Dialog = new(
        StyleTokens.Dialog,
        "An open dialog: its box and the text in it, under its border and the rows drawn in it.",
        ThemeStyle.Empty);

    /** <summary>An open dialog's border.</summary> */
    public static readonly ThemeToken DialogBorder = new(
        StyleTokens.DialogBorder,
        "An open dialog's border and title, the lines across it, and the mark before its text field, over the dialog.",
        new ThemeStyle { Foreground = ThemeColor.Cyan });

    /** <summary>The selection in a dialog.</summary> */
    public static readonly ThemeToken DialogSelected = new(
        StyleTokens.DialogSelected,
        "The selected item of a pick list, the whole row, or the selected button of a confirmation.",
        new ThemeStyle { Reverse = true });

    /** <summary>The characters a pick list's filter matched.</summary> */
    public static readonly ThemeToken DialogMatch = new(
        StyleTokens.DialogMatch,
        "The characters of a pick list item's title that the filter matched.",
        new ThemeStyle { Foreground = ThemeColor.Cyan, Bold = true });

    /** <summary>The icon bar.</summary> */
    public static readonly ThemeToken IconBar = new(
        StyleTokens.IconBar,
        "The icon bar, at the far left: its icons and background.",
        ThemeStyle.Empty);

    /** <summary>An icon bar entry's icon.</summary> */
    public static readonly ThemeToken IconBarItem = new(
        StyleTokens.IconBarItem,
        "An icon bar entry's icon, and the cells either side of it.",
        new ThemeStyle { Foreground = ThemeColor.BrightBlack });

    /** <summary>The active entry's icon.</summary> */
    public static readonly ThemeToken IconBarItemActive = new(
        StyleTokens.IconBarItemActive,
        "The icon of the entry whose view the side panel shows.",
        new ThemeStyle { Foreground = ThemeColor.Default, Bold = true });

    /** <summary>The selected entry.</summary> */
    public static readonly ThemeToken IconBarSelected = new(
        StyleTokens.IconBarSelected,
        "The entry the keyboard selection is on while the icon bar has the focus, drawn over its icon's style.",
        new ThemeStyle { Reverse = true });

    /** <summary>The side panel.</summary> */
    public static readonly ThemeToken SidePanel = new(
        StyleTokens.SidePanel,
        "The side panel: its text and background, under the views and text drawn in it.",
        ThemeStyle.Empty);

    /** <summary>The side panel's title.</summary> */
    public static readonly ThemeToken SidePanelTitle = new(
        StyleTokens.SidePanelTitle,
        "The title of the side panel's view, on the panel's first row.",
        new ThemeStyle { Bold = true });

    /** <summary>The bottom panel.</summary> */
    public static readonly ThemeToken BottomPanel = new(
        StyleTokens.BottomPanel,
        "The bottom panel: its text and background, under the views and text drawn in it.",
        ThemeStyle.Empty);

    /** <summary>The bottom panel's title.</summary> */
    public static readonly ThemeToken BottomPanelTitle = new(
        StyleTokens.BottomPanelTitle,
        "The title of the bottom panel's view, in the panel's top border.",
        new ThemeStyle { Bold = true });

    /** <summary>The command line.</summary> */
    public static readonly ThemeToken CommandLine = new(
        StyleTokens.CommandLine,
        "The command line, below the status bar in Vim mode.",
        ThemeStyle.Empty);

    /** <summary>Borders.</summary> */
    public static readonly ThemeToken Border = new(
        StyleTokens.Border,
        "The lines between regions, drawn over the region that owns them, so they keep its background.",
        new ThemeStyle { Foreground = ThemeColor.BrightBlack });

    /** <summary>The focused region's border.</summary> */
    public static readonly ThemeToken BorderFocused = new(
        StyleTokens.BorderFocused,
        "The border of the region with the focus.",
        new ThemeStyle { Foreground = ThemeColor.Cyan });

    /** <summary>The base of the text tokens.</summary> */
    public static readonly ThemeToken Text = new(
        StyleTokens.Text,
        "Styled text, the base of the text tokens; drawn over the area it is in, so it keeps the area's background unless it sets one.",
        ThemeStyle.Empty);

    /** <summary>Headings.</summary> */
    public static readonly ThemeToken TextHeading = new(
        StyleTokens.Heading,
        "A heading, such as the product name in the hints or the header row of a table.",
        new ThemeStyle { Bold = true });

    /** <summary>Text of less importance.</summary> */
    public static readonly ThemeToken TextMuted = new(
        StyleTokens.Muted,
        "Text of less importance, such as the command titles next to key hints.",
        new ThemeStyle { Foreground = ThemeColor.BrightBlack });

    /** <summary>Keys to press.</summary> */
    public static readonly ThemeToken TextKeys = new(
        StyleTokens.Keys,
        "Keys to press, such as \"ctrl+k ctrl+s\".",
        new ThemeStyle { Bold = true });

    /** <summary>Errors.</summary> */
    public static readonly ThemeToken TextError = new(
        StyleTokens.Error,
        "An error, such as a key binding that could not be read.",
        new ThemeStyle { Foreground = ThemeColor.Red });

    /** <summary>Warnings.</summary> */
    public static readonly ThemeToken TextWarning = new(
        StyleTokens.Warning,
        "A warning, such as a key binding terminals cannot send.",
        new ThemeStyle { Foreground = ThemeColor.Yellow });

    /** <summary>Something to know, such as the icon of a problem that is neither an error nor a warning.</summary> */
    public static readonly ThemeToken TextInformation = new(
        StyleTokens.Information,
        "Something to know, such as the icon of a problem that is neither an error nor a warning.",
        new ThemeStyle { Foreground = ThemeColor.Cyan });

    /** <summary>What the marks over the text of problems have in common.</summary> */
    public static readonly ThemeToken EditorDiagnostic = new(
        StyleTokens.EditorDiagnostic,
        "What the marks over the text of problems have in common. They are laid over the text's own style.",
        ThemeStyle.Empty);

    /** <summary>The mark over the text of an error, which keeps the text's colors.</summary> */
    public static readonly ThemeToken EditorDiagnosticError = new(
        StyleTokens.EditorDiagnosticError,
        "The mark over the text of an error, which keeps the text's colors.",
        new ThemeStyle { Underline = true, UnderlineColor = ThemeColor.Red });

    /** <summary>The mark over the text of a warning.</summary> */
    public static readonly ThemeToken EditorDiagnosticWarning = new(
        StyleTokens.EditorDiagnosticWarning,
        "The mark over the text of a warning.",
        new ThemeStyle { Underline = true, UnderlineColor = ThemeColor.Yellow });

    /** <summary>The mark over text there is something to know of.</summary> */
    public static readonly ThemeToken EditorDiagnosticInformation = new(
        StyleTokens.EditorDiagnosticInformation,
        "The mark over text there is something to know of.",
        new ThemeStyle { Underline = true, UnderlineColor = ThemeColor.Cyan });

    /** <summary>The mark over the text of a suggestion.</summary> */
    public static readonly ThemeToken EditorDiagnosticHint = new(
        StyleTokens.EditorDiagnosticHint,
        "The mark over the text of a suggestion.",
        new ThemeStyle { Underline = true, UnderlineColor = ThemeColor.BrightBlack });

    /** <summary>The mark over code that has no use, such as an import nothing uses.</summary> */
    public static readonly ThemeToken EditorDiagnosticUnnecessary = new(
        StyleTokens.EditorDiagnosticUnnecessary,
        "The mark over code that has no use, such as an import nothing uses.",
        new ThemeStyle { Dim = true });

    /** <summary>The mark over the use of something deprecated.</summary> */
    public static readonly ThemeToken EditorDiagnosticDeprecated = new(
        StyleTokens.EditorDiagnosticDeprecated,
        "The mark over the use of something deprecated.",
        new ThemeStyle { Strikethrough = true });

    /** <summary>The status bar.</summary> */
    public static readonly ThemeToken StatusBar = new(
        StyleTokens.StatusBar,
        "The status bar: its whole row and the segments in it.",
        new ThemeStyle { Reverse = true });

    /** <summary>A key sequence in progress.</summary> */
    public static readonly ThemeToken StatusBarPendingKeys = new(
        StyleTokens.StatusBarPendingKeys,
        "The keys of a sequence in progress, in the status bar.",
        new ThemeStyle { Bold = true });

    /** <summary>A status bar message.</summary> */
    public static readonly ThemeToken StatusBarMessage = new(
        StyleTokens.StatusBarMessage,
        "A message in the status bar, such as a key sequence that is not bound.",
        new ThemeStyle { Bold = true });

    /** <summary>The editor's mode.</summary> */
    public static readonly ThemeToken StatusBarMode = new(
        StyleTokens.StatusBarMode,
        "The mode the editor is in, in the status bar, such as Selecting.",
        new ThemeStyle { Bold = true });

    /** <summary>Vim's Normal mode.</summary> */
    public static readonly ThemeToken StatusBarModeNormal = new(
        StyleTokens.StatusBarModeNormal,
        "Vim's Normal mode, in the status bar.",
        ThemeStyle.Empty);

    /** <summary>Vim's Insert mode.</summary> */
    public static readonly ThemeToken StatusBarModeInsert = new(
        StyleTokens.StatusBarModeInsert,
        "Vim's Insert mode, in the status bar.",
        new ThemeStyle { Foreground = ThemeColor.Green });

    /** <summary>Vim's Visual modes.</summary> */
    public static readonly ThemeToken StatusBarModeVisual = new(
        StyleTokens.StatusBarModeVisual,
        "Vim's Visual modes, in the status bar.",
        new ThemeStyle { Foreground = ThemeColor.Magenta });

    /** <summary>Vim's Replace mode.</summary> */
    public static readonly ThemeToken StatusBarModeReplace = new(
        StyleTokens.StatusBarModeReplace,
        "Vim's Replace mode, in the status bar.",
        new ThemeStyle { Foreground = ThemeColor.Red });

    /** <summary>The completion chosen for the command line, in the status bar.</summary> */
    public static readonly ThemeToken StatusBarChoice = new(
        StyleTokens.StatusBarChoice,
        "The completion chosen for the command line, among the others in the status bar's row.",
        new ThemeStyle { Bold = true, Reverse = false });

    /** <summary>The file the editor area shows.</summary> */
    public static readonly ThemeToken StatusBarFile = new(
        StyleTokens.StatusBarFile,
        "The path of the file the editor area shows, with its markers, in the status bar.",
        ThemeStyle.Empty);

    /** <summary>Where the editor area's view is.</summary> */
    public static readonly ThemeToken StatusBarPosition = new(
        StyleTokens.StatusBarPosition,
        "Where the editor area's view is, in the status bar: the cursor's line and column, or the lines shown.",
        ThemeStyle.Empty);

    /** <summary>The indentation in effect.</summary> */
    public static readonly ThemeToken StatusBarIndentation = new(
        StyleTokens.StatusBarIndentation,
        "The indentation in effect in the editor the editor area shows, in the status bar, such as Spaces: 4 or Tabs: 8.",
        ThemeStyle.Empty);

    /** <summary>The file's type.</summary> */
    public static readonly ThemeToken StatusBarFileType = new(
        StyleTokens.StatusBarFileType,
        "The file type of the file the editor area shows, in the status bar.",
        ThemeStyle.Empty);

    /** <summary>The file's encoding and line ending.</summary> */
    public static readonly ThemeToken StatusBarEncoding = new(
        StyleTokens.StatusBarEncoding,
        "The encoding and line ending of the file the editor area shows, in the status bar.",
        ThemeStyle.Empty);

    /** <summary>Notification boxes.</summary> */
    public static readonly ThemeToken Notification = new(
        StyleTokens.Notification,
        "A notification box: its text and background.",
        ThemeStyle.Empty);

    /** <summary>Information notifications.</summary> */
    public static readonly ThemeToken NotificationInfo = new(
        StyleTokens.NotificationInfo,
        "The border and title of an information notification.",
        new ThemeStyle { Foreground = ThemeColor.Cyan });

    /** <summary>Warning notifications.</summary> */
    public static readonly ThemeToken NotificationWarning = new(
        StyleTokens.NotificationWarning,
        "The border and title of a warning notification.",
        new ThemeStyle { Foreground = ThemeColor.Yellow });

    /** <summary>Error notifications.</summary> */
    public static readonly ThemeToken NotificationError = new(
        StyleTokens.NotificationError,
        "The border and title of an error notification.",
        new ThemeStyle { Foreground = ThemeColor.Red });

    /** <summary>A tree view's rows.</summary> */
    public static readonly ThemeToken Tree = new(
        StyleTokens.Tree,
        "A tree view's rows, such as the Explorer's: the marks before folders, and the labels and icons of items without a token of their own, over the panel.",
        ThemeStyle.Empty);

    /** <summary>The selected item of a tree view with the focus.</summary> */
    public static readonly ThemeToken TreeSelected = new(
        StyleTokens.TreeSelected,
        "The selected item of a tree view, such as the Explorer's, the whole row, while its panel has the focus.",
        new ThemeStyle { Reverse = true });

    /** <summary>The selected item of a tree view without the focus.</summary> */
    public static readonly ThemeToken TreeSelectedInactive = new(
        StyleTokens.TreeSelectedInactive,
        "The selected item of a tree view, the whole row, while its panel does not have the focus, such as the active file the Explorer shows while you type in it.",
        new ThemeStyle { Reverse = false, Bold = true });

    /** <summary>The list of completions, and the box beside it.</summary> */
    public static readonly ThemeToken Completion = new(
        StyleTokens.Completion,
        "The list of completions and the box with the selected one's documentation, under the border (in the border's style) and the rows and lines drawn in them.",
        ThemeStyle.Empty);

    /** <summary>The selected completion.</summary> */
    public static readonly ThemeToken CompletionSelected = new(
        StyleTokens.CompletionSelected,
        "The selected completion, the whole row.",
        new ThemeStyle { Reverse = true });

    /** <summary>The characters of a completion that what is typed matches.</summary> */
    public static readonly ThemeToken CompletionMatch = new(
        StyleTokens.CompletionMatch,
        "The characters of a completion that what is typed matches.",
        new ThemeStyle { Foreground = ThemeColor.Cyan, Bold = true });

    /** <inheritdoc/> */
    public IEnumerable<ThemeToken> GetTokens()
    {
        return
        [
            MenuBar, MenuBarMnemonic, Menu, MenuSelected, MenuDisabled, MenuKeys, IconBar, IconBarItem, IconBarItemActive, IconBarSelected, SidePanel, SidePanelTitle, BottomPanel, BottomPanelTitle, CommandLine, Border, BorderFocused,
            Editor, Tabs, TabsActive, TabsModified, TabsDiskChanged, EditorGutter, EditorLineNumber, EditorLineNumberCurrent, EditorCurrentLine, EditorSelection, EditorControlCharacter, EditorFindMatch, EditorBracketMatch,
            EditorDiagnostic, EditorDiagnosticError, EditorDiagnosticWarning, EditorDiagnosticInformation, EditorDiagnosticHint, EditorDiagnosticUnnecessary, EditorDiagnosticDeprecated,
            Find, FindField, FindToggle, FindSelected,
            Text, TextHeading, TextMuted, TextKeys, TextError, TextWarning, TextInformation,
            StatusBar, StatusBarPendingKeys, StatusBarMessage, StatusBarMode, StatusBarModeNormal, StatusBarModeInsert, StatusBarModeVisual, StatusBarModeReplace, StatusBarChoice, StatusBarFile, StatusBarPosition, StatusBarIndentation, StatusBarFileType, StatusBarEncoding,
            Notification, NotificationInfo, NotificationWarning, NotificationError,
            Completion, CompletionSelected, CompletionMatch,
            Dialog, DialogBorder, DialogSelected, DialogMatch,
            Tree, TreeSelected, TreeSelectedInactive,
        ];
    }
}

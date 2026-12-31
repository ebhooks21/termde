/**
* StyleTokens.cs
* Author: Eric Hooks, 2026
* Purpose: The names of the workbench's theme tokens (its text, areas, and parts), so the
* core, plugins, and frontends agree on them; the theme gives each its colors.
*/

namespace Termde.Sdk.Views;

/**
* <summary>
* The names of the workbench's theme tokens: those of styled text
* (<see cref="StyledSpan.Style"/>), drawn over the area it is in, and those of the areas
* and parts frontends draw. Names are lowercase words in parts joined by dots, from the
* general to the particular, and a token inherits from the one its name extends
* (<see cref="Termde.Sdk.Themes.ThemeToken"/>); the theme decides how each looks.
* </summary>
*/
public static class StyleTokens
{
    /** <summary>No token: the default style of the area the text is shown in.</summary> */
    public const string Default = "";

    /** <summary>The editor area: its text and background, under the text drawn in it.</summary> */
    public const string Editor = "editor";

    /** <summary>The tab strip across the top of the editor area, and the tabs not shown, under them.</summary> */
    public const string Tabs = "tabs";

    /** <summary>The tab of the view the editor area shows, over the strip's style.</summary> */
    public const string TabsActive = "tabs.active";

    /** <summary>The modified marker of a buffer with unsaved changes, in place of its tab's close button.</summary> */
    public const string TabsModified = "tabs.modified";

    /** <summary>A tab's mark for a file that changed or was deleted on disk, such as "(deleted)".</summary> */
    public const string TabsDiskChanged = "tabs.disk-changed";

    /** <summary>An editor's gutter, left of its text: the sign column and the line numbers, under them.</summary> */
    public const string EditorGutter = "editor.gutter";

    /** <summary>The line numbers in an editor's gutter.</summary> */
    public const string EditorLineNumber = "editor.line-number";

    /** <summary>The number of the line the cursor is on.</summary> */
    public const string EditorLineNumberCurrent = "editor.line-number.current";

    /** <summary>The line the cursor is on, under its text, across the editor's width.</summary> */
    public const string EditorCurrentLine = "editor.current-line";

    /** <summary>Selected text in an editor, over the line it is on.</summary> */
    public const string EditorSelection = "editor.selection";

    /** <summary>A control character in an editor, shown in caret or hexadecimal notation, such as ^A.</summary> */
    public const string EditorControlCharacter = "editor.control-character";

    /** <summary>Text an editor's search matched, other than the selected match, while the find bar is open.</summary> */
    public const string EditorFindMatch = "editor.find-match";

    /** <summary>The bracket next to an editor's cursor, and the one it goes with.</summary> */
    public const string EditorBracketMatch = "editor.bracket-match";

    /** <summary>The find bar at the bottom of the editor area: its rows, under its labels, fields, and buttons.</summary> */
    public const string Find = "editor.find";

    /** <summary>A text field of the find bar, across its width.</summary> */
    public const string FindField = "editor.find.field";

    /** <summary>A toggle of the find bar that is on, such as Match Case.</summary> */
    public const string FindToggle = "editor.find.toggle";

    /** <summary>The part of the find bar the keyboard is on, a toggle or a button, over its own style.</summary> */
    public const string FindSelected = "editor.find.selected";

    /** <summary>The menu bar.</summary> */
    public const string MenuBar = "menubar";

    /** <summary>The letter of a menu's title that opens it with Alt.</summary> */
    public const string MenuBarMnemonic = "menubar.mnemonic";

    /** <summary>An open menu: its box, its items, and the open menu's title.</summary> */
    public const string Menu = "menu";

    /** <summary>The item the selection is on in an open menu.</summary> */
    public const string MenuSelected = "menu.selected";

    /** <summary>An item whose command does not apply.</summary> */
    public const string MenuDisabled = "menu.disabled";

    /** <summary>The keys bound to an item's command.</summary> */
    public const string MenuKeys = "menu.keys";

    /** <summary>An open dialog: its box and the text in it.</summary> */
    public const string Dialog = "dialog";

    /** <summary>An open dialog's border and title, and the lines across it.</summary> */
    public const string DialogBorder = "dialog.border";

    /** <summary>The selected item of a pick list, or the selected button of a confirmation.</summary> */
    public const string DialogSelected = "dialog.selected";

    /** <summary>The characters of a pick list item that the filter matched.</summary> */
    public const string DialogMatch = "dialog.match";

    /** <summary>The icon bar.</summary> */
    public const string IconBar = "iconbar";

    /** <summary>An icon bar entry's icon.</summary> */
    public const string IconBarItem = "iconbar.item";

    /** <summary>The icon of the entry whose view the side panel shows.</summary> */
    public const string IconBarItemActive = "iconbar.item.active";

    /** <summary>The entry the keyboard selection is on while the icon bar has the focus, drawn over its icon's token.</summary> */
    public const string IconBarSelected = "iconbar.selected";

    /** <summary>The side panel: its text and background.</summary> */
    public const string SidePanel = "sidepanel";

    /** <summary>The title of the side panel's view, on the panel's first row.</summary> */
    public const string SidePanelTitle = "sidepanel.title";

    /** <summary>The bottom panel: its text and background.</summary> */
    public const string BottomPanel = "bottompanel";

    /** <summary>The title of the bottom panel's view, in the panel's top border.</summary> */
    public const string BottomPanelTitle = "bottompanel.title";

    /** <summary>The command line, below the status bar in Vim mode.</summary> */
    public const string CommandLine = "commandline";

    /** <summary>The lines between regions, drawn over the region that owns them.</summary> */
    public const string Border = "border";

    /** <summary>The border of the region with the focus.</summary> */
    public const string BorderFocused = "border.focused";

    /** <summary>Styled text, the base of the text tokens, drawn over the area it is in.</summary> */
    public const string Text = "text";

    /** <summary>A heading, such as the header row of a table.</summary> */
    public const string Heading = "text.heading";

    /** <summary>Text of less importance, such as the titles next to key hints.</summary> */
    public const string Muted = "text.muted";

    /** <summary>Keys to press, such as "ctrl+k ctrl+s".</summary> */
    public const string Keys = "text.keys";

    /** <summary>An error, such as a key binding that could not be read.</summary> */
    public const string Error = "text.error";

    /** <summary>A warning.</summary> */
    public const string Warning = "text.warning";

    /** <summary>Something to know, such as the icon of a problem that is neither an error nor a warning.</summary> */
    public const string Information = "text.info";

    /** <summary>What the marks over the text of problems have in common.</summary> */
    public const string EditorDiagnostic = "editor.diagnostic";

    /** <summary>The mark over the text of an error, laid over the text's own style.</summary> */
    public const string EditorDiagnosticError = "editor.diagnostic.error";

    /** <summary>The mark over the text of a warning.</summary> */
    public const string EditorDiagnosticWarning = "editor.diagnostic.warning";

    /** <summary>The mark over text there is something to know of.</summary> */
    public const string EditorDiagnosticInformation = "editor.diagnostic.info";

    /** <summary>The mark over the text of a suggestion.</summary> */
    public const string EditorDiagnosticHint = "editor.diagnostic.hint";

    /** <summary>The mark over code that has no use.</summary> */
    public const string EditorDiagnosticUnnecessary = "editor.diagnostic.unnecessary";

    /** <summary>The mark over the use of something deprecated.</summary> */
    public const string EditorDiagnosticDeprecated = "editor.diagnostic.deprecated";

    /** <summary>The list of completions, and the box beside it.</summary> */
    public const string Completion = "completion";

    /** <summary>The selected completion, the whole row.</summary> */
    public const string CompletionSelected = "completion.selected";

    /** <summary>The characters of a completion that what is typed matches.</summary> */
    public const string CompletionMatch = "completion.match";

    /** <summary>A status bar segment in its usual style.</summary> */
    public const string StatusBar = "statusbar";

    /** <summary>The keys of a sequence in progress, in the status bar.</summary> */
    public const string StatusBarPendingKeys = "statusbar.pending-keys";

    /** <summary>A message in the status bar, such as a key sequence that is not bound.</summary> */
    public const string StatusBarMessage = "statusbar.message";

    /** <summary>The mode the editor is in, in the status bar, such as Selecting.</summary> */
    public const string StatusBarMode = "statusbar.mode";

    /** <summary>Vim's Normal mode, in the status bar.</summary> */
    public const string StatusBarModeNormal = "statusbar.mode.normal";

    /** <summary>Vim's Insert mode, in the status bar.</summary> */
    public const string StatusBarModeInsert = "statusbar.mode.insert";

    /** <summary>Vim's Visual modes, in the status bar.</summary> */
    public const string StatusBarModeVisual = "statusbar.mode.visual";

    /** <summary>Vim's Replace mode, in the status bar.</summary> */
    public const string StatusBarModeReplace = "statusbar.mode.replace";

    /** <summary>The completion chosen for the command line, among the others in the status bar's row.</summary> */
    public const string StatusBarChoice = "statusbar.choice";

    /** <summary>The path of the file the editor area shows, in the status bar.</summary> */
    public const string StatusBarFile = "statusbar.file";

    /** <summary>Where the editor area's view is, in the status bar: its line and column, or the lines shown.</summary> */
    public const string StatusBarPosition = "statusbar.position";

    /** <summary>The indentation in effect in the editor the editor area shows, in the status bar, such as Spaces: 4.</summary> */
    public const string StatusBarIndentation = "statusbar.indentation";

    /** <summary>The file type of the file the editor area shows, in the status bar.</summary> */
    public const string StatusBarFileType = "statusbar.file-type";

    /** <summary>The encoding and line ending of the file the editor area shows, in the status bar.</summary> */
    public const string StatusBarEncoding = "statusbar.encoding";

    /** <summary>A notification box: its text and background.</summary> */
    public const string Notification = "notification";

    /** <summary>The border and title of an information notification.</summary> */
    public const string NotificationInfo = "notification.info";

    /** <summary>The border and title of a warning notification.</summary> */
    public const string NotificationWarning = "notification.warning";

    /** <summary>The border and title of an error notification.</summary> */
    public const string NotificationError = "notification.error";

    /** <summary>A tree view's rows: their marks, and the labels and icons of items without a token of their own.</summary> */
    public const string Tree = "tree";

    /** <summary>The selected item of a tree view while its region has the focus, the whole row.</summary> */
    public const string TreeSelected = "tree.selected";

    /** <summary>The selected item of a tree view while its region does not have the focus, the whole row.</summary> */
    public const string TreeSelectedInactive = "tree.selected.inactive";
}

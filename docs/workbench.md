# The workbench
The workbench is what termde shows: the regions of the window (the menu bar, icon bar, side panel, editor area, bottom panel, status bar, and command line), the views in them, the menus and the icon bar's entries, dialogs, and notifications. The core keeps it as a model (`IWorkbench`, implemented by `Workbench` in `Termde.Core/Views`), lays the window out, and hands the frontend immutable snapshots of it; the terminal frontend (`Termde.Tui`) only draws them, and reports back the window's size and what the mouse does. Nothing in the model knows about terminals or Spectre.Tui, and it names no colors, only theme tokens ([themes.md](themes.md)), so in Phase 18 the same snapshots can cross a connection to a frontend in another process.

## Snapshots
`IWorkbench.Current` is a `WorkbenchView`, a record that never changes once made:

| Part | What it holds |
|---|---|
| `Version` | Goes up by one with every change; `WorkbenchChanged` is published with it |
| `Focus` | The region with the keyboard focus: the icon bar, the side panel, the editor area, or the bottom panel |
| `Layout` | Where every region is, in cells, with its title, content, and border (see [Layout](#layout)) |
| `MenuBar` | The menus' titles that fit in the menu bar, each with its column, width, and mnemonic, and the open menu, laid out as a box of rows: its items, each with its title, keys, and whether it is enabled and selected, and the lines between groups (see [Menu bar](#menu-bar)) |
| `IconBar` | The icon bar's entries whose conditions hold, each with its title, its icon in the style set, and whether it is active, and the entry selected while the icon bar has the focus (see [Icon bar](#icon-bar)) |
| `Editor` | The editor area: the view on top (`ActiveView`), a text view or an editor ([editor.md](editor.md)), the tab strip (`Tabs`, see [Tabs](#tabs)), and the find bar (`Find`, a `FindBarView`: its rows, the status on its line, and its fields and buttons laid out in cells) while it is open over an editor, or, when no view is open, the hints: termde's name and version and the keys of a few commands (Command Palette, Show Key Bindings, Quit), taken from the bindings in effect |
| `SidePanel`, `BottomPanel` | The panels, likewise: the view on top, or hints with the keys that hide the panel and move the focus; empty while the panel is hidden |
| `StatusBar` | The status bar, laid out: the segments that fit, each with its text, token, column, and width, and the separators between them (see [Status bar](#status-bar)) |
| `Notifications` | The notifications on screen, newest last |
| `Theme` | The theme to draw it in; a new theme makes a new snapshot |
| `CommandLine` | What the command line says or has typed in it, styled, while Vim mode shows it; null for nothing |
| `Completion` | The open list of completions, laid out in cells: its box, the rows in view, and the box with what there is to read about the selected one ([language-servers.md](language-servers.md#completing-what-you-type)); null while none is open |
| `Note` | The open box by the cursor, laid out in cells: its box, the lines in view, and which of how many they are ([language-servers.md](language-servers.md#finding-your-way-and-changing-code)); null while none is open |
| `Cursor` | Where the text cursor shows, in the window's cells, its shape, and whether it blinks; null while it is hidden, as it is unless the editor area has the focus and shows an editor's cursor ([editor.md](editor.md#the-cursor)), or a dialog with a text field is open, whose field has it; while the keyboard is in the find bar, it is in the bar's field, as a blinking bar, or on its toggle or button |
| `Dialog` | The open dialog, laid out in cells: its kind, box, and title, its message's lines, its text field, the items of a pick list shown, the buttons, and the rows of the lines across it (see [Dialogs](#dialogs)); null while none is open |

A view is a `ContentView`: a `TextView` carries its id, title, total line count, the first visible line, and only the lines that fit, a `TreeView` the same of a tree's rows with the line selected ([Tree views](#tree-views)), and an `EditorView` an editor's rows that fit, laid out in cells ([editor.md](editor.md#for-features)). The frontend tells the model the window's size with `SetWindowSize`, the model lays the window out, and each view is cut to its region's rows, so a snapshot never copies a whole document.

Text is made of `StyledLine`s, each a list of `StyledSpan`s: text with a **theme token** rather than a color, such as `text.heading`, `text.keys`, or `statusbar.pending-keys` (constants in `StyleTokens`). The theme says how each looks, and text is drawn over the area it is in, so it keeps the area's background; an empty token (`StyleTokens.Default`) is the area's own style, and a token the theme does not know looks like the token it extends. [themes.md](themes.md) lists every token and how the default theme draws it.

## Layout
The core lays the window out in terminal cells (`WorkbenchLayoutCalculator`), so paging a view, cutting it to what fits, and dragging a border are worked out in one place for every frontend:

```
┌──────────────────────────────────────────────────────┐
│ menu bar                                             │
├────┬────────────────┬────────────────────────────────┤
│icon│ side panel     │ editor area                    │
│bar │                │                                │
│    │                ├────────────────────────────────┤
│    │                │ bottom panel                   │
├────┴────────────────┴────────────────────────────────┤
│ status bar                                           │
│ command line                                         │
└──────────────────────────────────────────────────────┘
```

| Region | Where it is | Shown when termde starts |
|---|---|---|
| Menu bar | The top row: the menus' titles ([Menu bar](#menu-bar)) | Yes; hidden, it still shows while a menu is open |
| Icon bar | 6 columns at the far left, its last column a border; an entry every two rows from the top, its icon centered | Yes |
| Side panel | Right of the icon bar, 30 columns, its last column a border; a view's title on its first row | Yes |
| Editor area | The rest of the middle; the tab strip on its first row | Always |
| Bottom panel | Under the editor area, 10 rows, its first row a border that carries a view's title | No |
| Status bar | The row under them | Always |
| Command line | The bottom row, under the status bar | No; Vim mode shows it, for searches ([vim-mode.md](vim-mode.md#searching)) and commands ([vim-mode.md](vim-mode.md#the-command-line)) |

Regions give way to the editor area. A panel keeps its size while the editor area keeps at least 20 columns and 4 rows, then narrows or shortens down to its own least (12 columns, or 4 rows), and then is not shown; it is still turned on, and comes back when the window grows. The icon bar needs 26 columns, its own 6 and the editor area's 20; the menu bar needs 2 rows above the status bar and the command line, its own and one for the editor area; the status bar is the last to go. `WorkbenchLayout.RegionAt(column, row)` says which region a cell belongs to.

## Focus
One of the icon bar, the side panel, the editor area, and the bottom panel has the keyboard focus, and the commands that act on views (scrolling, closing) act on the one with it. F6 and Shift+F6 move the focus through the regions shown, in the order icon bar (while it has entries), side panel, editor area, bottom panel, and around; a click gives it to the region clicked. Focusing a hidden panel or icon bar shows it. When the region with the focus is hidden, or the window is too small to show it, the editor area takes the focus. The icon bar or a panel with the focus has its border drawn in `border.focused`, and in `border` otherwise. While a menu is open, it has the keyboard instead: the region keeps the focus, but the context keys of the focus are false, so the keys bound to a region do not apply ([Menu bar](#menu-bar)).

## Panels
| Command | Default keys | What it does |
|---|---|---|
| `layout.toggleSidePanel` | `ctrl+b` | Shows or hides the side panel; in Vim's Normal and Visual modes the key scrolls the editor instead ([vim-mode.md](vim-mode.md#the-keys)) |
| `layout.toggleBottomPanel` | `ctrl+j` | Shows or hides the bottom panel |
| `layout.toggleMenuBar`, `layout.toggleIconBar` | | Shows or hides the menu bar or the icon bar |
| `layout.focusNextRegion`, `layout.focusPreviousRegion` | `f6`, `shift+f6` | Moves the focus to the next or previous region shown |
| `layout.focusEditor`, `layout.focusSidePanel`, `layout.focusBottomPanel` | | Gives the focus to a region, showing it first |
| `layout.growSidePanel`, `layout.shrinkSidePanel` | `ctrl+k right`, `ctrl+k left` | Widens or narrows the side panel by 4 columns, while it is shown |
| `layout.growBottomPanel`, `layout.shrinkBottomPanel` | `ctrl+k up`, `ctrl+k down` | Makes the bottom panel 2 rows taller or shorter, while it is shown |

Ctrl+B, Ctrl+J, and F6 do what they do in VS Code. Inside tmux with its default prefix, Ctrl+B goes to tmux: press it twice to send it on to termde, or bind the command to other keys. Resizing starts from the size shown, so a panel a small window has narrowed shrinks at the first press. The sizes last while termde runs; `session-persistence` (Phase 5) keeps the side panel's width between runs. In code, `IWorkbench` has the same: `Focus`, `FocusNextRegion`, `IsRegionVisible`, `SetRegionVisible`, `GetPanelSize`, and `SetPanelSize`.

## Icon bar
The icon bar's entries switch the side panel between views: Explorer, the file tree ([explorer.md](explorer.md)), and Source Control, the files changed in git ([version-control.md](version-control.md#the-source-control-view)), and later Project Layout, NuGet, and NPM, which show only for their kinds of project. Activating an entry, with a click or from the keyboard, shows its view in the side panel, showing the side panel first, and gives the side panel the focus; activating the entry whose view the side panel shows hides the side panel, as in VS Code. The active entry's icon is drawn in `iconbar.item.active`, the others in `iconbar.item`. When termde starts, the side panel shows the first entry's view.

From the keyboard, F6 reaches the icon bar (or the command `iconBar.focus`), where the selection starts on the active entry and the status bar shows the selected entry's title:

| Command | Default keys | What it does |
|---|---|---|
| `iconBar.focus` | | Gives the icon bar the focus |
| `iconBar.selectNext`, `iconBar.selectPrevious` | `down`, `up` | Moves the selection, while the icon bar has the focus |
| `iconBar.activate` | `enter`, `space` | Activates the selected entry, while the icon bar has the focus; with the argument `entry` it activates that one from anywhere |

So `ctrl+k e` could show Explorer:

```toml
[[keys.bindings]]
keys = "ctrl+k e"
command = "iconBar.activate"
args = { entry = "explorer" }
```

The side panel's views are switched, not closed: Escape (`view.close`) does nothing there.

**Icons** are drawn in the style the setting `workbench.icon-style` sets: `unicode` (the default) for plain Unicode symbols, which every font has; `nerd-font` for Nerd Font glyphs, which look right only when the terminal's font, or its fallback, is a monospaced Nerd Font (`findings/0012`); or `ascii` for letters. Every icon has a two-cell slot, the icon and then a space, so a terminal that lets wide glyphs overflow (WezTerm's `allow_square_glyphs_to_overflow_width`, on by default) has room for them.

How big icons look is up to the terminal: termde puts characters in cells, and the terminal's font and font size draw them (in WezTerm, Ctrl+= and Ctrl+- change the size). A symbol the terminal's font does not have is drawn from a fallback font, often smaller or off center, so the built-in Unicode icons are symbols most monospaced fonts have (`findings/0028`). In WezTerm, `use_cap_height_to_scale_fallback_fonts = true` sizes fallback glyphs to match the font.

| Entry | `unicode` | `nerd-font` | `ascii` |
|---|---|---|---|
| Explorer (`explorer`) | `≡` | U+F07B, a folder | `F` |
| Source Control (`sourceControl`) | `±` | U+E0A0, a branch | `G` |

**In code**, a feature adds entries through an `IIconBarContributor` (in `Termde.Sdk/Views`), registered in `TermdeHost`; the host adds every contributor's entries when it starts (`IconBarRegistration`). An entry has an id, which is also the id of the view it shows, a title, an `Icon` with a glyph for each style (each one character one cell wide; for `unicode`, a symbol most monospaced fonts have), an order, a `When` condition over context keys, and `Open`, which opens its view in the side panel:

```csharp
public sealed class NuGetViews(IWorkbench workbench) : IIconBarContributor
{
    public IEnumerable<IconBarEntry> GetIconBarEntries()
    {
        yield return new IconBarEntry
        {
            Id = "nuget",
            Title = "NuGet",
            Icon = new Icon("\uF1B2", "◆", "N"),
            Order = 400,
            When = "projectType == dotnet",
            Open = () => workbench.OpenTextView(WorkbenchRegion.SidePanel, "nuget", "NuGet", Packages()),
        };
    }
}
```

An entry shows only while its condition holds, so the icon bar follows the context keys as they change. `IWorkbench` has `AddIconBarEntry` (which refuses a bad id, title, icon, or condition, and an id added twice), `ActivateIconBarEntry`, `OpenIconBarEntry` (the view without moving the focus), and `MoveIconBarSelection`.

## Menu bar
The menu bar across the top shows ten menus, always all of them and in this order, so each stays where the user learned it: File, Edit, View, Workspace, Code, Build, Run, VCS, Tools, and Help. Every item of a menu is a command: it shows the command's keys, and is disabled (`menu.disabled`) when the command does not apply.

```
 File  Edit  View  Workspace  Build  Run  VCS  Tools  Help
┌──────────────────────────────────┐
│ New File                  ctrl+n │
│ Open File...              ctrl+o │
├──────────────────────────────────┤
│ Save                      ctrl+s │
│ Save As...                       │
│ Save All                         │
├──────────────────────────────────┤
│ Revert File                      │
│ Reopen with Encoding...          │
│ Save with Encoding...            │
│ Change Line Ending...            │
├──────────────────────────────────┤
│ Close Tab                 ctrl+w │
├──────────────────────────────────┤
│ Quit                      ctrl+q │
└──────────────────────────────────┘
```

| Command | Default keys | What it does |
|---|---|---|
| `menu.open` | `f10`; `alt+f`, `alt+e`, `alt+v`, `alt+w`, `alt+c`, `alt+b`, `alt+r`, `alt+s`, `alt+t`, `alt+h` | Opens a menu, with the selection on its first item: the one named by the argument `menu` (`file`, `edit`, `view`, `workspace`, `build`, `run`, `vcs`, `tools`, `help`), or File; while the keyboard is in the find bar, Alt+W and Alt+R flip its toggles instead ([editor.md](editor.md#find-and-replace)) |
| `menu.next`, `menu.previous` | `right`, `left` | Opens the menu to the right or left, going around at either end |
| `menu.selectNext`, `menu.selectPrevious` | `down`, `up` | Moves the selection along the items, passing over the lines between groups and going around at either end |
| `menu.activate` | `enter`, `space` | Runs the selected item |
| `menu.close` | `escape`, `f10` | Closes the menu |
| `menu.openContext` | `shift+f10`, while a tree view has the focus | Opens the context menu of the tree's selected item |

All but `menu.open` and `menu.openContext` apply while a menu is open (`menuOpen`), and F10 opens a menu only while none is. Alt with a menu's underlined letter (`menubar.mnemonic`) opens that menu, from anywhere or from another menu; VCS's letter is S, as V is View's. Window managers and terminals often keep Alt for themselves (i3 uses it for its own keys, `findings/0011`), so F10 is the binding that always works; every one of them can be bound to other keys ([keymaps.md](keymaps.md)).

**While a menu is open** it has the keyboard: the context keys of the focus are false, so the keys bound to the editor or a panel do not apply, and the text cursor is hidden; the region with the focus keeps it, and has it again when the menu closes. A key bound to another command, such as Ctrl+B or Ctrl+Q, closes the menu and runs as usual. The items are enabled or disabled for where the focus was when the first menu opened, which is where their commands run: running an item closes the menu, then runs its command, as invoked from a menu (`CommandSource.Menu`), with the focus back where it was. A disabled item can be selected, but not run.

**With the mouse**, a click on a title opens its menu, or closes it when it is open; a click on an enabled item runs it, and one on a disabled item, a line, or the border does nothing. While a menu is open any other press closes it and does nothing else, so a click that dismisses a menu does not move the focus or the cursor.

**A menu bar the user hid** (`layout.toggleMenuBar`) shows while a menu is open, and the regions below it move down a row until the menu closes. A window too short for the menu bar (fewer than two rows above the status bar) opens no menu. In a window too narrow for every title, the titles that fit from the left are shown, or, when the open menu's would not fit, those before it that fit with it. An open menu is a box below its title, moved left as far as it must be to fit in the window; when the window is too short for its rows, it shows those around the selection.

The built-in items:

| Menu | Items |
|---|---|
| File | New File, Open File, Open Folder ([workspaces.md](workspaces.md#opening-another-folder)); Save, Save As, Save All; Revert File, Reopen with Encoding, Save with Encoding, Change Line Ending (those on the file shown while the editor area shows an editor; [editor.md](editor.md#file-commands)); Close Tab (while a tab is open); Quit |
| Edit | Undo, Redo; Cut, Copy, Paste; Select All, Toggle Selection Mode; Find, Replace, Find Next, Find Previous; Go to Line, Go to Bracket (while an editor has the focus; [editor.md](editor.md#editing), [Find and replace](editor.md#find-and-replace)); Settings ([configuration.md](configuration.md#the-settings-editor)), Colorscheme ([colorschemes.md](colorschemes.md)) |
| View | Command Palette ([Command palette](#command-palette)); Explorer and Source Control, which do what a click on their icons does; Problems, which shows the list of them in the bottom panel ([language-servers.md](language-servers.md#the-problems-they-find)); Toggle Menu Bar, Toggle Icon Bar, Toggle Side Panel, Toggle Bottom Panel; Focus Next Region, Focus Previous Region; Next Tab, Previous Tab (while a tab is open) |
| Workspace | Open Recent Workspace; Initialize Workspace (in a plain folder), Open Workspace File (in a workspace); Trust Workspace, Stop Trusting Workspace (in a workspace, the one that changes its trust; [workspaces.md](workspaces.md#commands)) |
| VCS | Commit, Amend Last Commit; Stage All, Unstage All; Show Source Control, Open Changes (while an editor is shown); Refresh, Stop Running Operation ([version-control.md](version-control.md)) |
| Tools | Language Servers ([language-servers.md](language-servers.md)) |
| Help | Key Bindings |

**Context menus.** A right click on a tree view opens the view's context menu there, and `menu.openContext` (`shift+f10`, while a tree has the focus) opens it by the item selected, for keyboards without a mouse at hand. It works as the menus of the menu bar do, with the same keys, except that Left and Right do nothing, since it has no neighbors. It opens below and to the right of the cell, or above it when there is no room below. A right click elsewhere while it is open moves it there; any other press outside closes it. A view without items in its context menu opens none. The Explorer has one ([explorer.md](explorer.md#files-and-folders)), and the Source Control view.

Build and Run have no items yet, and say `No items`: builds and run configurations (Phase 12) add theirs.

**In code**, a feature adds items through an `IMenuContributor` (in `Termde.Sdk/Views`), registered in `TermdeHost`; the host adds every contributor's items when it starts (`MenuRegistration`). An item names its menu (one of `Menus`), its command, and optionally the command's arguments, a title of its own (the command's title otherwise), a group, and an order:

```csharp
public sealed class FileCommands : ICommandContributor, IMenuContributor
{
    public IEnumerable<MenuItemDefinition> GetMenuItems()
    {
        yield return new MenuItemDefinition { Menu = Menus.File, Command = "file.save", Group = 20, Order = 100 };
        yield return new MenuItemDefinition { Menu = Menus.File, Command = "file.saveAll", Group = 20, Order = 300 };
    }
}
```

Groups are shown lowest first, with a line between them, and items by order within their group, those with the same order as they were added. The built-in groups leave room between them: in File, 10 for new and open, 20 for saving, 30 for reverting, encodings, and line endings, 80 for closing, and 90 for quitting; in View, 5 for the command palette, 10 for the views, 20 for the regions, 30 for the focus, and 40 for the tabs; in Help, 10. An item shows the keys of the binding that runs its command with the same arguments, one without a condition first, and only while its command is registered. Items of a context menu name it in the same way: `Menus.Context` lists them, and a tree view's has the view's id, such as `Menus.Explorer`. `IWorkbench` has `AddMenuItem` (which refuses an item that names no menu of `Menus`, or no command), `OpenMenu`, `OpenContextMenu`, `CloseMenu`, `MoveMenu`, `MoveMenuSelection`, and `ActivateMenuItem`.

## Dialogs
A dialog asks the user something, in a box in the middle of the window, and holds everything else back until it is answered. There are three kinds, all in `IDialogService` (`Termde.Sdk/Views`):

| Kind | Asks | Answer |
|---|---|---|
| Confirmation (`ConfirmAsync`) | A question with buttons, such as Save, Don't Save, and Cancel | The id of the button pressed |
| Text prompt (`PromptAsync`) | A line of text, optionally starting with some, with a placeholder shown while it is empty, and a check of the text as it changes; with `IsSecret`, each character shows as `*` | The text |
| Pick list (`PickAsync`) | One item of a list, filtered as the user types | The item |

```
┌─ File Changed on Disk ───────────────────────────────────┐
│ a.txt changed on disk while it had unsaved changes.      │
│ Reload it from the disk, or keep your changes and save   │
│ over it?                                                 │
│                                                          │
│             [ Reload ]  [ Keep My Changes ]              │
└──────────────────────────────────────────────────────────┘
```

Every kind answers null when the user closes it with Escape. The first was the question about a file changed on disk while its buffer had unsaved changes ([buffers.md](buffers.md#files-changed-on-disk)); the file commands ask about unsaved changes on close and quit, ask for Save As's path, and open files from a pick list that completes paths ([editor.md](editor.md#file-commands)), and the File Finder and the settings editor are large pick lists with a preview ([file-finder.md](file-finder.md), [configuration.md](configuration.md#the-settings-editor)). The pick list is also made for branches (Phase 10), colorschemes (Phase 6), and package versions (Phase 13). Notifications ([Notifications](#notifications)) are the short-lived messages that ask nothing.

| Command | Default keys | What it does |
|---|---|---|
| `dialog.accept` | `enter`; `space` on a confirmation | Presses the selected button, takes the text, or chooses the selected item |
| `dialog.cancel` | `escape` | Closes the dialog, answering null |
| `dialog.selectNext`, `dialog.selectPrevious` | `down`, `tab`; `up`, `shift+tab`; and `right`, `left` on a confirmation | Moves the selection along the buttons or the items, going around at either end |
| `dialog.complete` | `tab`, while the selected item of a pick list completes the text (`dialogCanComplete`) | Puts the item's completion in the field, such as a folder's path in Open File, and lists what follows; Tab selects the next item otherwise |
| `dialog.selectNextPage`, `dialog.selectPreviousPage` | `pagedown`, `pageup`, on a pick list | Moves the selection by the items shown, stopping at either end |
| `dialog.cursorLeft`, `dialog.cursorRight`, `dialog.cursorStart`, `dialog.cursorEnd` | `left`, `right`, `home`, `end`, on a prompt or pick list | Moves the cursor in the text field |
| `dialog.deleteLeft`, `dialog.deleteRight` | `backspace`, `delete`, on a prompt or pick list | Deletes the character before or after the cursor |
| `dialog.cursorUp`, `dialog.cursorDown` | `up`, `down`, on a form | Moves the cursor by a row, and from a field's first or last row to the field or button beside it |
| `dialog.submit` | `ctrl+s`, on a form | Answers with the texts, from any field |

They apply while a dialog is open (`dialogOpen`); those of a kind under `dialogHasButtons`, `dialogHasInput`, `dialogHasList`, or `dialogHasForm`. On a form, `dialogHasButtons` is true while a button has the keyboard, and `dialogHasInput` while a field has. Keys that are not bound and type text, a character alone or with Shift, are typed into the field (`KeyChord.Text`), and pasted text goes there too, its line breaks made spaces: a bracketed paste, or the clipboard's text by `dialog.paste` (Ctrl+V in the standard preset, through `Workbench.PasteIntoDialog`), each without a last line break. Without a dialog or a menu open, they go to the editor that has the focus ([editor.md](editor.md#editing)). A text too long for its field scrolls to keep the cursor in view.

**While a dialog is open** it has the keyboard and the mouse: the context keys of the focus are false, the commands that are not the dialog's own (`CommandDefinition.AvailableInDialogs`) are disabled, so their keys do nothing, and no menu opens; opening a dialog closes the open menu. Ctrl+Q waits too: Escape is the way out, and pressing Ctrl+Q again at a question about unsaved changes must not lose them. Code may still run any command (`CommandSource.Program`). A dialog asked for while another is open waits its turn, and they open one at a time, in the order asked.

**With the mouse**, a click on a button presses it, a click on an item chooses it, and a click in the text field moves the cursor there; any other click does nothing, and does not close the dialog. The wheel moves a pick list's selection by an item.

**The layout.** A dialog is at most 60 columns wide and centered in the window, except a pick list with a preview (below). A confirmation is as wide as its message and buttons need, its message wrapped at word boundaries, its buttons centered on its last row, and the default button selected when it opens. A prompt shows its message, then the field after `> `, and, when it has a check, the row for what is wrong with the text, in `text.error`; Enter does nothing while something is. A pick list shows the field, a line, and at most 10 items, each its title then its description in `text.muted`, and its keys at the right end in `text.keys`, scrolling to keep the selection in view; its top stays where the full list would put it, so it does not jump as the filter narrows it. When nothing matches it says `No matching items`, and a list without items `No items`. In a narrow window a dialog is as wide as the window leaves room for, its message wrapped to that width; in a short one it shows its message's first lines, and a pick list the items that fit. A title too long for the box is cut with `…`.

**A form** (`FillAsync`) asks for several texts at once, such as a commit's title and message. It is up to 80 columns wide, so that a field shows 72 and the cursor. Each `FormField` has its label above it and is one line, or, with `IsMultiline`, several, wrapped at spaces, in as many rows as the window leaves, up to 12. Tab and Shift+Tab go through the fields and the two buttons. Enter goes from a line to the next field, makes a new line in a longer text, and presses a button. `Validate` is asked when the user answers, and what is wrong shows above the buttons until something is typed; `TextChanged` hears of each change, so a feature can keep what was typed when the form is closed.

**The filter** matches the typed letters in order, not necessarily side by side, ignoring case, as fzf and VS Code's Quick Open do: `wbd` matches `WorkbenchDialogs`. Words separated by spaces must each match, in any order. Items rank by how well they match: letters at the start of the title, of a word, or of a part of a camelCase name, letters side by side, and the same case score higher, and gaps lower; the shorter title wins a tie, then the earlier. The letters matched are drawn in `dialog.match`. An empty filter shows every item in the order given. Filtering works out only the scores (`FuzzyMatcher.Filter`, in `Termde.Core/Text`), and the letters matched only for the rows shown, so a list of 100,000 paths filters in under a tenth of a second on the loop thread ([findings/0043](../findings/0043-fuzzy-filter-traced-every-match.md)).

**A pick list with a preview** (`Preview`) is large: it takes the window less a tenth of it on each side, the filter across its top, and below the line its items at the left, as many as fit, and the selected item's preview at the right, past a line down the box. The items take half the box's width, or the share in percent given by `ListWidthPercent` (20 to 80; the settings editor's rows take 60, for a whole key with its value). The preview shows while the items keep 36 columns and the preview 24, and the window is 7 rows high or more (a row for an item): from 92 columns at half. In a smaller window the items take the whole box. `Preview` gives the lines for an item; it is asked each time the selection changes, on the loop thread, with a token canceled when the selection changes again or the list closes, so slow work, such as reading a file, belongs on another thread. The preview shown stays until the next one arrives, one that arrives after its item is no longer selected is dropped, and one that fails shows nothing. Lines are cut to the preview's width, or with `WrapsPreview` wrapped at spaces, a word too long for a line broken where it must, for a preview of sentences such as a setting's description; those below the preview are left out, and control characters show as their notation (`^I` for a tab), so a preview expands tabs itself. The File Finder is one ([file-finder.md](file-finder.md)):

```
┌─ Go to File ──────────────────────────────────────────────────┐
│ > main                                                        │
├──────────────────────────────┬────────────────────────────────┤
│ src/main.cs                  │ class Main                     │
│ tests/MainTests.cs           │ {                              │
│                              │     int x;                     │
│                              │ }                              │
└──────────────────────────────┴────────────────────────────────┘
```

**A list's id** (`Id`) names it for key bindings: while it is open, the context key `pickList` holds it (`PickListContextKeys.Id`), so a binding with `when = "pickList == fileFinder"` and a command available in dialogs act in that list only, as the File Finder's Ctrl+T does: it notes that the file goes in a new tab, then answers the list as Enter does (`IWorkbench.AcceptDialog`). Such a binding on Space can leave Space to the filter while text is typed, with `!dialogHasText`, as the settings editor's does.

**Opening on an item, descriptions, and filling again.** `SelectedIndex` opens a list with that item selected, in the middle of its rows, when it matches the list's starting text; otherwise the best match is, as always. With `SearchesDescriptions`, the filter also keeps an item whose title does not match when each word typed matches its title or is part of its description, ignoring case; such items come after those whose titles match, in the list's order. `IWorkbench.RefreshPickList(id)` fills the open list with that id again from its `ItemsFor`, for items whose text changed while it was open: the item at the same index stays selected and the rows keep their place, `SelectionChanged` hears of the new item, and its preview is asked for again. It returns false when no list with that id is open. The settings editor uses all three, so a value changed in the list shows at once, and the list opens again on the setting after a value is chosen elsewhere.

**In code**, a feature asks through `IDialogService`, registered in the container (the workbench implements it), from any thread. A dialog's records are in `Termde.Sdk/Views/Dialogs.cs`:

```csharp
string? answer = await dialogs.ConfirmAsync(new Confirmation
{
    Title = "Unsaved Changes",
    Message = "Save the changes to a.txt?",
    Buttons = [new DialogButton("save", "Save"), new DialogButton("discard", "Don't Save"), new DialogButton("cancel", "Cancel")],
});

string? name = await dialogs.PromptAsync(new TextPrompt
{
    Title = "New File",
    Placeholder = "file name",
    Validate = text => text.Contains('/') ? "A name cannot contain '/'." : null,
});

PickListItem<string>? picked = await dialogs.PickAsync(new PickList<string>
{
    Title = "Colorscheme",
    Placeholder = "colorscheme name",
    Items = [.. names.Select(name => new PickListItem<string>(name, name) { Description = DescribeScheme(name) })],
    SelectionChanged = item => Apply(item?.Value),
});
```

`Validate` returns what is wrong with the text, or null; `SelectionChanged` is told each time the selected item changes, and of the item selected when the list opens (null when nothing matches), as to try a colorscheme out; a preview beside the list is `Preview`'s (above). Both run on the loop thread. Each method takes a `CancellationToken` that takes the question back: the dialog closes, or never opens, and the task is canceled; closing the workbench cancels them all. `IWorkbench` has `AcceptDialog`, `CancelDialog`, `MoveDialogSelection`, `EditDialogText`, and `CompleteDialogText`, which the commands run.

An item's `Keys` are shown at the right end of its row in `text.keys`, as a menu shows its items' keys, such as the keys that run a command in the command palette; a row too narrow for them and 12 cells of the title leaves them out.

**A list that follows its text.** A pick list may open with text (`Text`), and may give its items for the text as it changes (`ItemsFor`), as Open File lists the folder its path names so far (`PathCompletion`, in `Termde.Core/Editors`). `ItemsFor` returns a `PickListItems`: the items, and the part of the text that filters them, such as the name after the path's last slash; returning the same list again keeps it, so the list is read again only when it changes. An item with a `Completion` is one Tab completes the text to (`dialog.complete`), and with `CompletesOnAccept` Enter does the same instead of choosing it, as for a folder. `ItemsFor` runs on the loop thread, each time the text changes, so it must be quick and must not throw.

## Command palette
The command palette finds a command by name and runs it: Ctrl+P (`palette.show`, a default binding), or View > Command Palette. It is a pick list ([Dialogs](#dialogs)) of the commands that apply where it was opened, each as `Category: Title` with the keys that run it there at the right of its row, filtered as you type, category included: each word typed matches letters in order, so `fsave` and `save file` both match File: Save.

```
┌─ Command Palette ────────────────────────────────────────┐
│ > save                                                   │
├──────────────────────────────────────────────────────────┤
│ File: Save                                        ctrl+s │
│ File: Save All                                           │
│ File: Save As...                                         │
│ File: Save with Encoding...                              │
└──────────────────────────────────────────────────────────┘
```

- **Which commands:** those that apply where the palette was opened (`ICommandDispatcher.IsEnabled`, checked before its list opens), so those of an open menu or a dialog, and the editor's while the focus is elsewhere, are left out, as is the palette's own. The commands run from the palette come first, the most recent first (the last 50, kept in a workspace's session), then the others by name.
- **The keys shown** are those of the binding with the highest priority, among those that run the command without arguments, whose condition holds where the palette was opened, so a key shown works there; a command with none shows no keys.
- **Running:** Enter runs the command chosen once the list has closed, so the dialog does not hold it back, where the palette was opened, as invoked from the palette (`CommandSource.Palette`). A command with required arguments asks for each first in a prompt titled with the command, which says what the argument is and checks it as it is typed (`Enter a whole number.`); its optional arguments keep their defaults. Escape at the list or a prompt runs nothing.
- It opens once at a time: Ctrl+P while it is open, or pressed twice before it shows, does nothing more.

**In code**, `CommandPalette` (in `Termde.Core/Commands`) contributes the command, its binding, and its menu item; `ShowAsync` opens it, and `Recent` lists the ids run from it. A command needs nothing to be in the palette: every registered command is, where it applies. Give a command a `Title` and `Category` that read well together, since the palette shows them that way, and mark the arguments a command cannot do without `IsRequired`, so the palette asks for them.

## The mouse
While the setting `input.mouse` is on (the default), the frontend hands every click, drag, and wheel turn to the workbench (`HandleMouse`, with a `MouseEvent` from `Termde.Sdk/Input` whose cells count from 0). While a dialog is open, the mouse works it and nothing else ([Dialogs](#dialogs)). A click on a menu's title opens the menu, and while a menu is open the mouse works it ([Menu bar](#menu-bar)). A click on an icon bar entry, its icon or the row below it, activates the entry; a click elsewhere gives the focus to the region under it, on the tab strip also shows or closes a tab ([Tabs](#tabs)), on the find bar puts the keyboard in a field at the cell clicked, flips a toggle, presses a button, or closes the bar ([editor.md](editor.md#find-and-replace)), in a tree view selects the item clicked and opens, expands, or collapses it ([Tree views](#tree-views)), and in an editor places the cursor, taking the keyboard back from the find bar, which dragging extends into a selection, and a second click on the same cell within half a second selects a word ([editor.md](editor.md#the-mouse)). A middle click on a tab closes it, and in an editor pastes the primary selection there ([editor.md](editor.md#the-clipboard)): the workbench raises `EditorMiddleClicked` for it, and `MouseSelectionEnded` when a drag or a double click leaves text selected. Pressing on a panel's border (the side panel's right column, the bottom panel's top row) and dragging resizes the panel, as far as the editor area keeps its least size, until the button is released. The wheel scrolls the view under the pointer by three lines, or an editor or a tree by three rows, without moving the focus, the cursor, or the selection; over the tab strip, it scrolls the strip by a tab. While mouse reports are on, most terminals select text, and paste with the middle button, with Shift held.

## Drawing
The terminal frontend draws a frame after each batch of events (keys, the mouse, a resize, posted work, a timer), and only when the snapshot's version or the terminal's size changed, so an idle termde writes nothing. A command that changes the editor thousands of times sets `Workbench.HoldsEditorView`, so one snapshot shows all of it. Spectre.Tui's renderer then writes only the cells that differ from the last frame. After a resize or a resume the screen is cleared and painted in full, because the renderer assumes the screen still shows its last frame (`findings/0021`).

Each region shown is filled with its token (`menubar`, `iconbar`, `sidepanel`, `editor`, `bottompanel`, `statusbar`, `commandline`) and its border drawn over it. The menus' titles go where the core laid them out, each mnemonic in `menubar.mnemonic`, and the open menu's title in `menu`, as the top of the menu below it. The icon bar's entries go one every two rows from its top while they fit, each icon centered, its row in the entry's token and the selected entry's in `iconbar.selected` over it. The editor area's first row is the tab strip, in `tabs`: each tab where the core laid it out, the tab shown in `tabs.active`, a disk mark in `tabs.disk-changed`, and the modified marker in `tabs.modified`. A panel's view has its title on its first row: in the side panel in `sidepanel.title`; in the bottom panel in its top border, in `bottompanel.title`. An editor's rows show their gutter, in `editor.gutter` down the editor's left side, and their text over the row's highlight, such as `editor.current-line`, which reaches the editor's right edge; [editor.md](editor.md#what-an-editor-shows) has the rest. The find bar, below the editor's rows, is filled with `editor.find`: its top row a line in `border` with the status two cells in, then each field's label, its cells in `editor.find.field` with its text over them (in `editor.selection` while all of it is selected), the toggles in `editor.find.toggle` when on and `text.muted` when off, the close button and the replacement's buttons, and the part the keyboard is on in `editor.find.selected` over its own style. Hints are centered in their region. Notifications are boxes at the bottom right of the editor area, at most 60 columns wide and six lines of wrapped text, the newest lowest; in an editor area narrower than 18 columns they are not drawn. The open menu is drawn over everything: a box filled with `menu`, its border and the lines between groups in `border` over `menu`, each item's title and keys (`menu.keys`) in their columns, the selected item's row from border to border in `menu.selected`, and disabled items in `menu.disabled`. The open dialog is drawn over everything, notifications included: a box filled with `dialog`, its border, title, and lines in `dialog.border`, its message's lines and the text field's text, a placeholder in `text.muted`, each item's title with the letters the filter matched in `dialog.match`, the selected item's row from border to border in `dialog.selected`, and the buttons, the selected one in `dialog.selected`. Last, the cursor is put where the snapshot says, unless a notification covers its cell outside the dialog.

## Text views
A feature shows read-only text with `OpenTextView(id, title, lines)` in the editor area, or `OpenTextView(region, id, title, lines)` in the side or bottom panel. Each region keeps its views in the order they were last shown: opening one puts it on top (in the editor area, in a new tab), and opening an id that is already open there brings it back to the top where it was scrolled to, keeping its tab's place. `UpdateTextView(region, id, lines)` replaces an open view's text without showing it. The key bindings view (`keys.showBindings`, Ctrl+K Ctrl+S) is the first: it opens in the editor area, shows what `termde --list-keys` prints, with headings and problems styled, and refreshes when the bindings change while it is open, shown or not. Editors open in the editor area too, each in a tab beside the text views ([editor.md](editor.md)), and the icon bar's entries open their views in the side panel ([Icon bar](#icon-bar)).

| Command | Default keys |
|---|---|
| `view.scrollUp`, `view.scrollDown` | `up`, `down` |
| `view.pageUp`, `view.pageDown` | `pageup`, `pagedown` |
| `view.scrollToTop` | `home`, `ctrl+home` |
| `view.scrollToBottom` | `end`, `ctrl+end` |
| `view.close` | `escape` |

All of them act on the region with the focus, and apply only while it shows a text view (the condition `textViewFocus`); `view.close` closes the view's tab in the editor area, and leaves the side panel's views open, since the icon bar switches them.

## Tree views
A feature shows items in a tree with `OpenTreeView(region, id, title, provider, emptyText)`, in the side or bottom panel only; the Explorer is the first ([explorer.md](explorer.md), which lists the keys). The provider, an `ITreeDataProvider` (in `Termde.Sdk/Views`), does these things:

- `GetChildrenAsync(parentId)` gives an item's children, or the top-level items for `null`, in the order to show them. The tree asks each time the item is expanded, so nothing is read before it is needed, and it may await I/O: the rows change when the answer comes, and an answer older than the one shown is dropped. It should not throw.
- `Open(item, keepFocus)` opens an item that does not expand, chosen with Enter, Space, or a click.
- `Decorate(item)` may give an item another color and a letter at the row's right end, such as the Explorer's for changed files. It is asked each time the rows are made, so it must be quick; `RedrawTree` has the rows made again when the answers changed. It is optional.
- `Collapsed(id)` says that everything below an item is out of sight, so the provider can stop watching it.

A `TreeItem` has an id, unique in the tree, a label, whether it expands, an icon for each style and another for when it is expanded (an empty glyph shows none in that style), and the theme token its label and icon are drawn in. Ids are what the tree remembers: an item given again with the same id keeps its place, its expansion, and the selection.

The tree keeps the rest. `RefreshTree(region, id, itemId)` asks again for the children of an item that changed, if they are shown; `RevealTreeItemAsync(region, id, path)` expands the items of a path of ids and selects the last, without moving the focus; `GetTreeSelection` gives the id selected. `GetExpandedTreeItems` gives the ids of the items expanded in sight, from the top, and `ExpandTreeItems(region, id, itemIds)` expands items again without selecting them: an item the tree does not have yet waits, and is expanded when the provider gives it, so a folder and the folders below it come back level by level, as a session restores them. A waiting id is forgotten when it comes as an item that cannot expand, by Collapse All, or when the view closes. The commands work the tree with the focus, through `MoveTreeSelection`, `ExpandTreeItem`, `CollapseTreeItem`, `OpenTreeItem`, and `CollapseTree`. The selected row is drawn in `tree.selected` across the panel while the tree has the focus, and in `tree.selected.inactive` otherwise. A frontend gets a `TreeView` in the snapshot, with the rows in sight as styled text.

## Tabs
Every view open in the editor area, an editor or a text view, has a tab on the area's first row, in the order the views were opened: a new one goes after the others. A tab shows the buffer's file name or the view's title, then its button: `×` closes it, and a buffer with unsaved changes shows `●` in its place. A buffer whose file was deleted on disk is marked `(deleted)`, and one whose file changed on disk while it had unsaved changes `(changed on disk)` ([buffers.md](buffers.md#files-changed-on-disk)). Control characters in a name are shown as the editor shows them (`^I`).

```
 Program.cs ×  Startup.cs ×  Widget.cs (deleted) ●  Settings.cs ×
```

**A file opened in the tab shown** takes that tab, in place of the file it showed, as the File Finder's Enter does ([file-finder.md](file-finder.md)) and as Vim's `:e` does: the buffer it showed stays open without a tab, with its unsaved changes, which quitting still asks about, and opening its file again shows it, in a tab once more. A file that already has a tab shows that tab instead.

| Command | Default keys | What it does |
|---|---|---|
| `tabs.next`, `tabs.previous` | `ctrl+right`, `ctrl+left`, while the editor area has the focus (`editorFocus`) | Shows the next or the previous tab, going around at either end, and gives the editor area the focus |
| `tabs.close` | `ctrl+w` (standard preset), while the editor area has the focus | Closes the tab shown, asking first when its file has unsaved changes |

The three apply while a tab is open (`editorHasTabs`), and are in the menus: Close Tab in File, Next Tab and Previous Tab in View.

Ctrl+Left and Ctrl+Right cycle tabs, as the design asks, so moving by word is on Ctrl+Up and Ctrl+Down ([editor.md](editor.md#moving-the-cursor)). Any of them can be bound to other keys ([keymaps.md](keymaps.md)).

**Closing a tab** closes a text view at once. An editor's tab closes its buffer (`BufferManager.Close`), and the editor with it; for a buffer with unsaved changes it asks first whether to save them: Save, Don't Save, or Cancel ([editor.md](editor.md#file-commands)). Then the editor area shows the view shown before: the workbench keeps the views in the order they were last shown, which for buffers is also `BufferManager.RecentlyUsed`'s.

**With the mouse**, a click on a tab shows it, a click on its button (or the cell after it) closes it, and a middle click anywhere on it closes it.

**When the tabs do not fit**, the strip scrolls by whole tabs: the row's first and last cells become scroll buttons, `‹` and `›`, each shown while tabs are hidden on its side, and the tab shown is kept whole on the strip. A click on a scroll button, or the wheel over the strip, moves it by a tab; it stays where it is put until another tab is shown, and stops when the first or the last tab is in view. A tab wider than the whole row is cut.

The glyphs follow `workbench.icon-style`:

| | `unicode` | `nerd-font` | `ascii` |
|---|---|---|---|
| Close | `×` | U+F00D | `x` |
| Unsaved changes | `●` | U+F111 | `*` |
| Scroll buttons | `‹`, `›` | U+F104, U+F105 | `<`, `>` |

**In code**, `Workbench` (in `Termde.Core/Views`) has `TabIds`, `NextTab(backward)`, `ShowTab(id)`, `CloseTab(id)`, `CloseActiveTab()`, and `ScrollTabs(count)`; closing an editor's tab raises `EditorCloseRequested`, which `EditorService` answers by closing the buffer, through `FileActions.CloseAsync` when it has unsaved changes (without `FileActions`, as in some tests, such a buffer stays open with a warning). `IWorkbench.CloseActiveView` closes the tab shown while the editor area has the focus. Features open files through `IFileOpener` (`Termde.Sdk/Views`, implemented by `FileActions`): `OpenFile(path, EditorPlacement.OwnTab)` in a tab of its own, as everything else does, or `EditorPlacement.ActiveTab` in the tab shown; a binary file asks first, as Open File does. The snapshot's `AreaView.Tabs` is a `TabStripView`: the tabs shown, each a `TabView` laid out in window cells (id, title, mark, button, whether its buffer has unsaved changes, whether it is shown, column, and width), how many tabs are hidden on each side, and the scroll buttons' glyphs. The core lays the strip out and the frontend only draws it, so a click lands on the tab drawn.

## Context keys
| Key | True when |
|---|---|
| `menuOpen` | a menu is open; the keys of the focus below are all false meanwhile |
| `dialogOpen` | a dialog is open; the keys of the focus below are all false meanwhile |
| `dialogHasInput` | the open dialog has a text field: a prompt or a pick list |
| `dialogHasList` | the open dialog is a pick list |
| `dialogHasButtons` | the open dialog has buttons: a confirmation |
| `dialogCanComplete` | the item selected in the open pick list completes its text, as a folder in Open File does |
| `dialogHasText` | the open dialog's text field has text in it, as a pick list's filter does once something is typed |
| `pickList` | not true or false but the open pick list's id, such as `fileFinder` ([file-finder.md](file-finder.md)) or `settings` ([configuration.md](configuration.md#the-settings-editor)); empty while none is open, or the one open has none |
| `iconBarFocus` | the icon bar has the focus |
| `editorFocus` | the editor area has the focus |
| `sidePanelFocus` | the side panel has the focus |
| `bottomPanelFocus` | the bottom panel has the focus |
| `textViewFocus` | the region with the focus shows a text view on top |
| `treeFocus` | the region with the focus shows a tree view on top, such as the Explorer |
| `focusedTree` | not true or false but the id of that tree view, such as `explorer`; empty when there is none |
| `treeHasSelection` | an item is selected in that tree view |
| `editorTextFocus` | the editor area has the focus and shows an editor on top, and the keyboard is not in the find bar ([editor.md](editor.md#moving-the-cursor)) |
| `noteOpen` | the box by the cursor is open, with what a name means or a call takes |
| `hoverOpen` | it is, and says what a name means |
| `completionOpen` | the list of completions is open |
| `completionTakesEnter` | it is, and Enter puts the selected one in the text rather than starting a line |
| `completionAtWord` | it is not, and Tab would open it: the cursor is right after a word, a `.`, a `::`, or a `->` in code that a running language server completes |
| `findOpen` | the find bar is open over the editor on top of the editor area ([editor.md](editor.md#find-and-replace)) |
| `findFocus` | the keyboard is in the find bar: the editor area has the focus, and no menu or dialog is open |
| `findPart` | the part of the find bar the keyboard is on, while it is: `query`, `matchCase`, `wholeWord`, `regex`, `replacement`, `replace`, or `replaceAll` |
| `findFieldFocus` | the keyboard is in one of the find bar's text fields |
| `editorHasTabs` | the editor area has a tab open |
| `activeEditor` | the editor area shows an editor on top, wherever the focus is: the file commands act on its file ([editor.md](editor.md#file-commands)) |
| `editorFileType` | the id of that editor's file type, such as `python` (empty while there is none), for a binding of one file type: `when = "editorFileType == makefile"` ([file-types.md](file-types.md)) |
| `sidePanelVisible` | the side panel is turned on (a window too small for it may still hide it) |
| `bottomPanelVisible` | the bottom panel is turned on |

## Status bar
The status bar is a row of **segments**: the editor's mode and the file the editor area shows at the left, and where its cursor is and how the file is written at the right, with a separator between neighbors.

```
 src/Termde.Core/Buffers/PieceTable.cs ●    Ln 42/311 13% │ 42:8 │ Spaces: 4 │ C# │ UTF-8 LF
```

For the view the editor area shows, the workbench makes these segments each time it publishes:

| Segment | Shows | End and order | Priority |
|---|---|---|---|
| `workbench.mode` | Vim's mode in Vim mode ([vim-mode.md](vim-mode.md)), in `statusbar.mode.*`; `Selecting` while the editor is in selection mode ([editor.md](editor.md#selecting)), in `statusbar.mode` | left, -200 | 150 |
| `workbench.inputNote` | What else the way of editing says, such as `recording @a` in Vim mode, in `statusbar.pending-keys` | left, -199 | 150 |
| `workbench.pendingInput` | What is typed so far of a Vim command, such as `2d`, in `statusbar.pending-keys` | right, 0 | as a message |
| `workbench.file` | The file's path from the workspace folder; a file elsewhere by its whole path, with `~` for the home folder; an untitled buffer by its name (`Untitled-1`). Then `[RO]` (a lock with Nerd Font icons) while the file is read-only, and `●` while it has unsaved changes | left, -100 | 100, shortened from its start |
| `workbench.diagnostic` | The problem at the cursor, or the worst on its line, with its sign ([language-servers.md](language-servers.md#the-problems-they-find)) | left, -50 | 60, kept whole, then shortened from its end |
| `workbench.lines` | The cursor's line out of the lines and how far through them it is (`Ln 42/311 13%`); for a text view, the lines it shows (`3-24 of 140`, or `empty`) | right, 100 | 50 |
| `workbench.cursor` | The cursor's line and column (`42:8`), the column counted in cells, as VS Code counts it ([editor.md](editor.md#what-an-editor-shows)) | right, 200 | 200 |
| `workbench.indentation` | The indentation in effect: `Spaces: 4`, the size of a level of spaces, or `Tabs: 8`, the width of a tab, in `statusbar.indentation` ([file-types.md](file-types.md#the-status-bar-and-change-file-type)) | right, 240 | 30 |
| `workbench.file-type` | The file type's name (`Python`, `Plain Text`), in `statusbar.file-type` ([file-types.md](file-types.md)) | right, 260 | 40 |
| `workbench.encoding` | The encoding the next save writes and the line ending (`UTF-8 LF`, `UTF-8 with BOM CRLF`, `UTF-16 LE LF`; [files.md](files.md)) | right, 300 | 25 |

And on events:

| Segment | Shows | End and order | Priority |
|---|---|---|---|
| `keys.pending` | The key sequence in progress, from `PendingKeysChanged` | right, 0 | 300 |
| `workbench.message` | A message set with `ShowStatusMessage(text, duration)`. A sequence that was dropped, such as Ctrl+K followed by an unbound key, shows `ctrl+k x is not bound to a command` for five seconds | left, 0 | 300, kept whole, then shortened from its end |
| `iconBar.selection` | The selected icon bar entry's title, while the icon bar has the focus | left, 0 | 300, kept whole, then shortened from its end |
| `workspace.restricted` | `Restricted`, in `statusbar.restricted` (bold), while the workspace open is not trusted, from `WorkspaceTrustChanged` and `WorkspaceChanged` ([workspaces.md](workspaces.md#trust)) | left, -300 | 175 |
| `problems.errors`, `problems.warnings` | How many errors and warnings there are in all files (`● 2`), in `text.error` and `text.warning`; nothing when there are none | right, 50 and 51 | 120 |
| `vcs.branch` | The branch of the file's repository, in `statusbar.branch` ([version-control.md](version-control.md#what-it-shows)) | left, -150 | 45, shortened from its end |

The fields follow the buffer. Its name, its unsaved changes, its file on disk, its file's properties (read-only, encoding, line ending: `BufferChangeKind.PropertiesChanged`), and its file type (`BufferChangeKind.FileTypeChanged`) each publish a new snapshot when they change, as does a change to the settings the indentation comes from; a file made read-only or writable is found when the file watcher sees it, or when the terminal regains the focus ([buffers.md](buffers.md)).

### Adding segments
`SetStatus` adds or replaces a segment by id, and `RemoveStatus` takes it away. A `StatusSegment` has an id, its text, its token (drawn over `statusbar`), and its end, and three optional properties:

- `Order`: its place within its end, lowest first reading left to right. Segments with the same order keep the order they were set in, after the icon bar's selection and before the workbench's own.
- `Priority`: which segments stay when the row is too narrow; the lowest goes first. A feature's segment has 0 unless it says otherwise, so it goes before the workbench's.
- `Truncation`: `Start` or `End` lets it be shortened from that side, with `…` (`...` with ASCII icons) where the text was cut; `None`, the default, shows it whole or not at all.
- `KeepWhole`: for text to be read whole, such as a message, segments of lower priority are left out before it is shortened. Without it, a segment that may be shortened is shortened first, as the file's path is, so the segments after it stay.

The workbench lays the segments out in cells (`StatusBarLayout`), as it does the tab strip, and the frontend only draws them. When they do not fit, the segments that may be shortened are cut to 10 cells (one kept whole only once no segment of lower priority is left), then segments are left out, lowest priority first (of two with the same priority, the one further right), and the cells left go back to the shortened ones, the highest priority first. So a narrow window cuts the path from its start, keeping the file's name, then leaves out the encoding, the indentation, the file type, and then the lines, while a message stays whole as long as anything else can make room:

```
 …s/PieceTable.cs  Ln 42/311 13% │ 42:8
```

Control characters in a segment's text are shown as `^X`. The separator is `│` (`|` with ASCII icons), in the status bar's style. In Vim mode the status bar sits above the command line, and while a command there is completed, the choices take its row (`ChoiceBarLayout`).

The branch is such a segment ([version-control.md](version-control.md)).

## A way of editing with modes
`Workbench.EditorInput` takes an `IEditorInput`, a way of editing that has the first say in the editor with the focus: keys nothing is bound to go to its `Press`, which types them (false) or not, and pastes to its `Paste`, both also with no editor open while the editor area has the focus. Its `View` says what the status bar shows as the mode, beside it, and as pending, and the cursor's shape. It can also ask for a line of text (`Line`: a prompt and a `TextField`), which shows in the command line with the text cursor in it, and what can complete it (`Choices`), which takes the status bar's row, say something there while no line is typed (`Message`), and have text marked in the editor (`Highlight`, an `IEditorHighlight`), which the find bar's matches replace while it is open. `InputHistory` keeps the lines typed before. `RefreshEditorInput` redraws all of it. Vim mode is one ([vim-mode.md](vim-mode.md#how-it-works)); without one, keys are typed.

## Notifications
Every notification (`NotificationPosted`, and those posted before the frontend started) is shown, at most three at a time, for 5 seconds (information), 10 seconds (warnings), or 15 seconds (errors). All of them stay in the log and in `INotificationService.Recent`.

## Threads
`Current` can be read from any thread. Everything else, like the rest of the editor's state, belongs to the loop thread, including `SetWindowSize` and `HandleMouse`, which the frontend calls from its loop: code on another thread hands its change to the loop with `IEditorLoop.Post` ([commands.md](commands.md#threads)). The workbench does so itself for the events it follows, so they may be published from any thread, and for dialogs, which may be asked for from any thread; code that asks on the loop thread continues there with the answer. The hosted services start on the loop thread before the frontend's loop runs, under an `EditorLoopSynchronizationContext`, so what they await resumes on the loop once it runs and not on the thread pool (`findings/0045`).

## What comes later
Each phase adds its commands to the menus as it adds them.

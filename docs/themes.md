# Themes
Every color termde shows comes from the theme. Code never names a color: it names the part of the interface it draws with a **theme token** (`statusbar`, `text.error`, `notification.warning`), and the theme says how each token looks. The default theme uses the terminal's own colors; colorschemes, bundled or your own, set others ([colorschemes.md](colorschemes.md) says how to choose and write one). This guide lists the tokens they set, and explains themes in code.

## Tokens
A token's name is lowercase words joined by `-`, in parts joined by `.`, from the general to the particular. A token **inherits** from the token its name extends: `statusbar.pending-keys` from `statusbar`, and a top-level token such as `statusbar` from the terminal's own defaults. A theme sets only what differs, and a token a theme does not set, or that no feature defines, looks like the token it inherits from. A colorscheme can set `statusbar` and have every part of the status bar follow.

Text is drawn **over the area it is in**: the text's token is laid over the area's, so the text keeps whatever its token leaves unset, its background most of all. `text.error` in the editor area is red on the editor's background; in the status bar it is red in the status bar's reverse video. Spectre.Tui replaces a cell's whole style when it writes one (`findings/0008`), so every style is resolved in full before it is drawn.

The workbench's tokens, with how the default theme draws them:

| Token | What it colors | Default theme |
|---|---|---|
| `menubar` | The menu bar, across the top of the window | reverse |
| `menubar.mnemonic` | The letter of a menu's title that opens the menu with Alt, over the menu bar | underlined |
| `menu` | An open menu: its box and its items, under the border (in `border` over `menu`) and the rows drawn in it, and its title in the menu bar | the terminal's colors |
| `menu.selected` | The item the selection is on in an open menu, the whole row | reverse |
| `menu.disabled` | A menu item whose command does not apply where the focus is, its title and its keys | `bright-black` |
| `menu.keys` | The keys bound to a menu item's command, such as `ctrl+q` | bold |
| `iconbar` | The icon bar at the far left: its icons and background | the terminal's colors |
| `iconbar.item` | An entry's icon, and the cells either side of it | `bright-black` |
| `iconbar.item.active` | The icon of the entry whose view the side panel shows | the terminal's foreground, bold |
| `iconbar.selected` | The entry the keyboard selection is on while the icon bar has the focus, over its icon's style | reverse |
| `sidepanel` | The side panel: its text and background, under the hints, views, and text drawn in it | the terminal's colors |
| `sidepanel.title` | The title of the side panel's view, on its first row | bold |
| `editor` | The editor area: its text and background, under the hints, views, and text drawn in it | the terminal's colors |
| `tabs` | The tab strip across the top of the editor area, and the tabs not shown, under them | the terminal's colors |
| `tabs.active` | The tab of the view the editor area shows, over the strip | the terminal's foreground, bold, reverse |
| `tabs.modified` | The modified marker (`●`) of a buffer with unsaved changes, in place of its tab's close button, over the tab | nothing of its own: the tab's style |
| `tabs.disk-changed` | A tab's mark for a file that changed or was deleted on disk (`(deleted)`), over the tab | `yellow` |
| `editor.gutter` | An editor's gutter, left of its text: the sign column and the line numbers, under them | the terminal's colors |
| `editor.line-number` | The line numbers, over the gutter | `bright-black` |
| `editor.line-number.current` | The number of the line the cursor is on | the terminal's foreground |
| `editor.current-line` | The line the cursor is on, under its text, across the editor's width | the terminal's colors: the line number marks the line instead, since the terminal's palette has no color sure to be only a little lighter or darker than its background |
| `editor.selection` | Selected text, over the current line | reverse |
| `editor.control-character` | A control character, shown as `^A` or `<85>` | `cyan` |
| `editor.bracket-match` | The bracket next to the cursor, and the one it goes with | bold, underlined |
| `editor.diagnostic` | What the marks over the text of problems have in common. They are laid over the code's color and the selection | nothing of its own |
| `editor.diagnostic.error` | The mark over the text of an error | underlined in `red` |
| `editor.diagnostic.warning` | The mark over the text of a warning | underlined in `yellow` |
| `editor.diagnostic.info` | The mark over text there is something to know of | underlined in `cyan` |
| `editor.diagnostic.hint` | The mark over the text of a suggestion | underlined in `bright-black` |
| `editor.diagnostic.unnecessary` | The mark over code that has no use, such as an import nothing uses | dim |
| `editor.diagnostic.deprecated` | The mark over the use of something deprecated | struck through |
| `editor.change` | The marks beside changed lines, over `editor.gutter` | the terminal's colors |
| `editor.change.added` | The mark of a line git does not have | `green` |
| `editor.change.modified` | The mark of a line git has otherwise | `blue` |
| `editor.change.deleted` | The mark where lines git has are gone | `red` |
| `diff` | A diff's text, over the editor area | nothing of its own: the editor's style |
| `diff.added` | A diff's lines that are new, and their signs | `green` |
| `diff.added.text` | The part of a new line that differs from the line it took the place of | bold, underlined |
| `diff.deleted` | A diff's lines that are gone, and their signs | `red` |
| `diff.deleted.text` | The part of a line that is gone that differs from the one in its place | bold, underlined |
| `diff.place` | The lines of a diff that say where in the file the next ones are | `cyan` |
| `completion` | The list of completions, the box beside it, and the box by the cursor with what a name means or a call takes: their text and background, under the border (in `border`) and the rows and lines drawn in them. Icons are in the colors of the code (`syntax.*`), and deprecated names in `editor.diagnostic.deprecated` | nothing of its own: the terminal's colors |
| `completion.selected` | The selected completion, the whole row | reverse |
| `completion.match` | The characters of a completion that what is typed matches, and the parameter you are at in a call | `cyan`, bold |
| `editor.find-match` | A match of the find bar's query or of Vim mode's last search. The one selected, or shown while a search is typed, is drawn as selected text | `black` on `yellow` |
| `editor.find` | The find bar at the foot of the editor area: its background, labels, and status, under its line (in `border`), fields, and buttons | nothing of its own: the editor's style |
| `editor.find.field` | The cells of the find bar's query and replacement, under their text (selected text in `editor.selection`) | underlined |
| `editor.find.toggle` | A find toggle (`Aa`, `ab`, `.*`) that is on; one that is off is in `text.muted` | reverse |
| `editor.find.selected` | The toggle or button of the find bar that the keyboard is on, over its own style | bold, underlined |
| `bottompanel` | The bottom panel: its text and background, under the hints, views, and text drawn in it | the terminal's colors |
| `bottompanel.title` | The title of the bottom panel's view, in its top border | bold |
| `text` | Styled text, the base of the text tokens | nothing of its own |
| `text.heading` | A heading, such as the product name in the hints | bold |
| `text.muted` | Text of less importance, such as the command titles next to key hints | `bright-black` |
| `text.keys` | Keys to press, such as `ctrl+k ctrl+s` | bold |
| `text.error` | An error, such as a key binding that could not be read | `red` |
| `text.warning` | A warning, such as a key binding terminals cannot send | `yellow` |
| `text.info` | Something to know, such as the icon of a problem that is neither an error nor a warning | `cyan` |
| `statusbar` | The status bar: its whole row and the segments in it | reverse |
| `statusbar.pending-keys` | The keys of a sequence in progress | bold (and reverse, from `statusbar`) |
| `statusbar.message` | A message, such as a key sequence that is not bound | bold (and reverse) |
| `statusbar.mode` | The mode the editor is in: `Selecting` in selection mode | bold (and reverse) |
| `statusbar.mode.normal` | Vim's Normal mode: `NORMAL` | bold (and reverse), from `statusbar.mode` |
| `statusbar.mode.insert` | Vim's Insert mode: `INSERT` | `green`, bold (and reverse) |
| `statusbar.mode.visual` | Vim's Visual modes: `VISUAL`, `V-LINE`, and `V-BLOCK` | `magenta`, bold (and reverse) |
| `statusbar.mode.replace` | Vim's Replace mode: `REPLACE` | `red`, bold (and reverse) |
| `statusbar.choice` | The completion chosen for the command line, while the status bar's row shows what it can become | bold, not reverse |
| `statusbar.branch` | The branch of the file's repository, with `*` when files changed, and the commits it is ahead and behind | reverse |
| `statusbar.file` | The path of the file the editor area shows, with its markers | reverse, from `statusbar` |
| `statusbar.position` | Where the editor area's view is: the cursor's line and column, or the lines shown | reverse |
| `statusbar.indentation` | The indentation in effect in the editor: `Spaces: 4`, or `Tabs: 8` with the tab's width | reverse |
| `statusbar.file-type` | The file's type, such as `Python` | reverse |
| `statusbar.encoding` | The file's encoding and line ending | reverse |
| `commandline` | The command line, under the status bar in Vim mode; what went wrong is in `error`, and a search that went around in `warning` | the terminal's colors |
| `border` | The lines between regions (the icon bar's and side panel's right column, the bottom panel's top row), drawn over the region they belong to, so they keep its background | `bright-black` |
| `border.focused` | The border of the region with the focus | `cyan` |
| `notification` | A notification box: its text and background | the terminal's colors |
| `notification.info` | The border and title of an information notification | `cyan` |
| `notification.warning` | The border and title of a warning | `yellow` |
| `notification.error` | The border and title of an error | `red` |
| `dialog` | An open dialog: its box and the text in it, under its border and the rows drawn in it | the terminal's colors |
| `dialog.border` | An open dialog's border and title, the lines across it, and the `>` before its text field, over `dialog` | `cyan` |
| `dialog.selected` | The selected item of a pick list, the whole row, or the selected button of a confirmation | reverse |
| `dialog.match` | The characters of a pick list item's title that the filter matched | `cyan`, bold |
| `tree` | A tree view's rows, such as the Explorer's: the marks before folders, and the labels and icons of items without a token of their own, over the panel | the terminal's colors |
| `tree.selected` | The selected item of a tree view, the whole row, while its panel has the focus | reverse |
| `tree.selected.inactive` | The selected item of a tree view, the whole row, while its panel does not have the focus, such as the active file the Explorer shows while you type in it | bold, not reversed |
| `explorer` | The Explorer's files: their names and icons, over the tree's rows | the terminal's colors |
| `explorer.folder` | The Explorer's folders: their names and icons, over `explorer` | `blue`, bold |
| `explorer.ignored` | The files and folders git ignores, in place of `explorer` or `explorer.folder`, unless `explorer.hide-git-ignored` leaves them out | `bright-black` |
| `explorer.added` | Files new to git, and those renamed | `green` |
| `explorer.modified` | Files that changed, and the folders with one that did | `yellow` |
| `explorer.deleted` | Files git no longer has after the next commit | `red` |
| `explorer.untracked` | Files and folders git does not know | `green` |
| `explorer.conflicted` | Files with two changes to choose from, as in a merge | `red`, bold |

The tokens are named in `StyleTokens` (`Termde.Sdk/Views`) and defined in `WorkbenchThemeTokens` (`Termde.Core/Views`), and the Explorer's in `ExplorerThemeTokens` (`Termde.Core/Explorer`). Version control's are in `VersionControlThemeTokens` (`Termde.Core/VersionControl`).

A token drawn over another takes the parents it shares with that one **from the one below**. A tab's marks are drawn over the tab, and `tabs.modified` and `tabs.active` both inherit `tabs`: in the active tab, the marker is on the active tab's background, not on the one set on `tabs`. In the same way line numbers keep the background of `editor.gutter`, and a selection that sets only its text's color that of `editor.current-line` (`findings/0030`).

## Syntax tokens
Highlighted code has the tokens under `syntax` (`SyntaxThemeTokens`, in `Termde.Core/Syntax`). After `syntax.`, a token's name is the start of the TextMate scopes it colors, as a rule of a VS Code theme is: `syntax.keyword.control` colors `keyword.control.flow.cs`. A piece of code has several scopes, one inside another. The innermost one that the theme has a style for decides, by the longest start of its name that has one. So a string's quotes, whose own scope is `punctuation.definition.string`, are drawn as the string unless the theme styles `syntax.punctuation`. A token with no style of its own never decides; it is there for the tokens that inherit it. Selected text, find matches, and control characters are drawn in their own tokens instead of these.

| Token | What it colors | Default theme |
|---|---|---|
| `syntax` | Highlighted code: the base of the syntax tokens, whose names after "syntax." are the starts of TextMate scopes | nothing of its own |
| `syntax.comment` | Comments | `bright-black` |
| `syntax.string` | Strings, with their quotes | `green` |
| `syntax.string.regexp` | Regular expressions | `red` |
| `syntax.constant` | Numbers, characters, and other constants | `magenta` |
| `syntax.constant.language` | The language's own constants, such as true and null | `blue` |
| `syntax.constant.character` | Characters: the base of the escapes' token | nothing of its own |
| `syntax.constant.character.escape` | Escapes in strings, such as \n | `cyan` |
| `syntax.keyword` | Keywords | `blue` |
| `syntax.keyword.control` | Keywords that direct the flow, such as if and return, and preprocessor directives | `magenta` |
| `syntax.keyword.operator` | Operators, such as + and = | the terminal's foreground |
| `syntax.keyword.operator.new` | The new operator | `blue` |
| `syntax.keyword.operator.expression` | Operators that are words, such as typeof | `blue` |
| `syntax.keyword.operator.wordlike` | Other operators that are words, such as CMake's AND | `blue` |
| `syntax.storage` | Words that declare: types such as int, class, and modifiers such as public | `blue` |
| `syntax.variable` | Variables | nothing of its own |
| `syntax.variable.language` | The language's own variables, such as this and self | `blue` |
| `syntax.entity` | Names: the base of the name tokens | nothing of its own |
| `syntax.entity.name` | The names of things declared or used | nothing of its own |
| `syntax.entity.name.function` | Function and method names | `yellow` |
| `syntax.entity.name.type` | Type names | `cyan` |
| `syntax.entity.name.tag` | Tags in markup, keys in YAML, and table names in TOML | `blue` |
| `syntax.entity.other` | Other names | nothing of its own |
| `syntax.entity.other.attribute-name` | Attribute names in markup | `cyan` |
| `syntax.entity.other.inherited-class` | The types a type extends | `cyan` |
| `syntax.support` | Names the language's libraries define | nothing of its own |
| `syntax.support.function` | Library functions | `yellow` |
| `syntax.support.class` | Library classes | `cyan` |
| `syntax.support.type` | Library types, and property names in JSON and CSS | `cyan` |
| `syntax.markup` | Text in markup such as Markdown | nothing of its own |
| `syntax.markup.heading` | Headings | `blue`, bold |
| `syntax.markup.bold` | Bold text | bold |
| `syntax.markup.italic` | Italic text | italic |
| `syntax.markup.underline` | Underlined text and links | underline |
| `syntax.markup.strikethrough` | Text struck through | strikethrough |
| `syntax.markup.inline` | Text in a line: the base of the inline code token | nothing of its own |
| `syntax.markup.inline.raw` | Inline code | `green` |
| `syntax.markup.inserted` | Lines a diff adds | `green` |
| `syntax.markup.deleted` | Lines a diff removes | `red` |
| `syntax.markup.changed` | Lines a diff changes | `yellow` |
| `syntax.invalid` | Text the grammar says is wrong | `red` |

## Styles
A style (`ThemeStyle`) has a foreground and a background color and six attributes: bold, dim, italic, underline, strikethrough, and reverse (foreground and background swapped). An underline can have a color of its own (`UnderlineColor`), which shows in terminals with exact colors, for up to seven different colors in a theme; elsewhere the line has the text's color (`findings/0070`). Each is either set or left to what lies below, so `bold = false` turns off bold that a parent set, where leaving it out keeps it. Whether a terminal shows dim, italic, and strikethrough depends on the terminal.

Colors (`ThemeColor`) are written in any case as:

| Written | Color |
|---|---|
| `default` | The terminal's default foreground or background |
| `black`, `red`, `green`, `yellow`, `blue`, `magenta`, `cyan`, `white` | The terminal's palette colors 0 to 7 |
| `bright-black`, `bright-red`, ... `bright-white` | Its palette colors 8 to 15; most terminals show `bright-black` as grey |
| `color0` to `color255` | Any of the 256 palette colors: 16 to 231 are a 6×6×6 color cube, 232 to 255 greys |
| `#rrggbb` | An exact color |

## The default theme
The default theme uses only the terminal's default colors and its 16 palette colors, the ones the user's terminal theme sets, so termde matches the terminal, light or dark, until a colorscheme is chosen. Palette colors are sent as palette numbers (`ESC[38;5;1m`, or `ESC[31m` on a 16-color terminal), so the terminal's own red is the red shown. Exact colors are sent as they are to terminals with true color and brought down to the nearest of the 256 or 16 colors elsewhere, by what termde detects at startup (`TerminalColors`, from `COLORTERM`, `TERM`, and `NO_COLOR`; `findings/0051`).

## In code
`IThemeService` (in `Termde.Sdk/Themes`) has the theme in use (`Current`) and every token defined (`Tokens`). Features define tokens as they define settings, and register an `IThemeTokenContributor`:

```csharp
public sealed class MenuThemeTokens : IThemeTokenContributor
{
    public static readonly ThemeToken Menu = new("menu", "An open menu: its items and background.", ThemeStyle.Empty);
    public static readonly ThemeToken Selected = new("menu.selected", "The item the selection is on.", new ThemeStyle { Reverse = true });

    public IEnumerable<ThemeToken> GetTokens() => [Menu, Selected];
}
```

`ThemeService` (in `Termde.Core/Themes`) collects them when termde starts, failing at once for a token defined twice or one whose parent is not defined. Its `Default` theme is each token's default style. `CreateTheme(name, styles, ansiColors)` makes a theme that replaces the default styles of the tokens it sets, with the integrated terminal's colors (`Theme.AnsiColors`), and `Apply` (on the editor loop) puts it in use and publishes `ThemeChanged`. The workbench then makes a new snapshot: every `WorkbenchView` carries the theme it is drawn in, so a frontend draws a frame from the snapshot alone and redraws when the theme changes.

`Theme.Resolve(token)` lays a token's style over each token it inherits from, `Resolve(token, area)` lays text over its area, and `Resolve(token, layer, area)` over a layer in it, each without the parents they share with what is below. A theme never changes, and remembers what it resolved, so any thread may read it. In the terminal frontend `TuiTheme` turns resolved styles into Spectre.Tui styles, once per theme, and is the only code there that names a color, an attribute, or a style. `ThemeSourceTests` reads the source to keep it that way, checks that only the theme model and the files that define tokens name a theme color, and checks that this document lists every workbench token. `ColorschemeService` applies colorschemes ([colorschemes.md](colorschemes.md#in-code)).

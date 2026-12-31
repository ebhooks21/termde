# Colorschemes
A colorscheme says how termde looks: the menus, panels, tabs, and status bar, and the colors of highlighted code. termde comes with three, and you can write your own in a text file that takes effect as you save it.

## Choosing one
Edit > Colorscheme (Ctrl+K Ctrl+T, or `Preferences: Choose Colorscheme` in the command palette) lists them all, the one in use selected. The whole window shows each as you move to it with the arrows or by typing part of its name. Enter keeps the one selected and writes it in `config.toml`; Escape goes back. Where a workspace's settings name the colorscheme, the choice is written there instead.

By hand, it is the setting `workbench.colorscheme`:

```toml
[workbench]
colorscheme = "default-dark"
```

| Name | What it is |
|---|---|
| `default` | No colorscheme: the terminal's own colors, light or dark as your terminal is ([themes.md](themes.md#the-default-theme)) |
| `default-dark` | Soft colors on a dark blue-grey |
| `default-light` | Dark colors on a near-white |
| `high-contrast` | Bright colors on black, with no greys for text; what is selected in a list is underlined as well as colored |
| any other | Your file of that name, in the `colorschemes` folder |

## Writing one
Put a `.toml` file in `~/.config/termde/colorschemes/` (`colorschemes` in `$XDG_CONFIG_HOME/termde`). Its file name, without `.toml`, is the colorscheme's name. Name it in `config.toml`, or pick it from the list, then open the file in termde: each time you save, the window takes on its colors.

This is a whole colorscheme, `midnight.toml`:

```toml
[meta]
name = "Midnight"             # what the list calls it; the file's name when left out
extends = "default-dark"      # start from another, and change what differs

[palette]                     # your names for colors
bg = "#1b1e28"
fg = "#c8ccd4"
blue = "#61afef"

[ui]                          # the parts of the window
"editor" = { fg = "fg", bg = "bg" }
"statusbar.mode" = { fg = "bg", bg = "blue", bold = true }

[syntax]                      # highlighted code
"keyword" = { fg = "blue", italic = true }

[ansi]                        # the integrated terminal's 16 colors
blue = "blue"
```

**Start by extending** `default-dark` or `default-light`. They color every part of termde, so you only write what you want different, and parts that later versions add will look right too. What a colorscheme does not set, and none it extends does, is drawn as the default theme draws it, in the terminal's own colors, which may not go with yours.

### Colors
A color is written in quotes, as one of:
- a name from `[palette]`, which comes before any other: once the palette has a `blue`, `"blue"` is yours, not the terminal's;
- an exact color, `"#61afef"`;
- one of the terminal's colors, by name (`"red"`, `"bright-black"`) or number (`"color0"` to `"color255"`), or `"default"` for its own foreground or background ([themes.md](themes.md#styles)).

The colors in `[palette]` are exact ones or the terminal's, not names of others in it.

**Changing the palette of a colorscheme you extend changes it everywhere it is used.** The bundled dark and light ones share these names, so a few lines go a long way:

| Name | What it colors |
|---|---|
| `bg`, `shade`, `raised` | The editor; the panels, tabs, menus, and dialogs around it; the menu and status bars and the current line |
| `selection` | What is selected |
| `fg`, `bright`, `soft`, `grey`, `line` | Text; titles and selected text; less important text; line numbers and comments; borders |
| `red`, `orange`, `yellow`, `green`, `cyan`, `blue`, `magenta` | Highlighted code, messages, and what has the focus |

```toml
[meta]
extends = "default-dark"

[palette]
bg = "#002b36"
shade = "#00212b"
raised = "#073642"
```

### Styles
A style in `[ui]` or `[syntax]` has any of these:

| Key | Value |
|---|---|
| `fg`, `bg` | The color of the text, and behind it |
| `bold`, `dim`, `italic`, `underline`, `strikethrough` | `true` or `false` |
| `underline-color` | The color of the underline, in terminals with exact colors; the text's when left out. A colorscheme can have seven different ones |
| `reverse` | `true` or `false`: swaps the two colors |

What a style leaves out comes from what it is drawn over: `"text.error" = { fg = "red" }` is red on whatever background it is on. `false` turns off what would come from there. A style takes the place of the one the colorscheme you extend has for the same name, whole: to change only its color, write its other keys again.

### The window: `[ui]`
The names are theme tokens, and [themes.md](themes.md#tokens) lists them all with what each colors. A name's parts go from the general to the particular, and each token starts from the one before it: `"statusbar"` colors the whole status bar, and `"statusbar.mode"` only the mode shown in it.

A part drawn over another keeps that one's background unless it sets its own: line numbers are on the gutter's, and the mark of a changed file on its tab's.

### Code: `[syntax]`
The names are the starts of TextMate scopes, the names VS Code's themes use too: `"keyword"` colors every keyword, and `"keyword.control"` those such as `if` and `return`. The longest start wins, and the innermost scope that has a style. [themes.md](themes.md#syntax-tokens) lists those the bundled colorschemes set, but any scope a grammar gives can be used, such as `"variable.parameter"`, `"punctuation"`, or `"entity.name.function.python"`. Names that a [language server](language-servers.md#the-colors-of-names) knows take their colors from here as well.

### The integrated terminal: `[ansi]`
`black`, `red`, `green`, `yellow`, `blue`, `magenta`, `cyan`, and `white`, and the same with `bright-` before them. They are kept for the integrated terminal, which comes in a later version.

## Extending
`extends` names any colorscheme, bundled or yours, and that one may extend another. Palettes are laid over one another first, then the styles, yours last.

A file with a bundled colorscheme's name takes its place, and can extend it: a `default-dark.toml` with `extends = "default-dark"` changes the bundled one wherever it is used. The name `default` is taken: a file of that name is not used.

## When something is wrong
Mistakes show as notifications with the file and line as soon as you save, naming what you may have meant:

```
~/.config/termde/colorschemes/midnight.toml line 12: There is no theme token statusbar.mod; did you mean statusbar.mode?
~/.config/termde/colorschemes/midnight.toml line 15: "bleu" is not a color; did you mean "blue"? It was ignored.
```

Only what is wrong is left out. A file that cannot be read at all, because it is not valid TOML or extends a colorscheme that is not there, leaves the colors as they were until it is fixed, or the terminal's own when termde has just started. `termde --check-config` lists every problem of the colorscheme in use.

## Terminals with fewer colors
Exact colors are shown exactly where the terminal says it has true color (`COLORTERM=truecolor`), and brought down to the nearest of 256, or of 16, elsewhere. The bundled ones are checked to stay readable in all three. In 16 colors, close shades become the same, so make what matters, such as `selection`, clearly different from the background.

If yours has true color but the colors look rough, as over SSH, which seldom passes `COLORTERM` on, set it there: `export COLORTERM=truecolor`. In a terminal without colors, or with `NO_COLOR` set, colorschemes do not apply: the default theme marks a selection with reverse video, which such a terminal still shows.

## In code
| Class (`Termde.Core/Themes`) | What it does |
|---|---|
| `ColorschemeReader` | Reads one file: its palette, its styles with their colors as written, and its problems with their lines |
| `ColorschemeCatalog` | Finds colorschemes by name, yours before the bundled ones (`Themes/Colorschemes/*.toml`, embedded), and loads one with those it extends into a `Colorscheme` |
| `ColorschemeService` | Puts the one the setting names in use through `ThemeService`, watches its files and those it extends (`FileChangeWatcher`), and shows another for a while (`Preview`, `EndPreview`) |
| `ColorschemePicker` | The command `colorscheme.choose`: a pick list whose `SelectionChanged` previews, and which writes the setting with `ConfigurationWriter` |

`BundledColorschemeTests` measures the contrast of everything the workbench draws over anything else, in exact colors and as brought down to 256 and 16. A token added to termde with a color of the terminal's in its default style needs one in `default-dark.toml` and `default-light.toml`, or the test that no part is left in the terminal's colors fails.

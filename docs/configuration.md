# Configuration
termde reads its settings and key bindings from TOML files, edited by hand or, for settings, through the settings editor (Edit > Settings). This guide covers the files, how they combine, the settings, the settings editor, key bindings, how problems are reported, live reload, and how a feature defines its own settings and changes them in the files. The full user-facing reference arrives with Phase 19.

## The files
| File | Layer | Where |
|---|---|---|
| User | `User` | `$XDG_CONFIG_HOME/termde/config.toml` (default `~/.config/termde/config.toml`), or the file given with `--config <file>` |
| Workspace | `Workspace` | `.termde/settings.toml` in the workspace's root, the folder termde opens when it has a `.termde/workspace.toml`. It applies only once the user trusts the workspace |

Neither file has to exist. For each setting, the workspace's value wins over the user's, which wins over the built-in default. Key bindings from the files go to the keymap's `User` and `Workspace` layers, above termde's default bindings (see [keymaps.md](keymaps.md)).

A workspace's settings file can bind keys, so termde asks the first time a workspace opens whether the user trusts its files, and applies the file only once they do; trusting the workspace later, from the Workspace menu, applies it at once, and no longer trusting it takes it away. A plain folder's `.termde/settings.toml` does not apply at all: Initialize Workspace makes the folder a workspace. [workspaces.md](workspaces.md) covers workspaces and trust.

## Settings
A setting's key is a section and a name of lowercase words joined by hyphens, such as `keys.sequence-timeout`. In TOML it can be written in a table or as a dotted key; both lines below set the same setting:

```toml
[keys]
sequence-timeout = 500

# or, anywhere in the file:
keys.sequence-timeout = 500
```

| Setting | Type | Default | Meaning |
|---|---|---|---|
| `keys.preset` | text: `standard` or `vim` | `"standard"` | The set of key bindings under your own: `standard` for conventional editing keys (Ctrl+Z to undo, Shift with the arrows to select), `vim` for Vim mode, which View > Vim Mode turns on and off ([vim-mode.md](vim-mode.md), [keymaps.md](keymaps.md#presets)) |
| `keys.sequence-timeout` | whole number, 0 to 10000 | `1000` | How long a key sequence, such as `ctrl+k ctrl+s`, waits for its next key, in milliseconds; `0` waits until the next key (Vim's `timeoutlen`) |
| `input.escape-timeout` | whole number, 0 to 1000 | `50` | How long a lone Escape waits for the rest of an escape sequence before it counts as the Escape key, in milliseconds (Vim's `ttimeoutlen`); `0` does not wait, so sequences split between reads arrive as separate keys. Not used with the kitty keyboard protocol, where Escape is unambiguous |
| `input.mouse` | `true` or `false` | `true` | Whether the terminal sends mouse clicks, drags, and the wheel to termde; while on, most terminals select text with Shift held |
| `input.kitty-keyboard` | `true` or `false` | `true` | Whether termde uses the kitty keyboard protocol when the terminal supports it, so chords such as `ctrl+shift+s`, `ctrl+i`, and `ctrl+enter` can be told apart |
| `editor.undo-limit` | whole number, 1 to 100000 | `1000` | How many steps undo keeps for each buffer; beyond it the oldest are dropped (Vim's `undolevels`) ([buffers.md](buffers.md)) |
| `files.encoding` | text: `auto` or an encoding | `"auto"` | The encoding to read files without a byte order mark in, and to save new files in, such as `utf-8`, `utf-8-bom`, `utf-16le`, `latin1`, or `windows-1252`; `auto` detects UTF-8 and UTF-16 and saves new files as UTF-8 ([files.md](files.md)) |
| `files.fallback-encoding` | text: an encoding that gives every byte a character | `"windows-1252"` | The encoding to read files in when they are not valid in the detected or chosen one, so they save back unchanged; also `latin1` or `iso-8859-15` |
| `files.line-ending` | text: `auto`, `lf`, `crlf`, or `cr` | `"auto"` | The line ending of new files and of files without line breaks; `auto` is CRLF on Windows and LF elsewhere. Files with line breaks keep theirs |
| `files.large-file-size` | whole number, 1 to 1024 | `20` | The size from which a file opens in large-file mode, in megabytes: features that read the whole text, such as syntax highlighting and language servers, leave it alone |
| `files.editorconfig` | `true` or `false` | `true` | Whether `.editorconfig` files apply; their charset, line ending, indentation, trailing whitespace, and final line break win over these settings |
| `files.trim-trailing-whitespace` | `true` or `false` | `false` | Whether saving removes spaces and tabs at the ends of lines; `.editorconfig`'s `trim_trailing_whitespace` wins ([files.md](files.md#saving)) |
| `files.insert-final-newline` | `true` or `false` | `false` | Whether saving ends text that does not end with a line break with one; `.editorconfig`'s `insert_final_newline` wins |
| `editor.line-numbers` | text: `absolute`, `relative`, or `off` | `"absolute"` | How the gutter numbers lines: each line's number, each line's distance from the cursor's line (which shows its own), or none ([editor.md](editor.md#settings)) |
| `editor.soft-wrap` | `true` or `false` | `false` | Whether lines too long for the editor wrap onto more rows instead of the editor scrolling sideways |
| `editor.scroll-off` | whole number, 0 to 100 | `5` | How many rows the editor keeps above and below the cursor when the keyboard moves it; at most half the editor's height counts (Vim's `scrolloff`) |
| `editor.semantic-colors` | `true` or `false` | `true` | Whether names are colored as what a language server says they are, over the grammar's colors ([language-servers.md](language-servers.md#the-colors-of-names)) |
| `editor.tab-size` | whole number, 1 to 32 | `4` | How many cells apart tab stops are, and how many spaces a level of indentation is; a file's `.editorconfig` `tab_width`, or `indent_size`, wins, and for the level, the file's own indentation |
| `editor.insert-spaces` | `true` or `false` | `true` | Whether Tab and Enter indent with spaces rather than tab characters; a file's `.editorconfig` `indent_style`, or its own indentation, wins ([editor.md](editor.md#typing-help)) |
| `editor.detect-indentation` | `true` or `false` | `true` | Whether a file already indented with tabs, or with spaces in levels of some size, keeps to it, over the two settings above (VS Code's `editor.detectIndentation`) |
| `editor.auto-indent` | text: `none`, `keep`, `brackets`, or `full` | `"full"` | How Enter indents the new line: not at all; as the line it breaks; also one level more after an opening bracket, with a closing bracket typed at the start of a line going back a level; or also by the rules of the file type's language, such as a level more after a colon in Python ([editor.md](editor.md#typing-help)) |
| `editor.auto-close-brackets` | `true` or `false` | `true` | Whether typing `(`, `[`, or `{` adds the closing bracket, and goes around selected text |
| `editor.auto-close-quotes` | `true` or `false` | `true` | Whether typing a quote adds the one that ends it (not right after a letter or digit), and goes around selected text |
| `editor.match-brackets` | `true` or `false` | `true` | Whether the bracket next to the cursor and the one it goes with are marked ([syntax-highlighting.md](syntax-highlighting.md#matching-brackets)) |
| `editor.auto-complete` | `true` or `false` | `true` | Whether completions show while you type, where a language server has some; Ctrl+Space shows them at any time ([language-servers.md](language-servers.md#completing-what-you-type)) |
| `editor.tab-completes` | `true` or `false` | `true` | Whether Tab right after a word, or a `.` before a member's name, shows completions where a language server has some; elsewhere it indents |
| `editor.enter-completes` | `true` or `false` | `true` | Whether Enter puts the selected completion in the text while they show, as Tab does |
| `editor.auto-parameters` | `true` or `false` | `true` | Whether the parameters of a call show while you type it, where a language server knows them; Ctrl+K S shows them at any time ([language-servers.md](language-servers.md#finding-your-way-and-changing-code)) |
| `editor.change-marks` | `true` or `false` | `true` | Whether the lines that differ from git's are marked beside the text ([version-control.md](version-control.md)) |
| `editor.format-on-save` | `true` or `false` | `false` | Whether a language server that can lays the file out each time it is saved ([language-servers.md](language-servers.md#finding-your-way-and-changing-code)) |
| `editor.primary-selection` | `true` or `false` | `true` | Whether text selected with the mouse goes to the primary selection, and a middle click pastes it, as in other X11 and Wayland programs ([editor.md](editor.md#the-clipboard)) |
| `editor.cursor-style` | text: `bar`, `block`, or `underline` | `"bar"` | The text cursor's shape |
| `editor.cursor-blink` | `true` or `false` | `true` | Whether the text cursor blinks |
| `workbench.colorscheme` | text | `"default"` | The colorscheme: `default` for the terminal's own colors, `default-dark`, `default-light`, `high-contrast`, or the name of a file in `~/.config/termde/colorschemes/`; Edit > Colorscheme shows each as you move through them ([colorschemes.md](colorschemes.md)) |
| `workbench.icon-style` | text: `unicode`, `nerd-font`, or `ascii` | `"unicode"` | How icons are drawn: plain Unicode symbols, which every font has; Nerd Font glyphs, which need a Nerd Font as the terminal's font or its fallback (`findings/0012`); or ASCII letters ([workbench.md](workbench.md#icon-bar)) |
| `explorer.hide-git-ignored` | `true` or `false` | `false` | Whether the Explorer leaves out the files and folders git ignores, which it otherwise shows dimmed ([explorer.md](explorer.md)) |
| `explorer.auto-reveal` | `true` or `false` | `true` | Whether the Explorer selects the active editor's file whenever another editor comes to the top, expanding the folders down to it |
| `extensions.file-finder.enabled` | `true` or `false` | `true` | Whether the File Finder extension is on: Ctrl+F opens it in the standard preset, and Find moves to Ctrl+Shift+F; turned off, its command and keys go at once, and Ctrl+F opens the find bar ([file-finder.md](file-finder.md)). Each extension has such a setting, `extensions.<id>.enabled` |
| `extensions.cpp.enabled`, `extensions.csharp.enabled`, `extensions.go.enabled`, `extensions.python.enabled`, `extensions.rust.enabled`, `extensions.typescript.enabled` | `true` or `false` | `true` | Whether the language's extension is on, which brings its language server and commands ([language-servers.md](language-servers.md#the-languages-built-in)) |
| `vcs.diff-layout` | `unified` or `side-by-side` | `unified` | Whether a diff shows a file's two versions in one column or beside each other ([version-control.md](version-control.md#how-a-file-changed)) |
| `vcs.enabled` | `true` or `false` | `true` | Whether the branch, the changed files, and the changed lines of a git repository are shown ([version-control.md](version-control.md)) |
| `vim.ignore-case` | `true` or `false` | `false` | Whether a search in Vim mode finds text in any case (Vim's `ignorecase`; [vim-mode.md](vim-mode.md#searching)) |
| `vim.smart-case` | `true` or `false` | `false` | Whether a capital letter in a pattern makes a search in Vim mode match case, while `vim.ignore-case` is on (Vim's `smartcase`) |
| `vim.highlight-search` | `true` or `false` | `true` | Whether the matches of the last search in Vim mode stay marked, until Escape in Normal mode (Vim's `hlsearch`) |

Each feature adds its settings to this table as it is built.

The editor settings that shape how a file is edited (`editor.line-numbers`, `editor.soft-wrap`, `editor.tab-size`, `editor.insert-spaces`, `editor.detect-indentation`, `editor.auto-indent`, `editor.auto-close-brackets`, `editor.auto-close-quotes`, `editor.match-brackets`) and the two save settings (`files.trim-trailing-whitespace`, `files.insert-final-newline`) can also be set for one file type, in a `[file-types.<id>]` table, and `[files.associations]` maps file names and paths to file types. [file-types.md](file-types.md) covers both:

```toml
[files.associations]
"*.h" = "c"

[file-types.makefile]
editor.insert-spaces = false
```

Language servers are added, changed, and turned off in tables of their own, `[language-servers.<id>]` ([language-servers.md](language-servers.md)).

## The settings editor
Edit > Settings (`settings.open`, `Preferences: Open Settings` in the command palette) lists every setting, termde's own and those extensions contribute, in a large box over the workbench, and changes them in the files without touching anything else in them. It has no default key: VS Code's Ctrl+, reaches termde only through the kitty keyboard protocol. Any key can be bound to it:

```toml
[[keys.bindings]]
keys = "ctrl+k ctrl+o"
command = "settings.open"
```

```
┌─ User Settings (~/.config/termde/config.toml) ───────────────────────────────┐
│ > Type to find a setting                                                     │
├──────────────────────────────────────────────┬───────────────────────────────┤
│ editor.semantic-colors  Whether names…  true │ editor.tab-size               │
│ editor.soft-wrap  Whether lines too…   false │ How many cells apart tab      │
│ editor.tab-size  How many cells…  • 8 (user) │ stops are, and the cells of   │
│ editor.undo-limit  How many steps und…  1000 │ an indentation level; a       │
│                                              │ file's .editorconfig          │
│                                              │ tab_width, or indent_size,    │
│                                              │ wins.                         │
│                                              │                               │
│                                              │ Default: 4                    │
│                                              │ User: 8                       │
│                                              │ Values: a whole number        │
│                                              │                               │
│                                              │ enter or space changes it;    │
│                                              │ ctrl+r resets it; ctrl+o      │
│                                              │ opens the file.               │
└──────────────────────────────────────────────┴───────────────────────────────┘
```

**The list** has a row for each setting, by key, so a section's settings come together: the key, its description dimmed as far as it fits, and at the right the value. A `•` marks a value that is not the default, and `(user)` or `(workspace)` names the file it comes from; a value without one is the default. Typing filters the list as any pick list does ([workbench.md](workbench.md#dialogs)), and finds settings by their descriptions too: a setting whose key does not match stays when each word typed is part of its description, after those whose keys match, so `byte order mark` finds `files.encoding`. Beside the list, the selected setting is described in full: its description, its default, the value each file gives it, the value in effect when the workspace's differs, the values it allows, and the keys that change it.

| Key | What it does |
|---|---|
| Enter | Changes the selected setting: switches a `true` or `false` one in place, picks one with a fixed set of values from a list of them, or asks for a number or text |
| Space | The same, while nothing is typed in the filter; it types a space otherwise |
| Ctrl+R | Resets the setting: takes its key out of the file, so the value below applies (the default, or the user's in the workspace's settings) |
| Ctrl+O | Opens the file in an editor, closing the list |
| Ctrl+W | Shows the other file's settings, the user's or the workspace's, in a workspace the user trusts |
| Escape | Closes the list |

These are bindings like any other, on the commands `settings.change`, `settings.reset`, `settings.openFile`, and `settings.switchScope`, with `when = "pickList == settings"` ([keymaps.md](keymaps.md)), so they can be moved. A click on a row changes its setting as Enter does.

**Changing a value.** A `true` or `false` setting switches in place, and the list shows the new value at once. A setting with a fixed set of values, such as `editor.line-numbers`, opens a list of them with the current one selected and the default marked. A number or text opens a field that starts with the value, under the setting's description, and checks what is typed with the setting's own check, saying what is wrong (`It must be between 1 and 32 cells.`) before anything is written; Enter does nothing until it is right. After a choice, or Escape, the settings list opens again where it was, with its filter. A change applies at once, as a hand edit does: the file is read again as soon as it is written, so settings come in by one road. Choosing the value a setting would have without the file's key, such as its default, takes the key out rather than writing it, so the file keeps only what differs.

**Two scopes**, as in VS Code. The user's settings (`config.toml`) open first. In a workspace the user trusts, Ctrl+W, or `Preferences: Open Workspace Settings` in the palette, shows the workspace's (`.termde/settings.toml`): each setting with the value in effect, from the workspace's file, or else the user's or the default, and changes go to the workspace's file. The user's settings say when the workspace's file wins over a value (`In effect: false, from the workspace's settings`), so a user setting hidden by the workspace is not a puzzle. When the user stops trusting the workspace, the list goes back to the user's settings. The title names the file the list changes.

**How the file changes.** The editor changes the file's text in place, through Tomlyn's syntax tree, and only at the setting's key, so comments, order, blank lines, and the rest of the layout stay as they were:

- A key the file has gets its value replaced, a comment after it kept; reset, its line is taken out.
- A key the file lacks goes after the last key of its section's table when the file has one (`[editor]` for `editor.tab-size`, or `[extensions.file-finder]` for `extensions.file-finder.enabled`), with that key's indentation; otherwise as a dotted key (`editor.tab-size = 8`) after the file's last key outside tables, or at the end of a file without tables. A file of tables only gets a new table at its end.
- A file that does not exist yet is made, with its folder. The file keeps its line endings (CRLF when it has them) and its byte order mark, and a file reached through a link is changed where it is, the link kept.

The editor never writes over what it cannot change safely. A file that is not valid TOML is left alone: a change says so, with where the file first goes wrong, and offers to open the file (`Settings File Not Valid`, with Open the File and Cancel). A file that is not UTF-8 or is read-only is left alone too, with a notification saying why, and so is a key set in an inline table (`editor = { tab-size = 8 }`) that would have to grow or shrink. Key bindings are not in the list: they stay in the files and in the key bindings view (Ctrl+K Ctrl+S).

## Key bindings
Key bindings are the list `keys.bindings`. Each binding has `keys` (written as in [keymaps.md](keymaps.md)), `command` (a command id, or `-id` to remove earlier bindings of it), and optionally `when` (a condition in the language of [commands.md](commands.md)) and `args` (a table of text, numbers, and `true` or `false`):

```toml
[[keys.bindings]]
keys = "ctrl+t"
command = "app.quit"

# Ctrl+G goes to the first line at once, rather than asking which
[[keys.bindings]]
keys = "ctrl+g"
command = "editor.goToLine"
when = "editorTextFocus"
args = { line = 1 }

# Remove a default binding
[[keys.bindings]]
keys = "ctrl+q"
command = "-app.quit"
```

The same list can be written as an array of inline tables under `[keys]`: `bindings = [{ keys = "ctrl+t", command = "app.quit" }]`. A binding's origin, shown by `--list-keys` and in its problems, is its file and the line of its `keys`.

## Problems
termde never refuses to start because of its configuration. What it cannot use, it skips, and it says so:

- **Not valid TOML** (a syntax error, or a key defined twice): nothing in the file applies, and the error gives its line and column. If the file was applied before, during this run, that version stays in effect until the file is fixed.
- **Unknown setting**: a warning, with the closest setting when one is probably meant (`There is no setting keys.sequence-timout; did you mean keys.sequence-timeout?`). The line is ignored.
- **Value of the wrong type or out of range**: an error. The setting keeps the value it would have without the line (from the user's file, or the default).
- **Settings for a file type and file associations**: a setting that cannot differ by file type, a file type that does not exist (with the closest one), and an association whose value is not a file type's id, as [file-types.md](file-types.md#settings-for-a-file-type) lists them.
- **Key binding** with a missing or mistyped field: an error, and the binding is skipped; an unknown field is a warning. Problems the keymap finds (an unknown command, arguments the command does not accept, chords terminals cannot send) are reported as in [keymaps.md](keymaps.md).

Each problem is posted as a notification (at most ten per file at a time, then a count) and written to the log. Notifications appear at the bottom right of the screen ([workbench.md](workbench.md#notifications)).

`termde --check-config` loads the files, prints them and every problem, and exits with 1 when there is an error, so a configuration can be checked from a script or an editor. In a workspace it names the workspace and its trust first, with the problems of its `workspace.toml` ([workspaces.md](workspaces.md#checking)):

```
$ termde --check-config
Configuration files:
  ~/.config/termde/config.toml
  ~/project/.termde/settings.toml (not read: the folder is not a workspace)

error: ~/.config/termde/config.toml line 2: keys.sequence-timeout must be between 0 and 10000 milliseconds, not 20000; it keeps the value it would have without this line.
warning: ~/.config/termde/config.toml line 3: There is no setting keys.sequence-timout; did you mean keys.sequence-timeout?

1 error, 1 warning.
```

`termde --list-keys` also loads the files, so with `--config <file>` it lists that file's bindings and their problems.

## Live reload
While termde runs, it watches both files through the operating system's change notifications, without polling. A file that is created, changed, replaced (as editors that save to a new file and rename it do), or deleted is read again 150 ms after the last change, so a save made in steps is read once; a folder that does not exist yet (`~/.config/termde`, `.termde`) is watched for from its nearest existing parent. Files are read on a background thread and applied on the editor's loop thread. Only a file whose text changed is applied again; a deleted file sets nothing, so its settings return to the values below it.

When settings change, `ConfigurationChanged` is published on the loop thread with the keys whose values in effect changed. Code that reads a setting each time it needs it, as the key input does with the sequence timeout, needs no event; the frontend uses it to turn mouse reports and the keyboard protocol on or off at once.

## Defining a setting
A feature defines its settings as static `Setting<T>` fields, where `T` is `bool`, `long`, or `string`, with a key, a default, a description, and an optional check that returns why a value is refused:

```csharp
public sealed class KeymapSettings : ISettingContributor
{
    public static readonly Setting<long> SequenceTimeout = new(
        "keys.sequence-timeout",
        1000,
        "How long a key sequence waits for its next key, in milliseconds; 0 waits until the next key.",
        value => value is >= 0 and <= 10_000 ? null : "must be between 0 and 10000 milliseconds");

    public IEnumerable<SettingDefinition> GetSettings() => [SequenceTimeout];
}
```

A setting that takes one of a fixed set of values gives them instead of a check, and its check is made from them:

```csharp
public static readonly Setting<string> LineNumbersSetting = new(
    "editor.line-numbers",
    "absolute",
    "How the gutter numbers lines: ...",
    ["absolute", "relative", "off"]);   // refuses anything else: "must be absolute, relative, or off"
```

`SettingDefinition.AllowedValues` lists them (empty for a setting without such a set), and the settings editor offers them as a list. The values must be distinct and include the default.

A setting that can differ by file type says so with `PerFileType = true`, as the editor and save settings do, and code reads it for a file with `ISettings.GetValue(setting, fileType)` ([file-types.md](file-types.md#in-code)):

```csharp
public static readonly Setting<long> TabSize = new("editor.tab-size", 4, "...", value => ...)
{
    PerFileType = true,
};
```

A built-in feature registers its `ISettingContributor` in `TermdeHost.AddConfiguration`; the settings are registered when the host starts, before the files are read, so the files are checked against them. Code reads a value with `ISettings.GetValue(KeymapSettings.SequenceTimeout)`, which is safe from any thread and always returns a valid value. A definition with an invalid key, an unsupported type, or a default its own check refuses throws when it is created, so the mistake shows at startup.

## Changing a setting in a file
`ConfigurationWriter` (`Termde.Core/Configuration`) is what the settings editor writes through. `SetAsync(layer, setting, value)` sets a setting in the user's or the workspace's file, or with a null value takes it out, as described above; it checks the value with the setting first, writes on a background thread, one change at a time in the order asked, with a safe save (a temporary file renamed over the old one), and then reads the files again, so the new value applies on the loop thread and `ConfigurationChanged` is published as after a hand edit. It is safe to call from any thread, and returns a `ConfigurationEdit`: `Changed`, `Unchanged` (the file already said so), `InvalidFile`, or `Failed`, with the reason as a sentence. `ConfigurationService.IsValidToml(layer)` tells beforehand whether a file can be changed, and `Settings.TryGetLayerValue(setting, layer, out value)` gives the value a file sets. The text itself is changed by `ConfigurationFileEditor.Set(text, key, value)`, which reads its result back and refuses a change that would alter anything but the key.

## Threads
`IEditorLoop.Post` runs work on the editor's loop thread from any other thread (a file watcher, a timer, an external program's output). Work posted before the loop starts runs when it starts; work posted after it ended is dropped. The configuration service uses it to apply reloaded files, so the settings and the keymap change only on the loop thread. See [commands.md](commands.md#threads).

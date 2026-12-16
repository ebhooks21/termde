# Configuration
termde reads its settings and key bindings from TOML files that people edit by hand. This guide covers the files, how they combine, the settings, key bindings, how problems are reported, live reload, and how a feature defines its own settings. The full user-facing reference arrives with Phase 19.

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
| `keys.preset` | text: `standard` | `"standard"` | The set of key bindings under your own: `standard` for conventional editing keys (Ctrl+Z to undo, Shift with the arrows to select); Vim mode adds `vim` in Phase 7 ([keymaps.md](keymaps.md#presets)) |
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
| `editor.tab-size` | whole number, 1 to 32 | `4` | How many cells apart tab stops are, and how many spaces a level of indentation is; a file's `.editorconfig` `tab_width`, or `indent_size`, wins, and for the level, the file's own indentation |
| `editor.insert-spaces` | `true` or `false` | `true` | Whether Tab and Enter indent with spaces rather than tab characters; a file's `.editorconfig` `indent_style`, or its own indentation, wins ([editor.md](editor.md#typing-help)) |
| `editor.detect-indentation` | `true` or `false` | `true` | Whether a file already indented with tabs, or with spaces in levels of some size, keeps to it, over the two settings above (VS Code's `editor.detectIndentation`) |
| `editor.auto-indent` | text: `none`, `keep`, or `brackets` | `"brackets"` | How Enter indents the new line: not at all; as the line it breaks; or also one level more after an opening bracket, with a closing bracket typed at the start of a line going back a level |
| `editor.auto-close-brackets` | `true` or `false` | `true` | Whether typing `(`, `[`, or `{` adds the closing bracket, and goes around selected text |
| `editor.auto-close-quotes` | `true` or `false` | `true` | Whether typing a quote adds the one that ends it (not right after a letter or digit), and goes around selected text |
| `editor.primary-selection` | `true` or `false` | `true` | Whether text selected with the mouse goes to the primary selection, and a middle click pastes it, as in other X11 and Wayland programs ([editor.md](editor.md#the-clipboard)) |
| `editor.cursor-style` | text: `bar`, `block`, or `underline` | `"bar"` | The text cursor's shape |
| `editor.cursor-blink` | `true` or `false` | `true` | Whether the text cursor blinks |
| `workbench.icon-style` | text: `unicode`, `nerd-font`, or `ascii` | `"unicode"` | How icons are drawn: plain Unicode symbols, which every font has; Nerd Font glyphs, which need a Nerd Font as the terminal's font or its fallback (`findings/0012`); or ASCII letters ([workbench.md](workbench.md#icon-bar)) |
| `explorer.hide-git-ignored` | `true` or `false` | `false` | Whether the Explorer leaves out the files and folders git ignores, which it otherwise shows dimmed ([explorer.md](explorer.md)) |
| `explorer.auto-reveal` | `true` or `false` | `true` | Whether the Explorer selects the active editor's file whenever another editor comes to the top, expanding the folders down to it |
| `extensions.file-finder.enabled` | `true` or `false` | `true` | Whether the File Finder extension is on: Ctrl+F opens it in the standard preset, and Find moves to Ctrl+Shift+F; turned off, its command and keys go at once, and Ctrl+F opens the find bar ([file-finder.md](file-finder.md)). Each extension has such a setting, `extensions.<id>.enabled` |

Each feature adds its settings to this table as it is built.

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

A built-in feature registers its `ISettingContributor` in `TermdeHost.AddConfiguration`; the settings are registered when the host starts, before the files are read, so the files are checked against them. Code reads a value with `ISettings.GetValue(KeymapSettings.SequenceTimeout)`, which is safe from any thread and always returns a valid value. A definition with an invalid key, an unsupported type, or a default its own check refuses throws when it is created, so the mistake shows at startup.

## Threads
`IEditorLoop.Post` runs work on the editor's loop thread from any other thread (a file watcher, a timer, an external program's output). Work posted before the loop starts runs when it starts; work posted after it ended is dropped. The configuration service uses it to apply reloaded files, so the settings and the keymap change only on the loop thread. See [commands.md](commands.md#threads).

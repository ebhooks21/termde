# Key bindings
A key binding runs a command when keys are pressed. This guide explains how keys are written, how bindings in different layers combine, the presets, how key sequences behave, and how to check bindings with `termde --list-keys`. Bindings are set in the configuration files as described in [configuration.md](configuration.md).

Commands and the condition language are explained in [commands.md](commands.md). The contracts are in `Termde.Sdk` (`Keys/`, `Keymaps/`) and the implementations in `Termde.Core/Keymaps`.

## Writing keys
A **chord** is one key with its modifiers, joined with `+`: `ctrl+s`, `alt+enter`, `shift+tab`, `ctrl+shift+s`, `f5`. A **sequence** is chords separated by spaces, pressed one after another: `ctrl+k ctrl+s`, `g g`.

- **Modifiers:** `ctrl`, `alt`, `shift`, `super` (also `control`, `meta`, `option`), in any order and case. termde writes them as ctrl, alt, shift, super.
- **Named keys:** `escape` (`esc`), `enter` (`return`), `tab`, `backspace`, `delete` (`del`), `insert` (`ins`), `home`, `end`, `pageup` (`pgup`), `pagedown` (`pgdn`), `up`, `down`, `left`, `right`, `space`, and `f1` to `f24`, in any case.
- **Characters:** any other single character: `a`, `/`, `é`. The plus key is `+` (or `plus`): `ctrl++`.
- **Letters and Shift:** alone, a letter's case is Shift, as in Vim: `G` and `shift+g` are the same chord. With Ctrl, Alt, or Super the case does not matter and Shift is written: `ctrl+S` is `ctrl+s`, and Ctrl+Shift+S is `ctrl+shift+s`.
- **Shifted characters:** bind the character a shifted key types, not Shift and the key: `!`, not `shift+1` (terminals send `!`).
- `gg` is an error: a sequence needs spaces (`g g`).

## Bindings and layers
A binding has keys, a command id, and optionally a `when` condition and arguments for the command:

```csharp
new KeyBindingDefinition { Keys = "ctrl+g", Command = "editor.goToLine", When = "editorFocus", Arguments = CommandArguments.Empty.With("line", 1) }
```

Bindings come in four **layers**, from lowest to highest priority: `Default` (termde's built-in bindings), `Preset` (the standard or Vim keymap; [Presets](#presets)), `User` (the user's configuration), and `Workspace` (the workspace's configuration). Within a layer, a later binding comes before an earlier one.

When keys are pressed, the binding with the highest priority **that applies** runs: its condition holds and its command is enabled. A binding to a command that is missing or disabled does not apply, so a lower binding with the same keys runs instead. A binding can therefore be specialized without being replaced: a user binding of `ctrl+s` with `when = "vimMode"` leaves the default `ctrl+s` in effect everywhere else.

To take a binding away, bind its keys to the command id with a `-` in front: `-app.quit` on `ctrl+q` removes every binding of `ctrl+q` to `app.quit` that comes before it, in lower layers and earlier in the same layer. With a `when`, it removes only bindings with exactly that condition.

A built-in feature provides its default bindings through an `IKeyBindingContributor`, registered next to its `ICommandContributor` in `TermdeHost`. Every default and preset binding must work without Alt, Ctrl+Shift, and Super, or be an alternative to one that does: window managers and terminals often take those chords (`findings/0011`). A move that selects counts on its own: it needs such a key, or a move with one and selection mode ([editor.md](editor.md#selecting)). The host test `TheBuiltInBindingsWorkInEveryTerminal` checks every built-in binding.

## Presets
The setting `keys.preset` chooses the bindings of the `Preset` layer: `standard`, the default, for conventional editing keys, or `vim` for Vim mode ([vim-mode.md](vim-mode.md) has its keys and its conditions, such as `vimState == insert`). A built-in feature gives its bindings for each preset through an `IPresetKeyBindingContributor` (`Termde.Sdk/Keymaps`, with the names in `KeymapPresets`), and `PresetLayer` (`Termde.Core/Keymaps`) fills the layer with every contributor's bindings for the preset chosen: when the host starts, right after the default layer (which `DefaultLayer` fills), and again whenever the setting changes in a configuration file. An extension's bindings come after the built-in features' in each layer, so they win over them for the same keys, and both layers are filled again when an extension is turned on or off, so its bindings come and go with it ([file-finder.md](file-finder.md#built-as-an-extension)). The user's own bindings stay above it.

`f8`, `shift+f8`, `ctrl+k m`, and `ctrl+k i` go through the problems language servers find, in either preset ([language-servers.md](language-servers.md#the-problems-they-find)). `f12`, `shift+f12`, `f2`, and others after `ctrl+k` find the way around code and change it ([language-servers.md](language-servers.md#finding-your-way-and-changing-code)). `ctrl+k g` shows the files changed in git, where single letters stage and commit ([version-control.md](version-control.md#the-source-control-view)).

`ctrl+space` shows what can complete the text at the cursor, and Tab does right after a word, in either preset; while the list is open, it has the arrows, Tab, Enter, and Escape ([language-servers.md](language-servers.md#completing-what-you-type)).

Both bind `f3`, `shift+f3`, `ctrl+s`, `ctrl+k p`, and `ctrl+v` in text fields. The standard preset binds:

| Keys | What they do |
|---|---|
| Shift with `left`, `right`, `up`, `down`, `home`, `end`, `pageup`, `pagedown`; `ctrl+shift+home`, `ctrl+shift+end` | Select as they move ([editor.md](editor.md#selecting)) |
| `ctrl+up`, `ctrl+down` (also `alt+left`, `alt+right`) | Move by word |
| `ctrl+6` (sent as `ctrl+^`), `escape` | Start or end selection mode, and cancel the selection; Ctrl+Shift with the arrows, and Alt+Shift with Left and Right, select by word where the terminal passes them on |
| `tab`, `shift+tab` | Indent and outdent |
| `ctrl+z`, `ctrl+y`, `ctrl+a`, `ctrl+g` | Undo, redo, select all, go to line ([editor.md](editor.md#editing)) |
| `ctrl+x`, `ctrl+c`, `ctrl+v` | Cut, copy, and paste with the clipboard; `ctrl+v` pastes into a dialog's text field and the find bar's too ([editor.md](editor.md#the-clipboard)) |
| `ctrl+f` | Open the File Finder, while it is on (the default); find, while it is off ([file-finder.md](file-finder.md)) |
| `ctrl+shift+f`, `ctrl+h`, `f3`, `shift+f3` | Find (Ctrl+Shift+F while the File Finder has Ctrl+F), find and replace, find next, and find previous; `escape` closes the find bar, before it cancels the selection ([editor.md](editor.md#find-and-replace)) |
| `ctrl+n`, `ctrl+o`, `ctrl+s` | New file, open a file, and save the file shown ([editor.md](editor.md#file-commands)) |
| `ctrl+w` | Close the tab shown, asking first when its file has unsaved changes ([workbench.md](workbench.md#tabs)) |
| `ctrl+k p` | Copy the path of the Explorer's selected item while it has the focus, and otherwise of the file shown ([explorer.md](explorer.md#files-and-folders)) |

Enter, Backspace, and Delete are default bindings, as the arrows are, since every way of editing has them. Ctrl+S reaches termde rather than pausing the terminal's output, as Ctrl+Q does rather than resuming it, since raw mode turns the terminal's flow control off. Ctrl+H reaches termde as the byte many terminals also send for Ctrl+Backspace (`findings/0011`), so in those terminals Ctrl+Backspace opens Replace too; with the kitty keyboard protocol the two keys are told apart. Ctrl+C reaches termde as a key, since the terminal is in raw mode, so it copies rather than interrupting; the terminal's own copy and paste keys, such as Ctrl+Shift+C and Ctrl+Shift+V, stay the terminal's.

## Sequences
A key that begins a longer bound sequence waits for the next key (the status bar will show the keys so far). The sequence then:

- **completes** a binding, which runs;
- **continues**, and waits again;
- **cannot continue**. Its longest beginning that is bound runs, and the keys after it are handled again, as in Vim: with `g` and `g g` bound, `g j` runs `g`, then `j`. Each is looked up once the command before it has run, so a key after one that changes the mode means what it does in the new mode (`findings/0052`). If no beginning is bound:
    - a sequence that started with Ctrl, Alt, or Super is dropped as a whole, with the key that ended it, as in VS Code (`ctrl+k x` is reported as not bound);
    - one that started with another key reports its first key and handles the rest again. With Vim's Insert-mode `j k` bound, `j x` types `j` and then `x`, and `j j k` types `j` and runs the binding.

A sequence that waits longer than the **sequence timeout** (the setting `keys.sequence-timeout`: one second by default, like Vim's `timeoutlen`, or no timeout at `0`) ends as if the next key could not continue it: with `g` and `g g` bound, `g` and a pause runs `g`. Keys that are bound alone and also begin a longer sequence are noted by `--list-keys`, because they wait.

Keys that are not bound are published as `KeysNotBound`, on the loop thread as each is pressed. Those that are text (`KeyChord.Text`: a character alone or with Shift, or Space) are typed at once into an open dialog's text field, or else into the editor that has the focus, so they keep their place among the keys bound to editing commands, such as Backspace ([workbench.md](workbench.md#dialogs), [editor.md](editor.md#editing)). The sequence in progress is published as `PendingKeysChanged` and shown at the right of the status bar, and a dropped sequence is reported there (`ctrl+k x is not bound to a command`).

## Checking bindings
`termde --list-keys` prints every binding in effect, sorted by keys, with its command, the command's title and the binding's arguments (written as in the configuration file: `Menu: Open Menu { menu = "file" }`), its condition, and its layer (a binding replaced by a higher one with the same keys and condition is marked `overridden`), followed by the problems found:

| Severity | Problem |
|---|---|
| error | A binding could not be read (invalid keys, command id, or condition) and was ignored |
| error | A binding passes arguments its command does not accept |
| warning | A binding runs a command that does not exist (a plugin may be missing), so it does nothing |
| warning | The same keys are bound twice in one layer with the same condition: the later binding replaces the earlier |
| warning | A removal removes nothing |
| warning | A chord can never be pressed, such as `shift+1` |
| info | A chord most terminals send as another one unless they use the kitty keyboard protocol, such as `ctrl+shift+s` (sent as `ctrl+s`), `ctrl+i` (tab), `ctrl+6` (`ctrl+^`), `ctrl+enter`, `ctrl+backspace`, or any `super` chord; not when the same layer also binds the command, with the same condition and arguments, to the chord sent instead, so the key works either way |
| info | Keys that are bound alone and also begin a longer sequence, so they wait for the next key |

Inside termde, the command palette (Ctrl+P) shows next to each command the keys that run it where it was opened, and **Show Key Bindings** (`keys.showBindings`, Ctrl+K Ctrl+S) shows the same list in a view, on its own tab, refreshed when the bindings change, which Escape closes ([workbench.md](workbench.md#text-views)). The exit code of `--list-keys` is 1 when there is an error, so a configuration can be checked from a script; `--check-config` checks the rest of the configuration files ([configuration.md](configuration.md#problems)). Problems in the default bindings are also written to the log when termde starts, and problems in the configuration files' bindings are posted as notifications.

## What the terminal sends
termde reads the terminal's input itself (`TerminalInputParser` in `Termde.Tui/Input`) and hands each key to the bindings as a chord:

- **Text and control keys**: characters, Ctrl with a letter or `space`, `tab`, `enter`, `backspace`, and `ctrl+\`, `ctrl+]`, `ctrl+^`, and `ctrl+_`, which is how most terminals send Ctrl+4 to Ctrl+7 (`KeyChordLimits.SentInstead`).
- **Escape sequences**: arrows, `home`, `end`, `insert`, `delete`, `pageup`, `pagedown`, and `f1` to `f20`, with Shift, Alt, Ctrl, and Super as xterm reports them (`ctrl+left`, `shift+f5`), and the keypad.
- **Alt**: most terminals send Alt with a key as Escape followed by the key, so `alt+x` arrives as Escape and `x`.
- **A lone Escape** cannot be told apart from the start of a sequence, so it waits for the **escape timeout** (the setting `input.escape-timeout`, 50 ms, like Vim's `ttimeoutlen`) before it counts as `escape`. Raise it over slow connections, where sequences can arrive in pieces.
- **The kitty keyboard protocol**: when the terminal says it supports it (kitty, WezTerm, foot, Ghostty, and recent Alacritty and iTerm2 among others), termde turns it on, unless `input.kitty-keyboard` is false. Every key then arrives with all its modifiers, so the chords `--list-keys` notes as merged by most terminals can be told apart (`ctrl+shift+s` from `ctrl+s`, `ctrl+i` from `tab`, `ctrl+enter` from `enter`), and Escape never waits. The log says whether the terminal supports it. xterm's `modifyOtherKeys` reports are understood too.

Pasted text (bracketed paste) never runs bindings: it is published as `TextPasted` after the sequence in progress ends; an open dialog's text field takes it, its line breaks made spaces, or else the editor that has the focus inserts it as pasted. Focus changes are published as `TerminalFocusChanged`. Mouse clicks, drags, and the wheel are read (unless `input.mouse` is false) and handed to the workbench, which works the menus, focuses regions, resizes panels, and scrolls views with them ([workbench.md](workbench.md#the-mouse)); while mouse reports are on, most terminals select text with Shift held.

Ctrl+Q is a binding like any other: removed, or bound to another command, it does not quit, since File > Quit and the command palette (Ctrl+P, [workbench.md](workbench.md#command-palette)) reach Quit too. Until the palette, Ctrl+Q quit even without a binding that could run, as the only way out. A quit command that fails still quits when the user ran it, from a key, a menu, or the palette, since every way out runs that command.

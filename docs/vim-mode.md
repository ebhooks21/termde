# Vim mode
Vim mode edits with Vim's modes and commands. It is off until you turn it on, and turning it on or off never changes your text, tabs, or cursor.

## Turning it on
Any of these does it, at once and while termde runs:

- **View > Vim Mode**, or `View: Toggle Vim Mode` in the command palette (the command `view.toggleVimMode`).
- **The setting** `keys.preset = "vim"` in `config.toml`, or in Edit > Settings. The menu writes this setting ([configuration.md](configuration.md)).

Turned off, termde goes back to the standard preset's keys. What you were typing stays, as one step to undo, and selected text stays selected.

## The modes
The status bar shows the mode first at the left, and at the right what is typed so far of a command, such as `2"ad`.

| Mode | Shown as | Cursor | Condition (`vimState`) |
|---|---|---|---|
| Normal | `NORMAL` | block | `normal` |
| Waiting for an operator's motion or text object | `NORMAL` | underline | `operatorPending` |
| Insert | `INSERT` | `editor.cursor-style` | `insert` |
| Replace | `REPLACE` | underline | `replace` |
| Visual, by characters, lines, or a block | `VISUAL`, `V-LINE`, `V-BLOCK` | block | `visual`, `visualLine`, `visualBlock` |

The mode belongs to the editor shown: going to another tab starts in Normal mode there. Colorschemes style the segment with `statusbar.mode.normal`, `.insert`, `.visual`, and `.replace` ([themes.md](themes.md)).

## The keys
Commands follow Vim's grammar, `[count]["register]operator[count]motion`. Counts multiply: `2d3l` deletes six characters.

| Keys | What they do |
|---|---|
| `h` `j` `k` `l`, the arrows | Move by characters and lines |
| `0`, `^`, `$`, `home`, `end` | To the line's start, its first character that is not blank, and its end |
| `space`, `backspace`, `enter` | To the next and previous character across lines, and to the next line's first character |
| `w`, `b`, `e`, `g e` | To the next word's start, back to a word's start, to a word's end, and back to the end of the word before |
| `W`, `B`, `E`, `g E` | The same by WORDs, which only blanks separate |
| `g g`, `G` | To the first and last line, or to the line of the count: `12G` |
| `f`, `F` and a character | To that character further on in the line, or back |
| `t`, `T` and a character | The same, stopping next to it |
| `;`, `,` | Find that character again, or the other way |
| `%` | To the bracket that goes with the next one in the line; with a count, that many percent through the file |
| `{`, `}` | To the empty line before or after the paragraph |
| `H`, `M`, `L` | To the top, middle, and bottom line in view; with a count, that many lines from the top or bottom |
| `ctrl+d`, `ctrl+u` | Scroll half the height down or up with the cursor; a count sets the rows, then and from then on |
| `ctrl+f`, `ctrl+b`, `pagedown`, `pageup` | Scroll a page down or up; pages share two rows |
| `z t`, `z z`, `z b` | Scroll the cursor's line to the top, middle, or bottom, first going to the line of the count |
| `d`, `c`, `y` with a motion or a text object; `dd`, `cc`, `yy` | Delete, change (delete and start typing), or copy; doubled, whole lines |
| `>`, `<`, `=` with one; `>>`, `<<`, `==` | Indent the lines a level more or less, or as their language has them |
| `g u`, `g U`, `g ~` with one; `g u u`, `g U U`, `g ~ ~` | Make lowercase or uppercase, or swap the case |
| `p`, `P` | Put what was last deleted, changed, or copied after or before the cursor; lines go below or above |
| `x`, `delete`, `X` | Delete the characters at the cursor, or before it |
| `D`, `C`, `Y` | Delete or change to the line's end; copy the line |
| `s`, `S` | Change the characters at the cursor, or the line |
| `r` and a character | Replace the characters at the cursor with it; Enter breaks the line there |
| `~` | Swap the case of the characters at the cursor |
| `J`, `g J` | Join the line with the next, with a space between or as they are; a count says how many lines |
| `i`, `a`, `I`, `A`, `o`, `O` | Insert before or after the cursor, at the line's start or end, or on a new line below or above |
| `R` | Replace mode: type over the text; Backspace puts back what was there |
| `v`, `V`, `ctrl+v` | Select by characters, lines, or a block; again to stop |
| `o`, `O` while selecting | To the selection's other end, or a block's other side |
| `i` or `a` and a text object while selecting | Select it; again takes in more |
| `d`, `c`, `y`, `x`, `s`, `I`, `A` while selecting | Delete, change, copy, or insert at the start or end; on a block, on every line of it |
| `>`, `<`, `=`, `u`, `U`, `~`, `r`, `J`, `g J`, `p`, `P` while selecting | The same to what is selected. A count before `>` or `<` is how many levels; `p` keeps the text it replaces, and `P` does not |
| `D`, `X`, `Y`, `C`, `S`, `R` while selecting | Delete, copy, or change whole lines; `D` and `C` take a block to the ends of its lines |
| `u`, `ctrl+r` | Undo and redo |
| `.` | Make the last change again, with a new count if one is typed |
| `escape`, `ctrl+c` | Back to Normal mode |

Everything typed from entering Insert or Replace mode until Escape is one step to undo, whatever was typed.

As in Vim, `cw` on a word changes it without the blanks after it, and `dw` on a line's last word leaves the line break.

### Text objects
After an operator or while selecting, `i` (inner) and `a` (around) with one of these take the text the cursor is in: `ciw` changes a word, `da(` deletes brackets with what is in them, `yip` copies a paragraph.

| Character | The text | With `a` |
|---|---|---|
| `w`, `W` | A word or a WORD, or the blanks between two | And the blanks after it, or else before it |
| `s`, `p` | A sentence, or a paragraph | The same |
| `"`, `'`, `` ` `` | What the quotes in the line hold; before any, the next ones in the line | And the quotes, and blanks |
| `(` `)` `b`, `{` `}` `B`, `[` `]`, `<` `>` | What the brackets hold; outside any, the next ones | And the brackets |
| `t` | What an HTML or XML tag holds | And the tags |

A count takes more words, sentences, or paragraphs, or brackets and tags further out: `d2i(`.

### Other keys
Ctrl+B shows and hides the side panel only in Insert and Replace mode, or with the focus elsewhere, since it scrolls here; View > Toggle Side Panel does it in any mode. Of the other presets' keys, these work in Vim mode too: Ctrl+S saves, F3 and Shift+F3 find, and Ctrl+K P copies the file's path; so do the keys every preset has, such as Ctrl+P for the command palette, Ctrl+Q, F6, and F10. Ctrl+C no longer copies, nor Ctrl+V pastes: use Edit > Copy and Edit > Paste. `y` and `p` do not use the clipboard until registers arrive. Escape in Normal mode closes the find bar. In the Explorer and other trees, `h`, `j`, `k`, `l`, `g g`, and `G` move.

The mouse and the menus work in every mode. Text selected with the mouse or by Select All is a Visual selection. A paste of the terminal's goes after the cursor in Normal mode.

## Changing the keys
Every key above is a key binding of the preset `vim` to a command (`vim.left`, `vim.delete`, `vim.escape`), so it is changed like any other ([keymaps.md](keymaps.md)). For `j k` to leave Insert mode:

```toml
[[keys.bindings]]
keys = "j k"
command = "vim.escape"
when = "vimState == insert"
```

The conditions are `vimMode` (it is on), `vimState` (from the table above, or `character` while a register's name, the character `f`, `t`, or `r` takes, or a text object's is awaited), `vimCommands` (motions and operators apply), `vimVisual`, and `vimCount` (a count is being typed). `termde --list-keys` lists the bindings.

## Where it differs from Vim
- There is one place for text to put, whichever register is named, and it is not the clipboard. Registers come with `vim-registers-marks-macros`.
- `=` indents by the language's own rules ([editor.md](editor.md#indenting-lines-again)), not by Vim's for C or an external program. It leaves Python, YAML, and other languages in which indentation has a meaning alone, and files of a language it has no rules for.
- `>` and `<` move lines by the editor's indentation settings (`editor.tab-size`, `editor.insert-spaces`, and what the file is found to use), in place of `shiftwidth`.
- `.` after `p` or `P` over a selection puts the text again. Vim's only deletes as much again.
- `r` and Enter over a selection breaks the line at each character, where Vim writes a control character.
- An unknown sequence after an operator, such as `dgx`, drops the operator, but its last key still does what it does alone. A character that names no text object, as in `dix`, drops the command whole, as in Vim.
- `gU0` and `g~0` at a line's start change nothing. Vim changes the first character.
- Search and the EX command line come with the rest of Phases 7 and 8 of the [plan](../plan.md).
- `%` finds the brackets of the file's language, and passes over those in strings and comments when it starts in code. It does not go between comment marks or `#if` and `#endif`.
- `editor.scroll-off` is 5 rows, where Vim's `scrolloff` is 0, so `H`, `L`, `z t`, and `z b` stop that far from the edge; `0` gives Vim's places. How far a jump to a line out of view scrolls is termde's own.
- A motion back over more words than there are does nothing after an operator, where Vim also moves the cursor to the start.
- `I` and `A` on a selection of characters or lines insert at its start, and after its cursor or, for lines, at the end of the last one. Vim documents them only for blocks, and otherwise puts the text in less predictable places.
- `o` on a line of only blanks takes the blanks away, as Enter does in termde.
- After a click or an arrow key in Insert mode, undo still takes back everything typed since the mode was entered. Vim starts a new step there.

## How it works
`VimEngine` (`Termde.Core/Vim`) holds the mode; `VimCommands` contributes its commands and their keys for the preset (`IPresetKeyBindingContributor`), and the menu item. The engine subscribes to the `keys.preset` setting and attaches to the workbench as its `IEditorInput`: keys nothing is bound to go to its `Press` before they are typed, and its `View` gives the workbench the mode, the pending command, and the cursor's shape. Counts and registers are such keys (`VimInput`).

- **Motions** (`VimMotions`) are functions from a cursor and a count to a target, with a kind (exclusive, inclusive, linewise) that says what an operator takes. **Operators** (`VimOperators`) work on a `VimRange`. A new one of either is a line in its table, and gets its command and keys from there. **Text objects** (`VimObjects`) are a third table: functions from a cursor, or a selection, to a range; `VimSentences` finds the sentences, and the editor the brackets (`Editor.FindEnclosingBrackets`). What an operator deletes or copies is a `VimText`, which knows whether it is characters, lines, or a block, and how to be put. `VimWords` walks over words, and `VimFind` makes the motion of `f` and the others once their character is typed; until then the bindings of commands do not apply, so any character can be found.
- **Scrolling** (`VimEngine.Scrolling.cs`) is the editor's: `Editor.ScrollByRows`, `ScrollByPages`, and `ScrollCursorTo` move the view and say which line the cursor goes to.
- **Changes** (`VimChange`) are kept to be made again by `.`: how the change starts, and the `EditorAction`s typed in it, which `Editor.Acting` reports and `Editor.Perform` repeats.
- **Visual selections** are the editor's own, with `Editor.IsVisual` set: they cover the character under the cursor. Any other command that edits first turns them into ordinary ones of the same text (`CoverSelections`), so it needs to know nothing of Vim.
- **Undo groups** (`UndoHistory.BeginGroup`) make one step of an Insert session ([text.md](text.md#undo-and-redo)).

`tests/Termde.Core.Tests/Vim/VimCompatibilityTests.cs` is the compatibility suite: a text with its cursor, the keys, and what they leave. `python3 tests/vim/compare_with_vim.py` runs every case in the `vim` installed and prints those where Vim does something else. Run it after adding cases. Scrolling depends on the window, so `VimScrollingTests` has it, with places taken from Vim in a window of 10 rows.

# Vim mode
Vim mode edits with Vim's modes and commands. It is off until you turn it on, and turning it on or off never changes your text, tabs, or cursor.

## Turning it on
Any of these does it, at once and while termde runs:

- **View > Vim Mode**, or `View: Toggle Vim Mode` in the command palette (the command `view.toggleVimMode`).
- **The setting** `keys.preset = "vim"` in `config.toml`, or in Edit > Settings. The menu writes this setting ([configuration.md](configuration.md)).

Turned off, termde goes back to the standard preset's keys. What you were typing stays, as one step to undo, and selected text stays selected.

## The modes
The status bar shows the mode first at the left, `recording @a` beside it while a macro is recorded, and at the right what is typed so far of a command, such as `2"ad`. While [one command](#while-typing) runs from Insert mode, the mode is in parentheses: `(INSERT)`.

| Mode | Shown as | Cursor | Condition (`vimState`) |
|---|---|---|---|
| Normal | `NORMAL` | block | `normal` |
| Waiting for an operator's motion or text object | `NORMAL` | underline | `operatorPending` |
| Insert | `INSERT` | `editor.cursor-style` | `insert` |
| Replace | `REPLACE` | underline | `replace` |
| Visual, by characters, lines, or a block | `VISUAL`, `V-LINE`, `V-BLOCK` | block | `visual`, `visualLine`, `visualBlock` |

The row under the status bar is the command line, where a [search](#searching) or a [command](#the-command-line) is typed, and which says what came of it.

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
| `/`, `?` and a pattern | [Search](#searching) for it, onward or back |
| `n`, `N` | Search again, or the other way |
| `*`, `#`; `g *`, `g #` | Search for the word at the cursor, onward or back; with `g`, also inside other words |
| `%` | To the bracket that goes with the next one in the line; with a count, that many percent through the file |
| `{`, `}` | To the empty line before or after the paragraph |
| `H`, `M`, `L` | To the top, middle, and bottom line in view; with a count, that many lines from the top or bottom |
| `ctrl+d`, `ctrl+u` | Scroll half the height down or up with the cursor; a count sets the rows, then and from then on |
| `ctrl+f`, `ctrl+b`, `pagedown`, `pageup` | Scroll a page down or up; pages share two rows |
| `z t`, `z z`, `z b` | Scroll the cursor's line to the top, middle, or bottom, first going to the line of the count |
| `d`, `c`, `y` with a motion or a text object; `dd`, `cc`, `yy` | Delete, change (delete and start typing), or copy; doubled, whole lines |
| `>`, `<`, `=` with one; `>>`, `<<`, `==` | Indent the lines a level more or less, or as their language has them |
| `g u`, `g U`, `g ~` with one; `g u u`, `g U U`, `g ~ ~` | Make lowercase or uppercase, or swap the case |
| `p`, `P` | Put what was last deleted, changed, or copied, or the [register](#registers) named, after or before the cursor; lines go below or above |
| `x`, `delete`, `X` | Delete the characters at the cursor, or before it |
| `D`, `C`, `Y` | Delete or change to the line's end; copy the line |
| `s`, `S` | Change the characters at the cursor, or the line |
| `r` and a character | Replace the characters at the cursor with it; Enter breaks the line there |
| `~` | Swap the case of the characters at the cursor |
| `J`, `g J` | Join the line with the next, with a space between or as they are; a count says how many lines |
| `i`, `a`, `I`, `A`, `o`, `O` | Insert before or after the cursor, at the line's start or end, or on a new line below or above |
| `R` | Replace mode: type over the text; Backspace puts back what was there |
| `v`, `V`, `ctrl+v` | Select by characters, lines, or a block; again to stop |
| `g v` | Select what was last selected again |
| `o`, `O` while selecting | To the selection's other end, or a block's other side |
| `i` or `a` and a text object while selecting | Select it; again takes in more |
| `d`, `c`, `y`, `x`, `s`, `I`, `A` while selecting | Delete, change, copy, or insert at the start or end; on a block, on every line of it |
| `>`, `<`, `=`, `u`, `U`, `~`, `r`, `J`, `g J`, `p`, `P` while selecting | The same to what is selected. A count before `>` or `<` is how many levels; `p` keeps the text it replaces, and `P` does not |
| `D`, `X`, `Y`, `C`, `S`, `R` while selecting | Delete, copy, or change whole lines; `D` and `C` take a block to the ends of its lines |
| `m` and a letter; `` ` `` or `'` and a letter | Set a [mark](#marks-and-jumps), and go to it, or to its line |
| `ctrl+o`, `tab` | Back to where the last jump started, and forward again; a count goes further |
| `q` and a letter, `q`; `@` and a letter, `@ @` | Record a [macro](#macros) until the second `q`, and play it, or the last one again |
| `u`, `ctrl+r` | Undo and redo |
| `Z Z`, `Z Q` | [Close](#the-command-line) the file, saving its changes or losing them |
| `.` | Make the last change again, with a new count if one is typed |
| `escape`, `ctrl+c` | Back to Normal mode |

Everything typed from entering Insert or Replace mode until Escape is one step to undo, whatever was typed.

As in Vim, `cw` on a word changes it without the blanks after it, and `dw` on a line's last word leaves the line break.

### While typing
These keys work in Insert and Replace mode:

| Keys | What they do |
|---|---|
| `ctrl+w` | Delete the word before the cursor |
| `ctrl+u` | Delete what was typed in the line, and then, pressed again, what is before it; the indentation goes last |
| `ctrl+r` and a character | Type what that [register](#registers) holds: `ctrl+r` `+` for the clipboard. `ctrl+r` `ctrl+o` and the character keep its lines as they are, without indenting them |
| `ctrl+o` | Run one command of Normal mode, such as `D` or `2w`, and go on typing |
| `ctrl+n`, `ctrl+p` | Complete the word before the cursor |
| `ctrl+e`, `ctrl+y` | Type the character below or above the cursor |

Ctrl+W and Ctrl+U stop once where typing started. At a line's start they join it to the line above. In Replace mode they put back what was typed over.

**Completing** takes the words that start as what is typed: Ctrl+N those after the cursor first, and Ctrl+P those before it. Again, either goes to the next word or back, and after the last to what was typed; the command line says which one it is. After the words of this file come those of the others open. Ctrl+E puts back what was typed, and Ctrl+Y or any other key keeps the word. `vim.ignore-case` makes it find words in any case.

While a language server's list of completions is open, Ctrl+N and Ctrl+P go through that list instead, Ctrl+Y or Enter puts the selected one in, and Ctrl+E closes it ([language-servers.md](language-servers.md#completing-what-you-type)). `.` types a completion again, without its import. A macro records the keys, not the completion: nothing opens by itself while it plays, so type the whole word in one you record.

What was typed before a command run with Ctrl+O, the command, and what is typed after it are steps of their own to undo. A command that starts typing itself, such as `o`, ends in Normal mode as always.

Ctrl+P opens the command palette only outside these modes, so press Escape or Ctrl+O before it.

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

### Registers
`"` and a character before a command say where the text it deletes or copies goes, or where the text it puts comes from: `"ayy` copies the line to `a`, and `"ap` puts it.

| Register | What it holds |
|---|---|
| none, or `"` | What was last deleted or copied, wherever that went |
| `a` to `z` | What you put there; `A` to `Z` add to it |
| `0` | What was last copied without naming a register |
| `1` to `9` | The last text deleted that was more than part of a line, and those before it. `"1p` and then `.` puts one after another |
| `-` | The last text deleted within a line |
| `_` | Nothing: text deleted to it is gone, and the other registers stay |
| `+`, `*` | The desktop's clipboard, and the primary selection |
| `.`, `/`, `%`, `#` | The text last typed, the last search's pattern, the file's path from the workspace folder, and that of the file shown before it; these cannot be written |

The clipboard is used only when named, as in Vim. Text from another program that ends with a line break is put as lines. Keys typed while the clipboard is being read wait for it; one that cannot be read or written says so in a notification.

### Marks and jumps
`ma` marks the cursor's place as `a`. `` `a `` goes there, and `'a` to the first character of its line; after an operator, `` d`a `` takes the text up to the mark, and `d'a` whole lines. Marks `a` to `z` belong to their file. `A` to `Z` are one place each in any file, which opens again if it was closed. A mark follows its line, and goes when the line is deleted; undo brings both back.

| Mark | Where it is |
|---|---|
| `'`, `` ` `` | Where the last jump started: `` `` `` goes back and forth |
| `[`, `]` | The start and end of the text last changed, copied, or put |
| `<`, `>` | The start and end of the last selection |
| `.`, `^` | The last change, and where Insert mode last ended |
| `"` | The cursor when the file was last left for another |

Going far is a jump: `G`, `g g`, `%`, `{`, `}`, `H`, `M`, `L`, a search, a mark, and showing another file. The last 100 are kept for Ctrl+O and Tab (Ctrl+I, which most terminals send as Tab), across files.

### Searching
`/` and a pattern goes to the next match after the cursor, and `?` to the one before; at the text's end a search goes on at the other, and the command line says so. A count goes to a later match, and the search is a motion: `d/end` and Enter deletes up to `end`, and in a Visual mode the selection reaches there.

While you type, the editor shows the match and marks all others. Enter goes there. Escape, Ctrl+C, or Backspace in an empty line puts the cursor and the view back. The line has these keys besides the arrows, Home, End, and Delete:

| Keys | What they do |
|---|---|
| `tab`, `ctrl+g`; `shift+tab`, `ctrl+t` | Show the next or the previous match; Enter goes to the one shown |
| `up`, `down`; `ctrl+p`, `ctrl+n` | Earlier and later searches that start as what is typed |
| `ctrl+w`, `ctrl+u` | Delete the word before the cursor, or everything before it |
| `ctrl+b`, `ctrl+e` | To the line's start and end |
| `ctrl+r` and a register | Insert what the register holds |

The matches stay marked until Escape in Normal mode, and `n` marks them again. The last search is the same in every file, until termde quits.

**After the pattern**, `/` (or `?`, after `?`) and an offset say where the cursor goes: `/end/e` to the match's last character, `/end/e+1` one further, `/end/s-2` two before its start, and `/end/+1` to the line below, which makes an operator take whole lines. `;` and another search goes on from there: `/class/;/{`. Enter without a pattern searches for the last one again.

**Patterns** are Vim's, not the regular expressions of the find bar: `\(one\|two\)\+`, `\<word\>`, `a\{2,3}`, `[a-z]`, `\s`, `\d`, `\w`, `\_.`, `\zs` and `\ze`, `\@=`, `\@<!`, and the rest, with `\v`, `\m`, `\M`, and `\V` for how many characters are special. To look for one as it is, write a backslash before it: `a\.b`, `a\/b`.

| Setting | Default | What it does |
|---|---|---|
| `vim.ignore-case` | `false` | A search finds text in any case. `\c` in a pattern does it for one search, and `\C` the opposite |
| `vim.smart-case` | `false` | With it on too, a capital letter in a pattern makes that search match case; `*` and `#` do not look at it |
| `vim.highlight-search` | `true` | The matches of the last search stay marked |

A pattern that takes more than two seconds is stopped, and the command line says so.

### The command line
`:` in Normal mode or a Visual one opens the line for a command, and Enter runs it. It works with no file open too, so `:e notes.txt` opens the first. Escape, Ctrl+C, or Backspace in an empty line closes it. A Visual selection is over then, with the cursor at its start.

**Files.** Where a menu would ask, these refuse and say why, and `!` after the name does it all the same.

| Command | Shortest | What it does |
|---|---|---|
| `:write` | `:w` | Saves the file. `:w!` also over changes made on disk, and a read-only file, which stays read-only |
| `:write path` | | Writes a copy, and `:2,5w path` only those lines; the file shown keeps its name and its changes. A new file takes the name. `:w!` replaces a file that is there |
| `:saveas path` | `:sav` | Saves the file under another name, which it then has |
| `:wall` | `:wa` | Saves every file with changes |
| `:edit path` | `:e` | Opens a file, or a new one, in the tab on top; the file it showed stays open. `:e #` goes to the file shown before |
| `:edit` | `:e` | Reads the file again; `:e!` also when it has changes, which undo brings back |
| `:ls`, `:buffers`, `:files` | | Lists the open files in the bottom panel, with their numbers: `%` is the one shown, `#` the one before it, `=` read-only, and `+` has changes |
| `:buffer name` | `:b` | Shows an open file by its number (`:b2` or `:2b`), its name, or a part of its name that no other has; `:b#` the one shown before |
| `:bnext`, `:bprevious` | `:bn`, `:bp` | Shows the next or previous one by number, around the last; `:bNext` (`:bN`) is `:bp` |
| `:bdelete` | `:bd` | Closes the file shown, or those named (`:bd 2 5`), and shows the one before it. `:bd!` loses its changes |
| `:checktime` | | Looks for files changed on disk |

**Closing and quitting.** With one file open, or none, all of these quit termde. With several, only those with an `a` do, and the others close the file shown and show the one before it.

| Command | Shortest | What it does |
|---|---|---|
| `:quit` | `:q` | Closes the file, or quits. `:q!` loses its changes |
| `:wq` | | Saves it first. `:wq!` saves as `:w!` does, and `:wq path` as `:w path` |
| `:xit`, `:exit` | `:x`, `:exi` | Saves it first, if it has changes |
| `:qall`, `:quitall` | `:qa`, `:quita` | Quits. With unsaved changes it shows a file that has them instead; `:qa!` loses them all |
| `:wqall`, `:xall` | `:wqa`, `:xa` | Saves every file with changes, and quits. `:wqa!` saves as `:w!` does; if one still cannot be saved, termde stays |

`Z Z` is `:x`, and `Z Q` is `:q!`. A view that shows no file, such as the list of key bindings, closes alone.

**Text.** These work on the cursor's line, or on the [lines before them](#lines).

| Command | Shortest | What it does |
|---|---|---|
| `:delete`, `:yank` | `:d`, `:y` | Delete or copy the lines. A register and a count may follow: `:d a 3` is three lines, into `a` |
| `:move line`, `:copy line`, `:t line` | `:m`, `:co` | Move or copy the lines below that one; `0` is the top of the file |
| `:>`, `:<` | | Indent the lines a level more or less; `:>>` two |
| `:s/pattern/text/flags` | `:s` | [Replaces](#replacing) text |
| `:&`, `:~` | | Replace the same again; `:~` what was last searched for |
| `:global/pattern/command` | `:g` | Runs a command on each line with a match: `:g/TODO/d`. `:v`, or `:g!`, on each one without |
| `:undo`, `:redo` | `:u`, `:red` | Undo and redo |
| `:nohlsearch` | `:noh` | Unmarks the last search's matches, until the next search |

**Settings.**

| Command | Shortest | What it does |
|---|---|---|
| `:set key` | `:se` | Turns a setting on; `:set nokey` turns it off, and `:set key!` over |
| `:set key=value` | | Changes a setting. `key?` shows it, as `key` alone does for one that is not on or off, and `key&` puts the default back. Several can follow each other; a blank in a value needs a backslash before it |
| `:colorscheme name` | `:colo` | Puts a [colorscheme](themes.md) in use; without a name, says which one is |

`:set` takes termde's settings ([configuration.md](configuration.md)), such as `editor.tab-size`, and these options of Vim, long or short:

| Option | Setting |
|---|---|
| `number` `nu`, `relativenumber` `rnu` | `editor.line-numbers`; relative numbers show the cursor's line with its own |
| `tabstop` `ts`, `shiftwidth` `sw` | `editor.tab-size`, which is both |
| `expandtab` `et` | `editor.insert-spaces` |
| `autoindent` `ai` | `editor.auto-indent` |
| `wrap` | `editor.soft-wrap` |
| `scrolloff` `so` | `editor.scroll-off` |
| `ignorecase` `ic`, `smartcase` `scs`, `hlsearch` `hls` | `vim.ignore-case`, `vim.smart-case`, `vim.highlight-search` |

`:set` and `:colorscheme` write the settings where Edit > Settings does: in the workspace's file when that sets the key, and otherwise in yours. A file that is indented otherwise, or has an `.editorconfig`, keeps to that, and the line says so.

#### Lines

Before a command stand the lines it is for. Without a command, the cursor goes to the last of them: `:12` to line 12, `:$` to the last line. That is no jump, so Ctrl+O does not come back.

| Line | Which one |
|---|---|
| `12` | That line of the file |
| `.`, `$` | The cursor's, and the last |
| `'a` | The one with the [mark](#marks-and-jumps) `a` |
| `/pattern/`, `?pattern?` | The next one with a match, and the previous one. It is then the last search, which `n` repeats, with the lines right after it (`/one/+1`) |
| `\/`, `\?` | The same with the last search's pattern |
| `+2`, `-` | Lines on from the cursor's, or from what is before it: `$-1`, `'a+2`, `/one//two/` |

Two lines with a comma between them are all from one to the other: `2,5`, or `.,$`. `%` is all lines, and `*` or `'<,'>` the ones last selected. After `;` instead of a comma, the cursor goes to the first, so the second counts from there: `/one/;+3`. `:` over a selection writes `'<,'>` for you, and after a count the lines of it: `3:` starts with `.,.+2`. Ctrl+U takes that away.

`|` separates commands, which run one after another until one cannot be done: `:e notes.txt | $`. Write `\|` for one that belongs to the argument. What follows a `"` where a command would start is a comment.

All a line does to a file is one step to undo, however many lines `:g` went through.

#### termde's own commands
Every command of termde runs from here too, by its id with a capital letter and a blank for the first dot: `file.saveAs` is `:File saveAs`. So everything in the menus and the command palette has a name, those of extensions included, and Tab completes both words with the commands that apply now.

| Typed | What it runs |
|---|---|
| `:File saveAs` | `file.saveAs`, which asks for the name in its dialog |
| `:Settings` | The command alone: the only one, the one of the same name, or the one named `open` or `show`; here `settings.open` |
| `:Lay toggleB` | `layout.toggleBottomPanel`. Both words can be shortened while only one starts like that, and the second is taken in any case |
| `:Editor goToLine 12` | A command with an argument. Several come in their order, or by name (`line=12`), and a text that comes last may have blanks |
| `:2,5Editor copy` | A command for what is selected, with lines 2 to 5 selected |

A command that does not apply says so, and one that fails ends the line and a macro. One that asks something, or takes longer than a second, goes on by itself, so the keys typed next go to its dialog or the text. The commands of later phases, such as `:Build` and `:Git commit`, get their names in the same way. [commands.md](commands.md) says how commands are made.

#### Replacing
`:s/old/new/` replaces the first match in the line, and `:%s/old/new/g` all in the file. The pattern is [Vim's](#searching); empty, it is the last one searched for. Any character but a letter, a digit, `"`, `|`, or a backslash can stand for the `/`, as in `:s#/usr#/opt#`. A number after the flags says how many lines, from the last one given.

| Flag | What it does |
|---|---|
| `g` | Every match in a line |
| `c` | Asks at each match: `y` replaces it, `n` does not, `a` replaces it and all others, `l` it alone, and `q` or Escape ends it |
| `i`, `I` | In any case, or as written |
| `n` | Only counts the matches |
| `e` | Says nothing when there is none |
| `&` | First, keeps the flags of the last time |

In the new text, `&` or `\0` is what matched, `\1` to `\9` its groups, `~` the new text of the last time, `\r` a line break, and `\t` a tab. `\u` and `\l` make the next character uppercase or lowercase, and `\U` and `\L` all up to `\E`: `:s/\w\+/\u&/g`. In Normal mode `&` replaces again in the line, and `g&` in the whole file, with the same flags.

What cannot be done is said in the line, in red: `Not an editor command: x`. It stays until the next command.

The line has the keys of a search's line, except that **Tab** completes what is before the cursor: a command, a word of termde's own, a path, an open file by any part of its name, a setting or its value, or a colorscheme. With several to choose from, the first is put in, and the status bar's row shows them all; Tab and Shift+Tab go on and back, and past the last to what was typed. One alone is put in and done, so Tab again goes on, such as into a folder.

Up and Down go through the commands typed before, up to 200, that start as what is typed. The last is in the register `:`, and `@:` runs it again, with a count as often.

### Macros
`qa` records the keys typed until the next `q` in register `a`, and `3@a` plays them three times. A command that fails, such as `j` on the last line, ends all that is being played, so a large count works through a list to its end. **Ctrl+C** stops a macro that does not end. Everything a macro did in a file is one step to undo.

A macro is text: `"ap` puts it in a file, Escape and the like as control characters and other keys by name, and after changing it, `"ayy` or `"ay$` keeps it again. What is recorded is the keys you type, also those of the menus and dialogs, but not the mouse.

Registers, marks, and jumps last until termde quits.

### Other keys
Ctrl+B shows and hides the side panel only in Insert and Replace mode, or with the focus elsewhere, since it scrolls here; View > Toggle Side Panel does it in any mode. Of the other presets' keys, these work in Vim mode too: Ctrl+S saves, F3 and Shift+F3 find what the find bar looked for, which is apart from Vim's search, and Ctrl+K P copies the file's path; so do the keys every preset has, such as Ctrl+P for the command palette (not while typing), Ctrl+Q, F6, and F10. Ctrl+C no longer copies, nor Ctrl+V pastes: use `"+y` and `"+p`, or Edit > Copy and Edit > Paste. Ctrl+O goes back a jump; File > Open File opens a file. Escape in Normal mode closes the find bar, whose matches show in place of the last search's while it is open. In the Explorer and other trees, `h`, `j`, `k`, `l`, `g g`, and `G` move.

The mouse and the menus work in every mode. Text selected with the mouse or by Select All is a Visual selection. A paste of the terminal's goes after the cursor in Normal mode.

## Changing the keys
Every key above is a key binding of the preset `vim` to a command (`vim.left`, `vim.delete`, `vim.escape`), so it is changed like any other ([keymaps.md](keymaps.md)). For `j k` to leave Insert mode:

```toml
[[keys.bindings]]
keys = "j k"
command = "vim.escape"
when = "vimState == insert"
```

The conditions are `vimMode` (it is on), `vimState` (from the table above, or `character` while a register's name, the character `f`, `t`, or `r` takes, a mark's or a macro's name, or a text object's is awaited, `search` while a search is typed, or `commandLine` while a command is), `vimCommands` (motions and operators apply), `vimVisual`, and `vimCount` (a count is being typed). `termde --list-keys` lists the bindings.

## Where it differs from Vim
- The expression register (`"=`) is not there, as it needs Vim's script language.
- `` d`A `` and `v'A` do nothing when the mark is in another file.
- Keys with no character in Vim, such as an arrow, are written in a macro's register by termde's names, such as `left`, not in Vim's codes.
- A macro cannot play itself more than 1,000 deep except as its last command, which can go on for as long as you like.
- `=` indents by the language's own rules ([editor.md](editor.md#indenting-lines-again)), not by Vim's for C or an external program. It leaves Python, YAML, and other languages in which indentation has a meaning alone, and files of a language it has no rules for.
- `>` and `<` move lines by the editor's indentation settings (`editor.tab-size`, `editor.insert-spaces`, and what the file is found to use), in place of `shiftwidth`.
- Text typed after Ctrl+W or Ctrl+U went back past where typing started is all deleted by the next Ctrl+U. Vim still stops where typing started first.
- `.` types what Ctrl+R typed. Vim reads the register again after Ctrl+R Ctrl+O and for `-`.
- Ctrl+N and Ctrl+P show no list of the words; the list language servers fill is one of its own. Ctrl+X, Ctrl+T, Ctrl+D, Ctrl+K, and Ctrl+V are not there in Insert mode, nor Ctrl+R Ctrl+P.
- `.` after `p` or `P` over a selection puts the text again. Vim's only deletes as much again.
- `r` and Enter over a selection breaks the line at each character, where Vim writes a control character.
- An unknown sequence after an operator, such as `dgx`, drops the operator, but its last key still does what it does alone. A character that names no text object, as in `dix`, drops the command whole, as in Vim.
- `K` shows what a language server knows of the name rather than a man page, `gd` and `gD` ask it for the definition and declaration rather than searching the file, and `gr` lists references, where Vim's types over the text by columns ([language-servers.md](language-servers.md#finding-your-way-and-changing-code)).
- `gU0` and `g~0` at a line's start change nothing. Vim changes the first character.
- The command line has the commands [above](#the-command-line). Names with a capital letter are termde's own commands, as there is no `:command` to make some. `:normal` is not there. After an operator (`d:`) it does nothing.
- `:w` creates the folders missing on the way to a file. It does not write to a program (`:w !cmd`) or add to a file (`:w >>`).
- `:bd` closes a file for good, as Vim's `:bw` does. `:e path` and `:b` leave a changed file open without asking, as with Vim's `hidden`.
- `:e` and `:e!` can be undone also after the file changed on disk, and the cursor stays by its text.
- In the new text of `:s`, `\n` is a line break, as `\r` is, where Vim writes a null character. `\=` is not supported. While `:s` asks, Ctrl+E and Ctrl+Y do not scroll. After `:s`, `\/` in a line's place uses the last pattern used.
- After undoing `:m`, or a line with several commands, the cursor can be on another of the lines changed. `''` does not find a line that was joined to another.
- `:q` closes a file, where Vim closes a window. Files `:e` left open without a tab count too, so `:q` shows one of them instead of quitting. `:cquit` is not there.
- `:set` has no `list`, since the editor does not draw blanks.
- Lines given backward (`:5,2`) before a command are an error, where Vim asks whether to swap them. A mark in another file is no line, where Vim's `:'A` goes there. Before a name that is no command, the lines are not looked for.
- `:set` writes to the settings file, where Vim's options last until it quits.
- A path after `:edit` goes to the end of the line or a `|`, so its blanks need no backslash, though one is taken. `%` and `#` stand for a file only alone, and wildcards are not replaced.
- Tab goes through the completions at once (`wildmenu`, `wildmode=full`). Ctrl+D lists none, and the arrows do not go through them.
- Lines a register inserts in the command line are put on one, with blanks between them.
- Patterns have no `~`, `\%V`, `\%#`, `\%'m`, `\%23l` and the like, or `\z(`: they say that they are not supported. `\n` does not match after the last line.
- Tab shows the next match while a search is typed, where Vim writes a tab: write `\t`. The search always goes around the text's end (`wrapscan`), and is always shown while typed (`incsearch`).
- The matches stay marked by default, where Vim's `hlsearch` is off, and Escape takes the marks away.
- `%` finds the brackets of the file's language, and passes over those in strings and comments when it starts in code. It does not go between comment marks or `#if` and `#endif`.
- `editor.scroll-off` is 5 rows, where Vim's `scrolloff` is 0, so `H`, `L`, `z t`, and `z b` stop that far from the edge; `0` gives Vim's places. How far a jump to a line out of view scrolls is termde's own.
- A motion back over more words than there are does nothing after an operator, where Vim also moves the cursor to the start.
- `I` and `A` on a selection of characters or lines insert at its start, and after its cursor or, for lines, at the end of the last one. Vim documents them only for blocks, and otherwise puts the text in less predictable places.
- `o` on a line of only blanks takes the blanks away, as Enter does in termde.
- After a click or an arrow key in Insert mode, undo still takes back everything typed since the mode was entered. Vim starts a new step there.

## How it works
`VimEngine` (`Termde.Core/Vim`) holds the mode; `VimCommands` contributes its commands and their keys for the preset (`IPresetKeyBindingContributor`), and the menu item. The engine subscribes to the `keys.preset` setting and attaches to the workbench as its `IEditorInput`: keys nothing is bound to go to its `Press` before they are typed, and its `View` gives the workbench the mode, the pending command, and the cursor's shape. Counts and the names of registers are such keys (`VimInput`).

- **Motions** (`VimMotions`) are functions from a cursor and a count to a target, with a kind (exclusive, inclusive, linewise) that says what an operator takes. **Operators** (`VimOperators`) work on a `VimRange`. A new one of either is a line in its table, and gets its command and keys from there. **Text objects** (`VimObjects`) are a third table: functions from a cursor, or a selection, to a range; `VimSentences` finds the sentences, and the editor the brackets (`Editor.FindEnclosingBrackets`). What an operator deletes or copies is a `VimText`, which knows whether it is characters, lines, or a block, and how to be put. `VimWords` walks over words, and `VimFind` makes the motion of `f` and the others once their character is typed; until then the bindings of commands do not apply, so any character can be found.
- **Scrolling** (`VimEngine.Scrolling.cs`) is the editor's: `Editor.ScrollByRows`, `ScrollByPages`, and `ScrollCursorTo` move the view and say which line the cursor goes to.
- **Searching** (`VimEngine.Search.cs`): `VimPatternReader` writes a Vim pattern as a .NET regular expression, and `VimPattern` finds with it as Vim does, going on from each line's start without overlapping, so `n` and `N` stop at the same matches. `VimSearch` reads the offset and what follows `;`, and says where to go; the result is a motion like any other. The line typed is `EditorInputView.Line`, which the workbench shows in the command line with the message, and `EditorInputView.Highlight` is what the editor marks. Marks are found only around the rows shown, each time they are drawn, so they cost little in a long file while it is edited.
- **The command line** (`VimEngine.CommandLine.cs`): a search and a command are both a `VimLine`, with the same editing, and a history of their own. `ExLine` reads what is typed, one command at a time, and `VimEngine.Lines.cs` finds the lines before it. `ExCommandTable` runs the `ExCommand` it names, and completes it: the command says whether it takes lines, a number, `!`, a count, and an argument, and gets them in an `ExCall`, so it runs only with what it takes; a class that implements `IExCommandContributor` and is registered with the host adds commands, as `ExFileCommands`, `ExQuitCommands`, and `ExSettingCommands` do. The commands for text are the engine's own (below). A command returns an `ExMessage` to say something; an error also ends a macro. It runs on the editor's loop, and keys typed meanwhile wait for it, so it must not wait for a dialog. `ExIdeCommands` makes a command for a name with a capital letter from the registered commands each time one is typed, and stops waiting when a dialog opens. The workbench offers keys to the engine also when the editor area has the focus and shows no editor (`EditorAreaTakesKeys`), where only this line takes them. What `View` returns must be equal until something changes: the engine publishes when it is not.
- **Commands for text** (`VimEngine.TextCommands.cs`, `VimEngine.Substitute.cs`) use the operators, registers, and marks of the keys. `ExSubstitute` reads what follows `:s` and `:g`, `VimReplacement` the new text, and `VimSubstitution` goes through the matches, line by line unless the pattern can go past a line's end. `:g` first finds all its lines, and `VimLineFollower` follows them while they change, with one offset for all as long as changes come before them. `:s` with `c` is a command that waits for an answer: keys go to it until it is done, so the rest of the line, `:g`, and a macro wait too.
- **Changes** (`VimChange`) are kept to be made again by `.`: how the change starts, and the `EditorAction`s typed in it, which `Editor.Acting` reports and `Editor.Perform` repeats.
- **Typing** (`VimEngine.Typing.cs`): what these keys do is noted as `EditorAction`s too, so `.`, counts, and the register `.` have it. `VimTyping.From` is where typing started. After Ctrl+O the engine is in Normal mode with `_returnsTo` set, and each command that is complete goes back. `VimCompletion` finds the words, in up to 5 million characters.
- **Visual selections** are the editor's own, with `Editor.IsVisual` set: they cover the character under the cursor. Any other command that edits first turns them into ordinary ones of the same text (`CoverSelections`), so it needs to know nothing of Vim. That and the edit must be one change of the editor (`Editor.Act`), or the engine follows the first and selects otherwise before the second.
- **Registers** (`VimRegisters`) are for all editors. The clipboard is read into its register before a command that puts it runs, and written after the command, one write after another.
- **Marks** (`VimMarks`) are places of a line and a column, moved by the buffer's changes. Marks of deleted lines are kept aside for undo.
- **Macros** are played by `KeyPlayer` (`Termde.Core/Keymaps`), which every key goes through on its way to the bindings: played keys come before typed ones, and both wait while the clipboard is read. It plays for 20 ms at a time, so the screen is drawn and Ctrl+C arrives. `VimKeys` writes keys as text and reads them. Every command that cannot do what it says must call the engine's `Fail`, which ends the macro.
- **Undo groups** (`UndoHistory.BeginGroup`) make one step of an Insert session, or of a macro ([text.md](text.md#undo-and-redo)).

`tests/Termde.Core.Tests/Vim/VimCompatibilityTests.cs` is the compatibility suite: a text with its cursor, the keys, and what they leave. `python3 tests/vim/compare_with_vim.py` runs every case in the `vim` installed and prints those where Vim does something else. Run it after adding cases. Scrolling depends on the window, so `VimScrollingTests` has it, with places taken from Vim in a window of 10 rows.

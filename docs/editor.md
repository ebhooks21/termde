# Editors
An editor shows a buffer ([buffers.md](buffers.md)) in the editor area, in a tab: the text, with a gutter of line numbers at its left, and the file, where the cursor is, and how the file is written in the status bar. The core lays the text out (`Editor` in `Termde.Core/Editors`) and puts only the rows that fit in the workbench's snapshot, so a frontend only draws them ([workbench.md](workbench.md)). This guide covers opening files, the file commands (new, open, save, revert, encodings, and line endings, and the questions on close and quit), what an editor shows, the cursor, moving it, selecting, editing with the standard keys, the clipboard, scrolling, the mouse, and the settings.

## Opening files
```
termde [options] [path...]
```

Each file named on the command line opens in an editor, in a tab of its own, in order, so the last one is on screen with the focus. The first path names the folder termde opens: a folder, or for a file, the current folder when the file is in it and the file's own folder otherwise, so `termde src/a.cs` opens the project rather than `src` ([workspaces.md](workspaces.md#opening-a-workspace)). A file that does not exist yet opens empty, and saving creates it. A file that looks binary is asked about once termde is on screen ([File commands](#file-commands)). A path that cannot be opened (a folder after the first path, a file that cannot be read) is reported as an error notification, and termde starts anyway. In a workspace, the editors of its last session come back first, each with its cursors and scroll position, and the files named open after them ([workspaces.md](workspaces.md#the-session)).

Opening a file opens its buffer (`BufferManager.Open`) and shows it in its editor (`EditorService.Open`, `Workbench.ShowBuffer`). A buffer has one editor, so opening a file that is already open brings its editor back where it was scrolled to, with its cursor where it was. The buffer the editor area shows becomes the most recently used (`BufferManager.Activate`). Closing an editor's tab closes its buffer, asking first when it has unsaved changes, and closing a buffer closes its editor ([workbench.md](workbench.md#tabs)). Ctrl+O opens files from inside termde ([File commands](#file-commands)), and so does the Explorer ([explorer.md](explorer.md)); the file finder arrives later in Phase 5.

## File commands
The File menu has the file commands, and the standard preset binds three of them:

| Command | Keys | What it does |
|---|---|---|
| New File (`file.new`) | `ctrl+n` | Opens an untitled buffer (`Untitled-1`, `Untitled-2`, ...) in a new tab |
| Open File (`file.open`) | `ctrl+o` | Asks for a file in a list that completes paths, and opens it |
| Save (`file.save`) | `ctrl+s` | Saves the file shown; an untitled buffer asks for its path, as Save As does |
| Save As (`file.saveAs`) | | Saves the file shown under a path entered, which becomes its file |
| Save All (`file.saveAll`) | | Saves every buffer with unsaved changes, asking for the paths of untitled ones |
| Revert File (`file.revert`) | | Reads the file shown again, giving up its unsaved changes; Undo takes it back |
| Reopen with Encoding (`file.reopenWithEncoding`) | | Reads the file shown again in an encoding chosen from a list |
| Save with Encoding (`file.saveWithEncoding`) | | Saves the file shown in an encoding chosen from a list |
| Change Line Ending (`file.changeLineEnding`) | | Chooses the line ending the file shown is saved with: LF, CRLF, or CR |
| Change File Type (`file.changeFileType`) | | Chooses the file type of the file shown, which decides the settings its editor follows, or goes back to detecting it ([file-types.md](file-types.md#the-status-bar-and-change-file-type)) |

Close Tab (`tabs.close`, Ctrl+W) and Quit (`app.quit`, Ctrl+Q) follow them in the menu, and the command palette (Ctrl+P) finds every one of them by name, as `File: Save` ([workbench.md](workbench.md#command-palette)). The commands on the file shown act on the editor the editor area shows, wherever the focus is, and are disabled while it shows none (the context key `activeEditor`). Each answers in a dialog ([workbench.md](workbench.md#dialogs)), where Escape cancels.

**Open File** starts in the folder of the file shown, or the workspace folder, and lists its entries: folders first, each with a slash, then files. The text is a path from the workspace folder, from `~`, or from `/`; the part after its last slash filters the folder's entries, as other lists filter. Tab completes the selected folder into the path, and Enter on a folder does the same, so its entries follow; Enter on a file opens it. Names that start with a dot are listed once the name typed starts with one, as in a shell. A file that looks binary asks first: Open Anyway opens it as text, its bytes read in `files.fallback-encoding` ([files.md](files.md#opening-a-file)), and Cancel, which is selected, leaves it.

**Save As** asks for the path from the workspace folder or `~`, starting with the file's own. The path must name a file in a folder that exists, and not one another tab has open; the prompt says what is wrong as it is typed. A file that exists there is replaced only after Replace.

**When a save cannot be done as asked**, Save asks rather than failing:

- The file changed on disk since it was read or saved: Overwrite saves over it, Reload reads it (which Undo takes back), and Cancel, which is selected, leaves both. A buffer left marked `(changed on disk)` ([buffers.md](buffers.md#files-changed-on-disk)) is decided the same way, by saving or by Revert.
- The text has a character its encoding cannot hold: the question names the character and where it is, and Save in UTF-8 switches the buffer to UTF-8 and saves. Cancel keeps the encoding.
- The file is read-only: Save As saves the text under another path.

Anything else that stops a save, such as a full disk or a folder that cannot be written, is an error notification, and the buffer keeps its changes.

**Closing and quitting with unsaved changes.** Closing a tab whose buffer has unsaved changes asks: Save, which closes it once it is saved; Don't Save, which closes it and loses them; or Cancel. Quitting (Ctrl+Q, File > Quit, or the command palette) asks the same about every buffer with unsaved changes, naming them: Save All saves each, asking for the paths of untitled ones, and quits only when every one was saved. Nothing is asked without unsaved changes. termde ended by a signal (SIGTERM, or SIGHUP when its terminal closes) cannot ask, and its unsaved changes are lost.

**Encodings and line endings.** Reopen with Encoding and Save with Encoding list UTF-8, UTF-8 with a byte order mark, UTF-16 and UTF-32 in both byte orders, and common single-byte and East Asian encodings, the buffer's own first, filtered as you type. Reopening reads the file's bytes again in the encoding chosen, unless it has a byte order mark, which still decides ([files.md](files.md#encodings)); it is a reload, so Undo takes it back. Save with Encoding saves in the encoding chosen, and the buffer keeps it; when the save does not happen, the buffer keeps the one it had. Change Line Ending marks the buffer modified, and the next save writes every line break with the ending chosen; the status bar shows it at once.

## What an editor shows
```
 Program.cs ×  Startup.cs ×
    1 using System;
    2
    3 public static class Program
⋮
 Program.cs                      Ln 9/40 22% │ 9:13 │ UTF-8 LF
```

- **The tab:** the buffer's name on the tab strip, with `●` while it has unsaved changes ([workbench.md](workbench.md#tabs)).
- **The status bar:** `Selecting` in selection mode ([Selecting](#selecting)), then the file's path from the workspace folder, marked while it is read-only or has unsaved changes; at the right, the cursor's line out of the lines and how far through them it is, its line and column, and the file's encoding and line ending ([workbench.md](workbench.md#status-bar)). The column counts cells, as VS Code's does: a tab counts to the next tab stop, and a wide character, such as `漢`, two.
- **The gutter:** a sign column two cells wide, with the sign of the worst problem on the line ([language-servers.md](language-servers.md#the-problems-they-find)). Then the line numbers, right-aligned in at least three digits, then a space, or the mark of a line that differs from git's ([version-control.md](version-control.md#what-it-shows)). `editor.line-numbers` chooses `absolute` numbers, `relative` ones (each line's distance from the cursor's line, which shows its own number, as Vim's `number` with `relativenumber`), or `off` (the sign column stays).
- **The text:** tabs are spaces to the next tab stop, every `editor.tab-size` cells (a file's `.editorconfig` `tab_width`, or `indent_size`, wins; [files.md](files.md)). Control characters are shown in caret notation (`^A`, `^?`) in the `editor.control-character` token. A wide character cut by the left or right edge is shown as spaces. Combining marks join the character before them.
- **Colors:** code is in its language's colors, and the bracket next to the cursor and its match are marked ([syntax-highlighting.md](syntax-highlighting.md)).
- **Problems:** what a language server finds wrong is underlined, over the code's own colors and any selection.
- **The current line:** the cursor's line is highlighted across the editor in `editor.current-line`, and its number is in `editor.line-number.current`. The default theme leaves the line's background alone, because a terminal's palette has no color that is surely a shade of its background, and shows the current line by its number instead ([themes.md](themes.md)).
- **Selections:** selected text is in `editor.selection` (reverse video in the default theme). A selected line break shows as one selected cell after the line's end. The selection is drawn over the current line, which is drawn over the editor (`ThemeStyle.Over`), so a colorscheme can color each.

## The cursor
The snapshot's `Cursor` says where the text cursor shows, in the window's cells, and its shape: only while the editor area has the focus and the cursor is in view, and never under a notification. `editor.cursor-style` sets its shape (`bar`, the default, `block`, or `underline`) and `editor.cursor-blink` whether it blinks; the terminal frontend sets both with the DECSCUSR sequence, which xterm, WezTerm, kitty, and most terminals since support, and gives the terminal its own shape back when termde exits. Vim mode sets the shape for each mode ([vim-mode.md](vim-mode.md#the-modes)).

The frontend moves the cursor before showing it and hides it while it draws a frame, so it never flashes in another cell (`findings/0029`).

## Moving the cursor
| Command | Keys | Moves |
|---|---|---|
| `editor.cursorLeft`, `editor.cursorRight` | `left`, `right` | One character; a selection collapses to its start or end first |
| `editor.cursorUp`, `editor.cursorDown` | `up`, `down` | One line, toward the cell the cursor aims for, which it keeps through shorter lines |
| `editor.cursorHome` | `home` | To the line's first character that is not blank, or to its start when already there |
| `editor.cursorEnd` | `end` | To the line's end; Up and Down then keep to each line's end, as in Vim and VS Code |
| `editor.cursorPageUp`, `editor.cursorPageDown` | `pageup`, `pagedown` | A page of lines (the editor's rows less one), the view moving with it |
| `editor.cursorTop`, `editor.cursorBottom` | `ctrl+home`, `ctrl+end` | To the start or the end of the text |
| `editor.cursorWordLeft` | `ctrl+up` (standard preset; also `alt+left`) | Back over spaces to the start of a word, or to the line's start when only blanks come before; from a line's start, to the end of the line before |
| `editor.cursorWordRight` | `ctrl+down` (standard preset; also `alt+right`) | On over spaces to the end of a word, or to the line's end when only blanks come after; from a line's end, to the start of the next line |

They apply while the editor area has the focus and shows an editor (the condition `editorTextFocus`); a text view opened over an editor, such as the key bindings view, takes the same keys until it is closed. The keys without a note are termde's defaults, which every preset keeps; the others are the standard preset's ([keymaps.md](keymaps.md#presets)).

A word, as in VS Code, is a run of letters, digits, and underscores (in any script, with their combining marks), or a run of other symbols, such as `->`; spaces between words are passed over, and a line break is a stop of its own. Ctrl+Left and Ctrl+Right, which most editors use for words, cycle the tabs in termde ([workbench.md](workbench.md#tabs)), so words are on Ctrl+Up and Ctrl+Down; Alt+Left and Alt+Right work too where the window manager passes Alt on.

## Selecting
Each move takes the argument `select`, which extends the selections instead of moving the cursors alone. The standard preset binds Shift with the moves' keys to it: `shift+left`, `shift+right`, `shift+up`, `shift+down`, `shift+home`, `shift+end`, `shift+pageup`, `shift+pagedown`, `ctrl+shift+home`, and `ctrl+shift+end`.

Selecting by word with Shift would need Ctrl+Shift or Alt+Shift, which terminals and window managers often keep for themselves (WezTerm moves between its panes with Ctrl+Shift and the arrows; i3 takes Alt; `findings/0011`). The standard preset binds them anyway (`ctrl+shift+up` and `ctrl+shift+down`, `ctrl+shift+left` and `ctrl+shift+right`, `alt+shift+left` and `alt+shift+right`) for the setups that pass them on, and gives every terminal **selection mode**, as nano's mark does: `ctrl+6` (`editor.toggleSelectionMode`, in the Edit menu) starts it, and every move then extends the selection, by word too, as if Shift were held. The status bar shows `Selecting` before the file. Pressing `ctrl+6` again ends the mode and keeps the selection, to type over it or copy it; an edit, an undo, a click, or any other change of the selections ends it too. `escape` (`editor.cancelSelection`) ends the mode and collapses each selection to its cursor. Most terminals send Ctrl+6 as `ctrl+^`, and with the kitty keyboard protocol as `ctrl+6`, so both are bound.

`ctrl+a` (`editor.selectAll`) selects the whole text, and a double click selects the word under the pointer ([The mouse](#the-mouse)).

## Editing
Keys that type a character, Space included, type it at every cursor, replacing any selected text; keys bound to a command do not type. Typed keys go in at once, in order with the keys that run editing commands. Text the terminal pastes (a bracketed paste, such as from Ctrl+Shift+V or a middle click when mouse reports are off) goes in exactly as pasted, as one undo step; its line breaks become the buffer's ([buffers.md](buffers.md)). Ctrl+C, Ctrl+X, and Ctrl+V use the clipboard ([The clipboard](#the-clipboard)).

| Command | Keys | Does |
|---|---|---|
| `editor.type` | (typed keys) | Types its argument `text` at every cursor |
| `editor.newLine` | `enter` | Breaks the line at every cursor, indenting the new line ([Typing help](#typing-help)) |
| `editor.deleteLeft` | `backspace` | Deletes the selected text, or the character before each cursor (a whole grapheme cluster, such as an emoji with its skin tone); between an empty pair the editor added, both; in indentation of spaces, back to the tab stop before |
| `editor.deleteRight` | `delete` | Deletes the selected text, or the character after each cursor |
| `editor.indent` | `tab` (standard preset) | Indents the lines a selection spans by one level; at a cursor, inserts spaces to the next tab stop (or a tab), and a selection within a line is replaced by them |
| `editor.outdent` | `shift+tab` (standard preset) | Takes one level off each line the selections span, or the cursor's line: a tab, or the spaces back to the tab stop before |
| `editor.undo`, `editor.redo` | `ctrl+z`, `ctrl+y` (standard preset) | Undoes or redoes a step of the buffer's history ([buffers.md](buffers.md)), putting back the selections from before or after it |
| `editor.selectAll` | `ctrl+a` (standard preset) | Selects the whole text |
| `editor.goToLine` | `ctrl+g` (standard preset) | Asks for a line, and a column after a colon (`42` or `42:8`), and puts the cursor there; with the arguments `line` and `column` it goes at once |
| `editor.goToBracket` | `ctrl+\` (standard preset) | Moves the cursor to the bracket that goes with the one next to it, or out to the one that closes the brackets it is in ([syntax-highlighting.md](syntax-highlighting.md#matching-brackets)) |
| `editor.toggleSelectionMode`, `editor.cancelSelection` | `ctrl+6` and `ctrl+^`, `escape` (standard preset) | Start or end selection mode, and cancel the selection ([Selecting](#selecting)) |

Indenting with a selection over several lines leaves out empty lines and a last line the selection only reaches the start of; a selection that starts at a line's start grows to take in the indentation added there. A level is spaces or a tab, as the file's indentation says ([Typing help](#typing-help)).

Each edit is one undo step, which records the selections before and after it. As in VS Code, a run of typing is one step: it ends when the cursor moves (even back to where it was), before a space typed after a word, so undo takes back a word at a time, and at any other kind of edit; a run of Backspace or of Delete is one step too.

Go to Line's question shows how many lines there are and where the cursor is; a line past the last is refused with what the last is, and an empty answer, like Escape, goes nowhere. A line out of view comes to the middle of the editor, as near as the last line allows. Undo, Redo, Select All, Toggle Selection Mode, Go to Line, and Go to Bracket are in the Edit menu ([workbench.md](workbench.md#menu-bar)).

## Typing help
As in VS Code, typing gets help with indentation and with pairs of brackets and quotes. Pasted text never does: it goes in as it was copied.

**Indentation.** Whether an editor indents with tabs or spaces, and how many cells a level is, comes from, in order:

1. the file's `.editorconfig` (`indent_style`, `indent_size`, `tab_width`; [files.md](files.md#editorconfig)), for what it says;
2. with `editor.detect-indentation` on (the default), how the file is already indented, found when it is read: tabs when more of its indented lines start with a tab than with spaces; for spaces, the step between neighboring lines that comes up most (2, 4, 6, 8, 3, 5, or 7, and 2 rather than 4 when steps of 2 are at least half as common). Only the first 10,000 lines are read, and a single space (the middle of a `/** */` comment) does not count, so a file without indented lines tells nothing;
3. the settings `editor.insert-spaces` and `editor.tab-size`.

Tab indents except right after a word a language server can complete ([language-servers.md](language-servers.md#completing-what-you-type)). Tab, Shift+Tab, Enter, and a closing bracket all indent this way, so a Makefile indented with tabs keeps getting tabs.

**Enter**, with `editor.auto-indent` set to `full` (the default):

- The new line gets the indentation of the line it breaks, and the blanks right after the cursor go, so the text moved down starts there.
- With only blanks before the cursor, they move down with it, so the line left is empty rather than holding trailing blanks.
- After an opening bracket (`(`, `[`, or `{`, maybe followed by blanks), the new line is one level deeper. When the matching closing bracket follows the cursor, it goes on the line after, back at the first line's indentation: Enter in `{}` makes three lines, with the cursor on the middle one.
- A closing bracket typed with only blanks before it goes back a level from the nearest line above with text, or to that line's indentation when it ends with an opening bracket. It never indents more.
- The file type's language adds its own rules, from its `language-configuration.json` ([syntax-highlighting.md](syntax-highlighting.md#adding-a-grammar)). They come first: a level more after a line that ends in `:` in Python, ` * ` on the next line of a `/** */` comment in JavaScript, and a level more after CMake's `if(...)`. A line that comes to match the language's pattern of lines that go back does so as it is typed, as `endif` does. Its brackets take the place of the three above, and those in strings and comments do not count.

`brackets` leaves the language's rules and patterns out. `keep` keeps the indentation, adding no level after an opening bracket and taking none off for a closing one; `none` only breaks the line.

**Pairs**, with `editor.auto-close-brackets` and `editor.auto-close-quotes` (both on):

- Typing `(`, `[`, or `{` adds the closing bracket after the cursor, and `"`, `'`, or `` ` `` the same quote, when the cursor is at the end of a line or before a blank or one of `;:.,=}])>`. A quote is not paired right after a letter, a digit, `_`, or the same quote, so `don't` comes out as typed.
- Typing the closing character the editor added goes over it rather than doubling it, until the cursor is moved (by a key, a click, or undo); a closing character that was already there is typed as usual.
- Backspace between an empty pair the editor added deletes both.
- With text selected, a bracket or quote goes around the text, which stays selected, so the next goes inside: `(` and then `"` make `("text")`.
- All of it is part of the typing's undo step.

A language's own pairs take the place of these, as its `language-configuration.json` lists them. Most leave a quote alone in a string, which it ends, and in a comment. Some have more: Python pairs `f"`, JavaScript ends `/**` with `*/`, and `<` goes around selected text in C#. A C# file does not pair the backtick.

**Backspace** in indentation that ends in spaces deletes back to the tab stop before, so spaces come out a level at a time (VS Code's `editor.useTabStops`).

### Indenting lines again
Vim mode's `=` ([vim-mode.md](vim-mode.md)) gives lines the indentation their language has, from the lines above each: a level more after an opening bracket, a closing bracket back at its opening one's line, and the language's indentation patterns. Blank lines lose their blanks, and:

- The inside of a string over several lines stays. A comment moves as a whole, and so does a statement that goes on over lines that start with `.`, `?`, `:`, `&&`, or the like, so what was lined up by hand stays so.
- C, C++, C#, Java, TypeScript, and others like them, whose configurations have no patterns, use termde's: labels of a `switch`, and the one line after an `if`, `for`, or `else` without braces.
- Languages in which indentation has a meaning (Python, YAML, Markdown), and those with no patterns at all (Makefiles, shell scripts, plain text), are left as they are.

## The clipboard
| Command | Keys | Does |
|---|---|---|
| `editor.cut` | `ctrl+x` (standard preset) | Cuts the selected text to the clipboard; without a selection, the cursor's line |
| `editor.copy` | `ctrl+c` (standard preset) | Copies the selected text; without a selection, the cursor's line |
| `editor.paste` | `ctrl+v` (standard preset) | Pastes the clipboard's text at every cursor, replacing any selected text |
| `dialog.paste` | `ctrl+v` (standard preset), in a dialog's text field | Pastes the clipboard's text into the field, without its last line break and with the others made spaces |

Cut, Copy, and Paste are in the Edit menu. As in VS Code:

- **Selections:** several selections copy as their texts joined by line breaks, in the order of the text. Copying ends selection mode and keeps the selection, as nano's copy ends its mark.
- **Whole lines:** without a selection, Copy and Cut take each cursor's line whole, with its line break. Cut deletes the lines, and the cursor goes to the start of the line after them, or of the line before when they were the last. Pasting such a copy puts the lines above the cursor's line, the cursor staying where it is in its line. termde remembers the text it copied this way and compares it with the clipboard's, so text another program copied pastes at the cursor.
- **Several cursors:** text with as many lines as there are cursors puts one line at each; other text goes in whole at every cursor.
- **Undo:** a cut and a paste are each one undo step. A cut deletes the text at once; when the clipboard cannot take it, a warning says so, and Undo brings it back.

**Which clipboard:** the desktop's, through `wl-copy` and `wl-paste` under Wayland, or `xclip` or `xsel` under X11 (chosen when termde starts, and named in the log). Without a display or any of those tools, as over SSH, Copy and Cut send the text to the terminal with OSC 52, which most terminals put on the clipboard of the machine they run on; termde keeps the text too, so Ctrl+V pastes what termde copied. Terminals seldom let programs read their clipboard, so text copied in other programs comes in with the terminal's own paste (such as Ctrl+Shift+V), as a bracketed paste ([Editing](#editing)). Inside tmux, OSC 52 needs tmux's `set-clipboard on`. Paste waits for the tool to read the clipboard, which takes a few milliseconds; keys typed in that moment go in before the pasted text. A copy the tool refuses, a tool that cannot be run, and one that takes more than five seconds are reported as warnings, with what went wrong; an empty clipboard, or one that holds no text (an image), pastes nothing.

**The primary selection** (X11 and Wayland): with `editor.primary-selection` on (the default), text selected with the mouse, by a drag or a double click, goes to the primary selection, and a middle click in an editor places the cursor there and pastes the primary selection, as one undo step; other programs paste it with their own middle click. Selecting with the keyboard leaves the primary selection alone. Without a clipboard tool, the primary selection is kept inside termde. While termde has the mouse, the terminal cannot select or paste with it itself; most terminals do so with Shift held ([workbench.md](workbench.md#the-mouse)).

## Find and replace
| Command | Keys | Does |
|---|---|---|
| `find.open` | `ctrl+shift+f` while the File Finder is on, `ctrl+f` while it is off (standard preset) | Opens the find bar with the keyboard in it, to find the selected text or the word at the cursor |
| `find.openReplace` | `ctrl+h` (standard preset) | The same, with the replacement's row, the keyboard in it when there is something to find |
| `find.next` | `f3` (standard preset); `enter` in the find field | Selects the next match after the selection, going around to the text's start |
| `find.previous` | `shift+f3` (standard preset) | Selects the match before the selection, going around to the end |
| `find.close` | `escape` in the bar; `escape` in the editor while the bar is open (standard preset) | Closes the bar, keeping the match selected |
| `find.toggleMatchCase` | `alt+c` in the bar | Finds only text in the query's case |
| `find.toggleWholeWord` | `alt+w` in the bar | Finds only whole words |
| `find.toggleRegex` | `alt+r` in the bar | Takes the query as a regular expression |
| `find.replace` | `enter` in the replacement field | Replaces the selected match and selects the next |
| `find.replaceAll` | `enter` or `space` on All | Replaces every match, as one undo step |
| `find.focusNext`, `find.focusPrevious` | `tab`, `shift+tab` in the bar | Moves the keyboard through the bar's parts |
| `find.paste` | `ctrl+v` (standard preset), in a find field | Pastes the clipboard's text into the field, without its last line break and with the others made spaces |

Find, Replace, Find Next, and Find Previous are in the Edit menu.

**Find's key:** in the standard preset, Ctrl+F opens the File Finder while it is on, as it is by default, and Find moves to Ctrl+Shift+F ([file-finder.md](file-finder.md)). Terminals send Ctrl+Shift+F only with the kitty keyboard protocol, and many keep it for their own search ([keymaps.md](keymaps.md#what-the-terminal-sends)), so the bar also opens with Ctrl+H (with the replacement's row), F3 and Shift+F3, Edit > Find, and the command palette. With the finder turned off (`extensions.file-finder.enabled = false`), Ctrl+F opens the bar; to keep Ctrl+F for the bar with the finder on, bind it to `find.open` in your own keys, which win over the preset's. Below, "Find" is whichever key opens the bar.

As in VS Code:

- **The bar** takes the editor area's last two rows, three while replacing, and the editor shows fewer rows while it is open: a line saying which match is selected, then `Find`, the query, the toggles `Aa` (match case), `ab` (whole word), and `.*` (regular expression), drawn in reverse video while on, and a close button; then `Replace`, the replacement, and the buttons Replace and All. Below 40 columns the labels are left out. One bar serves the editor area: it finds in the editor on top, and keeps its query, replacement, and toggles from tab to tab and after it closes. A text view on top, such as the key bindings, hides it, and closing the last editor closes it.
- **What to find:** Find and Ctrl+H take the selected text when it is within a line, or else the word at or right before the cursor, escaped when regular expressions are on; otherwise the last query stays. The query is selected, so typing replaces it. With the keyboard already in the bar, Find selects the query again and leaves the editor's selection alone.
- **Finding as you type:** each change to the query or a toggle selects the first match at or after the start of the selection, so the match grows with the query, and scrolls a match out of view to the middle of the editor. Every match is marked (`editor.find-match`), the selected one in the selection's colors. With the keyboard in the bar, Enter and F3 go to the next match; Shift+F3 to the one before.
- **The status:** `3 of 12`; `? of 12` when the selection is not a match, as after an edit; `No results`, in the warning color; or what is wrong with a regular expression, in the error color.
- **The keyboard** goes to the bar with Find and Ctrl+H, or a click on a field, and back to the editor with Escape, which closes the bar, or a click in the text, which leaves it open. While the bar is open, F3 and Shift+F3 work from the editor too; with it closed, they open it without taking the keyboard, finding the word at the cursor when there is nothing to find yet. Tab and Shift+Tab go through the query, the three toggles, and, while replacing, the replacement, Replace, and All; Enter or Space presses a toggle or button. In a field: typing, Left, Right, Home, End, Backspace, Delete, and Ctrl+V. Alt+C, Alt+W, and Alt+R flip the toggles while the keyboard is in the bar; there, Alt+W and Alt+R do not open the Workspace and Run menus.
- **Whole words:** each end of a match must be the text's edge, a character that is not a word character, or next to one, so `ab` with whole words finds `ab` in `x ab.c`, and not in `abc`.
- **Regular expressions** are .NET's (`System.Text.RegularExpressions`): case is ignored unless `Aa` is on, `^` and `$` match at each line's start and end, and `\n` matches a line break, so a match can cover lines. In the replacement, `$1` and `${name}` put in a group, `$&` or `$0` the whole match, and `$$` a dollar sign, and `\n`, `\t`, and `\\` a line break, a tab, and a backslash. Without regular expressions, the replacement goes in as typed. A regular expression that takes more than a second to try one match, as `(a+)+$` can, stops and says so; Replace All then replaces nothing.
- **Replacing:** Enter in the replacement field, or Replace, replaces the selected match when the selection is one, and selects the next match after it; when the selection is not a match, it selects the next one first, so what will be replaced is always shown. Each replacement is its own undo step. All replaces every match as one undo step.
- **Large files:** while the bar is open, the editor copies its text into one string to search, and finds again in all of it after each change, so typing in a file of many megabytes slows; the copy and the matches are let go when the bar closes. Up to 20,000 matches are counted and marked (`20000+`, and `? of` for a match past them); Find Next and Find Previous, and Replace All, reach every match.

## Scrolling
- **Scroll-off:** when the keyboard moves the cursor, the editor scrolls so `editor.scroll-off` rows (5 by default; Vim's `scrolloff`) stay above and below it, at most half the editor's height. Near the end of the text the view stops with the last line at the bottom, as in Vim and VS Code.
- **Sideways:** without soft wrap, the view scrolls sideways just far enough to show the cursor's cell, and every row scrolls with it.
- **Soft wrap:** with `editor.soft-wrap`, a line too long for the editor takes more rows, breaking before the first character that would not fit, and the view never scrolls sideways. Only a line's first row has a number. Up and Down still move by lines, not rows. Lines break at characters, not between words.
- **The wheel** scrolls the editor under the pointer by three rows without moving the cursor, as far as the last line at the top.

## The mouse
A click in the text places a single cursor before the character clicked (on a tab or a wide character, before it); right of a line's end, at the end; in the gutter, at the start of the row; below the last line, at the end of the text. The click also gives the editor area the focus. A middle click pastes the primary selection there ([The clipboard](#the-clipboard)). A second click on the same cell within half a second (`Workbench.DoubleClickTime`) selects the word there: the run of word characters, symbols, or spaces it is in, within the line, or the run before it at a line's end; a third click places the cursor again. Terminals report presses, not double clicks, so the workbench times them. Dragging extends the selection from where the button went down; dragging above or below the editor scrolls it a row for each move the terminal reports. The wheel scrolls ([Scrolling](#scrolling)). While mouse reports are on, most terminals select their own text with Shift held ([workbench.md](workbench.md#the-mouse)).

## Settings
| Setting | Type | Default | Meaning |
|---|---|---|---|
| `editor.line-numbers` | text: `absolute`, `relative`, or `off` | `"absolute"` | How the gutter numbers lines |
| `editor.soft-wrap` | `true` or `false` | `false` | Whether long lines wrap onto more rows instead of the editor scrolling sideways |
| `editor.scroll-off` | whole number, 0 to 100 | `5` | The rows kept above and below the cursor when the keyboard moves it; at most half the editor's height counts |
| `editor.semantic-colors` | `true` or `false` | `true` | Whether names are colored as what a language server says they are, over the grammar's colors ([language-servers.md](language-servers.md#the-colors-of-names)) |
| `editor.tab-size` | whole number, 1 to 32 | `4` | How many cells apart tab stops are, and how many spaces a level of indentation is; a file's `.editorconfig` `tab_width`, or `indent_size`, wins, and for the level, the file's own indentation |
| `editor.insert-spaces` | `true` or `false` | `true` | Whether Tab and Enter indent with spaces rather than tab characters; a file's `.editorconfig` `indent_style`, or its own indentation, wins |
| `editor.detect-indentation` | `true` or `false` | `true` | Whether a file's own indentation wins over the two settings above ([Typing help](#typing-help)) |
| `editor.auto-indent` | text: `none`, `keep`, `brackets`, or `full` | `"full"` | How Enter indents the new line, and whether a closing bracket, or with `full` a line the language says, goes back a level |
| `editor.auto-close-brackets` | `true` or `false` | `true` | Whether an opening bracket adds its closing one, and goes around selected text |
| `editor.auto-close-quotes` | `true` or `false` | `true` | Whether a quote adds the one that ends it, and goes around selected text |
| `editor.match-brackets` | `true` or `false` | `true` | Whether the bracket next to the cursor and its match are marked |
| `editor.auto-complete` | `true` or `false` | `true` | Whether completions show while you type, where a language server has some; Ctrl+Space shows them at any time ([language-servers.md](language-servers.md#completing-what-you-type)) |
| `editor.tab-completes` | `true` or `false` | `true` | Whether Tab right after a word, or a `.` before a member's name, shows completions where a language server has some; elsewhere it indents |
| `editor.enter-completes` | `true` or `false` | `true` | Whether Enter puts the selected completion in the text while they show, as Tab does |
| `editor.auto-parameters` | `true` or `false` | `true` | Whether the parameters of a call show while you type it, where a language server knows them; Ctrl+K S shows them at any time ([language-servers.md](language-servers.md#finding-your-way-and-changing-code)) |
| `editor.change-marks` | `true` or `false` | `true` | Whether the lines that differ from git's are marked beside the text ([version-control.md](version-control.md)) |
| `editor.format-on-save` | `true` or `false` | `false` | Whether a language server that can lays the file out each time it is saved ([language-servers.md](language-servers.md#finding-your-way-and-changing-code)) |
| `editor.primary-selection` | `true` or `false` | `true` | Whether text selected with the mouse goes to the primary selection, and a middle click pastes it |
| `editor.cursor-style` | text: `bar`, `block`, or `underline` | `"bar"` | The text cursor's shape |
| `editor.cursor-blink` | `true` or `false` | `true` | Whether the text cursor blinks |

A change in the configuration file applies at once to every editor. Every one of these settings but `editor.scroll-off`, `editor.primary-selection`, and the cursor's can also be set for one file type, such as tabs for Makefiles, in a `[file-types.<id>]` table ([file-types.md](file-types.md#settings-for-a-file-type)).

## For features
`Workbench` (in `Termde.Core/Views`) shows buffers: `ShowBuffer` puts a buffer's editor on top, making it the first time, in a new tab, and gives the editor area the focus; `CloseEditor`, `ActiveEditor` (the editor the editor area shows, or null), `Editors`, and the event `ActiveEditorChanged`. `EditorService` (in `Termde.Core/Editors`) opens files in editors and keeps them in step with the buffers: it closes a buffer whose tab is closed (`Workbench.EditorCloseRequested`), and refreshes a buffer's tab when its name, unsaved changes, or file on disk change (`Workbench.RefreshTab`). A modified buffer's tab closes through `FileActions.CloseAsync`, which asks first.

`FileActions` (in `Termde.Core/Editors`) does what the file commands do and asks the user's questions through `IDialogService`: `Open(path)` (a binary file asked about on the loop), `New`, `SaveAsync`, `SaveAsAsync`, `SaveAllAsync`, `CloseAsync`, `ConfirmQuitAsync` (which `ApplicationCommands` awaits before publishing `QuitRequested`) and `ConfirmCloseAllAsync`, its question for another reason (opening another folder), `Revert(buffer, encoding)`, `ReopenWithEncodingAsync`, `SaveWithEncodingAsync`, `ChangeLineEndingAsync`, `ChangeFileTypeAsync`, and `Resolve` and `Display` for paths typed from the workspace folder or `~`. Each reports a file that fails as a notification and returns false, so a command that awaits one never fails because of a file. `FileCommands` contributes the commands, the standard preset's keys, and the File menu's items (groups 10 to 30, before Close Tab's 80 and Quit's 90). `PathCompletion` lists a folder's entries for a pick list whose text is a path (`PickList.ItemsFor`; [workbench.md](workbench.md#dialogs)), or its folders alone, after a `.` item for the folder typed, for Open Folder.

An `Editor` keeps its selections in a `SelectionTracker`, so they follow every edit of its buffer, and its own scroll position: `MoveCursor(move, select)`, `SetSelections`, `Click`, `DragTo`, and `SelectWordAt` (in cells from the editor's top left, gutter included), `ScrollRows`, `ScrollTo(topLine, topRow, leftCell)` (as a session restores it: a wrapped row waits for the editor's width), `SelectAll`, `GoTo(line, cell)`, `IsSelecting` with `ToggleSelecting` and `CancelSelection`, and `Changed`. Its edits (`Type`, `InsertText`, `NewLine`, `DeleteLeft`, `DeleteRight`, `Indent`, `Outdent`, in `Editor.Editing.cs`) make one edit of the buffer for all the cursors (`TextBuffer.Edit`), in an undo transaction with the selections before and after it (merge keys `Editor.TypeMergeKey`, `DeleteLeftMergeKey`, `DeleteRightMergeKey`); `Undo` and `Redo` set the selections the history returns. Typing help is in `Editor.Pairs.cs` (the closing characters it added, kept through every edit of the buffer and forgotten when the cursors move) and `Editor.AutoIndent.cs`; `Options` reads `EditorSettings.Read(settings, fileType, editorConfig, detected)` with the buffer's file type, the file's `.editorconfig`, and `TextFile.Indentation`, and `EditorService` refreshes the editor when its buffer's file type changes. A closing character typed over only moves the cursors, and `UndoHistory.MoveSelectionsAfter` keeps the typing one step. `Editor.Visual.cs` has what Vim mode uses: Visual selections (`SelectVisually`, `IsVisual`, `CoveredSelections`), `Edit` with the selections placed by the caller, `Overtype`, and `Acting` with `Perform`, which report what the user does and do it again. `Copy`, `Cut`, and `Paste` (in `Editor.Clipboard.cs`) make and take the clipboard's text, which `ClipboardCommands` reads and writes through `Clipboards` (`Termde.Core/Platform/Clipboard`: the session's `IClipboard` and its primary selection, chosen by `CommandClipboard.Detect`); `PrimarySelection` follows the workbench's `MouseSelectionEnded` and `EditorMiddleClicked`. Without a tool, `Osc52Clipboard` publishes `TerminalCopyRequested`, which the terminal frontend writes as OSC 52. Every move the user makes calls `UndoHistory.Break`, so a run of typing ends there. `WordMotions` (in `Termde.Core/Text`) finds standard editing's words; `VimWords` finds Vim's. `Editor.Scrolling.cs` scrolls with the cursor as Vim's commands do (`ScrollByRows`, `ScrollByPages`, `ScrollCursorTo`) and says which lines are in view, and `FindBracketMatch` finds the bracket Vim's `%` goes to. `Editor.Indenting.cs` has `ShiftLines`, `ShiftBlock`, and `ReindentLines`, which give the edits that indent lines, and `FindEnclosingBrackets` and `FindNextBracket` find those of Vim's text objects. `Build` makes its snapshot: an `EditorView` (in `Termde.Sdk/Views`, a `ContentView` like `TextView`) with the gutter's width, the cursor's position and cell, and the rows that fit, each an `EditorRow` of the gutter's cells, the text's cells, and the token laid under the row (`Highlight`). The workbench sizes each editor to the editor area and puts the cursor in its snapshot as a `CursorView`. `EditorSession` keeps the editors in a workspace's session: the files in the tabs' order, the order they were last shown in, and each one's selections, as lines and columns, scroll position, and file type when it was chosen.

## What comes later
Vim mode's `/` and `*` search on their own, with Vim's patterns ([vim-mode.md](vim-mode.md#searching)), and mark matches with the find bar's token. Signs in the gutter come in Phases 9 and 10. Each visible line is laid out whole, so a line of megabytes, as in a minified file, is slow to draw.

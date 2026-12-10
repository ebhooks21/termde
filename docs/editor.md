# Editors
An editor shows a buffer ([buffers.md](buffers.md)) in the editor area, in a tab: the text, with a gutter of line numbers at its left, and the file, where the cursor is, and how the file is written in the status bar. The core lays the text out (`Editor` in `Termde.Core/Editors`) and puts only the rows that fit in the workbench's snapshot, so a frontend only draws them ([workbench.md](workbench.md)). Editing the text arrives with Phase 4; this guide covers opening files, what an editor shows, the cursor, moving it, scrolling, the mouse, and the settings.

## Opening files
```
termde [options] [path...]
```

Each file named on the command line opens in an editor, in a tab of its own, in order, so the last one is on screen with the focus. The first path names the workspace, as before: a folder, or the folder a file is in ([configuration.md](configuration.md#the-files)). A file that does not exist yet opens empty, and saving creates it. A path that cannot be opened (a folder after the first path, a binary file, a file that cannot be read) is reported as an error notification, and termde starts anyway.

Opening a file opens its buffer (`BufferManager.Open`) and shows it in its editor (`EditorService.Open`, `Workbench.ShowBuffer`). A buffer has one editor, so opening a file that is already open brings its editor back where it was scrolled to, with its cursor where it was. The buffer the editor area shows becomes the most recently used (`BufferManager.Activate`). Closing an editor's tab closes its buffer, and closing a buffer closes its editor ([workbench.md](workbench.md#tabs)). Ctrl+O and the file tree arrive in Phases 4 and 5.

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
- **The status bar:** the file's path from the workspace folder, marked while it is read-only or has unsaved changes; at the right, the cursor's line out of the lines and how far through them it is, its line and column, and the file's encoding and line ending ([workbench.md](workbench.md#status-bar)). The column counts cells, as VS Code's does: a tab counts to the next tab stop, and a wide character, such as `漢`, two.
- **The gutter:** a sign column two cells wide, empty until diagnostics (Phase 9) and git changes (Phase 10) put icons in it, then the line numbers, right-aligned in at least three digits, then a space. `editor.line-numbers` chooses `absolute` numbers, `relative` ones (each line's distance from the cursor's line, which shows its own number, as Vim's `number` with `relativenumber`), or `off` (the sign column stays).
- **The text:** tabs are spaces to the next tab stop, every `editor.tab-size` cells (a file's `.editorconfig` `tab_width`, or `indent_size`, wins; [files.md](files.md)). Control characters are shown in caret notation (`^A`, `^?`) in the `editor.control-character` token. A wide character cut by the left or right edge is shown as spaces. Combining marks join the character before them.
- **The current line:** the cursor's line is highlighted across the editor in `editor.current-line`, and its number is in `editor.line-number.current`. The default theme leaves the line's background alone, because a terminal's palette has no color that is surely a shade of its background, and shows the current line by its number instead ([themes.md](themes.md)).
- **Selections:** selected text is in `editor.selection` (reverse video in the default theme). A selected line break shows as one selected cell after the line's end. The selection is drawn over the current line, which is drawn over the editor (`ThemeStyle.Over`), so a colorscheme can color each.

## The cursor
The snapshot's `Cursor` says where the text cursor shows, in the window's cells, and its shape: only while the editor area has the focus and the cursor is in view, and never under a notification. `editor.cursor-style` sets its shape (`bar`, the default, `block`, or `underline`) and `editor.cursor-blink` whether it blinks; the terminal frontend sets both with the DECSCUSR sequence, which xterm, WezTerm, kitty, and most terminals since support, and gives the terminal its own shape back when termde exits. Vim mode (Phase 7) sets the shape for each mode.

The frontend moves the cursor before showing it and hides it while it draws a frame, so it never flashes in another cell (`findings/0029`).

## Moving the cursor
| Command | Default keys | Moves |
|---|---|---|
| `editor.cursorLeft`, `editor.cursorRight` | `left`, `right` | One character; a selection collapses to its start or end first |
| `editor.cursorUp`, `editor.cursorDown` | `up`, `down` | One line, toward the cell the cursor aims for, which it keeps through shorter lines |
| `editor.cursorHome` | `home` | To the line's first character that is not blank, or to its start when already there |
| `editor.cursorEnd` | `end` | To the line's end; Up and Down then keep to each line's end, as in Vim and VS Code |
| `editor.cursorPageUp`, `editor.cursorPageDown` | `pageup`, `pagedown` | A page of lines (the editor's rows less one), the view moving with it |
| `editor.cursorTop`, `editor.cursorBottom` | `ctrl+home`, `ctrl+end` | To the start or the end of the text |

They apply while the editor area has the focus and shows an editor (the condition `editorTextFocus`); a text view opened over an editor, such as the key bindings view, takes the same keys until it is closed. Each takes the argument `select`, which extends the selections instead of moving the cursors alone. Phase 4's standard keymap binds Shift with the same keys to it (`standard-keymap`); until then a binding can do it:

```toml
[[keys.bindings]]
keys = "ctrl+l"
command = "editor.cursorRight"
when = "editorTextFocus"
args = { select = true }
```

## Scrolling
- **Scroll-off:** when the keyboard moves the cursor, the editor scrolls so `editor.scroll-off` rows (5 by default; Vim's `scrolloff`) stay above and below it, at most half the editor's height. Near the end of the text the view stops with the last line at the bottom, as in Vim and VS Code.
- **Sideways:** without soft wrap, the view scrolls sideways just far enough to show the cursor's cell, and every row scrolls with it.
- **Soft wrap:** with `editor.soft-wrap`, a line too long for the editor takes more rows, breaking before the first character that would not fit, and the view never scrolls sideways. Only a line's first row has a number. Up and Down still move by lines, not rows. Lines break at characters, not between words.
- **The wheel** scrolls the editor under the pointer by three rows without moving the cursor, as far as the last line at the top.

## The mouse
A click in the text places a single cursor before the character clicked (on a tab or a wide character, before it); right of a line's end, at the end; in the gutter, at the start of the row; below the last line, at the end of the text. The click also gives the editor area the focus. Dragging extends the selection from where the button went down; dragging above or below the editor scrolls it a row for each move the terminal reports. The wheel scrolls ([Scrolling](#scrolling)). While mouse reports are on, most terminals select their own text with Shift held ([workbench.md](workbench.md#the-mouse)).

## Settings
| Setting | Type | Default | Meaning |
|---|---|---|---|
| `editor.line-numbers` | text: `absolute`, `relative`, or `off` | `"absolute"` | How the gutter numbers lines |
| `editor.soft-wrap` | `true` or `false` | `false` | Whether long lines wrap onto more rows instead of the editor scrolling sideways |
| `editor.scroll-off` | whole number, 0 to 100 | `5` | The rows kept above and below the cursor when the keyboard moves it; at most half the editor's height counts |
| `editor.tab-size` | whole number, 1 to 32 | `4` | How many cells apart tab stops are; a file's `.editorconfig` `tab_width`, or `indent_size`, wins |
| `editor.cursor-style` | text: `bar`, `block`, or `underline` | `"bar"` | The text cursor's shape |
| `editor.cursor-blink` | `true` or `false` | `true` | Whether the text cursor blinks |

A change in the configuration file applies at once to every editor.

## For features
`Workbench` (in `Termde.Core/Views`) shows buffers: `ShowBuffer` puts a buffer's editor on top, making it the first time, in a new tab, and gives the editor area the focus; `CloseEditor`, `ActiveEditor` (the editor the editor area shows, or null), `Editors`, and the event `ActiveEditorChanged`. `EditorService` (in `Termde.Core/Editors`) opens files in editors and keeps them in step with the buffers: it closes a buffer whose tab is closed (`Workbench.EditorCloseRequested`), and refreshes a buffer's tab when its name, unsaved changes, or file on disk change (`Workbench.RefreshTab`).

An `Editor` keeps its selections in a `SelectionTracker`, so they follow every edit of its buffer, and its own scroll position: `MoveCursor(move, select)`, `SetSelections`, `Click` and `DragTo` (in cells from the editor's top left, gutter included), `ScrollRows`, and `Changed`. `Build` makes its snapshot: an `EditorView` (in `Termde.Sdk/Views`, a `ContentView` like `TextView`) with the gutter's width, the cursor's position and cell, and the rows that fit, each an `EditorRow` of the gutter's cells, the text's cells, and the token laid under the row (`Highlight`). The workbench sizes each editor to the editor area and puts the cursor in its snapshot as a `CursorView`.

## What comes later
Typing, editing, the clipboard, undo keys, and Shift selection arrive with Phase 4, and the file type in the status bar with Phase 6 (`filetype-detection`). Syntax colors arrive in Phase 6, signs in the gutter in Phases 9 and 10, and Vim's cursor shapes in Phase 7. Each visible line is laid out whole, so a line of megabytes, as in a minified file, is slow to draw.

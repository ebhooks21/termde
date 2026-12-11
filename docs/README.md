# Documentation
User and developer documentation for termde. Each guide is written in the phase that builds its feature (see [plan.md](../plan.md)):

| Guide | Added in |
|---|---|
| [commands.md](commands.md): defining and running commands, the condition language, events, and threads | Phase 1 |
| [keymaps.md](keymaps.md): writing keys, binding layers and removals, the presets and the standard preset's keys, key sequences, checking bindings with `--list-keys`, and what the terminal sends (escape timeout, kitty keyboard protocol) | Phase 1; presets in Phase 4 |
| [configuration.md](configuration.md): the configuration files and their layers, settings, key bindings in TOML, problems and `--check-config`, live reload, and defining settings | Phase 1 |
| [workbench.md](workbench.md): what termde shows: snapshots, styled text, the layout and its regions, focus, panels and their keys, the icon bar and icon styles, the menu bar (its menus and keys, items and their groups, and adding items), dialogs (confirmations, prompts, and pick lists, their keys, the filter, lists that follow their text and complete paths, and asking from code), the mouse, drawing, text views and their keys, the editor area's tabs (cycling, closing, scrolling the strip), the find bar's place, drawing, and context keys, the status bar (its fields, segments' order and priority, and how a narrow bar gives way), and notifications | Phase 1; the layout, the icon bar, the tabs, the status bar, the menu bar, and dialogs in Phase 3 |
| [text.md](text.md): text buffers: offsets, lines, and columns, line endings, snapshots, edits and the changes they report, how text is stored, screen cells, cursors and selections (moves, following edits, and the text they cover), undo and redo, and performance | Phase 2 |
| [files.md](files.md): opening and saving files: encodings and their detection, binary and large files, safe saves, changes on disk and reloading, `.editorconfig`, the indentation found on reading, and the file settings (trimming whitespace on save too) | Phase 2; save settings and indentation in Phase 4 |
| [buffers.md](buffers.md): the open buffers: numbers, names, and order of use, opening and closing, unsaved changes, files changed or deleted on disk (and the question about a file changed under unsaved changes), and changes to a file's properties | Phase 2 |
| [themes.md](themes.md): theme tokens and how they inherit (and what that means for tokens drawn over others), styles and colors, the default theme, and defining tokens | Phase 3 |
| [editor.md](editor.md): editors: opening files from the command line, the file commands (new, open with path completion, save, Save As, Save All, revert, encodings, line endings, and the questions when a save cannot be done as asked, on close, and on quit), the gutter and line numbers, the current line and selections, the cursor and its shape, moving it (by word too), selecting (with Shift, in selection mode, by double click), typing and editing (indent, undo, Go to Line), typing help (auto-indent, bracket and quote pairs, indentation from `.editorconfig` or the file), the clipboard (copy, cut, paste, OSC 52, the primary selection and middle click), find and replace (the find bar, its toggles and keys, regular expressions and replacement syntax), scrolling, soft wrap, the mouse, and the editor settings | Phase 3; editing and the file commands in Phase 4 |
| `colorschemes.md`: writing colorschemes | Phase 6 |
| `platform-checklist.md`: manual checks on each platform | Phase 15 |
| `plugins.md`: writing plugins | Phase 17 |
| `protocol.md`: the client/server protocol | Phase 18 |
| User guide, configuration reference, and key binding reference | Phase 19 |

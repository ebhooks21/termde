# termde
Terminal Based Generic IDE

termde is a keyboard-first IDE that runs in the terminal, with mouse support. It is planned to have a file and project tree, tabbed editing with syntax highlighting, an optional Vim mode with EX commands, language server support, git integration, build systems and run configurations, NuGet and NPM package managers, and an integrated terminal. Linux comes first, then Windows and macOS.

**Status:** early development, Phase 5 of the [plan](plan.md): the file tree, workspaces, and session state. The Explorer in the side panel shows the folder opened as a tree, read folder by folder as it is expanded, worked with the arrows, Enter, and Space (F6 moves the focus there) or the mouse; it follows files created, renamed, and deleted on disk, selects the active editor's file, dims what git ignores or leaves it out (`explorer.hide-git-ignored`), and shows icons by file type in the Nerd Font style. Files and folders are created (Insert), renamed (F2), moved, duplicated, and deleted (Delete, to the desktop's trash) there, from the keys, the command palette, or a context menu (a right click, or Shift+F10); open tabs follow what is renamed or moved, nothing is ever replaced, and Ctrl+K P copies a path ([docs/explorer.md](docs/explorer.md)). A folder with a `.termde/workspace.toml` is a workspace: it names the project and lists the folders the Explorer shows. Its `.termde/settings.toml` applies only once you trust it: termde asks the first time it opens, shows `Restricted` until you do, and remembers the answer. Workspace > Initialize Workspace makes the folder open a workspace. File > Open Folder and Workspace > Open Recent Workspace switch to another one in the same terminal, asking about unsaved changes first ([docs/workspaces.md](docs/workspaces.md)). The file finder and the settings editor come next. Phase 4, standard editing, is complete: text is typed and pasted at the cursor, Enter, Backspace, and Delete edit it, Tab and Shift+Tab indent and outdent, Ctrl+Z and Ctrl+Y undo and redo (a word of typing at a time), Shift with the arrows, Home, End, and Page Up and Down selects, Ctrl+Up and Ctrl+Down move by word, Ctrl+6 starts selection mode (every move then selects, as nano's mark does, for terminals that keep Ctrl+Shift for themselves), Ctrl+A selects all, a double click selects a word, Ctrl+G goes to a line, and Ctrl+W closes a tab. Ctrl+C, Ctrl+X, and Ctrl+V copy, cut, and paste with the desktop's clipboard, or over SSH with the terminal's (OSC 52), a whole line when nothing is selected; text selected with the mouse goes to the primary selection, which a middle click pastes. Enter keeps the line's indentation (a level more after an opening bracket), brackets and quotes close themselves, and each file keeps to its `.editorconfig`'s indentation, or to the tabs or spaces it already uses. Ctrl+F opens a find bar at the foot of the editor area that finds as you type and marks every match, with toggles for case, whole words, and regular expressions; F3 and Shift+F3 go to the next and previous match, and Ctrl+H replaces one match at a time or all of them in one undo step. Ctrl+S saves, Ctrl+N opens a new file, and Ctrl+O opens a file from a list of the folder typed, which Tab completes like a shell; the File menu adds Save As, Save All, Revert File, Reopen and Save with Encoding, and Change Line Ending. A save that cannot be done as asked asks instead (overwrite or reload a file changed on disk, save in UTF-8 text its encoding cannot hold, save a read-only file elsewhere), and closing a tab or quitting with unsaved changes asks whether to save them. These keys are the `standard` preset (the setting `keys.preset`), under the user's own. Ctrl+P opens the command palette, which finds any command that applies by name, fzf style, shows the keys that run it, asks for the arguments it needs, and lists the commands run from it first; it is also View > Command Palette. Phase 3, the application shell, is complete: every color comes from named theme tokens, with a default theme in the terminal's own colors, and the window has the IDE's layout: a menu bar, an icon bar, a side panel (Ctrl+B), the editor area, a bottom panel (Ctrl+J), and the status bar. F6 moves the focus between them, and the panels resize with Ctrl+K and an arrow or by dragging their borders with the mouse. The icon bar switches the side panel between Explorer and Source Control, whose view says when git arrives; icons are plain Unicode, or Nerd Font glyphs or ASCII with the setting `workbench.icon-style`. Files named on the command line open in editors, each in a tab (Ctrl+Left and Ctrl+Right cycle them, a click shows or closes one, and the strip scrolls when they do not fit), with line numbers (absolute or relative), the current line, a cursor in the shape set (bar, block, or underline), scroll-off, and optional soft wrap; the arrows, Home, End, Page Up and Down, and Ctrl+Home and Ctrl+End move the cursor, a click places it, a drag selects, and the wheel scrolls. The status bar shows the file from the workspace folder (marked when it is read-only or has unsaved changes), the cursor's line out of the lines, its line and column, and the encoding and line ending, and gives way in a narrow window by shortening the path and then leaving fields out. The menu bar has File, Edit, View, Workspace, Build, Run, VCS, Tools, and Help: F10 or a click opens a menu (Alt with its underlined letter too, where the window manager leaves Alt free), the arrows move through the menus and their items, and every item is a command, shown with its keys and disabled where it does not apply. Dialogs ask questions in the middle of the window, holding everything else back until they are answered: confirmations with buttons, text prompts, and pick lists filtered as you type, fzf style; the first asks what to do when a file changes on disk while it has unsaved changes, reload it or keep your changes. Phase 2, the text model, is complete: the text buffer, the cursor and selection model, undo, opening and saving files (encodings, safe saves, `.editorconfig`), and the open buffers (watched for changes on disk). Phase 1, the core architecture, is complete: termde takes over the terminal and shows an empty workbench with a status bar and notifications; Ctrl+Q quits, Ctrl+K Ctrl+S shows the key bindings, and keys (including arrows, function keys, Alt chords, and with the kitty keyboard protocol every Ctrl+Shift chord) can be bound to commands in the configuration file, which applies changes while termde runs.

## Requirements
- [.NET 10 SDK](https://dotnet.microsoft.com/download) (version 10.0.100 or later)
- Linux for now: Windows support is planned for Phase 15 and macOS for Phase 16. The build and the unit tests already run on Windows.
- `setsid` (util-linux, installed on every common distribution): termde starts external programs through it so they cannot draw on its screen.
- Optional: `git`, for the Explorer to dim what it ignores. `wl-clipboard` (Wayland), or `xclip` or `xsel` (X11), for the system clipboard and the primary selection; without one, Copy and Cut go to the terminal's clipboard with OSC 52 (inside tmux, with `set-clipboard on`), and Ctrl+V pastes what termde copied, while the terminal's own paste brings text from other programs. `gio` (GLib) or `trash-put` (trash-cli), to move files on other disks to the trash.

## Build, test, and run
```sh
dotnet build                                        # build everything (warnings fail the build)
dotnet test                                         # run all tests
dotnet run --project src/Termde.App                 # start termde
dotnet run --project src/Termde.App -- --help       # show the command-line options
python3 tests/pty/terminal_lifecycle_check.py src/Termde.App/bin/Debug/net10.0/termde   # check the terminal lifecycle (Linux)
```

## Running termde
```
termde [options] [path...]
```

| Option | Effect |
|---|---|
| `path` | Files to open in editors, or a folder to open (default: the current folder). The first path names the folder termde opens: a folder, or for a file the current folder when the file is in it, else the file's folder. A folder with a `.termde/workspace.toml` opens as a workspace ([docs/workspaces.md](docs/workspaces.md)). |
| `--config <file>` | Use `<file>` instead of the user configuration file (`~/.config/termde/config.toml`). The file must exist. |
| `--log-level <level>` | Least severe messages to log: `trace`, `debug`, `information` (default), `warning`, `error`, `critical`, or `none` (no log file) |
| `--list-keys` | Print the key bindings in effect and any problems with them, then exit (exit code 1 if a binding has an error) |
| `--check-config` | Check the configuration files, print their problems, then exit (exit code 1 if a file has an error) |
| `--version` | Print the version and exit |
| `-h`, `--help` | Print the options and exit |

**Configuration:** settings and key bindings are read from `$XDG_CONFIG_HOME/termde/config.toml` (by default `~/.config/termde/config.toml`) and then from `.termde/settings.toml` in the folder opened, whose values win. Both are TOML, both are optional, and both are watched: a saved change applies at once, and a mistake is reported with its line and never stops termde ([docs/configuration.md](docs/configuration.md)). For example, to bind Ctrl+T to quit and shorten the key sequence timeout:

```toml
[keys]
sequence-timeout = 500

[[keys.bindings]]
keys = "ctrl+t"
command = "app.quit"
```

termde must run in a terminal (except with `--list-keys` and `--check-config`). It always gives the terminal back (raw mode off, alternate screen left, cursor shown): on Ctrl+Q, after an error, and on SIGTERM, SIGHUP, SIGINT, or SIGQUIT. Suspending and resuming the process (SIGSTOP and SIGCONT) keeps the screen and raw mode.

**Logs:** one file per run in `$XDG_STATE_HOME/termde/logs/` (by default `~/.local/state/termde/logs/`), named after the start time and process id; the 20 most recent are kept. Nothing is logged to the terminal. The log records which clipboard termde uses and, at `debug`, every external program it runs.

**Desktop integration:** the clipboard and the primary selection are the desktop's (through `wl-copy`/`wl-paste` under Wayland, `xclip` or `xsel` under X11, or the terminal's clipboard through OSC 52 without them) and deleted files go to the desktop trash (`$XDG_DATA_HOME/Trash`, by default `~/.local/share/Trash`), where the file manager can restore them. Files on a temporary file system such as `/tmp` cannot be trashed ([findings/0017](findings/0017-no-trash-on-tmpfs.md)), so the Explorer offers to delete them permanently.

**Exit codes:** `0` normal exit, `1` error (including the terminal closing), `2` invalid command line, `128 + n` after signal `n` (`143` for SIGTERM, `129` for SIGHUP).

## Repository layout
| Path | Contents |
|---|---|
| `src/Termde.App` | The `termde` executable: command line, .NET Generic Host, signal handling, and log files |
| `src/Termde.Core` | Headless editor engine; never references a user interface library. `Commands/` (registry, dispatcher, built-in commands), `Conditions/` (the condition language), `Context/`, `Events/`, and `Notifications/` implement the command system, `Keymaps/` the key bindings, `Configuration/` the settings and configuration files, `Threading/` the editor loop, `Views/` the workbench, the model of what termde shows, and its layout, `Themes/` the theme in use, and `Text/` the text buffer (a piece table with snapshots), the mapping of text to screen cells, cursor moves, the selections that follow edits, and undo; `Files/` opening and saving files: encodings, safe saves, changes on disk, and `.editorconfig`, and creating, moving, copying, and deleting them; `Buffers/` the open buffers; `Editors/` the editors that show them, their settings, and opening files in them; `Explorer/` the file tree and its file commands; `Platform/` holds the operating system services: directories, executable lookup and process launching (`Processes/`), clipboard, and trash |
| `src/Termde.Sdk` | Public contracts for plugins and frontends: commands, context keys, events, notifications, keys, key bindings, input events (keys and the mouse), settings, the editor loop, the workbench and its snapshots, editors' included (`Views/`), theme tokens, styles, and colors (`Themes/`), and text snapshots, positions, edits, changes, and selections (`Text/`) so far |
| `src/Termde.Tui` | Terminal frontend: the terminal device and session (raw mode, input, signals) in `Terminal/`, the input parser (keys, paste, mouse, focus, the kitty keyboard protocol) in `Input/`, the event loop, and drawing the workbench's regions, editors, and the text cursor with Spectre.Tui in `Rendering/`, in the theme's styles (see [docs/workbench.md](docs/workbench.md) and [docs/themes.md](docs/themes.md)) |
| `tests/Termde.App.Tests` | Unit tests for the executable: command line, host, lifetime, logging |
| `tests/Termde.Core.Tests` | Unit tests for the core, including the platform services against real programs (`Platform/`) |
| `tests/Termde.Tui.Tests` | Unit tests for the terminal frontend, through a fake terminal device |
| `tests/Termde.Architecture.Tests` | Dependency rules between the assemblies, and checks that the source names colors only in the theme |
| `tests/pty` | Checks that run the real `termde` in a pseudo-terminal (Linux) |
| `benchmarks/Termde.Benchmarks` | Performance benchmarks (BenchmarkDotNet), such as edits in a 100 MB text and reading and saving it; run with `dotnet run -c Release --project benchmarks/Termde.Benchmarks -- --filter '*'` |
| `spikes/` | Throwaway prototypes that answer design questions; not part of the solution ([spikes/README.md](spikes/README.md)) |
| `docs/` | User and developer guides, added as features are built; [docs/commands.md](docs/commands.md) explains commands, conditions, and events, [docs/keymaps.md](docs/keymaps.md) key bindings, [docs/configuration.md](docs/configuration.md) the configuration files, [docs/workbench.md](docs/workbench.md) what termde shows and its layout, [docs/themes.md](docs/themes.md) theme tokens and the default theme, [docs/text.md](docs/text.md) text buffers, cursors, selections, and undo, [docs/files.md](docs/files.md) opening and saving files, [docs/buffers.md](docs/buffers.md) the open buffers, [docs/editor.md](docs/editor.md) editors, and [docs/explorer.md](docs/explorer.md) the file tree |
| `findings/` | Errors and issues found during development, and how they were resolved |
| `plan.md` | Design, rules, development phases, and decisions |

## Conventions
- **Code style:** `.editorconfig` and `Directory.Build.props` enforce the style during the build, where every warning is an error. Every public type and member must have a documentation comment.
- **Comments:** every file starts with the header block described in the Rules section of [plan.md](plan.md), and multi-line comments use `/** */`.
- **Packages:** versions are set only in `Directory.Packages.props`.
- **Tests:** xUnit v3 on Microsoft.Testing.Platform (selected in `global.json`).
- **Workflow:** one branch per feature, named with hyphens. CI builds and tests on Linux and Windows for every pull request, and runs the pseudo-terminal check on Linux.

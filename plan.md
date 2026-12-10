# Project Description
- Build a terminal based multi-purpose generic IDE that can handle multiple different types of projects.

# Tech Stack
- Dotnet 10
- Spectre.TUI for rendering
- Vim style modes and EX commands, which can be enabled or disabled
- Multiple colorschemes, with an extendable system that allows users to build their own colorschemes in an easily human editable configuration format
- Extensibility with potential user created plugins/extensions
- Potential server/client based architecture, allowing for custom frontends to be designed by users and hooked into the application.

# Project Design
- Application should be present in the standard IDE format: 
    - File/Project/Layout tree on the left-hand side
    - Buffer/editor pane on the right hand side
    - Tabs across the top of the Buffer/editor pane
    - Allows for multiple files to be opened at once
        - Buffers/editor panes should be cyclable by using CTRL-Left/Right, mouse, or custom keybind
        - Buffers/editor panes should have syntax highlighting for the type of file opened, which should be intelligently detected
    - Workspaces similar to Visual Studio Code workspaces
    - Support for standard project files for different project types: such as .sln/.slnx for C# projects
    - Should be able to use standard LSP services, provided they are installed on the system, to provide linting and tab completion for various file types to users
    - Should have a command section on the bottom, where EX commands can be entered by the user. This command section should be hidden if Vim mode is disabled.
    - Should have a status bar above the command section, which would be at the bottom if Vim mode is disabled, with the following:
        - Shows the current mode(if Vim mode is enabled)
        - Shows the current branch if a VCS is used
        - Shows the file name and path, which can be left truncated if it is longer than the available area
        - Shows the current line, the total number of lines, the current percentage that the cursor is at
        - Shows the file type
        - Shows the file encoding
        - Shows the current line and current position in that line
- The application should save the current state when closed, which is restored when the editor is reopened in that workspace root directory(this should only work if a workspace is setup)
- In Vim mode, :q, :qa, :wq, :wqa, :q!, :qa!, :wqa! should close the editor if only one buffer is open. Otherwise, only the ones with an 'a' in the command should close the application. Others should only close the current buffer.
- Should have an in built terminal modal that can be opened with a keybind
- Should allow for configurations to be setup, such as the properties file for Visual Studio Code or runners for Intellij applications, which allow the user to configure running the project
- Should have a view for VCS
    - Should allow the user to enter in a commit message title
    - Should allow the user to enter in a commit message
    - Should allow the user to make a commit
    - Should allow the user to see a tree of previous commits on the current branch
    - Should allow the user to create a new branch
    - Should allow the user to create a new branch based off another branch
    - Should allow the user to look at the details for a given commit
- The application should have an icon bar on the far left, before the File/Project/Layout tree, that has the icon buttons for:
    - The File/Project/Layout tree
    - The VCS View
    - A project layout view, if a project file has been loaded(example: .sln) that gives information about the project
    - For Dotnet projects, there should be a Nuget icon button that loads a Nuget manager view(this should be hidden for non-Dotnet projects)
        - Should allow searching, installing, updating, and removing of Nuget packages
    - For NodeJS projects, there should be a NPM icon button that loads a NPM manager view(this should be hidden for non-NodeJS projects).
        - Should allow searching, installing, updating, and removing of NPM packages
- The application should support build systems such as:
    - Make
    - Cmake
    - Ninja
    - Dotnet
    - Gradle
- In Vim mode, standard vim functions should work using vim commands
- In non-Vim mode, users should be able to save/copy/paste/etc using keybinds. Standard keybinds should be used: CTRL-S, CTRL-C, CTRL-V, etc.
- The application should have the standard application menu across the top of the application: File, Edit, Project/Workspace, etc.
- The application should focus on keyboard usage, but should allow mouse usage as well

# Rules
- All code should be written in a human maintainable and understandable way, with easy to understand and read code
- All code should be written in a professional and business class design
- All code should be commented and documented
    - Each change/addition should have easily readable and understandable comments telling what the section/function/method/class does
    - All files should start with a similar comment block:
        /**
        * {FILENAME}
        * Author: Eric Hooks, {YEAR}
        * Purpose: {PURPOSE OF THE FILE/CLASS/CODE.
        */
    - Single line comments should use a single line comment: //
    - Multi-line comments should be block comments, with the starting of the block and ending of the block on their own lines:
        /**
        * {COMMENT}
        */
- The Readme file should be updated and kept current during the design
- The plan should be updated as the project grows/changes
- Any errors/issues found during development should be added to individual findings markdown files and kept in a findings folder in this project, so that it can be referenced by the agent as needed.
- Each feature should have its own branch in git
- A git commit message should be created after each feature/addition is made
    - The messaged should have a title that describes the feature being added
    - The message should have a line for each individual file added/changed, with a description of the change
    - Each semi-large change should have a commit in git
    - The agent should pause once each feature is done, so that the developer can review and push the commits that have been made
    - The developer will push the commits, create a PR, merge into the main branch, and then the agent will continue once told and create a new branch for the next feature
    - The branch name should follow a hyphen style naming convention, with a hyphen between each word

# Development Phases
The phases below build the application from an empty solution up to the full design described above. Each phase is split into features, and **each feature is developed on its own branch** (the suggested branch name is in backticks). Phases 9 to 14 depend only on Phases 0 to 8, so they can be reordered if priorities change. Phases 0 to 14 target Linux; Windows (Phase 15) and macOS (Phase 16) support follow, ahead of plugins and client/server, which the Tech Stack lists as potential features.

## Phase Overview
| Phase | Focus | Milestone |
|---|---|---|
| 0 | Foundation and technical spikes | |
| 1 | Core architecture | |
| 2 | Text buffers and file I/O | |
| 3 | Application shell and layout | |
| 4 | Standard (non-Vim) editing | |
| 5 | File tree, workspaces, and session state | M1: usable everyday editor |
| 6 | File types, syntax highlighting, and colorschemes | |
| 7 | Vim mode: modes, motions, and operators | |
| 8 | Vim EX command line | M2: Vim-ready editor |
| 9 | Language Server Protocol (LSP) | |
| 10 | Version control (git) | |
| 11 | Project systems and project layout view | |
| 12 | Build systems, tasks, and run configurations | |
| 13 | Package managers: NuGet and NPM | |
| 14 | Integrated terminal | M3: full IDE on Linux |
| 15 | Windows support | |
| 16 | macOS support | M4: Linux, Windows, and macOS |
| 17 | Plugin and extension system | |
| 18 | Client/server architecture | M5: extensible platform |
| 19 | Polish, performance, documentation, and release | 1.0 |

## Progress
- **Current:** Phase 3. `menu-bar` is in review; `dialog-framework` is next.
- **Merged features:** `project-scaffolding` and `spectre-tui-spike` (Phase 0, complete); `application-host`, `platform-services`, `command-system`, `keymap-system`, `configuration-system`, `input-pipeline`, and `frontend-boundary` (Phase 1, complete); `text-buffer`, `cursor-selection-model`, `undo-redo`, `file-io-encoding`, and `buffer-manager` (Phase 2, complete); `theme-tokens`, `application-layout`, `icon-bar`, `editor-view`, `buffer-tabs`, and `status-bar` (Phase 3).

## Guiding Architecture
- **Headless core, thin frontends**: `Termde.Core` holds all editor state and logic (buffers, editing, modes, commands, workspace) and never references Spectre.Tui. The TUI renders view models and forwards input. This makes the future client/server architecture a transport change instead of a rewrite.
- **Everything is a command**: key bindings, EX commands, menu items, mouse actions, and plugins all invoke named commands from one registry (for example `file.save`, `buffer.next`, `vcs.commit`).
- **Built-in features use the extension points**: VCS, project systems, build systems, package managers, language servers, and colorschemes are providers written against the same `Termde.Sdk` contracts that plugins will use. Language support goes furthest: termde has a generic language server client, and each language is a built-in extension, enabled by default, that the user can turn off or replace (Phase 9, see Decisions).
- **Volatile dependencies stay behind project-owned interfaces**: Spectre.Tui (pre-1.0), the highlighting engine, the LSP transport, and git.
- **The terminal owns stdout**: nothing writes to the console except the renderer; logging goes to files.
- **External tools run through one process service** (git, dotnet, npm, make, cmake, ninja, gradle, language servers) with streaming output, cancellation, and timeouts.
- **Cross-platform by design**: Linux first, Windows second, macOS third. Everything OS-specific (directories, terminal modes, clipboard, trash, process launching, pseudo-terminals) sits behind platform service interfaces, so Windows and macOS support adds implementations instead of changing features. Paths in this plan are written in their Linux form.

## Per-Feature Workflow
Every feature follows the Rules section:
1. Create the feature branch from an up-to-date `main`.
2. Implement it with the required file header blocks and comments, and add or update tests.
3. `dotnet build` (warnings as errors) and `dotnet test` pass.
4. Update the README for user-visible changes, this plan if scope changed, and `findings/` for any errors or issues encountered.
5. Commit with a descriptive title and one line per added or changed file.
6. Pause so the developer can review, push, open the PR, and merge; start the next feature only when told.

## Phase 0: Foundation and Technical Spikes
**Goal:** a building, tested, empty solution, and proof that Spectre.Tui can support the required UI and input.
- `project-scaffolding`
    - Solution in `.slnx` format with this layout (later phases add projects such as `Termde.Lsp`, `Termde.Vcs.Git`, `Termde.Projects.Dotnet`, `Termde.Projects.Node`, `Termde.Build`, `Termde.Terminal`, `Termde.Protocol`, and `Termde.Server`):
        ```
        termde/
        ├── Termde.slnx
        ├── Directory.Build.props        # shared settings: nullable, warnings as errors, analyzers
        ├── Directory.Packages.props     # central package versions
        ├── src/
        │   ├── Termde.App/              # entry point, command-line arguments, dependency injection
        │   ├── Termde.Core/             # headless editor engine
        │   ├── Termde.Sdk/              # public contracts for plugins and frontends
        │   └── Termde.Tui/              # Spectre.Tui frontend
        ├── tests/
        │   ├── Termde.Core.Tests/           # unit tests for the core
        │   └── Termde.Architecture.Tests/   # dependency rules between the assemblies
        ├── docs/
        └── findings/
        ```
    - `tests/Termde.Tui.Tests` is created with the first frontend code (it arrived with Phase 1's `application-host`). An empty test project would add nothing.
    - `Directory.Build.props`: nullable reference types, warnings as errors, .NET analyzers, XML documentation output with missing-documentation warnings (CS1591) enabled to enforce the documentation rule. C# reads XML doc tags inside `/** */` block comments, so the comment style in the Rules still applies; CS1587 is suppressed so the `/** */` file headers build (see `findings/0001`).
    - `.editorconfig` for code style; `.gitattributes` keeping LF line endings; `global.json` pinning the .NET 10 SDK; test projects using xUnit v3 on Microsoft.Testing.Platform (see `findings/0002`).
    - `findings/README.md` (index) and `findings/TEMPLATE.md` (title, date, context, symptoms, cause, resolution, status).
    - README updated with build and run instructions; add `tags` (ctags output) to `.gitignore`.
    - CI workflow (if the repository host supports one) running `dotnet build` and `dotnet test` on Linux and Windows for every pull request, so the code stays portable long before Windows support is finished in Phase 15. macOS joins in Phase 16.
- `spectre-tui-spike` (throwaway prototype in `spikes/`, results recorded in `findings/`)
    - Spectre.Tui is at version 0.14.0 and its README warns it "may change at any time". Confirm what it provides and what we must build ourselves. `Spectre.Tui.App` provides a render loop, key input, and a screen stack for popups.
    - Layout: full-screen multi-region layout with borders, tabs, and a popup on top; redraw on terminal resize.
    - Keyboard: Ctrl+Left/Right, Ctrl+S/C/V/Z (these need raw mode with XON/XOFF flow control and signal keys disabled), Alt combinations, Esc without a noticeable delay, bracketed paste. Decide whether `Spectre.Tui.App` key messages are enough or a custom raw input reader is needed.
    - Mouse: click, drag, and wheel through SGR (1006) mouse reporting. The Spectre.Tui README does not show mouse support, so this may need our own input parser.
    - Rendering: scrolling speed with a 10,000-line buffer, truecolor and 256-color detection, widths of wide characters (CJK, emoji) and Nerd Font glyphs.
    - Test in the developer's daily terminal plus at least one other (for example kitty, Alacritty, Konsole, GNOME Terminal) and inside tmux, then repeat the layout, keyboard, and mouse checks in Windows Terminal (on a Windows machine or VM) so the go/no-go decision covers the second platform.
    - Outcome: go/no-go on Spectre.Tui and an input-handling decision, both recorded in this plan.
    - **Result** ([findings/0003](findings/0003-spectre-tui-spike-results.md)): go on Spectre.Tui for rendering (buffers, frame comparison, layout, widgets, widths, color detection); termde writes its own input reader and VT parser, event loop, and terminal lifecycle handling instead of using Spectre.Tui.App. 35 automated checks pass in a Linux pseudo-terminal, a full 120×40 frame takes about 1 ms, and WezTerm (the daily terminal, 247×67) confirmed the input and rendering results at about 2 ms per frame. Chords that never reach termde (Alt under i3, WezTerm's Ctrl+Shift bindings) shaped the default key binding rule in Phase 1 (`findings/0011`). Nerd Font icons came out small and unevenly spaced because they depend on the terminal's fonts (`findings/0012`). The checks in other terminals are deferred: Alacritty, Konsole, and tmux to Phase 4 `standard-keymap`, and Windows Terminal to the first time a Windows machine is available, at the latest the start of Phase 15.

**Done when:** `dotnet build` and `dotnet test` pass on a clean clone, and the spike findings are written up with the decisions reflected in this plan.

## Phase 1: Core Architecture
**Goal:** the skeleton every feature plugs into: hosting, commands, key maps, configuration, input, and the frontend boundary.
**Depends on:** Phase 0.
- `application-host`
    - `Termde.App` entry point: command-line arguments (`termde [path]`, `--config`, `--log-level`, later `--server`), .NET Generic Host with dependency injection, file logging to the platform state directory (`~/.local/state/termde/logs/` on Linux).
    - The terminal is always restored (raw mode off, alternate screen exited, cursor shown) on normal exit, unhandled exceptions, and termination signals.
    - SIGTERM and SIGHUP (on Windows: console close, logoff, shutdown) must be registered explicitly: .NET's default handling ends the process without running any managed cleanup. The handlers cancel the default, post a shutdown event (so unsaved work can go to a recovery file), and fall back to a direct restore after a short timeout (see `findings/0007`).
    - After a suspend, SIGCONT re-applies raw mode, cancels .NET's default handling (which would restore the startup terminal settings), and redraws the whole screen (see `findings/0006`).
    - **Result:** `termde [options] [path]` with `--config`, `--log-level`, `--version`, and `--help` (`--server` comes with Phase 18); exit codes 0, 1 (error or terminal closed), 2 (invalid command line), and 128 + the signal number. The host starts from an empty `HostApplicationBuilder` (no console logging, appsettings, or command-line configuration) with container validation on, and `TermdeHostLifetime` replaces the console lifetime: SIGTERM, SIGHUP, SIGINT, and SIGQUIT cancel .NET's default handling and stop the application, a 3-second grace period or a second signal restores the terminal directly and exits, and an unhandled exception on any thread restores the terminal before the runtime ends the process. One log file per run in the state directory, the 20 most recent kept, flushed per message so a crash loses nothing. Two pieces of `platform-services` came with this feature because the host needs them: the terminal device (`ITerminalDevice`, Linux implementation `UnixTerminalDevice`: termios raw mode kept across SIGCONT, a raw input thread, direct writes, SIGWINCH) with `TerminalSession` on top (alternate screen, hidden cursor, restore exactly once from any thread), all in `Termde.Tui`; and the configuration, state, and log directories (`IAppDirectories`, `XdgAppDirectories`) in `Termde.Core`. Until the renderer exists, `TerminalFrontend` runs the on-demand event loop with a placeholder screen and quits on Ctrl+Q. On Windows termde reports that it is not supported yet (Phase 15). Closing the terminal first crashed termde, because writes to a hung-up terminal fail (`findings/0013`). The host adds about 90 ms to startup, inside the budget (`findings/0014`). `tests/pty/terminal_lifecycle_check.py` runs the real executable in a pseudo-terminal (33 checks: raw mode, Ctrl+Q, resize, suspend and resume, each signal, a real hang-up, the log) and runs in CI on Linux.
- `platform-services`
    - Interfaces for everything OS-specific: configuration, state, and log directories; terminal mode control; clipboard; trash; executable lookup and process launching; default shell; and (from Phase 14) pseudo-terminals.
    - Linux implementations now; Windows implementations in Phase 15 and macOS in Phase 16.
    - The directories (`IAppDirectories`, XDG) and the terminal device (`ITerminalDevice`, termios raw mode) arrived with `application-host`; this feature adds the rest and registers them all with the host.
    - **Result:** in `Termde.Core/Platform`, registered with the host. `IExecutableLocator` (`PathExecutableLocator`) searches `PATH` on every call, skipping relative entries so a project cannot plant a program termde would run, and tries `PATHEXT` on Windows. `IProcessRunner` (`ProcessRunner`) runs programs without a shell: output captured exactly or streamed line by line (never after the call returns), input written or closed at once, environment changes, a timeout, and cancellation; a timeout or cancellation stops the whole process tree. On Linux every program starts through `setsid`, without a controlling terminal: a program with all three streams redirected could otherwise still open `/dev/tty` and prompt over termde's screen, as git, ssh, and gpg do for credentials (`findings/0015`). After a program exits, its output is read for at most one more second, because the clipboard tools leave a background process holding the pipes (`findings/0016`). `IShell` (`UnixShell`) gives the user's shell from `$SHELL` and runs command lines with `/bin/sh -c`. `IClipboard` uses wl-clipboard under Wayland, then xclip or xsel under X11, and an in-memory clipboard otherwise, and logs its choice. `ITrash` (`FreedesktopTrash`) follows the freedesktop.org Trash specification for the home trash and hands items on other file systems to `gio trash` or `trash-put`; on macOS and Windows it refuses (`UnavailableTrash`) until Phases 16 and 15, rather than hide files where the system's file manager cannot show them. Files on tmpfs mounts such as `/tmp` cannot be trashed at all, so deleting must offer permanent deletion (`findings/0017`). `XdgBaseDirectories` now holds the user's XDG directories for both termde's directories and the trash. Checked for real besides the unit tests: a copy and paste through xclip, trashing on the same and on another file system, and, from a pseudo-terminal, that a program started by the runner cannot open `/dev/tty` while one started directly can. Pseudo-terminals stay in Phase 14.
- `command-system`
    - Command registry: id, title, category, handler, arguments, and enablement conditions (for example `editorFocus`, `vimMode`, `projectType == dotnet`).
    - Command failures surface as notifications, never as crashes.
    - Event bus for core events: buffer opened, changed, or saved; mode changed; workspace opened; configuration changed.
    - **Result:** contracts in `Termde.Sdk` (so plugins use the same ones), implementations in `Termde.Core`, documented in `docs/commands.md`. A `CommandDefinition` has an id (dot-separated camelCase words, such as `file.save`), title, category, typed parameters (text, whole number, boolean), an enablement condition, and a handler. The registry checks all of it when a command is registered, so a mistake stops termde at startup; built-in features contribute commands through `ICommandContributor`, registered by a hosted service when the host starts (in a constructor, a command that needs the dispatcher would make a dependency cycle). `ICommandDispatcher.ExecuteAsync` never throws: arguments from key bindings, the command line, and code are checked and converted to the parameters' types, and every outcome other than success or cancellation becomes a notification (an unknown id, a disabled command, invalid arguments listed in one message, a `CommandException` shown as a warning, any other exception as an error with the stack trace in the log). Enablement conditions use a small language over context keys (`editorFocus && !vimMode`, `projectType == dotnet`, `||`, parentheses, quoted values), parsed once with column-precise errors; key bindings will use the same language. The event bus delivers synchronously by event type, including base types, and isolates failing subscribers. Notifications are logged, kept (the last 100), and published; the frontend shows them from `frontend-boundary`. Ctrl+Q now runs the `app.quit` command, which publishes `QuitRequested` for the frontend; if the command cannot run, termde quits anyway. The frontend loop installs a synchronization context, so an asynchronous command started from the loop continues on the loop thread and the editor's state has one owner. Each feature defines the events and context keys for the state it owns: buffer opened, changed, and saved in Phase 2, configuration changed in `configuration-system`, workspace opened in Phase 5, mode changed and `vimMode` in Phase 7, `projectType` in Phase 11. A `&` in a `/** */` file header fails the build (`findings/0018`).
- `keymap-system`
    - Key chords and multi-key sequences (`ctrl+k ctrl+s`, Vim `gg`), scoped by mode and context.
    - Layering: built-in defaults, then the keymap preset (standard or Vim), then user overrides, then workspace overrides. Conflict detection and a command that lists the effective bindings.
    - Bindings name a command id, optional arguments (checked by the dispatcher), and an optional `when` condition in the `command-system` language (`Condition`). When several bindings match a key, the first whose condition holds and whose command is enabled (`ICommandDispatcher.IsEnabled`) runs. The Ctrl+Q check hard-wired in `TerminalFrontend` becomes the default binding `ctrl+q` → `app.quit`.
    - Every default binding works without Alt and without Ctrl+Shift chords; those are offered only as alternatives. Window managers often take Alt (i3 uses it as its modifier), terminals take several Ctrl+Shift chords (WezTerm: Ctrl+Shift+arrows, P, and V by default), and without the kitty keyboard protocol Ctrl+Shift+letter sends the same bytes as Ctrl+letter (`findings/0011`).
    - **Result:** documented in `docs/keymaps.md`. `KeyChord` and `KeySequence` (in `Termde.Sdk/Keys`) give every chord one canonical form (`ctrl+shift+s`, `alt+enter`, `G` for Shift+G, `ctrl++`, `g g`), so bindings from code, configuration, and the terminal compare equal; mistakes such as `gg` for `g g` get a message that says so. `Keymap` holds the four layers (default, preset, user, workspace); a binding is keys, a command id, an optional `when` condition, and optional arguments, and `-command` removes earlier bindings. A bad binding never throws: it is skipped and reported, and `GetDiagnostics` also reports unknown commands, arguments the command does not accept, duplicates within a layer, removals that remove nothing, keys that wait for a longer sequence, and chords terminals cannot send (`KeyChordLimits`: `shift+1` never arrives, `ctrl+shift+s` arrives as `ctrl+s` and `ctrl+i` as tab without the kitty keyboard protocol). `KeyInput` resolves presses: the highest binding whose condition holds and whose command is enabled runs, so a missing or disabled command lets a lower binding run. A sequence that cannot continue runs its longest bound beginning and replays the rest (Vim); without one, a sequence started with Ctrl, Alt, or Super is dropped as a whole (VS Code's chords) and one started with a plain key reports its first key and replays the rest, so Vim's Insert-mode `j k` still lets `j x` be typed. A waiting sequence ends after one second (Vim's `timeoutlen`), timed by the frontend loop. Unbound keys (`KeysNotBound`, for the editor to type) and the sequence in progress (`PendingKeysChanged`) are published on the event bus. Features contribute default bindings through `IKeyBindingContributor`; `ctrl+q` → `app.quit` is the first, and a test keeps every default reachable without Alt, Ctrl+Shift, or Super. The effective bindings and their problems are listed by `termde --list-keys`, whose exit code is 1 when a binding has an error (the command that shows them in termde needs a view: `frontend-boundary`). Until `input-pipeline`, the frontend decoded only control bytes and text (`BasicKeyDecoder`, since replaced). Ctrl+Q still quits when no binding for it can run, because it is the only way out until the command palette exists.
- `configuration-system`
    - Human-editable TOML (recommended library: Tomlyn; see Decisions).
    - Key bindings from the user and workspace files fill the keymap's `User` and `Workspace` layers (`IKeymap.SetLayer`), each with its file and line as `Origin`; their problems (`IKeymap.GetDiagnostics`) are posted as notifications. Settings for the keymap preset (standard or Vim, the `Preset` layer) and the sequence timeout (`KeyInput.SequenceTimeout`, waiting for ever when turned off). With `--config`, `termde --list-keys` checks that file.
    - Layering: built-in defaults, then user (`~/.config/termde/config.toml` on Linux), then workspace (`.termde/settings.toml`). Strongly typed options classes, validation with line-numbered error messages, and live reload when a file changes.
    - **Result:** documented in `docs/configuration.md`. TOML through Tomlyn (see Decisions). A setting is a typed definition (`Setting<T>` for `bool`, `long`, or `string`: key, default, description, and a check) rather than an options class (see Decisions); features contribute theirs through `ISettingContributor`, and code reads values with `ISettings.GetValue`, from any thread. Keys are lowercase words joined by hyphens in sections (`keys.sequence-timeout`), written in TOML as tables or dotted keys. Each file is checked as TOML first (syntax, keys defined twice: `findings/0019`), and a file that is not valid TOML is not applied at all: its last good version stays in effect. Every other problem has its line: unknown settings are warnings with the closest key suggested, a wrong type or range is an error and the setting keeps its value from below, and key bindings (`[[keys.bindings]]` with `keys`, `command`, `when`, `args`) go to the keymap's `User` and `Workspace` layers with their file and line as origin. Problems are notifications (ten per file at a time) and log entries, and `termde --check-config` prints them all, exiting with 1 on an error. Both files, and their folders when they do not exist yet, are watched without polling; changes are read 150 ms after the last one, off the loop, and applied on the loop thread through `IEditorLoop`, which the frontend attaches to its loop; `ConfigurationChanged` lists the keys whose values changed. The first setting is `keys.sequence-timeout` (milliseconds, 0 for none), which the key input reads each time. The keymap preset setting moves to Phase 4 `standard-keymap`, where the `Preset` layer first gets bindings. Until Phase 5 `workspaces`, the workspace file is read from the folder termde opens (see Risks). The pty check binds a key in `config.toml` and edits the file while termde runs.
- `input-pipeline`
    - Raw terminal input becomes normalized key, mouse, paste, resize, and focus events, which go through key map resolution to command dispatch. Configurable escape-sequence timeout (like Vim's `ttimeoutlen`).
    - Termde's own raw-mode reader and VT input parser, as decided in Phase 0 (`findings/0003`, `findings/0004`): raw mode through termios (Windows: `SetConsoleMode` with virtual terminal input), a reader thread, and a parser for keys with modifiers, SGR mouse, bracketed paste, focus reports, and terminal replies. Raw mode and the reader thread exist since `application-host` (`UnixTerminalDevice` delivers raw bytes); this feature adds the parser, the escape timeout, and turning the reporting modes on and off in `TerminalSession`, so the restore paths turn them off too. Spectre.Tui.App's input is not used. Optional kitty keyboard protocol support for terminals that offer it, which makes chords like Ctrl+Shift+S distinguishable. The spike's parser and its pseudo-terminal harness are the starting point for the parser's test suite.
    - Replaces `BasicKeyDecoder` (control bytes and text only, since `keymap-system`) and hands `KeyChord`s to `IKeyInput.Press`; `KeyChordLimits` lists the chords the legacy encoding cannot express. The escape timeout is separate from the keymap's sequence timeout.
    - **Result:** documented in `docs/keymaps.md` ("What the terminal sends") and `docs/configuration.md`. `TerminalInputParser` (in `Termde.Tui/Input`) turns bytes into `TerminalInput` records: keys as `KeyChord`s (text and control keys; xterm's CSI and SS3 keys with modifiers, including the keypad and the Linux console's function keys; Alt as an Escape prefix; the kitty keyboard protocol's CSI u keys, with releases and keys termde has no names for, such as media keys, ignored; and xterm's `modifyOtherKeys`), bracketed paste, SGR and X10 mouse reports, focus reports, and the replies to the protocol and device attributes queries. It keeps an incomplete sequence across reads, so a sequence split between two reads is one key, and skips unrecognized sequences whole instead of typing their bytes; a paste may span any number of reads, and sequences and strings that never end are given up at 256 bytes and 1 MiB. The frontend parses each read; when input waits for the rest of a sequence (a lone Escape), the escape timeout (`input.escape-timeout`, 50 ms, Vim's `ttimeoutlen`) resolves it as keys. Pasted text ends the key sequence in progress and is published as `TextPasted` (the SDK's `Termde.Sdk.Input`); focus changes as `TerminalFocusChanged`; mouse reports are logged until panes use them (Phase 3). `TerminalSession` turns bracketed paste and focus reports on with the alternate screen, and mouse reports (`input.mouse`) and the kitty keyboard protocol on request; the restore pops the protocol before leaving the alternate screen (each screen has its own stack), turns every mode off even if it was never on, and a resume turns them back on. After the first frame the frontend asks for the protocol flags followed by the device attributes, which every terminal answers, so a terminal without the protocol is known as soon as it replies; with a reply and `input.kitty-keyboard` on, it pushes the "disambiguate" flag, so Escape is immediate and chords such as `ctrl+shift+s` and `ctrl+i` arrive whole. The log records which. Changing `input.mouse` or `input.kitty-keyboard` applies at once. `ESC X` and `ESC ^` are Alt chords, not control strings (`findings/0020`). Pseudo-terminal checks cover the modes being turned on and off, keys from escape sequences reaching a binding, a lone Escape, a paste that contains Ctrl+Q, and a terminal that supports the protocol.
- `frontend-boundary`
    - The view-model and event contracts the core exposes to a frontend (layout regions, viewport lines with style spans, cursor, status segments, menus, dialogs, notifications) and the `Termde.Tui` adapter that renders them. Phase 18 puts a transport across this seam.
    - An on-demand event loop drives Spectre.Tui's `Renderer` with no target frame rate: it blocks until input, a resize (SIGWINCH; a buffer-size event on Windows), or a core event arrives, then draws one frame. Spectre.Tui.App's loop is not used: it keeps about 40% of a core busy while idle (`findings/0005`). Only the `Spectre.Tui` package is referenced. The loop exists since `application-host` (`TerminalFrontend`, drawing a placeholder screen); this feature replaces the placeholder with the renderer, writing through `TerminalSession`.
    - Adds tests for the adapter to `tests/Termde.Tui.Tests` (created by `application-host`).
    - Shows notifications (`NotificationPosted`, and `INotificationService.Recent` for those posted before the frontend started), which until then only reach the log, and redraws after core events. Sets the `editorFocus` context key and its siblings for the focused region.
    - Shows the key sequence in progress (`PendingKeysChanged`) and a message for a dropped sequence (`KeysNotBound` with more than one key). Adds the command that shows the key bindings and their problems in a view (`KeymapReport`, which `termde --list-keys` prints until then).
    - **Result:** documented in `docs/workbench.md`. The core keeps the workbench (`IWorkbench` in `Termde.Sdk/Views`, `Workbench` in `Termde.Core/Views`): every change makes a new immutable snapshot (`WorkbenchView`, versioned and published as `WorkbenchChanged`) holding the focused region, the editor area (the text view on top, or hints when none is open), the status bar's segments, and the notifications on screen. Text is `StyledLine`s whose spans carry style tokens (`text.heading`, `statusbar.pending-keys`), never colors; `Termde.Tui` maps the tokens to styles until Phase 3 `theme-tokens`. The frontend reports each region's size (`SetViewportSize`; since `application-layout`, the window's size, and the core lays the window out), so a text view's snapshot carries only its visible lines. Read-only text views stack (`OpenTextView`) and scroll and close with commands bound under `textViewFocus` (the arrows, Page Up and Down, Home and End, Escape); `editorFocus` and `textViewFocus` are the first context keys for the frontend's regions. The key bindings view (`keys.showBindings` on Ctrl+K Ctrl+S, from `KeymapReport.FormatLines`) is the first view, and refreshes when the bindings change. The status bar shows the sequence in progress and, for five seconds, a dropped one (`ctrl+k x is not bound to a command`); notifications, including those posted before the frontend started, appear as boxes above the status bar, three at most, for 5, 10, or 15 seconds by severity. `Termde.Tui` references only the `Spectre.Tui` package (0.14.0): `SessionTerminal` writes its output through `TerminalSession` (`findings/0022`), and `WorkbenchRenderer` draws a snapshot in the colors the terminal supports (`TerminalColors`, detected at startup). The loop draws once per batch of events, and only when the snapshot's version or the size changed, so an idle termde writes nothing; a resize or a resume clears the screen and repaints it with a new renderer, because the renderer writes only the cells that changed since its last frame (`findings/0021`). Tests read what is on screen through small screen emulators, in C# and in the pseudo-terminal checks (63 checks), which now also cover the hints, the key bindings view, the status bar, a notification for a broken `config.toml`, and silence while idle. The cursor, menus, and dialogs join the model with the Phase 3 features that produce them (`editor-view`, `menu-bar`, `dialog-framework`), as do the other regions (`application-layout`).

**Done when:** the app starts in a blank full-screen layout, a test command bound to a key in `config.toml` runs when pressed, configuration changes apply live, and quitting or crashing always restores the terminal.

## Phase 2: Text Buffers and File I/O
**Goal:** a correct, fast, well-tested text model with no UI dependency.
**Depends on:** Phase 1.
- `text-buffer`
    - Piece table with an indexed line-start structure for O(log n) line access; immutable snapshots for background readers (highlighting, LSP sync).
    - Every edit produces a `TextChange` (range, removed text, inserted text) consumed by undo, highlighting invalidation, LSP incremental sync, and later the client/server protocol.
    - Position mapping between offsets, (line, column), and screen cells, accounting for tabs, wide characters, and grapheme clusters.
    - **Result:** documented in `docs/text.md`. `TextBuffer` (in `Termde.Core/Text`) is a piece table whose pieces are kept in a persistent AVL tree, balanced by joins, each node holding its subtree's characters and line breaks. Text is stored once, in chunks that never change (loaded and pasted text in sealed chunks of 64K characters, typed text appended to a chunk of 16K), and each piece knows which of its chunk's line breaks it holds, so edits, line lookups, and conversions between offsets and positions are O(log n) in the number of pieces, whatever the size of the text. An edit shares all but one path of the tree with the version before, so `TextSnapshot`s (`ITextSnapshot` in `Termde.Sdk/Text`) never change, cost nothing to take, and may be read from any thread; typing extends the piece typed before. Edits come one at a time or several as one version (`Edit`), and return a `TextChangeSet`, also raised as `Changed`: each `TextChange` holds the offset, the removed and inserted text, and the start, old end, and new end positions, listed from the end of the text back, so they also apply one after another, as language servers expect. Inside, every line ends in `"\n"`: `"\r\n"`, `"\r"`, and `"\n"` all end lines, as for language servers, the most common one becomes the buffer's `LineEnding`, a file with one kind is written back byte for byte, and in a file with several all become the most common one, with `MixedLineEndings` set so `file-io-encoding` can tell the user (see Decisions). `TextCells` maps columns to terminal cells by grapheme cluster: a tab to the next stop, wide characters and emoji two cells, combining marks none, and control characters the cells of their caret or hexadecimal notation. Widths come from Wcwidth at the version Spectre.Tui compiles in, and a test draws text with Spectre.Tui to check that every cluster lands on the core's cell (see Decisions). The buffer is tested against a plain string through thousands of random edits, with the tree's balance and totals checked after each. `benchmarks/Termde.Benchmarks` (BenchmarkDotNet) measures a 100 MB text (2 million lines): an insert takes 3.6 µs (5.1 µs after 100,000 earlier edits), deleting a line 3.2 µs, pasting 100 lines 8 µs, a line's text or a position under 1 µs, and loading 116 ms, far inside one frame (16 ms). The first version allocated a 96 KB typing chunk for each buffer's first keystroke; chunks for typed text now start at 1K characters and double up to 16K (`findings/0023`).
- `cursor-selection-model`
    - Cursors and selections as core state, with character, line, and block selections (block is needed for Vim visual-block mode); designed so multiple cursors can be added later.
    - **Result:** documented in `docs/text.md`, "Cursors and selections". A cursor is an offset between grapheme clusters; Vim's cursor on a character is the offset before it. `Selection` (in `Termde.Sdk/Text`) has an anchor, the active end (the cursor), a kind (`Character`, `Line`, or `Block`), and the cell vertical moves aim for (`EndOfLine` for Vim's `$`). `SelectionSet` holds an editor's selections, sorted, with a primary, merging those that overlap as VS Code does, so several cursors work from the start: commands change every selection with `Transform`. Offsets follow edits through `TextChange.MapOffset` and `TextChangeSet.MapOffset`: a caret moves after text typed at it, a selection grows with text inserted at its edges, and ends inside removed text go to the edge of its replacement. `SelectionTracker` (in `Termde.Core/Text`) keeps one editor's selections with its buffer, follows edits made by any editor of it, and reports each change with its reason. `TextMotions` has the moves both editing styles share: one grapheme cluster left or right (reading only the text near the cursor, so long lines stay fast), line start and end, first non-blank character, and up and down toward a desired cell through tabs and wide characters. `SelectionSpans` gives the text a selection covers, exclusive (standard) or inclusive (Vim's Visual mode): the text between the ends, whole lines, or a block's span on each line, covering tabs and wide characters its edges cut through. Tests cover mapping, merging, the moves over emoji sequences, flags, and long clusters, the covered spans, and thousands of random edits against random selections.
- `undo-redo`
    - Transactions that group related edits (one insert-mode session is one undo step), cursor restoration, and save-point tracking for the modified flag.
    - Selection sets never change, so a transaction keeps the editor's `SelectionSet` from before and after it, and undo and redo set them back on the `SelectionTracker` (`cursor-selection-model`).
    - **Result:** documented in `docs/text.md`, "Undo and redo". `UndoHistory` (in `Termde.Core/Text`) is one linear history per buffer, shared by its editors, that records every edit the buffer reports: edits outside a transaction are a step each, and `Begin` opens a transaction whose edits are one step (transactions inside it join it). Transactions record the editor's selections before and after, which undo and redo return (`UndoResult`) for that editor to set; other editors' selections follow the changes. A transaction with a merge key merges into the last step when nothing came between them, including a cursor move, so typing is one step per run; steps that change nothing, and merges that cancel the last step, are dropped. Each step keeps its snapshots before and after and the ranges where they differ, composed as its edits come (`ChangeRanges`); undo and redo put back the earlier tree as a new version (`TextBuffer.Restore`), copying nothing and reporting only those ranges as changes. `IsModified` follows the save point that `MarkSaved` records, also for a snapshot older than the current text, and `Changed` reports when undo, redo, or the modified flag change. A step limit (1,000 by default) drops the oldest steps. Handlers of `TextBuffer.Changed` can no longer edit the buffer, so every handler sees every edit in order. Undoing and redoing a word takes 0.7 µs and a replacement in 1,000 places 1 ms in a 100 MB text; recording adds about 1 µs a keystroke. Tests compose thousands of random edits and check the ranges rebuild the result, and run thousands of random edits, transactions, undos, redos, and saves against a model, checking every text, every reported change, and the modified flag.
- `file-io-encoding`
    - Encoding detection (byte order mark, UTF-8 validation, configurable fallback); encoding, byte order mark, line endings (LF/CRLF), and final newline are all preserved on save.
    - Files are read into buffers with `TextBuffer.Load` and saved with `TextSnapshot.WriteTo`; a file whose line endings were mixed (`TextBuffer.MixedLineEndings`) is reported when it is opened, because saving makes them all the same.
    - Atomic saves (write a temporary file, then rename, keeping permissions), read-only detection, binary-file detection, a large-file mode, and detection of changes made outside the editor with a reload prompt.
    - `.editorconfig` support (indent style and size, line endings, charset, whitespace trimming).
    - A save calls `UndoHistory.MarkSaved` with the snapshot it wrote, also when editing went on during the save. Reloading a file changed outside the editor is an edit, so it can be undone, followed by `MarkSaved` (`undo-redo`).
    - **Result:** documented in `docs/files.md`. `TextFile` (in `Termde.Core/Files`) is a file open for editing: its buffer, its `UndoHistory`, and how it is stored. Opening decides the encoding by the byte order mark, then `.editorconfig`'s `charset` or the `files.encoding` setting, then detection over the first 64 KB (UTF-16 without a mark, binary, or valid UTF-8), and decodes strictly: a file not valid in that encoding, even past the sample, is read again in `files.fallback-encoding` (Windows-1252), which gives every byte a character, so it saves back unchanged; the user is warned, as for mixed line endings (`Warnings`). .NET's default encodings would have replaced such bytes, and characters a save cannot encode, silently (`findings/0024`); `FileEncoding` makes every encoding strict, and a save checks the text first and fails with `UnencodableTextException`, naming the character and its line. Binary files are refused unless asked (`NotTextFileException`); `IsReadOnly` and `IsLarge` (`files.large-file-size`, 20 MB) are set on open. `SaveAsync` refuses a file changed on disk since it was read (`FileChangedOnDiskException`, unless overwriting), makes `.editorconfig`'s whitespace edits as one undoable step, checks and writes on the thread pool, and marks the history saved with the snapshot written, so edits made meanwhile stay modified. `SafeFileWriter` writes a temporary file beside the old one and renames it over, keeping the permissions, the owner and group (Linux `statx` and `chown`), and symbolic links; it writes in place for files with other hard links, an owner it cannot keep, or a folder it cannot write, and refuses read-only files, which a rename would get around (`findings/0025`). `CheckDisk` compares the file's length and write time (`FileStamp`), and `Reload` makes the buffer the file's text as one undoable edit that reports only the range between the common start and end (`ChangeRanges.Between`), sharing the new text's tree, then marks it saved. `EditorConfig.Resolve` reads `.editorconfig` files up to `root = true` with the specification's globs (`**`, sets, alternatives, number ranges), `unset`, and its indentation rules; charset, end of line, trailing whitespace, and the final line break apply now, and indentation is read for Phase 4 `editing-behaviors`. Five settings (`files.*`) make `TextFileOptions`. Tests round-trip every kind of file byte for byte (UTF-8 with and without a mark, UTF-16 and UTF-32 both ways, CRLF and CR, no final line break, empty and mark-only files, every byte through Windows-1252, invalid UTF-8 past the sample), and cover the globs, nested `.editorconfig` files, permissions, symbolic and hard links, read-only files and folders, changes on disk, reloading and undoing it, and editing during a save, on a loop like the editor's. Reading 100 MB takes 138 ms, checking it 15 ms, and writing it 113 ms.
- `buffer-manager`
    - Open buffers with stable numeric ids (for `:ls` and `:b N`), most-recently-used order, untitled buffers, and the unsaved-changes queries the close and quit logic needs.
    - Each buffer gets its `UndoHistory`, with the step limit from a setting; the unsaved-changes queries read `UndoHistory.IsModified` (`undo-redo`).
    - Files open through `TextFile` (`TextFile.Open`, and `CreateNew` for untitled buffers), and its `Warnings` are posted as notifications. Open files are watched (`FileChangeWatcher`, and `CheckDisk` when the terminal regains focus): a file changed on disk is reloaded when it has no unsaved changes, and otherwise marked for the user to choose between reloading and keeping theirs (the dialog comes with Phase 3 `dialog-framework`); a deleted file stays open, modified (`file-io-encoding`).
    - **Result:** documented in `docs/buffers.md`. `BufferManager` (in `Termde.Core/Buffers`) keeps the open buffers (`EditorBuffer`: a number, a name, its `TextFile`, and how its file on disk stands). Numbers start at 1 and are never reused while termde runs, as in Vim; untitled buffers are `Untitled-1`, `Untitled-2`, taking the lowest free number; `RecentlyUsed` keeps the order of use, updated by opening, creating, and `Activate`. `Open` returns the buffer already open for a file, also through a symbolic link; a missing file opens empty for saving to create, and the file's warnings are posted as notifications. `SaveAsync`, `SaveAsAsync` (refused onto a file open in another buffer), `Reload`, `KeepChanges`, and `Close` (which needs `discardChanges` for unsaved changes) go through the manager, which reports every change (`Changed`: opened, closed, activated, renamed, modified, disk state). `HasUnsavedChanges` and `GetUnsaved` answer the close and quit questions. Each history's step limit is `editor.undo-limit` (1,000), applied at once when it changes. Open files are watched, and all are checked when the terminal regains focus (`TerminalFocusChanged`) or on `CheckAll` (Vim's `:checktime`): an unmodified buffer whose file changed is reloaded as an edit that can be undone; a modified one becomes `DiskState.Changed` with a warning, until the user reloads or keeps their changes, after which the next save overwrites; a deleted file becomes `DiskState.Deleted`, modified (`UndoHistory.ClearSavePoint`), and saving writes it again; a file that can no longer be read keeps the buffer's text. On Linux each `FileSystemWatcher` takes one of the user's inotify instances, often limited to 128 (`findings/0027`), so `FileSetWatcher` shares one watcher among a folder's open files. Tests cover the numbers, order, names, opening (again, through links, missing, folders, binary, warnings), unsaved changes, reported changes, the undo limit, Save As, reloads, conflicts, kept changes, deletions, unreadable files, focus, and the watcher on real files.

**Done when:** unit tests cover the buffer, including round-tripping files with a byte order mark, CRLF endings, and non-UTF-8 encodings byte for byte, and benchmarks (BenchmarkDotNet) show edits and line lookups on a 100 MB file stay well under one frame (16 ms).

## Phase 3: Application Shell and Layout
**Goal:** the IDE frame from the Project Design section, with every color coming from the theme from day one.
**Depends on:** Phases 1 and 2.
- `theme-tokens`
    - All UI colors resolve from named theme tokens (`editor.background`, `statusbar.mode.insert`, `tabs.active`, and so on) with one built-in default theme. No hard-coded colors; the full colorscheme system arrives in Phase 6.
    - **Result:** documented in `docs/themes.md`. A theme token names a part of the interface and holds a whole style (`ThemeStyle`: foreground, background, and bold, dim, italic, underline, strikethrough, and reverse, each set or left unset), so the editor's background is the `editor` token's background rather than an `editor.background` token (see Decisions). Colors (`ThemeColor`) are the terminal's default, its 256 palette colors (the first 16 by name), or exact `#rrggbb`. A token inherits from the one its name extends (`statusbar.pending-keys` from `statusbar`), so a theme sets only what differs and a token it does not know looks like its parent; text is drawn over the area it is in (`Theme.Resolve(token, area)`), keeping the area's background, since Spectre.Tui replaces a cell's whole style (`findings/0008`). Features define tokens with a description and a default style through `IThemeTokenContributor`, as they define settings; `ThemeService` (in `Termde.Core/Themes`) checks them at startup, makes the default theme from their defaults, makes themes over it (`CreateTheme`), and puts one in use (`Apply`, publishing `ThemeChanged`). Every `WorkbenchView` carries its theme, so a theme change is a new snapshot and a redraw. The workbench defines 16 tokens (`WorkbenchThemeTokens`: the editor area and its view titles, the text tokens, the status bar, and notifications and their severities); the default theme draws them in the terminal's default and 16 palette colors, which reach the terminal as palette numbers, so termde follows the user's terminal colors, and looks as it did before. In `Termde.Tui`, `TuiTheme` converts a theme's resolved styles once per theme and is the only code that names a color or a text attribute; `TuiStyles` is gone. `ThemeSourceTests` reads the source to fail on a color named anywhere else (in the frontend, or outside the theme model and the files that define tokens) and checks that `docs/themes.md` lists every workbench token. Tests cover colors as written, styles laid over one another, inheritance, the service's checks, a new theme's snapshot, the conversion to Spectre.Tui, and a theme coloring every part of the screen.
- `application-layout`
    - Regions: menu bar (top), icon bar (far left), side panel, editor area with tab strip, an optional bottom panel (hidden by default; used later for Output and Problems), status bar, and the command line (Vim mode only).
    - Each region gets a theme token for its background and one for its borders, defined in an `IThemeTokenContributor` with a default style in the terminal's own colors, and the focused region's border its own token (`theme-tokens`).
    - Side and bottom panels can be resized with the keyboard or by dragging with the mouse, and toggled; keyboard shortcuts move focus between regions.
    - **Result:** documented in `docs/workbench.md`. The core lays the window out in cells (`WorkbenchLayoutCalculator` in `Termde.Core/Views`; `WorkbenchLayout`, `RegionLayout`, and `CellRectangle` in `Termde.Sdk/Views`), and every snapshot carries the layout, the region with the focus, and what the editor area and both panels show. The frontend reports only the window's size (`SetWindowSize`, which replaces `SetViewportSize`) and the mouse (`HandleMouse`; `MouseEvent` moved to `Termde.Sdk/Input`), so paging, a view's visible lines, and dragging a border are worked out once for every frontend (see Decisions, Frontend boundary). The menu bar is the top row, the icon bar 4 columns at the far left, the side panel 30 columns, the editor area the rest, the bottom panel 10 rows under the editor area (hidden at first), then the status bar and the command line below it (hidden until Vim mode, Phase 8). A panel keeps its size while the editor area keeps 20 columns and 4 rows, shrinks to 12 columns or 4 rows, and then is not shown, though still turned on; the status bar goes last. `LayoutCommands` shows and hides the panels (Ctrl+B and Ctrl+J, VS Code's keys; inside tmux Ctrl+B is the default prefix, so it is pressed twice), the menu bar, and the icon bar; moves the focus (F6 and Shift+F6 through the regions shown, or to one region, showing it); and resizes the panels by 4 columns or 2 rows (Ctrl+K with an arrow, from the size shown). A click gives the focus to the region under it, dragging a panel's border resizes the panel as far as the editor area allows, and the wheel scrolls the view under the pointer by three lines. The editor area and each panel keep their own stack of text views, the view commands act on the region with the focus, and a panel with no view shows hints with its keys; `sidePanelFocus`, `bottomPanelFocus`, `sidePanelVisible`, and `bottomPanelVisible` join the context keys. Nine tokens join the theme: one per region (`menubar`, `iconbar`, `sidepanel`, `bottompanel`, `commandline`), the panels' view titles, and `border` and `border.focused`. The borders share one pair rather than a pair per region, because a border is a single line between two regions, drawn over the background of the region it belongs to; `border.sidepanel` can extend `border` later if colorschemes need it. `WorkbenchRenderer` fills each region with its token, draws the borders (the focused panel's in `border.focused`), and then the views, hints, status bar, and notifications, which stay in the editor area. Tests cover the layout at every size, the focus, showing and hiding regions, resizing by keys and by the mouse, the wheel, and every region drawn. The pseudo-terminal checks (77) now read the colors on screen too, and check the frame, Ctrl+B, Ctrl+J, the focus moved by F6 and by clicks (through the focused border's color), dragging the side panel's border, and the wheel; they wait for the side panel's hints at startup, because notifications can cover the editor area's.
- `icon-bar`
    - Vertical buttons that switch the side panel view. Providers contribute the entries, so Project Layout, NuGet, and NPM appear only when their project type is detected.
    - Icon style setting: Nerd Font glyphs, plain Unicode, or ASCII for terminals without a patched font. The default is plain Unicode (see Decisions).
    - Every icon gets a two-cell slot (the icon, then a space), in the icon bar, tabs, tree, and status bar. Nerd Font icons only look right when the terminal's font is a monospaced Nerd Font; with fallback fonts they are drawn small and unevenly (`findings/0012`).
    - **Result:** documented in `docs/workbench.md`. Features contribute entries through `IIconBarContributor` (`Termde.Sdk/Views`), added by the host when it starts (`IconBarRegistration`): each has an id, which is also its side panel view's, a title, an `Icon` with a glyph for each style, an order, a `When` condition over context keys, and `Open`, which opens its view. The workbench refuses bad ids, titles, conditions, and glyphs that are not one character one cell wide, and shows each entry only while its condition holds, following context keys as they change, so Project Layout, NuGet, and NPM can appear with their project types. Activating an entry (a click on its icon or the row below it, Enter or Space on the selected entry, or `iconBar.activate` with an `entry` argument from any key binding) shows its view in the side panel and gives the side panel the focus; activating the active entry hides the side panel, as in VS Code. The icon bar can have the focus while it has entries: F6 reaches it first, Up and Down move its selection, and the status bar shows the selected entry's title (`iconBarFocus` is the context key). The side panel's views are switched, not closed: `view.close` leaves them open. Explorer and Source Control are the built-in entries (`SidePanelViews`), with the spike's Nerd Font glyphs and Unicode symbols most monospaced fonts have (`≡` and `±`); their views say when the file tree (Phase 5) and git (Phase 10) come, and termde opens with Explorer. The setting `workbench.icon-style` (`unicode`, the default, `nerd-font`, or `ascii`) changes the icons at once when the configuration file changes. In review the icons looked small: the first Unicode symbols (`▤`, `⎇`) were not in the terminal's font and came from fallback fonts, and the font size is the terminal's to set, not termde's (`findings/0028`). So the icon bar grew from 4 columns to 6, with each icon centered, and the symbols changed. Three tokens join the theme: `iconbar.item` (bright black), `iconbar.item.active` (the terminal's foreground, bold), and `iconbar.selected` (reverse, over the entry's own). Tests cover order and conditions, activation by every route, the selection and the focus, clicks, the setting, the checks on entries, the built-in entries, and drawing; the pseudo-terminal checks (88) now start from Explorer in the side panel and check the icons, clicks that switch and hide the side panel, F6, Up, and Enter on the icon bar, and the icon style changed in `config.toml` while termde runs.
- `editor-view`
    - Buffer rendering: absolute or relative line numbers, a gutter column for signs (diagnostics, git changes), current-line highlight, cursor shape per mode, horizontal and vertical scrolling with scroll-off, optional soft wrap.
    - Mouse: click to place the cursor, drag to select, wheel to scroll.
    - Files named on the command line open through `BufferManager.Open`, and showing a buffer in an editor calls `Activate` (`buffer-manager`).
    - The cursor's cell comes from `TextMotions.GetCell`, the highlighted text from `SelectionSpans` (only for the visible lines), and moving the cursor from `TextMotions`; the editor keeps its selections in a `SelectionTracker` (`cursor-selection-model`).
    - Spectre.Tui does not layer styles (writing text replaces a cell's whole style), so the theme background, current line, selection, search matches, diagnostics, and syntax colors are resolved into one style per span before drawing (`findings/0008`).
    - Tokens under `editor` (line numbers, the current line and its number, the gutter, and selections) layer as text does over areas: `ThemeStyle.Over` puts selection over current line over `editor` (`theme-tokens`).
    - **Result:** documented in `docs/editor.md`. An `Editor` (`Termde.Core/Editors`) shows one buffer: it keeps its selections in a `SelectionTracker` and its own scroll position (top line, the row of a wrapped top line, and the first cell shown), and builds an `EditorView` snapshot of the rows that fit. `EditorView` and `TextView` share the base `ContentView` (`Termde.Sdk/Views`), so the editor area shows either; each `EditorRow` holds its gutter's cells, its text's cells, and the token laid under the row. The gutter is a two-cell sign column, empty until diagnostics and git changes (Phases 9 and 10), then the line numbers in at least three digits: absolute, relative (the cursor's line shows its own), or off (`editor.line-numbers`). Rows lay text out with `TextCells`: tabs as spaces to the next stop (`editor.tab-size`, 4, where a file's `.editorconfig` wins), control characters in caret notation in `editor.control-character`, and wide characters cut by an edge as spaces; selections come from `SelectionSpans`, only for the lines shown, and a selected line break shows as a selected cell. The renderer resolves each span as text over the row's highlight over `editor` (`TuiTheme.Get(token, layer, area)`, `findings/0008`), so selection is drawn over current line over editor; the title row shows the cursor's line and its column in cells, as VS Code counts. Moves use `TextMotions` (`editor.cursorLeft` and the rest, bound to the arrows, Home, End, Page Up and Down, and Ctrl+Home and Ctrl+End while `editorTextFocus` holds, each with a `select` argument that Phase 4's Shift bindings will use); End keeps to line ends, Home goes to the first character that is not blank and then to the line's start, and Page Up and Down move the view with the cursor. The view keeps `editor.scroll-off` rows (5) around the cursor, stops with the last line at the bottom, scrolls sideways to the cursor's cell, or with `editor.soft-wrap` wraps long lines at characters. The mouse places the cursor (also from the gutter and below the text), drags a selection that scrolls the view past the editor's edges, and the wheel scrolls rows without moving the cursor. The workbench sizes editors to the editor area, shows a buffer in its one editor (`ShowBuffer`), closes it with its buffer, and puts the cursor in the snapshot (`CursorView`: cell, shape, blinking) while the editor area has the focus; `EditorService` opens files through `BufferManager.Open`, and the buffer the editor area shows becomes the most recently used (`Activate`). The command line takes several paths: the first names the workspace, every file opens in an editor (`FileOpening`), and what cannot be opened becomes an error notification. The cursor's shape (`editor.cursor-style`: bar, block, or underline; `editor.cursor-blink`) is written with DECSCUSR, and leaving the terminal restores the terminal's own. Spectre.Tui showed the cursor before moving it and left it on while drawing, so `SessionTerminal` moves it first and hides it at the start of each frame (`findings/0029`). Cursor shapes per mode wait for Vim mode (Phase 7), which sets the snapshot's shape. Six tokens join the theme: `editor.gutter`, `editor.line-number` (bright black), `editor.line-number.current` (the terminal's foreground), `editor.current-line` (empty, since the palette has no color sure to be a shade of the background), `editor.selection` (reverse), and `editor.control-character` (cyan). Tests cover the rows, gutter, and numbers, tabs, control and wide characters, selections, every move, scroll-off, pages, sideways scrolling, soft wrap, clicks, drags, the wheel, edits, settings, the workbench's editors, keys, and cursor, opening files from the command line, drawing, and the cursor's bytes; the pseudo-terminal checks (98) now open a file from the command line and check its gutter, the cursor's place and shape, Down, End, and Ctrl+End, a click and a drag that selects in reverse video, the wheel, the cursor hidden when the focus leaves, editor settings changed while termde runs, and the terminal's cursor shape given back on exit.
- `buffer-tabs`
    - Tab strip across the top of the editor area: file name, modified marker, close button, scrolling when tabs overflow, mouse selection.
    - Tabs show `EditorBuffer.Name` and follow `BufferManager.Changed`: a modified marker on `ModifiedChanged`, a mark for files changed or deleted on disk (`DiskState`), and renames on `PathChanged`; closing a tab shows the most recently used buffer (`RecentlyUsed`) (`buffer-manager`).
    - Cycling with Ctrl+Left/Right (the design's default), the mouse, or any custom binding.
    - Tokens `tabs`, `tabs.active`, `tabs.modified`, and `tabs.disk-changed` (`theme-tokens`).
    - **Result:** documented in `docs/workbench.md`, "Tabs". Every view in the editor area has a tab on the area's first row, editors and text views alike, in the order they were opened. Beside that order the workbench keeps the views in the order they were last shown, so closing a tab shows the view shown before it, which for buffers is `RecentlyUsed`'s order. A tab shows the buffer's name or the view's title, then `×`, or `●` while the buffer has unsaved changes, and `(deleted)` or `(changed on disk)` for its file; the glyphs follow `workbench.icon-style`. The core lays the strip out in cells (`TabStripView` and `TabView` in `Termde.Sdk/Views`, in `AreaView.Tabs`), so a click lands on the tab drawn. When the tabs do not fit, the strip scrolls by whole tabs and keeps the shown tab whole, and the row's first and last cells become scroll buttons; those buttons and the wheel over the strip move it, and it stays where it is put until another tab is shown. A click shows a tab, and a click on its button, or a middle click, closes it. `tabs.next` and `tabs.previous` are bound to Ctrl+Right and Ctrl+Left while the editor area has the focus (see Decided); `tabs.close` has no default key until `standard-keymap` binds Ctrl+W. Closing an editor's tab raises `Workbench.EditorCloseRequested`, and `EditorService` closes the buffer; a buffer with unsaved changes stays open, with a warning, until Phase 4 `file-commands` asks. `EditorService` refreshes a buffer's tab on `PathChanged`, `ModifiedChanged`, and `DiskStateChanged`, posted to the loop, so no snapshot is built while a buffer reports an edit. The cursor's line and column, and a text view's lines, moved from the title row to the status bar (`workbench.position`), where `status-bar` adds the other fields; the tokens `editor.view-title` and `editor.view-position` went with the title row. `IWorkbench.UpdateTextView` replaces a view's text without showing it, so the key bindings view follows the keymap on its tab, shown or not. The default theme sets nothing on `tabs` and draws the active tab in reverse video, because a token drawn over another brings its parents' styles, which win over the layer (`findings/0030`, for `colorscheme-system`). The pseudo-terminal checks (107) open three files in tabs, scroll the strip in a narrow window, cycle with Ctrl+Left and Ctrl+Right, and close tabs with clicks and a middle click.
- `status-bar`
    - Segment-based (plugins can add segments). Shows the mode (Vim only), VCS branch (connected in Phase 10), file name and path left-truncated to fit, current line / total lines and percentage, cursor line and column, file type, and encoding with line ending.
    - Example: ` NORMAL │  main │ …/Core/Buffers/PieceTable.cs ● │ Ln 42/310 13% │ 42:8 │ C# │ UTF-8 LF `
    - The encoding is `TextFile.Encoding.DisplayName` (`UTF-8 with BOM`, `Windows-1252`), the line ending `Buffer.LineEnding`, and read-only files (`TextFile.IsReadOnly`) get a marker (`file-io-encoding`).
    - At the very bottom when Vim mode is off; directly above the command line when it is on.
    - Segments carry theme tokens under `statusbar` (`statusbar.mode.normal`, `statusbar.mode.insert`, `statusbar.branch`), drawn over the bar's style, so a colorscheme can color each mode (`theme-tokens`).
    - **Result:** documented in `docs/workbench.md`, "Status bar". A `StatusSegment` (now in `Termde.Sdk/Views/StatusBarView.cs`) has an id, text, token, and end, plus an `Order` within its end, a `Priority` for when the bar is too narrow, and a `Truncation` (`Start`, `End`, or `None`). The core lays the bar out in cells (`StatusBarLayout`), as it does the tab strip, and the snapshot carries the result (`WorkbenchView.StatusBar`: a `StatusBarView` of `StatusItemView`s and separator columns) in place of the list of segments. Neighbors at the same end get a `│` separator; when the row is too narrow, segments that may be shortened are cut to 10 cells with `…`, the lowest priority segments are left out (on a tie, the one further right), and the cells left go back to the shortened ones. For the editor area's view the workbench makes four segments each time it publishes: the file (`workbench.file`, at the left: the path from the workspace folder, a file elsewhere with its whole path and `~`, an untitled buffer by its name, then `[RO]`, a lock with Nerd Font icons, while it is read-only, and `●` while it has unsaved changes; shortened from its start), the cursor's line out of the lines and the percentage (`Ln 42/311 13%`, or a text view's `3-24 of 140`), the cursor's line and column (`42:8`, in cells), and the encoding and line ending (`UTF-8 LF`, from `FileEncoding.DisplayName` and `LineEnding.ToDisplayName`). In a narrow window the path shortens first, then the encoding and then the lines are left out, and the cursor stays; messages, the keys in progress, and the icon bar's selection outrank them and are cut from their end. `ConfigurationFiles` now holds the workspace folder, which names the files (`DisplayInWorkspace`), and the workbench takes it. So that every field is accurate, the buffer manager reports `PropertiesChanged` when a file becomes read-only or writable (on a check of the disk) or a reload or save changes its encoding or line ending, and `EditorService` publishes for it as it does for the other changes. Three tokens join the theme, empty by default: `statusbar.file`, `statusbar.position`, and `statusbar.encoding`. The mode (Phase 7), the branch (Phase 10), and the file type (Phase 6 `filetype-detection`) are left to the features that know them; their places are in the guide. A reload, an edit that can be undone, reported `ModifiedChanged` as the buffer became modified and again as it was marked saved, though nothing showed it; `UndoHistory.RecordSaved` now records a reload's edit and its save point as one change of the history, so neither is reported (`findings/0031`). Tests cover the layout's order, separators, shortening, priorities, wide and control characters, each field on real files (subfolders, outside the workspace, untitled, CRLF, UTF-16, a byte order mark, unsaved changes, read-only and writable again), a narrow window, text views, and the change reports; the pseudo-terminal checks (113) read every field in the status bar, a path cut in a narrow window, and the read-only and modified markers after the terminal regains the focus.
- `menu-bar`
    - File, Edit, View, Workspace, Build, Run, VCS, Tools, Help. Every item is a command, shows its current key binding, and is disabled when it does not apply. Opened from the keyboard (F10, and Alt+letter where the window manager leaves Alt free) or the mouse.
    - Tokens `menu`, `menu.selected`, `menu.disabled`, and `menu.keys` (`theme-tokens`).
    - **Result:** documented in `docs/workbench.md`, "Menu bar". The nine menus are fixed (`Menus` in `Termde.Sdk/Views/MenuBar.cs`, each with its title and the letter Alt opens it with; VCS's is S) and always shown in order, so each stays where the user learned it; a menu with no items yet says `No items`. Features add items through `IMenuContributor`, which the host collects when it starts (`MenuRegistration`), as it does icon bar entries: an item names its menu, a command, and optionally the command's arguments, a title of its own, a group (a line between groups), and an order. An item shows the keys of the binding that runs its command with the same arguments, preferring one without a condition, and only while its command is registered. The core lays the bar and the open menu out in cells (`WorkbenchView.MenuBar`: a `MenuBarView` of `MenuTitleView`s and a `MenuView` of rows), and the frontend draws them, the open menu over everything. Commands `menu.open` (F10, and Alt with each menu's letter, with the argument `menu`), `menu.next` and `menu.previous` (Right, Left), `menu.selectNext` and `menu.selectPrevious` (Down, Up, passing over the lines), `menu.activate` (Enter, Space), and `menu.close` (Escape, F10); the mouse opens a menu from its title and runs an item with a click. While a menu is open it has the keyboard: the context key `menuOpen` is true and the keys of the focus false, so the region's bindings do not apply, the cursor is hidden, and a key bound to another command closes the menu. Items are enabled or disabled for where the focus was when the first menu opened, which is where their commands run, after the menu closes, as invoked from a menu (`CommandSource.Menu`); the workbench now takes the command dispatcher for that. A disabled item can be selected but not run; a click outside the open menu closes it and does nothing else. A hidden menu bar shows while a menu is open; a narrow window shows the titles around the open menu, which moves left to fit, and a short one the rows around the selection. Built-in items: File has Close Tab and Quit, View the views (Explorer, Source Control), the regions' toggles, the focus, and the tabs, and Help Key Bindings; the tab commands now apply only while a tab is open (the context key `editorHasTabs`). Five tokens join the theme: `menu` (the box and the open menu's title), `menu.selected` (reverse), `menu.disabled` (bright black), `menu.keys` (bold), and `menubar.mnemonic` (underlined), the one not planned. The nine Alt bindings of one command read alike in `--list-keys` and the key bindings view, so the report now writes a binding's arguments after its title, as the configuration file writes them (`Menu: Open Menu { menu = "file" }`). Tests cover the titles and their layout, items in groups and order with their keys, empty menus, disabled items and the focus, every key, the mouse (titles, items, lines, the border, and presses elsewhere), commands run from keys while a menu is open, a hidden menu bar, narrow and short windows, the checks on items, drawing, and the built-in items; the pseudo-terminal checks (124) open menus with F10, Alt+H, Right, and clicks, run items with Enter and a click, and close them with Escape and a click outside.
- `dialog-framework`
    - Reusable modal components: confirmation (Save / Don't Save / Cancel), text prompt, fuzzy-filtered pick list (reused for opening files, branch pickers, colorscheme picker, package versions), and short-lived notifications.
    - The first confirmation asks about a buffer whose file changed on disk while it had unsaved changes (`DiskState.Changed`): Reload (`BufferManager.Reload`) or Keep My Changes (`KeepChanges`) (`buffer-manager`).
    - Tokens `dialog`, `dialog.border`, `dialog.selected`, and `dialog.match` for the characters a fuzzy filter matched; notifications already have theirs (`theme-tokens`).

**Done when:** the full frame renders and resizes correctly, files passed on the command line open in tabs, tabs cycle with Ctrl+Left/Right and the mouse, and every status bar field is accurate.

## Phase 4: Standard (Non-Vim) Editing
**Goal:** a complete editor using conventional key bindings and the mouse.
**Depends on:** Phase 3.
- `standard-keymap`
    - Ctrl+S save, Ctrl+C/X/V clipboard, Ctrl+Z/Y undo and redo, Ctrl+A select all, Ctrl+F find, Ctrl+G go to line, Ctrl+N new, Ctrl+O open, Ctrl+W close tab (`tabs.close`), Shift with arrows/Home/End to select, word-wise movement and selection (on keys other than Ctrl+Left/Right, which cycle tabs, and without Alt or Ctrl+Shift chords; see Decided), Tab and Shift+Tab to indent and outdent, double-click to select a word.
    - Undo and redo run `UndoHistory.Undo` and `Redo` and set the selections they return. Typing records each character with a merge key, so a run of characters is one step until the cursor moves; like VS Code, a run also breaks at the first space after a word (`UndoHistory.Break`) (`undo-redo`).
    - Combinations many terminals cannot tell apart (several Ctrl+Shift chords, for example) get terminal-safe defaults. Word-wise selection needs a default other than Ctrl+Shift+Left/Right, which WezTerm keeps for pane navigation (`findings/0011`).
    - Check the default bindings with the spike's `keys` mode in Alacritty, Konsole, and inside tmux (deferred from the Phase 0 spike, which covered WezTerm).
    - The bindings form the keymap's `Preset` layer, and the test that keeps default bindings reachable without Alt, Ctrl+Shift, or Super (`keymap-system`) covers them too. Adds the setting that chooses the preset (standard now, Vim from Phase 7), as a `Setting<string>` that fills the `Preset` layer again when it changes (`configuration-system`).
- `clipboard-integration`
    - Provider chain: Wayland (`wl-copy`/`wl-paste`), X11 (`xclip`/`xsel`), OSC 52 (works over SSH and inside tmux), and an in-memory fallback. Bracketed paste inserts text exactly as pasted. Windows and macOS providers arrive in Phases 15 and 16.
    - The Wayland, X11, and in-memory providers exist since Phase 1 `platform-services` (`IClipboard`, `CommandClipboard.Detect`); this feature adds OSC 52, the primary selection (for middle click and Vim's `*` register), and the key bindings.
    - Ctrl+V is a key termde handles itself (paste from the provider chain); the terminal's own paste (Ctrl+Shift+V, Shift+Insert) arrives as a bracketed paste. While mouse reporting is on, middle click reaches termde as a mouse event instead of pasting, so termde pastes the primary selection itself on middle click (X11 and Wayland). Holding Shift bypasses mouse reporting in most terminals, for the terminal's own text selection; the Help documents this (`findings/0011`).
- `editing-behaviors`
    - Auto-indent, tabs or spaces per file type and `.editorconfig`, optional bracket and quote pairing, optional trailing-whitespace trimming.
    - `.editorconfig`'s indentation comes from `TextFile.EditorConfig` (`IndentStyle`, `IndentSize`, `TabWidth`), and saves already trim trailing whitespace and add the final line break when it asks (`file-io-encoding`).
- `find-replace`
    - Incremental find in the current buffer with match highlighting; case, whole-word, and regex toggles; replace and replace-all (one undo step).
- `file-commands`
    - New, Open (pick list with path completion), Save, Save As, Save All, Close, and Revert, with an unsaved-changes confirmation on close and quit.
    - Each goes in the File menu, in groups before Close Tab (group 80) and Quit (90), and the editing commands of `standard-keymap`, `clipboard-integration`, and `find-replace` in the Edit menu (`menu-bar`).
    - Close and quit ask about `BufferManager.GetUnsaved()`, then close with `discardChanges` or save first; quitting publishes `QuitRequested` only after that (`buffer-manager`).
    - Save runs `TextFile.SaveAsync` (through `BufferManager.SaveAsync`) and answers its errors: a file changed on disk asks whether to overwrite, reload, or cancel; text the encoding cannot hold offers UTF-8; a read-only file offers Save As. Revert is `TextFile.Reload`. Adds Reopen with Encoding, Save with Encoding (set `TextFile.Encoding`, then save), and Change Line Ending, and asks before opening a binary file (`TextFileOptions.AllowBinary`) (`file-io-encoding`).
- `command-palette`
    - A fuzzy-searchable list of every command (title, category, and current key binding), opened with Ctrl+P or from View > Command Palette.
    - Ctrl+P works in standard mode and in Vim Normal and Visual modes, where it replaces Vim's rarely used Ctrl-P (a duplicate of `k`). Vim Insert mode keeps Vim's own Ctrl-P completion.
    - Ctrl+P rather than Ctrl+Shift+P: most terminals send the same code for both, and Windows Terminal reserves Ctrl+Shift+P for its own command palette. Like every binding, it can be changed.
    - Lists only commands that apply in the current context, recently used commands first; commands that need arguments prompt for them.
    - Shows each command's bindings (`IKeymap.GetBindingsFor`). Once the palette exists, Ctrl+Q no longer needs to quit when no binding for it can run (`TerminalFrontend`, since `keymap-system`).

**Done when:** a user can open, edit, search, copy and paste to and from other applications, and save files entirely with standard key bindings or the mouse, without ever losing unsaved work, and every command can be found and run from the command palette.

## Phase 5: File Tree, Workspaces, and Session State
**Goal:** project-scale navigation and workspaces, including restoring the previous session.
**Depends on:** Phase 4.
- `file-tree`
    - Lazily loaded tree of the workspace folders, navigable by keyboard (j/k in Vim mode) and mouse; live updates from file system watching; option to hide git-ignored files; reveal the active file; file-type icons.
- `file-operations`
    - Create, rename, move, delete (to trash where supported), duplicate, and copy path. Open buffers follow renames and moves.
    - Deleting uses `ITrash`. When an item cannot go to the trash (it is on a tmpfs such as `/tmp`, or on a disk without a trash helper), offer to delete it permanently, with a confirmation that names the item and the reason (`findings/0017`).
- `workspaces`
    - A workspace is a root directory containing `.termde/workspace.toml`, similar to a VS Code workspace: one or more folders, workspace settings, and (in Phase 12) run configurations.
    - Workspace settings and key bindings live in `.termde/settings.toml` since `configuration-system`, which reads it from whatever folder termde opens; this feature reads it from the workspace root instead. It also decides how a workspace's files are trusted before they apply (they can bind keys, and from Phase 12 a key can run a task), for example by asking the first time a workspace is opened, as VS Code's workspace trust does.
    - "Initialize Workspace" command and menu item, recent workspaces list, and detection of the workspace when `termde` starts in or is given its root.
- `session-persistence`
    - On exit, save open buffers, tab order, active buffer, cursor and scroll positions, side panel width and view, and expanded tree nodes (undo history optional) to `.termde/state/`, which gets its own generated `.gitignore` so it is never committed.
    - Restored on the next start in that workspace root. Only workspaces get this, as the design requires.

**Done when:** closing and reopening the editor in a workspace restores the previous session exactly, and a plain directory without a workspace opens fresh every time.

## Phase 6: File Types, Syntax Highlighting, and Colorschemes
**Goal:** correct highlighting for detected file types, and the user-extensible colorscheme system.
**Depends on:** Phase 3 (and Phase 5 for workspace overrides).
- `filetype-detection`
    - Resolution order: user and workspace overrides, exact file name (`Makefile`, `Dockerfile`, `CMakeLists.txt`), extension, shebang line, modeline, content heuristics, then plain text. Shown in the status bar, at the right between the cursor's line and column and the encoding (`status-bar`), and changeable per buffer.
- `syntax-highlighting`
    - Recommended engine: TextMateSharp with the TextMateSharp.Grammars bundle (TextMate grammars; the same engine AvaloniaEdit uses) behind an `ISyntaxHighlighter` interface. Tree-sitter remains a later option (see Decisions).
    - Incremental tokenization: per-line tokenizer state, re-tokenize from an edit until the state matches again, visible lines first and the rest in the background. User grammars load from the configuration directory.
    - Grammars are described the way VS Code extensions describe them: a `package.json` with `contributes.languages` (language ids, file extensions and names, first-line patterns, and a `language-configuration.json` for comments, brackets, and auto-closing pairs) and `contributes.grammars` (TextMate grammars, injections, and embedded languages). User grammars use the same layout, so Phase 17 `vscode-packages` loads grammars from VS Code extension packages without converting them.
    - Bracket matching using token information.
- `colorscheme-system`
    - Colorscheme files in TOML: a named palette, UI token colors, syntax scope colors, the 16 ANSI colors for the integrated terminal, and `extends` for inheritance:
        ```toml
        [meta]
        name = "midnight"
        extends = "default-dark"

        [palette]
        bg = "#1b1e28"
        fg = "#c8ccd4"
        blue = "#61afef"

        [ui]
        "editor" = { fg = "fg", bg = "bg" }
        "statusbar.mode.normal" = { fg = "bg", bg = "blue", bold = true, reverse = false }

        [syntax]
        "keyword" = { fg = "blue", italic = true }
        ```
    - A scheme's `[ui]` keys are theme token names and its values styles (`theme-tokens`): a palette name or any color `ThemeColor.TryParse` reads (`red`, `color208`, `#61afef`), and the attributes of `ThemeStyle`. A scheme becomes a `Theme` through `ThemeService.CreateTheme` over its `extends` chain, and `Apply` shows it live. An unknown token is reported with a suggestion, as a misspelled setting is, from `IThemeService.Tokens`.
    - Bundled dark, light, and high-contrast schemes; user schemes loaded from `~/.config/termde/colorschemes/`; live reload while editing a scheme; automatic fallback from truecolor to 256 or 16 colors; a picker with live preview (`:colorscheme` comes in Phase 8).
    - A token drawn over another (a tab's marks over the tab, line numbers over the gutter, a selection over the current line) takes the parents it shares with that layer from the layer, not from its own resolved style, so a scheme's backgrounds show where they are set (`findings/0030`).
    - `docs/colorschemes.md` authoring guide.

**Done when:** common languages (C#, JavaScript/TypeScript, JSON, XML and project files, C/C++, CMake, Makefile, Markdown, shell, Python) highlight correctly, and a user-written colorscheme file restyles the whole UI live.

## Phase 7: Vim Mode: Modes, Motions, and Operators
**Goal:** Vim-style modal editing that can be turned on or off at any time.
**Depends on:** Phase 4.
- `vim-mode-engine`
    - Mode state machine: Normal, Insert, Visual (character, line, block), Replace, Operator-pending, and Command-line. It translates key sequences into core commands, so Vim and standard modes share the same buffer and command layer.
    - Command grammar `[count]["register]operator[count]motion-or-text-object`; dot-repeat records the last change.
    - Each Insert-mode session is one undo step: entering Insert mode opens an `UndoHistory` transaction and leaving it completes the transaction. `u` and Ctrl-R put the cursor at the start of the changed text, from `UndoResult.Changes` (`undo-redo`).
    - Turned on or off by setting, menu (View > Vim Mode), or command. Turning it off switches to the standard key map and hides the command line.
    - The mode is a status bar segment, first at the left before the file, in the `statusbar.mode.*` tokens (`status-bar`).
    - Vim's bindings are the keymap's `Preset` layer, with `when` conditions on mode context keys that the engine keeps up to date (`vimMode`, and one for the mode); sequences such as `g g` and Insert-mode mappings such as `j k` follow the keymap's sequence rules and timeout (`docs/keymaps.md`). Counts, registers, and operator-pending input are the engine's own.
- `vim-motions`
    - `h j k l`, `w b e W B E ge`, `0 ^ $`, `gg G {n}G`, `f t F T ; ,`, `%`, `{ }`, `H M L`, `Ctrl-d/u/f/b`, `zz zt zb`.
- `vim-operators-text-objects`
    - `d c y p P x X r R J > < = ~ gu gU`; text objects `iw aw iW aW is as ip ap`, quotes, brackets, and tags.
- `vim-registers-marks-macros`
    - Unnamed, named (`a` to `z`, appending with `A` to `Z`), numbered, small-delete, black-hole, and read-only registers, with `+` and `*` mapped to the system clipboard; marks (`m`, `'`, and backtick); jump list (`Ctrl-o`/`Ctrl-i`); macros (`q`, `@`, `@@`).
- `vim-search`
    - `/` and `?` with incremental highlighting, `n N * #`, ignorecase and smartcase.
- `vim-insert-mode-keys`
    - `Ctrl-w`, `Ctrl-u`, `Ctrl-r {register}`, `Ctrl-o`, and `Ctrl-n`/`Ctrl-p` word completion (until LSP completion arrives in Phase 9).
- Testing: a table-driven compatibility suite (starting text and cursor, keys typed, expected text and cursor) covering every motion and operator.

**Done when:** the compatibility suite passes, the status bar shows the correct mode, and toggling Vim mode at runtime never loses editor state.

## Phase 8: Vim EX Command Line
**Goal:** the bottom command section and the EX commands.
**Depends on:** Phase 7.
- `ex-command-line`
    - Command line below the status bar (Vim mode only): line editing, history (up/down, filtered by prefix), tab completion of commands, file paths, buffer names, settings, and colorschemes; Vim-style error and message display.
- `ex-parser`
    - Ranges and addresses (`%`, `.`, `$`, `'<,'>`, `'a`, `/pattern/`, numbers with offsets), the `!` modifier, counts, and arguments.
- `ex-commands-core`
    - Files and buffers: `:w [file]`, `:e file`, `:e!`, `:sav`, `:wa`, `:x`, `:ls`, `:b N`, `:bn`, `:bp`, `:bd`, `:{n}` (go to line).
    - `:ls` lists `BufferManager.Buffers` with their numbers, `:b N` finds one with `TryGet`, `:bd` and `:bd!` are `Close` without and with `discardChanges`, `:e!` is `Reload`, and `:checktime` is `CheckAll` (`buffer-manager`).
    - Editing: `:s` with flags (`g i c n`), `:d`, `:y`, `:m`, `:t`/`:co`, `:>`, `:<`, `:noh`, `:undo`, `:redo`. `:g`/`:v` and `:norm` are stretch goals.
    - Settings: `:set` for supported options (`number`, `relativenumber`, `tabstop`, `shiftwidth`, `expandtab`, `wrap`, `ignorecase`, `smartcase`, `list`, and so on) and `:colorscheme name`.
- `ex-quit-semantics`
    - Implements the quit rules from the Project Design section exactly. Plain commands refuse when there are unsaved changes, as in Vim; `!` discards them:

        | Command | One buffer open | Multiple buffers open |
        |---|---|---|
        | `:q` | Close the editor | Close the current buffer |
        | `:q!` | Close the editor, discarding changes | Close the current buffer, discarding changes |
        | `:wq` | Save, then close the editor | Save, then close the current buffer |
        | `:qa` | Close the editor | Close the editor |
        | `:qa!` | Close the editor, discarding all changes | Close the editor, discarding all changes |
        | `:wqa` | Save all, then close the editor | Save all, then close the editor |
        | `:wqa!` | Save all (forcing writes where permitted), then close the editor | Same |
    - `:x` and `ZZ` (save if modified, then close) and `ZQ` (like `:q!`) follow the same one-versus-many rule.
- `ex-ide-commands`
    - Every registered IDE command can be run from the command line by a capitalized name with completion (`:Build`, `:Run`, `:Terminal`, `:Git commit`, `:Nuget`), so the whole IDE is keyboard-driven in Vim mode.

**Done when:** every listed EX command has passing tests, the quit table behaves exactly as specified, and every menu action can be performed from the command line.

## Phase 9: Language Server Protocol (LSP)
**Goal:** linting and completion from language servers installed on the system.
**Depends on:** Phases 2 and 6.
- `lsp-client-core` (new project `Termde.Lsp`)
    - JSON-RPC over stdio (evaluate StreamJsonRpc with project-owned protocol types against the OmniSharp LanguageClient library); initialize and shutdown lifecycle; capability negotiation; position-encoding negotiation (UTF-16 or UTF-8, a common source of off-by-one bugs).
    - The client is generic: it knows no language. Each server comes from a **language server definition** contributed through `ILanguageServerContributor` in `Termde.Sdk`: an id, the languages it serves, the command and arguments, root markers, settings and initialization options, install hints, and, for the few servers that need it, code for their own requests and notifications.
    - Definitions are layered like the keymap: those of extensions, then the user's, then the workspace's configuration. A setting turns a server off, and a definition with the same id replaces it, so a user can point termde at another build of a server, or another server, without code.
    - Servers are detected on `PATH`; missing ones are listed with their install hints; crashed servers restart with backoff.
    - Incremental document sync driven by `TextChange` events.
- `language-extensions`
    - The built-in language extensions, one project per language under `extensions/` (for example `Termde.Extensions.CSharp` with csharp-ls or the Roslyn language server, `Termde.Extensions.TypeScript`, `Termde.Extensions.Cpp` with clangd, `Termde.Extensions.Python` with pyright, `Termde.Extensions.Go` with gopls, and `Termde.Extensions.Rust` with rust-analyzer). Each references only `Termde.Sdk`, which an architecture test enforces, and contributes its language server definition, file type defaults, and language-specific commands.
    - They are enabled by default. Until Phase 17's loader exists the host registers them like the other contributors; from Phase 17 they load from termde's own extensions folder like any plugin, and can be disabled or replaced the same way.
- `lsp-diagnostics`
    - Gutter signs, colored underlines, the message for the cursor position, a Problems list in the bottom panel with jump-to-location, and error and warning counts in the status bar.
- `lsp-completion`
    - Completion popup triggered while typing and by Tab or Ctrl+Space (configurable), fuzzy filtering, documentation preview, snippets inserted as plain text at first, and auto-import edits.
- `lsp-navigation`
    - Hover, signature help, go to definition, declaration, and implementation, find references (pick list), rename symbol, format document or selection (and format on save), code actions, and a document symbol outline. Vim defaults: `K`, `gd`, `gr`, `]d`/`[d`.
- `lsp-semantic-tokens`
    - Optional semantic highlighting layered over the TextMate tokens.

**Done when:** a C# project and a TypeScript project both get live diagnostics and completion from their installed servers through the built-in C# and TypeScript extensions, a missing server falls back cleanly to syntax highlighting only, and turning a language extension off, or replacing its server in `config.toml`, takes effect without code changes.

## Phase 10: Version Control (Git)
**Goal:** the VCS view and branch awareness throughout the UI.
**Depends on:** Phases 3 and 5.
- `vcs-provider-git` (new project `Termde.Vcs.Git`)
    - An `IVersionControlProvider` interface with a git implementation that runs the `git` CLI with machine-readable output (`status --porcelain=v2`, custom `log` formats). Recommended over LibGit2Sharp: no native dependency, complete feature coverage, and it honors the user's git configuration, hooks, credential helpers, and commit signing.
    - Watches the repository to stay current: branch name in the status bar (a segment at the left, after the mode and before the file; `status-bar`), file tree decorations (modified, added, untracked, ignored), and change signs in the editor gutter.
    - Credentials: git runs without a terminal (`findings/0015`), so it cannot prompt for a user name, password, or passphrase. termde sets `GIT_ASKPASS` and `SSH_ASKPASS` (with `SSH_ASKPASS_REQUIRE=force`) to a small helper that asks through termde's own prompt, and `GIT_TERMINAL_PROMPT=0`; credential helpers configured by the user keep working.
- `vcs-view-commit`
    - Changed files grouped as staged and unstaged, stage and unstage per file or all, discard changes (with confirmation), and a unified or side-by-side diff viewer.
    - Commit title field, commit message field, and Commit action (with an amend option); hook output is shown when a commit fails.
- `vcs-history-view`
    - Commit graph for the current branch (lane layout, loaded in pages for long histories). Commit details: hash, author, date, full message, changed files, and the diff of each file.
- `vcs-branches`
    - Create a branch from the current commit, create a branch based on another branch (pick list of local and remote branches), and switch branches with a warning about uncommitted changes.

**Done when:** the full cycle (edit, review the diff, stage, write the title and message, commit, see it in the history, create a branch from another branch) works without leaving the editor.

## Phase 11: Project Systems and Project Layout View
**Goal:** understand project files and show project structure.
**Depends on:** Phase 5.
- `project-system-core`
    - An `IProjectSystemProvider` interface: detect project files in the workspace, load a project model (projects, target frameworks or targets, references, dependencies, scripts), and publish capabilities (`dotnet`, `node`, `cmake`, and so on) that decide which icon bar buttons, menus, and commands appear.
- `dotnet-project-system` (new project `Termde.Projects.Dotnet`)
    - `.sln` and `.slnx` through Microsoft's `Microsoft.VisualStudio.SolutionPersistence` library, which reads and writes both formats. `.csproj` and `.fsproj` read as XML, with evaluated values from `dotnet msbuild -getProperty`/`-getItem` when needed. Central Package Management (`Directory.Packages.props`) aware.
- `node-project-system` (new project `Termde.Projects.Node`)
    - `package.json` (scripts, dependencies, dev dependencies, workspaces) and lockfile detection to pick npm, yarn, or pnpm.
- `native-project-detection`
    - Detection and basic models for `Makefile`, `CMakeLists.txt` with `CMakePresets.json`, `build.ninja`, and Gradle (`settings.gradle[.kts]`, `build.gradle[.kts]`, `gradlew`). Feeds Phase 12.
- `project-layout-view`
    - Icon bar view shown only when a project file is loaded: solution, projects, dependencies, packages, project references, target frameworks, and output type; npm scripts for Node.js projects (runnable after Phase 12); add or remove projects in a .NET solution.

**Done when:** opening this repository's own `Termde.slnx` shows its projects and packages in the project layout view, and the NuGet and NPM buttons appear only for matching project types.

## Phase 12: Build Systems, Tasks, and Run Configurations
**Goal:** build and run any supported project from inside the editor.
**Depends on:** Phase 11.
- `task-runner-output` (new project `Termde.Build`)
    - Runs build and run tasks through the process service, streaming output to an Output panel (ANSI colors kept), with cancellation, exit status, elapsed time, and concurrent tasks.
    - Programs whose output is redirected usually turn colors off. Keep them on with the common variables (`FORCE_COLOR`, `CLICOLOR_FORCE`, and for .NET `DOTNET_SYSTEM_CONSOLE_ALLOW_ANSI_COLOR_REDIRECTION`), or run a task in a pseudo-terminal (Phase 14) when it needs one.
    - Sample projects for each build system under `tests/fixtures/` for integration tests.
- `build-system-providers`
    - An `IBuildSystemProvider` interface with implementations for Make (target discovery), CMake (configure presets, build directory, build and clean), Ninja (`ninja -t targets`), dotnet (build, rebuild, clean, test, and publish per project or solution), and Gradle (prefers `./gradlew`; task list cached).
    - Build menu, key bindings, and a Vim `:make`-style command.
- `problem-matchers`
    - Turn compiler output into Problems entries with jump-to-location for MSBuild/dotnet, GCC/Clang, CMake, javac/Kotlin/Gradle, and tsc/ESLint, plus user-defined regex matchers in configuration. Vim quickfix-style navigation (`:copen`, `:cn`, `:cp`).
- `run-configurations`
    - `.termde/run.toml` holds named configurations, similar to VS Code's `launch.json` or IntelliJ run configurations: type (dotnet, node, npm script, make target, CMake target, Gradle task, or shell command), program or project, arguments, working directory, environment variables, and a pre-launch build task.
    - Suggested configurations generated from detected projects, a create and edit view with validation, an active-configuration selector, and Run (with or without building first) from the menu, a key binding, or `:Run`.

**Done when:** each of the five build systems builds its sample project from the editor with errors listed in Problems, and a run configuration launches this repository's own app.

## Phase 13: Package Managers: NuGet and NPM
**Goal:** manage dependencies without leaving the editor.
**Depends on:** Phases 11 and 12.
- `package-manager-framework`
    - One shared view used by both providers: search box, results with versions, description, and download counts, an Installed tab, an Updates tab, a version picker with a prerelease toggle, and progress and errors in the Output panel.
- `nuget-manager`
    - Icon bar button visible only for .NET workspaces. Uses the `dotnet` CLI with JSON output where available: `dotnet package search`, `dotnet package list` (with `--outdated`), `dotnet package add`, `dotnet package update`, and `dotnet package remove`. Target project selection in multi-project solutions; respects `nuget.config` sources and Central Package Management.
- `npm-manager`
    - Icon bar button visible only for Node.js workspaces. Uses `npm search --json`, `npm ls --json --depth=0`, `npm outdated --json`, `npm install`, `npm update`, and `npm uninstall`; choice of dependency or dev dependency; package selection in npm workspaces (monorepos). Yarn and pnpm can follow later through the same provider interface.

**Done when:** a package can be searched for, installed, updated, and removed in both a .NET and a Node.js sample project, with project files changed exactly as the CLI tools would change them.

## Phase 14: Integrated Terminal
**Goal:** a terminal modal opened with a key binding.
**Depends on:** Phase 3.
- `pty-abstraction` (new project `Termde.Terminal`)
    - A pseudo-terminal behind the platform services: `openpty`/`forkpty` through P/Invoke for Linux in this phase (macOS reuses it in Phase 16), and ConPTY for Windows in Phase 15. Evaluate existing .NET PTY libraries before writing our own. Resizes are passed to the shell; process exit is handled.
- `terminal-emulator`
    - VT/xterm escape-sequence parser and screen model: cursor movement, SGR colors (16, 256, truecolor), alternate screen, scroll regions, scrollback, bracketed paste, and mouse passthrough. This is the highest-effort item in the plan, so evaluate existing .NET emulator code (for example the XtermSharp project on GitHub) before building from scratch.
- `terminal-modal`
    - Modal overlay opened and hidden with a configurable key binding or `:Terminal`. It keeps running while hidden, starts in the workspace root with `$SHELL` (configurable), uses the colorscheme's ANSI palette, and has a reserved key chord that returns focus to the editor. Multiple terminal sessions are optional.

**Done when:** interactive programs (`vim`, `htop`, the `git log` pager) work correctly inside the terminal modal, and resizing the editor resizes the terminal.

## Phase 15: Windows Support
**Goal:** every feature from Phases 0 to 14 works on Windows, with Windows Terminal as the primary terminal.
**Depends on:** Phase 14.
- `windows-console-io`
    - Console setup through `SetConsoleMode` (virtual terminal input and output, UTF-8 code page) so keys, mouse, resize, and bracketed paste arrive as the same VT sequences the Linux input parser already handles. Console modes are restored on every exit path.
    - Windows Terminal is fully supported; the legacy console host is best-effort.
    - Start with the Phase 0 spike's checks in Windows Terminal if they have not been done yet (`spikes/README.md`): the spike's Windows code (`SetConsoleMode`, `ReadConsoleInputW`) builds but has never run.
    - Character fields in native structs are declared as `ushort`, because `LibraryImport` cannot pass a struct with a `char` field (`findings/0010`).
- `windows-platform-services`
    - Directories: configuration in `%APPDATA%\termde`, state and logs in `%LOCALAPPDATA%\termde`.
    - Win32 clipboard provider, deletion to the Recycle Bin, and file system differences: drive letters, `\` separators, case-insensitive paths, long paths, and saving files that another process holds open.
    - CRLF as the default line ending for new files on Windows (configurable; `.editorconfig` still wins).
- `windows-process-launching`
    - Executable lookup through `PATH` and `PATHEXT`, because many tools are `.cmd` or `.bat` shims (`npm.cmd`, `gradlew.bat`, and language servers installed with npm). `PathExecutableLocator` already tries `PATHEXT` (Phase 1); verify it on Windows. cmd.exe parses the arguments of `.cmd` and `.bat` files by its own rules, so arguments passed to them need cmd's escaping (the 2024 "BatBadBut" vulnerabilities).
    - Default shell for tasks and the terminal: PowerShell 7 (`pwsh`) when installed, otherwise Windows PowerShell; configurable, including `cmd`.
    - Cancelling a task ends its whole process tree (Windows job objects).
- `windows-pty`
    - ConPTY implementation of the pseudo-terminal interface from Phase 14, with resizing and exit handling.
- `windows-toolchains`
    - Build systems on Windows: dotnet, CMake with Visual Studio or Ninja generators, Ninja, Gradle through `gradlew.bat`, and Make when MSYS2 or MinGW provides it. A problem matcher for MSVC (`cl.exe`) errors.
- `windows-release`
    - The full test suite, including integration tests, runs on Windows in CI; `win-x64` and `win-arm64` builds.
    - A manual checklist covering the M3 feature set in `docs/platform-checklist.md`, reused for macOS in Phase 16.

**Done when:** the full test suite passes on Windows, and the manual checklist passes in Windows Terminal.

## Phase 16: macOS Support
**Goal:** every feature works on macOS. macOS shares most Unix code with Linux, so this phase is smaller than Phase 15.
**Depends on:** Phase 15.
- `macos-terminal-io`
    - Keyboard behavior in Terminal.app and iTerm2: Alt bindings need the terminal's "Option as Meta" setting (documented), and the Command key is not passed to terminal applications, so every default binding stays Ctrl- or Alt-based. Color-depth fallback where truecolor is unavailable.
- `macos-platform-services`
    - Directories: `~/.config/termde` and `~/.local/state/termde`, honoring XDG variables when set, as Neovim and other terminal editors do on macOS.
    - Clipboard through `pbcopy`/`pbpaste`, deletion to the Trash, and case-insensitive (case-preserving) file systems. Until then macOS gets the in-memory clipboard and a trash that refuses (`UnavailableTrash`), so deleting offers permanent deletion.
- `macos-pty-toolchains`
    - Verify the Unix pseudo-terminal code from Phase 14 on macOS, with `zsh` as the default shell. Toolchains: Xcode command line tools (Clang, Make), CMake, Ninja, and Gradle, including tools installed through Homebrew.
- `macos-release`
    - The full test suite runs on macOS in CI; `osx-arm64` and `osx-x64` builds, code signed and notarized for direct downloads.

**Done when:** the full test suite passes on macOS, and the manual checklist passes in Terminal.app and iTerm2.

## Phase 17: Plugin and Extension System
**Goal:** let users extend the IDE with the same power as the built-in features.
**Depends on:** Phases 1 to 14 (a settled internal API).
- `plugin-sdk`
    - Stabilize `Termde.Sdk` as a versioned NuGet package covering commands, key maps, menus, status bar segments, icon bar and side panel views, dialogs, file types and grammars, colorschemes, language server definitions, project, build, and package providers, and core events. Semantic versioning with an API compatibility check in CI.
- `plugin-loader`
    - Plugin folders with a `plugin.toml` manifest (id, name, version, supported Termde API range, entry assembly, declared contributions), loaded into isolated, unloadable `AssemblyLoadContext`s. Enable and disable without restarting where possible; a failing plugin is disabled and reported instead of crashing the editor.
    - Declarative extensions (colorschemes, key maps, grammars, snippets, language server definitions) need no code.
    - termde's built-in extensions (the Phase 9 language extensions) load the same way, from the application's own extensions folder, and are listed, disabled, and replaced like any other plugin.
    - Plugins run with the user's full permissions, so a trust prompt appears before a plugin first runs.
- `vscode-packages`
    - Read the declarative parts of VS Code extension packages (`.vsix` files, which are zip archives), from a local file or from the Open VSX registry: languages and their `language-configuration.json`, TextMate grammars (Phase 6 uses the same layout), snippets, and color themes, mapped to colorscheme scopes and UI keys where a mapping exists. A package's code is never run, so the parts it adds in JavaScript, including any language server it starts, are not available; the manager view says so for each package.
    - Packages come from Open VSX or local files, not the Visual Studio Marketplace, whose terms allow its extensions only in Microsoft's products (see Decisions).
- `plugin-manager-view`
    - List installed plugins, enable or disable them, and see their errors and contributions; install from a local folder or archive (a remote registry could come later).
- `plugin-template`
    - A `dotnet new` template, a sample plugin, and a `docs/plugins.md` authoring guide.

**Done when:** a sample plugin built only against the published SDK adds a command, a key binding, a status bar segment, and a side panel view, and can be disabled at runtime; a built-in language extension can be disabled from the manager view; and a VS Code extension package from Open VSX adds a language with its grammar and snippets.

## Phase 18: Client/Server Architecture
**Goal:** run the core as a server so users can build their own frontends.
**Depends on:** Phase 1 (frontend boundary). Scheduled after Phase 17 so the protocol can later carry out-of-process plugins written in any language.
- `protocol-definition` (new project `Termde.Protocol`)
    - JSON-RPC 2.0 messages carrying the Phase 1 view-model updates and input events. Semantic UI state (layout, panes, viewport lines with style spans, cursor, status segments, menus, dialogs) rather than raw terminal cells, so graphical frontends are possible. Protocol versioning and capability negotiation.
- `headless-server` (new project `Termde.Server`)
    - `termde --server` over stdio, a Unix domain socket, or a named pipe (TCP only on localhost with an access token); session lifecycle; optionally several clients attached to one session.
- `tui-client-transport`
    - The built-in TUI speaks the protocol too: over an in-process transport by default (no overhead), or to a separate server with `termde --connect`.
- `protocol-docs-sample-client`
    - `docs/protocol.md` and a minimal sample client (for example a read-only console viewer) proving a third-party frontend works.

**Done when:** the TUI behaves identically in-process and against a separate server process, and the sample client can attach to a running session.

## Phase 19: Polish, Performance, Documentation, and Release
**Goal:** a reliable 1.0 release.
**Depends on:** all previous phases.
- `performance-pass`
    - Profile startup, typing latency, scrolling, and large files and workspaces; set budgets (for example startup under 300 ms and keystroke-to-screen under 16 ms) and add benchmarks that guard them.
    - Scrolling output: Spectre.Tui rewrites nearly the whole screen on a one-line scroll (about 12 KB at 120×40). If remote use (SSH, Phase 18) needs it, scroll the editor region with terminal scroll regions before drawing (`findings/0009`).
    - Startup: building the .NET Generic Host takes about 90 ms of JIT compilation (first output 160 to 200 ms after launch in `application-host`; 116 to 135 ms with ReadyToRun). Options, cheapest first: ReadyToRun builds, a first frame drawn before the host is built, or the plain DI container without the Generic Host (`findings/0014`).
- `help-system`
    - `:help` and a Help menu with a searchable key binding reference, a command list, and links into `docs/`.
- `documentation`
    - User guide, configuration reference, key binding reference (standard and Vim), and the colorscheme, plugin, and protocol guides; README brought fully up to date.
- `packaging-release`
    - Distribution as a `dotnet tool` and as self-contained single-file builds for Linux, Windows, and macOS on x64 and Arm64 (ReadyToRun for faster startup). Native AOT conflicts with loading plugins at runtime, so consider an AOT build only if startup time requires it. Versioning, changelog, and a release workflow.

**Done when:** release builds install and run on clean Linux, Windows, and macOS machines, and the documentation covers every feature.

# Decisions
## Decided
- **Target platforms** (2026-12-06): Linux, Windows, and macOS, in that order of priority. Phases 0 to 14 target Linux; Phases 15 and 16 add Windows and macOS.
- **Command palette** (2026-12-06): added to Phase 4 on Ctrl+P. Ctrl+Shift+P was the alternative, but most terminals cannot tell it apart from Ctrl+P, and Windows Terminal uses it for its own command palette.
- **Spectre.Tui** (2026-12-07; confirmed on Linux by the automated checks and WezTerm; checks in other terminals deferred, see Phase 0): go. termde uses the `Spectre.Tui` package for rendering, layout, widgets, and text widths, behind `Termde.Tui`, with the version pinned. `Spectre.Tui.App` is not used (`findings/0003`).
- **Input handling** (2026-12-07): termde's own raw-mode reader and VT input parser, with optional kitty keyboard protocol support (Phase 1 `input-pipeline`; `findings/0004`).
- **Event loop** (2026-12-07): termde's own on-demand loop drives Spectre.Tui's renderer, drawing only when something changed (Phase 1 `frontend-boundary`; `findings/0005`).
- **Frontend boundary** (2026-12-09; the layout moved into the core in Phase 3 `application-layout`): the core owns what is shown, as immutable, versioned snapshots of semantic state (the window's regions laid out in cells, visible lines with style tokens, status segments, notifications), and a frontend only draws them and reports back the window's size and the mouse. The alternative, frontends reading the core's live objects, would tie them to the core's thread and process; snapshots let the terminal frontend draw without locks and let Phase 18 send the same data, or its differences, over a connection. Style tokens, not colors, keep themes (Phase 3 and 6) in one place for every frontend. The frontend first laid the window out and reported each region's size; the core now does it, as Neovim's core owns the grid it sends to every UI, so paging, the lines a view shows, clamping panels to the window, and dragging a border are worked out once, not in each frontend, and a mouse event needs only its cell (`docs/workbench.md`).
- **Threading** (2026-12-08): the editor's state belongs to the frontend's loop thread. Commands started from the loop run on it, and the loop's synchronization context brings asynchronous commands back to it after each await; code that only does I/O (the process runner) may leave it with `ConfigureAwait(false)`. Services that other threads use (the event bus, context keys, the command registry, notifications) are thread-safe. Phase 18 runs the core behind a transport and keeps the same rule on the server's loop (`docs/commands.md`).
- **Key sequences** (2026-12-08): a sequence that cannot continue runs its longest bound beginning and replays the keys after it, as Vim does with mappings. Without a bound beginning, a sequence that started with Ctrl, Alt, or Super is dropped as a whole, like VS Code's chords (`ctrl+k x` must not type `x`), and one that started with a plain key reports its first key as unbound and replays the rest, so Vim's Insert-mode `j k` does not swallow typed text. Sequences end after a one-second timeout, as Vim's `timeoutlen` (VS Code waits indefinitely), and the timeout can be set or turned off (`docs/keymaps.md`).
- **Configuration format** (2026-12-09; the recommendation, taken when `configuration-system` began): TOML, read with Tomlyn (2.11.1, pinned), which gives the line and column of every key and error. Comments, readable nesting, and arrays of tables (`[[keys.bindings]]`) suit hand-edited files; YAML (indentation-sensitive) and JSON with comments (no standard, noisy quoting) were the alternatives. Colorschemes (Phase 6) and workspaces (Phase 5) use TOML too.
- **Settings** (2026-12-09): typed setting definitions (`Setting<T>`) read through `ISettings`, rather than options classes bound by Microsoft.Extensions.Configuration. Each setting carries its key, default, description, and check, so every value is checked with its line, misspelled keys get a suggestion, values change per key on reload, and the configuration reference can be generated from the definitions; configuration binding loses line numbers and turns wrong types into defaults or exceptions. Keys are kebab-case in sections (`keys.sequence-timeout`), like most TOML-configured tools.
- **Language support as extensions** (2026-12-09): termde's language server client is generic, and every language's server comes from a language server definition, contributed by a built-in extension that is enabled by default (Phase 9 `language-extensions`) and that the user can turn off or replace by configuration or another extension. Decided before Phase 9 so the client never learns about a specific language; splitting it out afterwards would cost more. VS Code extensions are used for their declarative parts only (Phase 17 `vscode-packages`): their languages, grammars, snippets, and themes are data, but their language servers are started by JavaScript through the VS Code API, and running that would need a Node.js extension host reimplementing a large and monthly-changing part of that API, as Eclipse Theia does. That is larger than Phase 9 itself, duplicates termde's own client, and would still not reach several of the most useful language extensions (Pylance, C# Dev Kit, the C/C++ extension's binaries, the .NET debugger), which are licensed only for Microsoft's products. The Visual Studio Marketplace's terms allow its extensions only in Microsoft's products too, so packages come from Open VSX or local files. Running VS Code extension code is listed under Candidate Additions, not planned.
- **External programs** (2026-12-08): every external program runs through `IProcessRunner` with its streams redirected and, on Linux, through `setsid` without a controlling terminal, so it can never draw on termde's screen or read its keys. Programs that need to ask the user something go through termde's own prompts: askpass helpers for git and ssh (Phase 10), the integrated terminal for interactive programs (Phase 14) (`findings/0015`).
- **Line endings in buffers** (2026-12-09): buffers store every line ending as `"\n"`. `"\r\n"`, `"\r"`, and `"\n"` all end lines when text is loaded or inserted, which is what language servers count, so line numbers always agree with theirs. The file's most common ending is remembered and written back on save, so files with one kind of ending round-trip byte for byte; a file with mixed endings is changed to its most common one when loaded, as VS Code does, and the user is told. Keeping each line's own ending would round-trip mixed files too, but every edit and lookup would have to handle `"\r\n"` pairs split between pieces, and the stored text would no longer be what language servers, search, and copy see (`docs/text.md`).
- **Character widths** (2026-12-09): the core measures characters in terminal cells with the Wcwidth library at the version Spectre.Tui compiles in, and splits grapheme clusters as Spectre.Tui does (.NET's UAX #29 segmentation), so the core's columns and the renderer's cells always agree; `CellWidthAgreementTests` draws text with Spectre.Tui to check it, and the two libraries are updated together. Terminals differ among themselves on some emoji sequences and on characters of ambiguous width; termde follows Wcwidth rather than guessing per terminal.
- **Cursors and selections** (2026-12-09): a cursor is an offset between grapheme clusters, and one model serves both editing styles: Vim's cursor on a character is the offset before it, and Vim's Visual modes cover the character under the cursor too (inclusive spans), where standard editing covers only the text between the ends. Editors hold a set of selections with a primary from the start, merged as VS Code merges them, so multiple cursors need no second model later.
- **File encodings** (2026-12-09): files are decoded strictly in the encoding a byte order mark, `.editorconfig`, the `files.encoding` setting, or detection gives, and a file not valid in it is read in a fallback that gives every byte a character, Windows-1252 by default, so any file saves back unchanged. Detection only tells UTF-8, UTF-16 without a mark, and binary apart, rather than guessing code pages from letter statistics as chardet does: guesses are often wrong on short files and silently pick a different encoding each time, while UTF-8 covers most files today and the others can be chosen in `.editorconfig` or with Reopen with Encoding (Phase 4 `file-commands`). Windows-1252 rather than ISO-8859-1 as the fallback: both keep every byte, but Windows-1252 shows the curly quotes, dashes, and euro sign that legacy Windows files hold, where ISO-8859-1 shows control characters, and HTML5 reads `latin1` labels as Windows-1252 for the same reason.
- **Saving files** (2026-12-09): a save writes a temporary file and renames it over the old one, so a crash, a full disk, or a failed write never leaves half a file. It writes in place when renaming would lose something, much as Vim's `backupcopy=auto` decides (other hard links, an owner the user cannot set, and a folder they cannot write), and refuses read-only files, which a rename would get around. A save refuses a file changed on disk since it was read unless told to overwrite, and the history's save point is the snapshot written, not the text when the save ends. `.editorconfig` wins over the file settings, as the project's choice. `insert_final_newline = false` leaves a final line break alone: the specification says `false` ensures there is none, but editors' plugins differ on it, and removing the line break from a file that has one changes its last line without the user seeing why.
- **Files changed on disk** (2026-12-09): a buffer without unsaved changes is reloaded at once when its file changes on disk, as VS Code does and Vim's `autoread` does, and the reload can be undone; a buffer with unsaved changes is never changed behind the user's back, but marked so they choose between the file's text and theirs, and a save refuses to overwrite until they do. A deleted file's buffer stays open and becomes modified, so closing or quitting asks, rather than closing on its own and losing the text. Buffers are numbered for good, as in Vim, so `:b 3` always means the same buffer, and a file opened through a symbolic link is the buffer of the file it leads to.
- **Theme tokens** (2026-12-09): a theme token names a part of the interface (`statusbar`, `tabs.active`) and holds a whole style, foreground, background, and attributes, rather than one color per key as VS Code's theme colors do (`statusBar.background`, `statusBar.foreground`): half the keys, and bold and reverse video, which terminal interfaces lean on, are part of the theme. Tokens inherit from the token their name extends, as TextMate scopes do, so a colorscheme that sets `statusbar` restyles every part of the status bar, and plugins' tokens look right in schemes written before them. The default theme uses only the terminal's own default and 16 palette colors, so termde matches the user's terminal, light or dark, until they choose a colorscheme (`docs/themes.md`).
- **Icon style** (2026-12-10; the recommendation, taken when `icon-bar` began): plain Unicode symbols by default, with Nerd Font glyphs and ASCII letters as the other values of the setting `workbench.icon-style`. Nerd Font glyphs look right only when the terminal's font, or its fallback, is a monospaced Nerd Font, which termde cannot detect; with another fallback they are drawn small and unevenly (`findings/0012`), while most monospaced fonts have the Unicode symbols chosen (`findings/0028`). Users with a Nerd Font set one line (`docs/workbench.md`).
- **Undo** (2026-12-09): one linear history per buffer, shared by its editors, that records every edit the buffer reports, so edits from anywhere can be undone; transactions and merge keys group edits into steps. Undo and redo put back the trees of earlier snapshots instead of applying inverse edits, and report only the ranges that differ. Vim's undo branches (`g-`, `g+`, `:earlier`, `:later`) are not planned: an edit after an undo drops the steps that could have been redone, as in VS Code.
- **Ctrl+Left/Right** (2026-12-10; the recommendation, taken when `buffer-tabs` began): Ctrl+Left and Ctrl+Right cycle the editor area's tabs while it has the focus, as the design asks (`tabs.previous` and `tabs.next`), and both can be rebound. Word-wise movement and selection get other defaults in Phase 4 `standard-keymap`: keys that need neither Alt, which tiling window managers take, nor Ctrl+Shift, which WezTerm takes for its panes (`findings/0011`).

## Open
The phases assume the recommendations below. Confirm or change each before the phase that needs it.
1. **Syntax highlighting engine** (Phase 6): TextMateSharp (recommended: mature .NET library, large set of existing grammars) or tree-sitter (structural parsing, but native parser libraries for every language and platform).
2. **Git access** (Phase 10): the git CLI (recommended) or LibGit2Sharp.
3. **Plugin model** (Phase 17): in-process .NET assemblies first (recommended), with out-of-process plugins over the Phase 18 protocol later.

# Risks
- Spectre.Tui is pre-1.0 and explicitly unstable: keep it inside `Termde.Tui`, pin its version, and record breaking changes in `findings/`. termde depends only on its rendering core (renderer, layout, widgets), not on Spectre.Tui.App, which limits what an upgrade can break.
- Terminals disagree on the width of some characters (emoji sequences, symbols, Nerd Font glyphs). When termde and the terminal disagree, that row is drawn out of line: checked with the spike's width table, and the icon style setting offers plain Unicode and ASCII.
- Terminals differ in what keys they report (Ctrl+Shift chords, Ctrl+S flow control, Esc delay), and window managers and terminals keep some chords for themselves: the Phase 0 spike settled the input design, default bindings avoid Alt and Ctrl+Shift chords, and the kitty keyboard protocol is optional (`findings/0003`, `findings/0011`).
- The Vim engine and the terminal emulator are the largest pieces of work: reuse existing code where possible and drive both with compatibility test suites.
- Language servers vary in behavior and position encoding: keep integration tests per supported server.
- A folder's `.termde/settings.toml` applies when termde opens the folder and can bind keys; once keys can run tasks (Phase 12), opening a cloned repository could bind a key to run its code. Phase 5 `workspaces` adds workspace trust before that, and the configuration guide warns about it until then.
- Windows and macOS arrive after the Linux feature set, so Linux-only assumptions could creep in: the Phase 1 platform services and Windows CI from Phase 0 keep them out, and the Phase 0 spike's Windows Terminal checks (deferred) run as soon as a Windows machine is available, at the latest at the start of Phase 15.

# Candidate Additions
Common IDE features that are not in the design above and are not scheduled; listed for consideration later:
- Fuzzy "go to file" (could be a mode of the command palette) and workspace-wide search and replace.
- Split editor panes (Vim `:sp`, `:vs`, `Ctrl-w` commands).
- Debugging through the Debug Adapter Protocol, building on run configurations.
- Snippets, multiple cursors, and code folding.
- A built-in key inspector (like the spike's `keys` mode) that shows what the terminal sends for each key, so users can see why a binding does not work in their setup.
- A language server installer: a registry of servers with their install recipes (npm, pip, cargo, go, or a GitHub release), such as the one mason.nvim uses for Neovim, so a missing server can be installed from termde into its own data folder and picked up by the language server definitions. Check the registry's license before reusing it. This gives most of what downloading VS Code extensions would, without running their code.
- Running VS Code extensions' code, mainly to reuse the language servers they start: a Node.js extension host implementing the parts of the VS Code API that `vscode-languageclient` and the extensions call (workspace, windows, language feature providers, commands, configuration, status bar, progress), connected over the Phase 18 protocol, with each registered provider mapped back to termde's features. Very large, needs Node.js, follows VS Code's monthly API changes, and cannot use extensions licensed only for Microsoft's products. Not planned (see Decisions, Language support as extensions); webviews, custom editors, and notebooks cannot work in a terminal at all.

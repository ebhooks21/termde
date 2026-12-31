# Language servers
A language server is a program that knows a language: it finds mistakes, completes names, and goes to definitions. termde talks to the servers installed on your system with the Language Server Protocol (LSP) 3.17. termde starts them, keeps your files' text the same in them, shows the problems they find, completes what you type, finds the way around your code, and colors names as what they are.

## The languages built in
Open a file of one of these languages, and its server starts if it is installed. There is nothing to configure.

| Language | Server (its id) | To install it |
|---|---|---|
| C and C++ | clangd (`clangd`) | Your system's package: `clangd`, `clang`, or `clang-tools` |
| C# | Microsoft's Roslyn server (`roslyn-language-server`) | `dotnet tool install --global roslyn-language-server --prerelease` |
| Go | gopls (`gopls`) | `go install golang.org/x/tools/gopls@latest` |
| Python | Pyright (`pyright`) | `npm install --global pyright` |
| Rust | rust-analyzer (`rust-analyzer`) | `rustup component add rust-analyzer` |
| TypeScript and JavaScript | typescript-language-server (`typescript-language-server`) | `npm install --global typescript-language-server typescript` |

The program must be in `PATH`: .NET puts its tools in `~/.dotnet/tools`, and Go in `~/go/bin`. termde never installs anything itself.

- **C and C++:** clangd learns how your files are compiled from a `compile_commands.json`, which CMake writes with `-DCMAKE_EXPORT_COMPILE_COMMANDS=ON`, or from a `compile_flags.txt`. **Switch Between Header and Source** in the command palette (`:Cpp switchHeaderSource`) opens the other file of the pair.
- **Python:** Pyright uses the `python` in `PATH`. Start termde with your virtual environment active, or name it in `pyproject.toml` or `pyrightconfig.json` (`venvPath` and `venv`).
- **Rust:** **Open Cargo.toml** (`:Rust openCargoToml`) opens that of the crate the file is in, and **Reload the Cargo Workspace** (`:Rust reloadWorkspace`) has the server read the project again.
- **C#:** csharp-ls works too, in place of Roslyn's. Its newest version needs the newest .NET SDK. To use it:

    ```toml
    [language-servers.roslyn-language-server]
    name = "csharp-ls"
    command = "csharp-ls"
    arguments = []
    ```

Each language is an extension, which a setting turns off with its server and commands: `extensions.cpp.enabled`, `extensions.csharp.enabled`, `extensions.go.enabled`, `extensions.python.enabled`, `extensions.rust.enabled`, and `extensions.typescript.enabled`. The language's colors, indentation, and file type stay.

## The problems they find
Problems show as you type, without a save, though some servers run a compiler that reads the saved file: rust-analyzer finds most errors only when you save.

```
     │ b.py ×  a.py ×
     │    1 good = 1
     │●   2   odd = 2; bad
     │─ Problems ──────────────────────────────────
     │▾ b.py (2)
     │    ▲ 2:3  odd is not a name [demo]
     │    ● 2:12  bad is not a name [demo]
 b.py │ ● bad is not a name [demo]    ● 2 │ ▲ 1 │ 2:12
```

- **In the text:** a line in the problem's color under it. Code with no use, such as an import nothing uses, is dim, and deprecated names are struck through. The line has its color in terminals with exact colors (`COLORTERM=truecolor`); in others it has the text's.
- **In the gutter:** the sign of the line's worst problem: `●` for an error, `▲` a warning, `■` information, and `·` a hint. With `workbench.icon-style = "ascii"` they are `E`, `W`, `I`, and `H`.
- **In the status bar:** the problem at the cursor, or else the worst on its line, and how many errors and warnings there are in all files.
- **In the Problems list,** in the bottom panel: every error, warning, and piece of information, by file. Hints are only in the text. Enter or a click goes to the place.

| Command | Keys | What it does |
|---|---|---|
| `problems.show` | `ctrl+k m`, View > Problems, `:Problems` in Vim mode | Shows the list |
| `problems.next`, `problems.previous` | `f8`, `shift+f8`; in Vim mode also `] d`, `[ d` | Goes to the next or previous problem, on through the other files and around |
| `problems.showMessage` | `ctrl+k i` | Shows the whole message at the cursor, for those too long for the status bar |

Most servers find problems only in the files that are open. Closing a file takes its problems away, and so does its server when it stops. The colors are theme tokens, `editor.diagnostic.*` ([themes.md](themes.md#tokens)).

## Completing what you type
A list of what can come next opens as you type a word, or a character such as the `.` before a member's name:

```
     │    4 text.Appe
     │         ┌───────────────────────────┐┌──────────────────────────────┐
     │         │ ƒ Append                  ││ StringBuilder Append(...)    │
     │         │ ƒ AppendFormat            ││                              │
     │         │ ƒ AppendLine              ││ Appends a copy of the text.  │
     │         └───────────────────────────┘└──────────────────────────────┘
```

Type on to narrow it: the letters may be anywhere in the name, as `sb` in `StringBuilder`, but the first must start one of its words. The box beside the list has the declaration and documentation of the selected item. Its import or `#include` is added with it, a moment later if the server takes long to say which, and one undo takes both back. With several cursors, each one after the same text gets the item.

| Keys | What they do |
|---|---|
| `ctrl+space` | Show the list, at any place |
| `tab` right after a word, a `.`, a `::`, or a `->` | Show the list; elsewhere Tab indents |
| `down`, `up`, `pagedown`, `pageup`, the wheel | Go through it; in Vim mode also `ctrl+n` and `ctrl+p` |
| `tab`, `enter`, a click | Put the selected item in the text; in Vim mode also `ctrl+y`. Enter starts a new line when the word is whole already |
| `escape` | Close it until the next word; in Vim mode `ctrl+e`, as Escape goes to Normal mode |

Three settings change this, for a [file type](file-types.md) too: `editor.auto-complete` (`false`: only on request), `editor.tab-completes` (`false`: Tab only indents while the list is closed), and `editor.enter-completes` (`false`: Enter always starts a new line). The keys are bindings like any other: the commands are `completion.show`, `completion.accept`, `completion.close`, `completion.next`, `completion.previous`, `completion.nextPage`, and `completion.previousPage`, with the conditions `completionOpen`, `completionTakesEnter`, and `completionAtWord` ([workbench.md](workbench.md#context-keys)).

Nothing opens by itself in comments and strings, except after a character the server asks for, such as the `/` of a path. A file without a running server has no list. Code to fill in (snippets) is put in as plain text, and the members C# offers after `override` put in only their names.

## Finding your way and changing code
With the cursor on a name:

| Keys | In Vim mode also | What they do |
|---|---|---|
| `ctrl+k h` | `K` | Show what it is: its declaration and documentation, and the problem there. `pagedown` and `pageup` scroll it, in Vim mode also `ctrl+f` and `ctrl+b`; Escape or moving the cursor closes it |
| `f12` | `g d` | Go to its definition |
| | `g D` | Go to its declaration, such as in a C header |
| | `g y` | Go to the definition of its type |
| `ctrl+f12` | | Go to its implementation |
| `shift+f12` | `g r` | List where it is used, with the code around the one selected; Enter goes there |
| `ctrl+k b`, `ctrl+k n` | `ctrl+o`, `ctrl+i` | Go back to where you were, and forward again |
| `f2` | | Rename it wherever it is used |
| `ctrl+k a` | | List code actions: fixes for the problem there, then refactorings, then what applies to the whole file, such as sorting the imports |
| `ctrl+k o` | `g O` | List what the file declares, starting at what the cursor is in |
| `ctrl+k f` | | Format the file, or only what is selected |
| `ctrl+k s` | | Show the parameters of the call the cursor is in; again shows the next overload |

All of them are in the **Code** menu too. Where more than one place is found, they are listed as references are. A command that no server of the file knows says so in the status bar: Pyright, for one, does not format, and only some servers know declarations apart from definitions.

**The parameters of a call** show over it as you type its `(` or `,`, with the one you are at marked. `editor.auto-parameters = false` leaves them to `ctrl+k s`.

**Renaming** changes every file at once, or none if one of them cannot be changed. A file that was not open gets a tab behind the one shown. Nothing is saved: look at the changes, then File > Save All. Each file has one step to undo.

**Formatting** uses the file's indentation and the server's own settings, such as a `.clang-format`. `editor.format-on-save = true` does it at every save, for a [file type](file-types.md) if you like:

```toml
[file-types.go.editor]
format-on-save = true
```

If the server fails or takes longer than two seconds, the file is saved as it is, and the status bar says so.

A server may not create, move, or delete files: an action that would is refused with a message, and changes nothing.

The commands are `code.showInfo`, `code.showParameters`, `code.goToDefinition`, `code.goToDeclaration`, `code.goToTypeDefinition`, `code.goToImplementation`, `code.findReferences`, `code.goBack`, `code.goForward`, `code.rename`, `code.showActions`, `code.showOutline`, `code.format`, `code.closeInfo`, `code.infoPageDown`, and `code.infoPageUp`, for [keys of your own](keymaps.md).

## The colors of names
A grammar colors a file by how it is written, so it often cannot tell a type from a variable, or a constant from either. A server knows. Names get the colors of what the server says they are: types, functions, constants, and enum members in your code look the same wherever they are used. In C, C++, and C#, code that an `#if` leaves out is drawn as a comment.

- The grammar's colors are there at once, and the server's are drawn over them when it has read the project. Without a server that gives them, the grammar's stay: Pyright gives none.
- Only names are colored this way. Keywords, strings, numbers, and comments keep the grammar's colors, which tell more of them apart.
- The colors are your [colorscheme](colorschemes.md#code-syntax)'s, by the same names as the grammar's. A name the colorscheme has no color for keeps what the grammar gave it. The bundled ones leave variables, parameters, and properties plain; color them with their scopes:

```toml
[syntax]
"variable.parameter" = "#e0af68"
"variable.other.property" = "#7dcfff"
```

| What a name is | Its scope |
|---|---|
| Namespace | `entity.name.namespace`, `entity.name.type.namespace` |
| Type, class, struct, interface, enum, type parameter | `entity.name.type`, and `.class`, `.struct`, `.interface`, `.enum`, `.parameter` after it |
| Function, method | `entity.name.function`, `entity.name.function.member` |
| Macro, decorator | `entity.name.function.preprocessor`, `entity.name.decorator` |
| A type or function of the language's own library | `support.type`, `support.class`, `support.function` |
| Variable, one that never changes | `variable.other.readwrite`, `variable.other.constant` |
| Parameter, property, event | `variable.parameter`, `variable.other.property`, `variable.other.event` |
| Enum member | `variable.other.enummember`, else `constant` |
| Label | `entity.name.label` |

`editor.semantic-colors = false` turns this off, for a [file type](file-types.md) if you like:

```toml
[file-types.cpp]
editor.semantic-colors = false
```

## Adding a server
A table in `config.toml` ([configuration.md](configuration.md)) adds a server:

```toml
[language-servers.lua]
command = "lua-language-server"
languages = ["lua"]
```

Open a Lua file, and the server starts. The table's name is the server's id: lowercase words joined by `-`.

| Field | What it is |
|---|---|
| `command` | The program: a name found in `PATH`, or a path. Needed for a server of your own |
| `languages` | The ids of the [file types](file-types.md) it serves. Needed for a server of your own |
| `arguments` | Its arguments, such as `["--stdio"]`. It must speak on its standard input and output |
| `enabled` | `false` turns the server off |
| `name` | What it is called in termde; its id if not given |
| `environment` | Environment variables for it: `{ RUST_LOG = "info" }` |
| `root-markers` | Files in the root folder of a project, such as `["*.sln", ".git"]` ([below](#which-folder-a-server-gets)) |
| `initialization-options` | A table the server gets as it starts, as its documentation says |
| `settings` | A table of its settings, by the names its documentation gives: `settings.rust-analyzer.check.command = "clippy"` |
| `install-hint` | How to install it, shown while it is not found |

For a server termde knows already, a table changes only what it gives: `command = "/opt/llvm/bin/clangd"` alone points termde at another build. `environment`, `settings`, and `initialization-options` are added to those below, table by table. A [workspace](workspaces.md)'s `.termde/settings.toml` changes the user's in the same way, once you trust it.

Changes apply when the file is saved. New settings are told to the server while it runs; a new command, argument, environment, or option starts it again. A mistake is reported with its line, as for every setting.

## Seeing how they stand
**Tools > Language Servers** (`:LanguageServers` in [Vim mode](vim-mode.md)) lists the servers: which run and in which folder, which are not installed and how to install them, which are turned off, and why one stopped. Enter starts the selected one again. **Restart the File's Language Servers** in the command palette (`:LanguageServers restart`) does so for the file shown.

- A server that is **not installed** is never an error: its files have syntax highlighting only. termde looks for it again each time one of its files is opened.
- One that **crashes** is started again after 1 second, then 2, 4, and 8. After five crashes, with less than three minutes between a start and a crash, termde says so and leaves it stopped until you start it.
- One that **never ran** is not tried again: termde shows the last line it wrote about why, and how to install it. `rust-analyzer` does this when only rustup is installed: rustup puts a program of that name in `PATH` before the component is there.
- **Large files** (`files.large-file-size`) and files without a name are not given to servers.

What a server says goes to the log file with `--log-level debug`; its warnings and errors for you are shown as notifications.

**Trust.** In a workspace you have not trusted, no server starts, since many run code of the project to understand it, such as its build scripts. A plain folder has nothing to trust, so servers start there: be as careful with a folder from someone else as when you build it.

## Which folder a server gets
One server runs for each project, in its root folder. That is the nearest folder above the file with the first of the `root-markers` that is found at all: with `["*.sln", "*.csproj"]`, the solution's folder wins over a project's nearer one. In a workspace's folder the search stops at that folder, which is the root when no marker is found. A file outside, such as a library's header, goes to a server that runs already, if it is in no project of its own.

## How it works
- **`Termde.Sdk/LanguageServers`** has the contract: `LanguageServerDefinition`, which `ILanguageServerContributor` provides. An extension that implements it has its servers known while it is on. Each language built in is one, in a project of its own under `extensions/` that refers only to the SDK. Its commands find the server of the file shown with `ILanguageServers`. A definition can bring `Handlers` for requests and notifications only its server sends, which get an `ILanguageServer` to send others with.
- **`LanguageServerRegistry`** (`Termde.Core/LanguageServers`) puts the layers together: contributed, the user's, and the workspace's. `ConfigurationReader` reads the tables.
- **`Termde.Lsp`** is the client. It knows no language.
    - `LanguageServerService` follows the open buffers and the registry on the editor's loop, and holds one session for each server and root folder, through its starts and crashes.
    - `LspClient` is one running server. Everything sent to it goes through one queue, which starts to move when the server has answered `initialize`. So a request always finds the text as it was when it was made, and a slow server never holds up typing. The texts are snapshots, turned into messages on the sending thread.
    - **Edits** are sent as they were made (`TextChangeSet`), or as the whole text to a server that asks for that. Edits made while others wait go in one message; more than 500 at once are sent as the whole text.
    - **Columns** count UTF-16 code units in termde. Servers may count bytes of UTF-8 instead; termde offers both, prefers its own, and `Positions` converts, both ways, with the text the place belongs to.
    - **Problems** come in two ways. Some servers tell them (`textDocument/publishDiagnostics`), and others must be asked (`textDocument/diagnostic`): termde asks 250 ms after the last edit, one request at a time for each file, and again when the server says its answers are out of date. rust-analyzer does both, with different problems, so what was told and what was answered are kept apart. termde does not offer dynamic registration for them, as Roslyn's server would then split its problems over ten registrations. An answer about an older text is dropped.
    - `LspConnection` is the only class that uses [StreamJsonRpc](https://github.com/microsoft/vs-streamjsonrpc), for JSON-RPC and its framing. The messages are termde's own types, or JSON where a feature reads only a part. The OmniSharp client library was the other choice: it brings its own hosting, dependency injection, and types for the whole protocol.
- **`ICompletionProvider`** (`Termde.Sdk/Completion`) finds completions; `LanguageServerService` is one, and asks every server of the file.
    - `CompletionService` in the core holds a `CompletionSession` for the word being typed. What was typed since a request moves the answer's places (`EditsSince`), so a server slower than the typing is still of use. One request is out at a time. A list the server calls incomplete is asked for again after more is typed, and the old one stays meanwhile, filtered.
    - Items are ordered by how well they match (`CompletionFilter`), then as the server orders them. Each is matched against the text it takes the place of, which for TypeScript's members includes the dot.
    - Documentation and imports are asked for (`completionItem/resolve`) once an item stays selected for 80 ms, or when it is accepted. `Editor.Complete` and `Editor.EditElsewhere` change the text as one undo step.
    - `Workbench` lays the list out (`CompletionView`), and closes it when the editor no longer takes text.
- **`ICodeNavigator`** (`Termde.Sdk/Navigation`) answers questions about a place in the code, and `LanguageServerService` is one. `Supports` says what the servers of a file can do, so a command can say at once that none can.
    - `CodeNavigation` in the core has the commands that go somewhere, list, or change; `CodeNotes` has the box by the cursor, which `Workbench` lays out (`NoteView`). An answer that comes after the cursor moved or the text changed is dropped.
    - `PlaceHistory` keeps the places left, for going back. In Vim mode going somewhere is also a jump. Its places do not move with edits.
    - `IWorkspaceEditor` changes files for whoever asks. It works out every change before it makes the first, and refuses them all when one is for a text that was edited since.
    - Some servers leave a code action's changes to a second request (`codeAction/resolve`), or do it themselves: termde sends the action's command (`workspace/executeCommand`), and the server sends the changes (`workspace/applyEdit`). Only commands the server says it knows are offered. C#'s server groups actions its own way, which the definition's `NestedActions` reads.
- **`ISemanticTokens`** (`Termde.Sdk/Syntax`) takes what the names in a file are, as TextMate scopes, under an owner's name.
    - `SemanticTokensService` in the core gives each buffer its `SemanticHighlight`, which moves the names with every edit until new ones come: one typed on stays whole, and one cut in two is dropped. `Editor.View.cs` draws them over the grammar's spans.
    - Only the file shown is asked about: when it is shown, 250 ms after the last edit, and when the server says it knows more (`workspace/semanticTokens/refresh`), as most do once they have read the project. The whole file is asked for each time, not what changed since. An answer for an older text is dropped.
    - `SemanticLegend` reads the server's numbers. The scopes of types only one server has, such as Roslyn's `recordClass`, are in its definition's `TokenScopes`.
- **`IDiagnostics`** (`Termde.Sdk/Diagnostics`) takes the problems of a file from any feature, under an owner's name. `DiagnosticsService` in the core keeps them by file and owner, and moves them with the text as it is edited until new ones come. The build's (Phase 12) will go in the same list.
- **`IProcessStarter`** (`Termde.Core/Platform/Processes`) starts programs termde keeps talking to, detached from the terminal as all others are.

`tests/Termde.Lsp.Tests` plays a server that reads and writes the protocol's bytes itself, and `tests/Termde.Extensions.Languages.Tests` runs each built-in language's real server, when it is installed, on a project of two files, on a file with a mistake that is then corrected, on one with a member and an import to complete, on one with a function to find, rename, format, and fix, and on one with names to color. Left for later: telling servers of files changed on disk outside termde (`workspace/didChangeWatchedFiles`), which those that need it do themselves when a client does not.

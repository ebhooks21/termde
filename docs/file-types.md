# File types
Each buffer has a file type, such as Python or Makefile. It decides which settings the buffer's editor and its saves follow, and, from `syntax-highlighting` on, how its text is colored. This guide covers how termde finds a file's type, where the type shows and how to change it, file associations, settings for one file type, the built-in file types, and the code behind them.

A file type's id is the language identifier VS Code uses (`python`, `shellscript`, `makefile`, `csharp`), so names from VS Code settings carry over. Its name (`Python`, `Shell Script`) is what the status bar and the pick list show.

## How a file's type is found
termde tries these in order, and the first that gives an answer decides:

| Step | Looks at | Example |
|---|---|---|
| Chosen | The type picked with Change File Type, which stays until Auto Detect is picked | |
| Associations | `[files.associations]` in the workspace's settings, then the user's ([below](#file-associations)) | `"*.h" = "c"` |
| File name | The whole name, case ignored, then name patterns, the longest first | `Makefile`, `Dockerfile`, `CMakeLists.txt`, `Dockerfile.dev`, `tsconfig.base.json` |
| Extension | From the name's first dot, the longest extension first, case ignored | `.d.ts` before `.ts`, `.PY` as `.py` |
| `#!` line | The interpreter, through `env` (skipping its options and `VAR=value`), exactly, then without its version | `#!/usr/bin/env -S python3.12 -u` is Python |
| Modeline | A Vim modeline in the first or last five lines, or an Emacs one on the first line (the second after a `#!` line), matched against ids and the names Vim and Emacs use | `# vim: set ft=sh:`, `-*- mode: python -*-` |
| Content | The first line, for a few formats that announce themselves | `<?xml`, `<!DOCTYPE html>`, `<?php`, `diff --git`, `#cloud-config` |
| Plain text | Nothing else told | |

Detection reads at most the first and last five lines, each cut to 1000 characters, so a large file costs no more than a small one. It runs when a buffer opens, and again when the answer could change:

- Save As, or a rename or move in the Explorer, gives the file a new name.
- A save writes a `#!` line or a modeline into a file whose name says nothing.
- A reload, after a change on disk or Revert, brings new text.
- The associations change in either configuration file.

An untitled buffer is plain text until it is saved. A type chosen with Change File Type stays through all of these.

## The status bar and Change File Type
The status bar shows the indentation in effect and the file type at the right, between the cursor's line and column and the encoding:

```
 src/tool.py                       Ln 1/40 2% │ 1:1 │ Spaces: 4 │ Python │ UTF-8 LF
```

`Spaces: 4` means Tab and Enter indent with spaces, four to a level. `Tabs: 4` means they indent with tab characters, drawn four cells wide. Both come from `.editorconfig`, the file's own indentation, and the settings for its file type, in that order ([below](#settings-for-a-file-type)). In a narrow window, the encoding is left out first, then the indentation, then the file type ([workbench.md](workbench.md#status-bar)).

**Change File Type...** (`file.changeFileType`), in the File menu and the command palette, picks the buffer's file type. **Auto Detect** comes first, and while the type is detected, its description says what decided it (`current: from the file's name`). Every file type follows, by name, each with its id. Typing filters them by name or by id, so `cpp` finds C++. A type picked this way stays the buffer's whatever happens to its name or text, and the session keeps it ([workspaces.md](workspaces.md#the-session)). Auto Detect goes back to detecting the type.

The context key `editorFileType` holds the id of the type of the editor the editor area shows (empty while it shows none). A key binding for one file type uses it:

```toml
[[keys.bindings]]
keys = "f5"
command = "make.run"
when = "editorFileType == makefile"
```

## File associations
`[files.associations]` maps globs to file types, in the user's `config.toml` or a workspace's `.termde/settings.toml`. It wins over everything but a type chosen by hand:

```toml
[files.associations]
"*.h" = "c"                  # every .h file is C, not C++
"Jenkinsfile.*" = "groovy"
"docs/**/*.txt" = "markdown" # .txt files anywhere under a docs folder
"/etc/nginx/*.conf" = "ini"  # a leading slash matches the whole path
```

- A pattern without a slash matches the file's name, in any folder.
- A pattern with a slash matches the end of the file's path, or, when it starts with a slash, the whole path.
- `*` stays within a folder, `**` goes across folders, and `?`, `[abc]`, `{a,b}`, and `{1..9}` work as in `.editorconfig`.
- The workspace's associations come before the user's, and within each file the longest pattern comes first.

A value that is not a file type's id in quotes is an error, and its line is ignored. An id no file type has is a warning that names the closest one (`There is no file type pyhton; did you mean python?`); until a file type with that id exists, the files it matches keep the type they would have without it. Changing the associations detects the open buffers' types again at once.

## Settings for a file type
A `[file-types.<id>]` table holds settings for one file type's files, written as they are at the top of the file:

```toml
[editor]
tab-size = 4

[file-types.makefile]
editor.insert-spaces = false

[file-types.yaml.editor]
tab-size = 2

[file-types.markdown]
files.trim-trailing-whitespace = false
```

These settings can differ by file type:

- `editor.line-numbers`, `editor.soft-wrap`, `editor.tab-size`, `editor.insert-spaces`, `editor.detect-indentation`, `editor.auto-indent`, `editor.auto-close-brackets`, `editor.auto-close-quotes`, and `editor.match-brackets`;
- `files.trim-trailing-whitespace` and `files.insert-final-newline`.

For a buffer, each setting's value comes from the first of these that sets it:

1. The file's `.editorconfig`, for what it says ([files.md](files.md#editorconfig)).
2. The file's own indentation, with `editor.detect-indentation` on, for tabs or spaces and the size of a level of spaces.
3. The workspace's `[file-types.<id>]`.
4. The user's `[file-types.<id>]`.
5. The file type's own value. Makefiles and Go indent with tabs, and YAML with two spaces.
6. The workspace's value for every file.
7. The user's value for every file.
8. The default.

So a Makefile indents with tabs even with `editor.insert-spaces = true` set for every file. The order is VS Code's: a value for the file type beats a value for every file, wherever each is set. Changes apply at once, as for any setting ([configuration.md](configuration.md#live-reload)).

Problems are reported with the whole key and its line, as other settings' are ([configuration.md](configuration.md#problems)):

- A setting that cannot differ by file type, such as `editor.cursor-style`, is a warning, and the line is ignored: set it for every file instead.
- A file type id that does not exist is a warning that names the closest one. Its settings are read anyway and apply once a file type with that id exists, as when an extension adds one.
- `keys.bindings` and `files.associations` cannot go in a file type's table.

The settings editor shows the values for every file. Values for a file type are edited in the file for now.

## Built-in file types
Batch (`bat`), C (`c`), C# (`csharp`), C++ (`cpp`), CMake (`cmake`), CSS (`css`), Diff (`diff`), Dockerfile (`dockerfile`), F# (`fsharp`), Git Commit Message (`git-commit`), Git Rebase Message (`git-rebase`), Go (`go`), Groovy (`groovy`), HTML (`html`), Ignore (`ignore`), Ini (`ini`), Java (`java`), JavaScript (`javascript`), JavaScript JSX (`javascriptreact`), JSON (`json`), JSON with Comments (`jsonc`), Kotlin (`kotlin`), LaTeX (`latex`), Less (`less`), Lua (`lua`), Makefile (`makefile`), Markdown (`markdown`), Perl (`perl`), PHP (`php`), Plain Text (`plaintext`), PowerShell (`powershell`), Properties (`properties`), Python (`python`), Razor (`razor`), Ruby (`ruby`), Rust (`rust`), SCSS (`scss`), Shell Script (`shellscript`), SQL (`sql`), Swift (`swift`), TOML (`toml`), TypeScript (`typescript`), TypeScript JSX (`typescriptreact`), Visual Basic (`vb`), XML (`xml`), and YAML (`yaml`).

Their extensions and file names are mostly VS Code's, with a few common additions such as `.h` as C++, `tsconfig.json` as JSON with Comments, `.csproj` and the other MSBuild files as XML, and shell dotfiles such as `.bashrc` as Shell Script. No two built-in file types claim the same name, extension, or interpreter, which a test checks. `src/Termde.Core/FileTypes/BuiltInFileTypes.cs` lists them all.

Language packages add more: the ones bundled for syntax highlighting, and your own, each of whose languages becomes a file type ([syntax-highlighting.md](syntax-highlighting.md#adding-a-grammar)). A package's language with the id of a built-in type leaves that type as it is.

## In code
The contract is in `Termde.Sdk.FileTypes`:

- `FileTypeDefinition` describes a file type: `Id`, `Name`, `Extensions` (each with its dot), `FileNames`, `FileNamePatterns` (globs of `*` and `?`), `Interpreters`, `Aliases` (modeline names), `FirstLine` (a regular expression), and `Settings` (its own values of settings that can differ by file type).
- `IFileTypeContributor.GetFileTypes()` gives a feature's file types.
- `IFileTypes` lists them (`All`, `PlainText`) and finds one by id (`TryGet`).

`FileTypeRegistry` (`Termde.Core.FileTypes`) is termde's `IFileTypes`, made from every registered contributor:

- `Register(definition)` adds a file type at run time and returns the `IDisposable` that removes it.
- `SetAssociations(layer, associations)` takes a configuration file's associations, which `ConfigurationService` passes on.
- `Detect(path, head, tail)` gives the type and the step that decided it (`FileTypeSource`).
- `Changed` is raised when the file types or the associations change.

Of two contributors that give the same id, the first one's file type stands. `Register` refuses an id already taken, an id that is not lowercase words joined by hyphens, an extension without its dot, and a `FirstLine` that is not a valid expression.

`BufferManager` keeps each buffer's `FileType` and `FileTypeSource` and detects them as above. `SetFileType(buffer, type)` chooses one, and a null type detects it again. A new type is reported as `BufferChangeKind.FileTypeChanged`, on which the buffer's editor and tab are refreshed. A setting marked `PerFileType = true` can be set for a file type, and `ISettings.GetValue(setting, fileType)` reads it in the order above, before `.editorconfig` and the file's own indentation, which `EditorSettings.Read(settings, fileType, editorConfig, detected)` lays on top. `ConfigurationReader` reads `[file-types.<id>]` into `ConfigurationFileContents.FileTypeValues` and `[files.associations]` into `Associations`, checking the ids against the `IFileTypes` given. `TermdeHost.AddConfiguration` registers the built-in file types as an `IFileTypeContributor`, and the registry as both `FileTypeRegistry` and `IFileTypes`.

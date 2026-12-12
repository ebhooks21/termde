# Explorer
The Explorer shows the workspace folder as a tree in the side panel: the folder termde opened ([configuration.md](configuration.md#the-files)). This guide covers what it shows, its keys and mouse, how it follows the disk and the active editor, its settings, and how it is built. It is the first entry of the icon bar, so it is what the side panel shows when termde starts; View > Explorer, or a click on its icon, shows and hides it ([workbench.md](workbench.md#icon-bar)).

## What it shows
Each folder is read when it is expanded, so a large workspace opens as fast as a small one. Folders come first and then files, each by name without regard to case. Hidden files are shown; `.git` is not. A link to a folder is shown as a folder, and is read only when it is expanded, so a link to a folder above it does no harm.

- **Folders** have a mark before them, `▸` collapsed and `▾` expanded, and are drawn in `explorer.folder` (bold blue in the default theme).
- **What git ignores** is drawn dimmed (`explorer.ignored`), or left out with `explorer.hide-git-ignored`. Git decides: termde runs `git check-ignore`, so every `.gitignore`, `.git/info/exclude`, and the user's own excludes file count, and everything in an ignored folder is ignored too. A file git tracks never is. Without git, or outside a repository, nothing is.
- **File-type icons** need Nerd Font glyphs, so they show with `workbench.icon-style = "nerd-font"` ([workbench.md](workbench.md#icon-bar)), by file name (`Dockerfile`, `.gitignore`, `package.json`) or extension. The other styles have none; with `ascii` the marks are `+` and `-`.

## Keys and mouse
F6 moves the focus to the side panel. Then:

| Command | Default keys | What it does |
|---|---|---|
| `tree.down`, `tree.up` | `down`, `up` | Selects the next or previous row |
| `tree.pageDown`, `tree.pageUp` | `pagedown`, `pageup` | Moves the selection by a page |
| `tree.first`, `tree.last` | `home`, `end` | Selects the first or last row |
| `tree.expand` | `right` | Expands the folder selected; on an expanded one, selects what is first in it |
| `tree.collapse` | `left` | Collapses the folder selected; on a file or a collapsed folder, selects the folder it is in |
| `tree.open` | `enter` | Opens the file selected and gives the editor the focus, or expands or collapses the folder |
| `tree.openKeepingFocus` | `space` | The same, with the focus kept in the tree, to look through files |
| `tree.collapseAll` | | Collapses every folder |
| `explorer.revealActiveFile` | | Shows the Explorer with the focus, and selects the active editor's file in it |
| `explorer.refresh` | | Reads every folder shown again |

The `tree` commands work any tree view with the focus (the condition `treeFocus`). All of these are in the command palette where they apply, and any key can be bound to them ([keymaps.md](keymaps.md)), such as Vim's `j` and `k` until the Vim preset brings them in Phase 7:

```toml
[[keys.bindings]]
keys = "j"
command = "tree.down"
when = "treeFocus"
```

A click on a file opens it and keeps the focus in the tree; a click on a folder expands or collapses it. The wheel scrolls without moving the selection.

## Following the disk
The folders shown are watched, and a file or folder created, deleted, or renamed in one, by any program, changes the tree within about a tenth of a second, keeping what is expanded and selected. A changed `.gitignore` asks git again about every folder shown below it. Folders out of sight are not watched; they are read again when they are next expanded.

Some changes cannot be heard of: those another computer makes on a network drive, and changes to git's rules outside a `.gitignore`, such as `.git/info/exclude` or a file added with `git add -f`. `explorer.refresh` reads them.

## Following the active editor
When another editor comes to the top of the editor area, its file is selected in the tree, with the folders down to it expanded and the row scrolled to the middle, unless `explorer.auto-reveal` is off. The focus stays where it is, and the row is drawn in bold rather than in reverse video while the tree does not have the focus. A file outside the workspace folder, or left out because git ignores it, leaves the tree as it is.

## Settings
| Setting | Values | Default | What it does |
|---|---|---|---|
| `explorer.hide-git-ignored` | `true` or `false` | `false` | Whether the files and folders git ignores are left out, rather than shown dimmed |
| `explorer.auto-reveal` | `true` or `false` | `true` | Whether the active editor's file is selected whenever another editor comes to the top |

Both apply at once when the configuration file is saved. Its theme tokens (`explorer`, `explorer.folder`, `explorer.ignored`, and the `tree` ones) are in [themes.md](themes.md).

## How it is built
The code is in `Termde.Core/Explorer`:

- `FileExplorer` is the provider of a tree view ([workbench.md](workbench.md#tree-views)) whose ids are full paths. It lists folders on the thread pool, and does everything else on the loop thread.
- `FolderWatcher` (`Termde.Core/Files`) watches the folders. On Linux one inotify instance watches them all, with a watch per folder (`InotifyWatchBackend`), because .NET's `FileSystemWatcher` takes an instance each and a user often has only 128 (`findings/0027`); elsewhere, or when inotify cannot start, each folder gets a `FileSystemWatcher`. Changes are reported in batches, 100 ms after the first, so a build writing into a folder that is shown does not redraw it for each file. A folder that cannot be watched, such as one past the system's watch limit (`fs.inotify.max_user_watches`), is logged as a warning and still shown.
- `GitIgnoreChecker` asks git, once for each folder read. It turns off the repository's `core.fsmonitor` hook, which git would otherwise run, so showing a folder never runs code from it (`findings/0039`).
- `FileIcons` holds the icons, and `ExplorerCommands` the commands, the icon bar entry, and the View menu's item.

Creating, renaming, moving, and deleting files come next (`file-operations`), then several folders in a workspace (`workspaces`), and keeping the expanded folders between sessions (`session-persistence`). Version control (Phase 10) adds the marks of modified and new files.

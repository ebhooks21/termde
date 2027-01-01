# Explorer
The Explorer shows the workspace's folders as a tree in the side panel: the folder termde opened, or the folders its `.termde/workspace.toml` lists ([workspaces.md](workspaces.md#the-workspace-file)). This guide covers what it shows, its keys and mouse, creating, moving, and deleting files in it, how it follows the disk and the active editor, its settings, and how it is built. It is the first entry of the icon bar, so it is what the side panel shows when termde starts; View > Explorer, or a click on its icon, shows and hides it ([workbench.md](workbench.md#icon-bar)).

## What it shows
With one folder, the tree's top rows are that folder's entries. With several, each folder is a top row of its own, named as the workspace file names it and in its order, and expanded like any folder. Those top folders belong to the workspace file, so Rename, Move, Duplicate, and Delete leave them alone and say so; change `.termde/workspace.toml` instead. When the file's folders change, the tree follows at once.

Each folder is read when it is expanded, so a large workspace opens as fast as a small one. Folders come first and then files, each by name without regard to case. Hidden files are shown; `.git` is not. A link to a folder is shown as a folder, and is read only when it is expanded, so a link to a folder above it does no harm.

- **Folders** have a mark before them, `▸` collapsed and `▾` expanded, and are drawn in `explorer.folder` (bold blue in the default theme).
- **What git ignores** is drawn dimmed (`explorer.ignored`), or left out with `explorer.hide-git-ignored`. Git decides: termde runs `git check-ignore`, so every `.gitignore`, `.git/info/exclude`, and the user's own excludes file count, and everything in an ignored folder is ignored too. A file git tracks never is. Without git, or outside a repository, nothing is.
- **Changed files** are in color, with git's letter at the right end: `M` for a modified file, `A` for an added one, `U` for one git does not know ([version-control.md](version-control.md#what-it-shows)).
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

The `tree` commands work any tree view with the focus (the condition `treeFocus`). All of these are in the command palette where they apply, and any key can be bound to them ([keymaps.md](keymaps.md)); the Vim preset binds `h`, `j`, `k`, `l`, `g g`, and `G` ([vim-mode.md](vim-mode.md)).
A click on a file opens it and keeps the focus in the tree; a click on a folder expands or collapses it. The wheel scrolls without moving the selection. A right click selects the row under it and opens the context menu there, and Shift+F10 opens it by the row selected; below the last row, a right click selects nothing, so New File is for the workspace folder.

## Files and folders
These commands are for the file or folder selected, in the context menu and the command palette while the Explorer has the focus (`focusedTree == 'explorer'`):

| Command | Default keys | What it does |
|---|---|---|
| New File (`explorer.newFile`) | `insert` | Asks for a name and makes an empty file in the folder selected, or beside the file selected, then selects and opens it |
| New Folder (`explorer.newFolder`) | | The same for a folder |
| Rename (`explorer.rename`) | `f2` | Asks for another name in the same folder |
| Move (`explorer.move`) | | Asks for a path, from the workspace folder or from `~`: a folder, which it moves into, or a new path |
| Duplicate (`explorer.duplicate`) | | Asks for a name, suggesting a free one such as `notes copy.txt`, and copies it beside itself |
| Delete (`explorer.delete`) | `delete` | Asks, then moves it to the trash |
| Delete Permanently (`explorer.deletePermanently`) | `shift+delete` | Asks, with Cancel selected, then deletes it for good |
| Copy Path (`file.copyPath`) | `ctrl+k p` (standard preset) | Copies its full path; while the Explorer does not have the focus, the path of the file in the editor |
| Copy Relative Path (`file.copyRelativePath`) | | The same, from the workspace folder it is in, such as `src/Program.cs` |

**Names** are checked as they are typed: one that exists, one open in another tab though it is not on disk yet, `.` and `..`, and one that starts or ends with a space are refused, saying why. New File and New Folder take folders before the name, which are made when they do not exist (`docs/guides/start.md`), and a New File name that ends with `/` makes a folder. Rename takes a name alone; Move is for another folder, which must exist.

**Nothing is ever replaced.** A name taken by another program between typing it and pressing Enter is an error too, since the disk checks and renames in one step (on Linux), and everything stays as it was.

**Expanded folders stay expanded.** A folder renamed or moved is expanded at its new place if it was, with the folders expanded below it.

**Open tabs follow.** When a file or folder is renamed or moved, the tabs of its files go with it, with their unsaved changes, undo history, and cursors, and save to the new place; its `.editorconfig` applies from then on. When one is deleted, the tabs of its files close, except those with unsaved changes: the question names them, and they stay open, marked `(deleted)`, and saving one writes its file again, making its folder if that went too. Duplicate copies what is on disk, not unsaved changes.

**Deleting** goes to the desktop's trash, where the file manager can restore it. What cannot go there, as on a temporary file system such as `/tmp` or on a disk without a trash helper (`gio` or `trash-put`), can be deleted permanently instead, if you say so; Cancel is selected:

```
┌─ Delete Permanently ─────────────────────────────────────┐
│ a.txt could not be moved to the trash by gio: gio:       │
│ file:///tmp/project/a.txt: Trashing on system internal   │
│ mounts is not supported. Delete a.txt permanently? This  │
│ cannot be undone.                                        │
│                                                          │
│            [ Delete Permanently ]  [ Cancel ]            │
└──────────────────────────────────────────────────────────┘
```

**Links** are renamed, moved, copied, and deleted themselves, never what they lead to.

**Copies** keep permissions and files' times. A copy of a folder, and a move to another file system (which copies, then deletes the original), work under a temporary name beside their place (`.name.termde-1a2b3c4d.tmp`) and take their own when everything is there, so one that fails leaves nothing that looks finished, and the original whole. Pipes, sockets, and devices have no contents to copy: Duplicate leaves them out and says how many, and a folder with one in it does not move to another file system. The editor keeps working meanwhile, and the status bar says what is being done. Quitting while a large copy runs stops it, which can leave the folder with the temporary name behind, to be deleted by hand.

These commands cannot be undone with Ctrl+Z, which is for a file's text.

## Following the disk
The folders shown are watched, and a file or folder created, deleted, or renamed in one, by any program, changes the tree within about a tenth of a second, keeping what is expanded and selected. A changed `.gitignore` asks git again about every folder shown below it. Folders out of sight are not watched; they are read again when they are next expanded.

Some changes cannot be heard of: those another computer makes on a network drive, and changes to git's rules outside a `.gitignore`, such as `.git/info/exclude` or a file added with `git add -f`. `explorer.refresh` reads them.

## Following the active editor
When another editor comes to the top of the editor area, its file is selected in the tree, with the folders down to it expanded and the row scrolled to the middle, unless `explorer.auto-reveal` is off. The focus stays where it is, and the row is drawn in bold rather than in reverse video while the tree does not have the focus. A file outside the workspace's folders, or left out because git ignores it, leaves the tree as it is. Editors that come to the top one after another in one go, as when a session is restored or several files open from the command line, select only the file of the one left on top, so the folders down to the others' files stay as they were.

## Between sessions
In a workspace, the folders expanded when termde exits are expanded again the next time it opens the workspace, as part of its session ([workspaces.md](workspaces.md#the-session)). A folder deleted meanwhile is forgotten. A plain folder's tree starts collapsed every time.

## Settings
| Setting | Values | Default | What it does |
|---|---|---|---|
| `explorer.hide-git-ignored` | `true` or `false` | `false` | Whether the files and folders git ignores are left out, rather than shown dimmed |
| `explorer.auto-reveal` | `true` or `false` | `true` | Whether the active editor's file is selected whenever another editor comes to the top |

Both apply at once when the configuration file is saved. Its theme tokens (`explorer`, `explorer.folder`, `explorer.ignored`, and the `tree` ones) are in [themes.md](themes.md).

## How it is built
The code is in `Termde.Core/Explorer`:

- `FileExplorer` is the provider of a tree view ([workbench.md](workbench.md#tree-views)) whose ids are full paths. It lists folders on the thread pool, and does everything else on the loop thread. `ExpandedFolders` and `ExpandFolders` give and expand the folders expanded, through the tree's `GetExpandedTreeItems` and `ExpandTreeItems`, keeping them for the tree when it is not open yet; it keeps them in the session as the `explorer` part.
- `FolderWatcher` (`Termde.Core/Files`) watches the folders. On Linux one inotify instance watches them all, with a watch per folder (`InotifyWatchBackend`), because .NET's `FileSystemWatcher` takes an instance each and a user often has only 128 (`findings/0027`); elsewhere, or when inotify cannot start, each folder gets a `FileSystemWatcher`. Changes are reported in batches, 100 ms after the first, so a build writing into a folder that is shown does not redraw it for each file. A folder that cannot be watched, such as one past the system's watch limit (`fs.inotify.max_user_watches`), is logged as a warning and still shown.
- `GitIgnoreChecker` asks git, once for each folder read. It turns off the repository's `core.fsmonitor` hook, which git would otherwise run, so showing a folder never runs code from it (`findings/0039`).
- `FileIcons` holds the icons, and `ExplorerCommands` the commands, the icon bar entry, and the View menu's item.
- `ExplorerFileCommands` holds the commands on files and folders, their keys, and the context menu, and `ExplorerFileActions` does what they do: it asks on the loop thread, works on the disk off it, moves and deletes through `BufferManager` so the open buffers follow ([buffers.md](buffers.md#files-moved-and-deleted-by-termde)), and reports failures as notifications. A question is asked once, however often its key is pressed before it opens.
- `FileOperations` (`Termde.Core/Files`) does the work on the disk ([files.md](files.md#moving-copying-and-deleting)), and `ITrash` (`Termde.Core/Platform/Trash`) moves items to the trash.

The colors and letters of changed files come from `VersionControlService` ([version-control.md](version-control.md#how-it-is-built)), through the tree's `Decorate`.

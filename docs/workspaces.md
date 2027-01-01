# Workspaces
A workspace is a folder that holds a `.termde/workspace.toml` file. That folder is the workspace's root. The idea is the same as a VS Code workspace: it names the project, lists the folders the Explorer shows, and carries settings and key bindings for the project in `.termde/settings.toml`. Run configurations join it in Phase 12. A workspace also keeps termde's session, which comes back when termde opens the workspace again. This guide covers how termde finds a workspace, the workspace file, trusting a workspace, the commands, the session, opening another folder, and the code that reads it all.

## Opening a workspace
termde opens a folder: the first path given on the command line when it is a folder, or the current folder. Given a file, termde opens the current folder when the file is inside it, and otherwise the file's own folder (see [editor.md](editor.md)). The folder opened is a workspace when it has `.termde/workspace.toml`. termde does not search the parent folders for one, so starting in `~/shop/src` opens `src` as a plain folder even when `~/shop` is a workspace.

A plain folder works as before, with one change: its `.termde/settings.toml`, if it has one, no longer applies. termde says so in a notification, and Initialize Workspace makes the folder a workspace.

## The workspace file
Every key is optional, and an empty file makes a workspace too:

```toml
name = "Shop"

[[folders]]
path = "."

[[folders]]
path = "../shared"
name = "Shared"
```

| Key | What it is |
|---|---|
| `name` | The workspace's name, which the trust question, the recent list, and messages use. It defaults to the root folder's name |
| `folders` | The folders the Explorer shows, in order. A `path` goes from the root, or from the home folder after `~`, or is a full path. A `name` labels the folder in the Explorer and defaults to the folder's own name. A string alone (`folders = [".", "../shared"]`) is a path with no name. Without any folders, the root is the only one |

Problems are reported as the configuration's are ([configuration.md](configuration.md#problems)). A folder that does not exist, is listed twice, or is inside another listed folder is left out with a warning; the Explorer would show the same files twice. An unknown key is a warning that names the key meant when one is close. A value of the wrong type is an error. TOML that does not parse keeps the last good version in effect for the rest of the run.

termde watches the file. A change to the name or the folders applies at once: the Explorer shows the new folders, and folders no longer listed stop being watched.

## Trust
A workspace's `.termde/settings.toml` can change settings and bind keys, and from Phase 12 a bound key can run a task. A folder cloned from someone else could do harm the moment it opens. So, as with VS Code's workspace trust, the settings file applies only once the user trusts the workspace:

- **The first time** a workspace opens, termde asks: *Do you trust the files of the workspace Shop in ~/shop?* The buttons are Trust and Don't Trust. Don't Trust is selected, so Enter is the safe answer. Either answer is remembered.
- **Escape** answers nothing. The workspace stays restricted for now, and termde asks again the next time it opens.
- **While restricted**, the status bar shows *Restricted* at its left, and the workspace's settings and key bindings do not apply. Everything else works.
- **Git** is not asked about the repository while restricted, since a repository's configuration can name programs that git runs ([version-control.md](version-control.md#trust)).
- **The Workspace menu** changes the answer at any time, with Trust Workspace and Stop Trusting Workspace. The change applies at once: settings return to the user's values, or take the workspace's.
- **Initialize Workspace** trusts the workspace it makes, since the user made it.

termde keeps the answers in `trusted-workspaces.toml` in its state folder (`$XDG_STATE_HOME/termde`, by default `~/.local/state/termde`). Each answer is keyed by the root folder with symbolic links resolved, so a link to a workspace shares its answer. If that file cannot be written, the answer holds until termde ends, and a warning says so. Trust covers only the workspace's files. The user's own `config.toml` always applies.

## Commands
| Command | Where | What it does |
|---|---|---|
| Open Folder... | File menu | Asks for a folder with a pick list of folders, starting at the parent of the folder open. Tab goes into the folder selected, and Enter opens it; the item `.` is the folder typed itself |
| Open Recent Workspace... | Workspace menu | Lists the workspaces opened lately, the most recent first. It leaves out the one open and any that no longer exist, and opens the one chosen |
| Initialize Workspace | Workspace menu, in a plain folder | Writes `.termde/workspace.toml` from a commented template, trusts the workspace, and opens the file to edit |
| Open Workspace File | Workspace menu, in a workspace | Opens `.termde/workspace.toml` in an editor |
| Trust Workspace | Workspace menu, in a restricted workspace | Trusts it |
| Stop Trusting Workspace | Workspace menu, in a trusted workspace | Restricts it |

None has a key by default; all are in the command palette, under *Workspace:*. The recent list holds up to 20 workspaces in `recent-workspaces.toml` in the state folder. A workspace joins it each time it opens.

## The session
When termde exits in a workspace, it saves the session, and the next time termde opens that workspace's root it restores it. That covers Ctrl+Q and File > Quit, opening another folder, the terminal closing, and a termination signal. The session holds:

- **The editors:** the files open in tabs, in the tabs' order, each with its selections (every cursor) and scroll position. The file on top is on top again, and closing it shows the one shown before it, as it would have.
- **The layout:** which bars and panels show, the side panel's width and its view, the bottom panel's height, and the region that had the focus.
- **The Explorer:** the folders it had expanded.
- **The command palette:** the commands run from it lately, which it lists first.

It leaves out untitled buffers, unsaved changes (termde asks about them as it quits, and a file reopens as it is on disk), undo history, and a file or folder deleted or moved meanwhile. Files named on the command line open after the session, the last on top. A session is restored whether or not the workspace is trusted: it is termde's own state, it changes no setting, and it runs nothing.

A plain folder has no session. It opens fresh every time, and termde writes nothing in it. Initialize Workspace makes a folder a workspace, which keeps its session from then on.

termde keeps the session in `.termde/state/session.toml` in the workspace's root, written whole as termde exits. The folder gets a `.gitignore` of its own that ignores everything in it, so the session is never committed, whatever the repository's own rules say. Paths in the file are relative to the root, so a workspace moved with its files keeps its session. Deleting the file makes the next start fresh. After a crash nothing is saved, and the session before it stays.

termde reads the file it wrote, but a file someone edited still works as far as it can. A value of the wrong type is skipped. A file that is not valid TOML, has another `version`, or is over 1 MiB is left alone with a warning in the log, and termde opens fresh. At most 256 tabs are restored, and only files that are still files: not folders, pipes, or devices.

```toml
version = 1
[editors]
recent = [1, 0]
[[editors.tabs]]
path = "README.md"
selections = [[0, 0, 0, 0]]
[[editors.tabs]]
path = "src/app.cs"
selections = [[40, 4, 40, 9]]
top-line = 25
[explorer]
expanded = ["src"]
[workbench]
side-panel-width = 34
side-panel-view = "explorer"
focus = "editor"
```

## Opening another folder
Everything termde holds belongs to the folder it opened: buffers, settings, the Explorer, and the workspace. So another folder opens the way VS Code opens one in a new window. termde asks about unsaved changes as it does on quitting (*Save them before opening ~/web?*), then ends this run and starts again in the new folder, in the same process and terminal. The screen may flash as it does so. Cancel stays in the folder open. Choosing the folder that is already open does nothing and says so.

## Checking
`termde --check-config` names the workspace and whether it is trusted. It also lists the problems in its file first, and says why a workspace's `settings.toml` was not read:

```
$ termde --check-config
Workspace Shop:
  ~/shop/.termde/workspace.toml (not trusted yet: termde asks when it opens the workspace)

Configuration files:
  ~/.config/termde/config.toml
  ~/shop/.termde/settings.toml (not read: the workspace is not trusted)
```

## For developers
`IWorkspace` (in `Termde.Sdk.Workspaces`) gives the folder opened, whether it is a workspace, its name, its folders, and whether it is trusted; a plain folder is never trusted. `WorkspaceService` in Core implements it:

- **Opening.** A hosted service opens the workspace before the configuration loads. `ConfigurationService.SetWorkspaceFileApplies` then lets `.termde/settings.toml` in only when the workspace is trusted, and it can let the file in or take it out later.
- **Reading.** `WorkspaceDefinition.Read` reads the file into a name, the folders, and the problems.
- **Storing.** `WorkspaceTrustStore` and `RecentWorkspaces` keep their TOML files in the state folder.
- **Events.** `WorkspaceChanged` is published when the name or folders change, and `WorkspaceTrustChanged` when the trust does.
- **Context keys.** `workspaceOpen` and `workspaceTrusted` let commands and bindings depend on the workspace, as Trust Workspace's `Enablement = "workspaceOpen && !workspaceTrusted"` does.
- **Switching.** `WorkspaceSwitch` carries a request to open another folder to `Program`, which builds a new host for it once the current one stops. A run that ends with a signal or a closed terminal never starts another. The session is saved before the host stops, so the next folder's host finds the last one's session saved.
- **The session.** `SessionService` (in `Termde.Core.Sessions`) saves and restores it, in a workspace only. Each `ISessionPart` keeps a table of its own, named by `Name`, with `Save` and `Restore`. It writes and reads the table through `SessionTable`, whose getters give a fallback for a value missing or of the wrong type, and whose path methods keep paths relative to the root. The parts are `CommandPalette` (`palette`), `FileExplorer` (`explorer`), `EditorSession` (`editors`), and `WorkbenchSession` (`workbench`). They are restored in that order, set in `TermdeHost.AddSession`: the workbench last, as it gives the focus back after the editors take it. A part with nothing to keep leaves its table empty, and the table is left out of the file. `SessionRestoring`, a hosted service after `DiskChangeWatching` and before `FileOpening`, gives the workbench the terminal's size first, so a panel can take the focus and an editor knows its rows, then restores. `Program.RunHost` saves once the frontend returns, with the editors still open. A change to the file's layout that an older termde would misread raises `SessionService.Version`.
- **Listing the files.** `IWorkspaceFiles.ListAsync` (in `Termde.Sdk.Workspaces`, implemented by `WorkspaceFiles` in Core) lists every file of the workspace's folders, each folder's in order and by path within it, for features that go through all of them, as the File Finder does ([file-finder.md](file-finder.md)). Git decides what is left out, as in the Explorer: in a repository, `git ls-files` gives the files it tracks (less those deleted from the disk and the submodules) and those it does not ignore, with every `.gitignore`, `.git/info/exclude`, and the user's excludes file counting, and with fsmonitor hooks turned off, as for every folder shown (`findings/0039`). Elsewhere, or without git, the folders are walked, leaving out `.git` folders and folders reached through links. The list stops at 100,000 files and says when it did. It is made off the loop thread, each time it is asked for, so it is never out of date.

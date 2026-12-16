# Workspaces
A workspace is a folder that holds a `.termde/workspace.toml` file. That folder is the workspace's root. The idea is the same as a VS Code workspace: it names the project, lists the folders the Explorer shows, and carries settings and key bindings for the project in `.termde/settings.toml`. Run configurations join it in Phase 12, and the state termde restores on reopening joins it with `session-persistence`. This guide covers how termde finds a workspace, the workspace file, trusting a workspace, the commands, opening another folder, and the code that reads it all.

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
- **Switching.** `WorkspaceSwitch` carries a request to open another folder to `Program`, which builds a new host for it once the current one stops. A run that ends with a signal or a closed terminal never starts another.
- **Listing the files.** `IWorkspaceFiles.ListAsync` (in `Termde.Sdk.Workspaces`, implemented by `WorkspaceFiles` in Core) lists every file of the workspace's folders, each folder's in order and by path within it, for features that go through all of them, as the File Finder does ([file-finder.md](file-finder.md)). Git decides what is left out, as in the Explorer: in a repository, `git ls-files` gives the files it tracks (less those deleted from the disk and the submodules) and those it does not ignore, with every `.gitignore`, `.git/info/exclude`, and the user's excludes file counting, and with fsmonitor hooks turned off, as for every folder shown (`findings/0039`). Elsewhere, or without git, the folders are walked, leaving out `.git` folders and folders reached through links. The list stops at 100,000 files and says when it did. It is made off the loop thread, each time it is asked for, so it is never out of date.

# The File Finder
The File Finder goes to any file of the workspace by typing a few letters of its path, in the style of fzf and telescope.nvim: a large box over the workbench, the filter typed at its top, the workspace's files ranked by how well they match, and the selected file's start previewed beside them. Ctrl+F opens it in the standard preset, as do File > Go to File and the command palette's `File: Go to File...`.

```
┌─ Go to File ───────────────────────────────────────────────────────────┐
│ > wbd                                                                  │
├────────────────────────────────────┬───────────────────────────────────┤
│ src/Termde.Core/Views/Workbench.D… │ /**                               │
│ tests/Termde.Core.Tests/Views/Wor… │ * Workbench.Dialogs.cs            │
│ docs/workbench.md                  │ * Author: Eric Hooks, 2026        │
│                                    │ * Purpose: The workbench's dialog │
│                                    │ * asked, the open one's selection │
│                                    │ * find bar, or the editor, while  │
│                                    │ * and completing it (as Open File │
│                                    │ * preview of its selected item, t │
│                                    │ * the middle of the window, or ov │
│                                    │ */                                │
└────────────────────────────────────┴───────────────────────────────────┘
```

It is a built-in extension, on by default, which the setting `extensions.file-finder.enabled` turns off ([Turning it off](#turning-it-off)).

## Keys
| Command | Keys | Does |
|---|---|---|
| `fileFinder.open` | `ctrl+f` (standard preset) | Opens the finder; also File > Go to File |
| `fileFinder.openInNewTab` | `ctrl+t`, in the finder (`pickList == fileFinder`) | Opens the selected file in a new tab |

In the finder, the pick list's keys apply ([workbench.md](workbench.md#dialogs)): typing filters, Up and Down (or Tab and Shift+Tab) move the selection, Page Up and Page Down move it by the rows shown, Enter opens the selected file in the current tab, and Escape closes the finder. A click on a file opens it as Enter does, and the wheel moves the selection. Ctrl+T is free in the standard preset, and acts only while the finder is open, as in telescope.nvim. The Vim preset keeps Ctrl+F as Vim's page down; Phase 7 gives the finder a key of its own there.

## What it lists
Every file of the workspace's folders, listed again each time the finder opens, so files made since are there ([workspaces.md](workspaces.md#for-developers)):

- **What git ignores is left out**, as in the Explorer with `explorer.hide-git-ignored` ([explorer.md](explorer.md)): in a git repository, the files git tracks and those it does not ignore. Outside one, or without git, every file but those in `.git` folders. Links to files are listed; folders reached through links are not.
- **The order** is each folder's files by path, case ignored, until something is typed.
- **Several folders:** in a workspace of several folders ([workspaces.md](workspaces.md#the-workspace-file)), each path starts with its folder's name, such as `api/src/Program.cs`.
- **The limit:** at most 100,000 files are listed; a workspace with more says so in the title, `Go to File: the first 100,000 files`.

## Finding a file
The filter is the pick list's ([workbench.md](workbench.md#dialogs)), on the path from the workspace folder: the letters typed must appear in order, not necessarily side by side, case ignored, so `wbd` finds `src/Termde.Core/Views/Workbench.Dialogs.cs`, as above. Words separated by spaces must each match, in any order, so `views core` finds it too. Letters at the starts of the path's parts, of words, and of camelCase parts, and letters side by side, rank highest; the shorter path wins a tie. The letters matched are drawn in `dialog.match`.

Filtering runs on the editor's loop at each key typed. A repository of a few thousand files filters in a few milliseconds, and the 100,000 files of the limit in under a tenth of a second ([findings/0043](../findings/0043-fuzzy-filter-traced-every-match.md)).

## The preview
Where the window is 92 columns wide or more, and 7 rows high or more, the selected file's start is shown at the right, past a line down the box; in a smaller window the paths take the whole box. The preview is read off the loop each time the selection changes, so the list never waits for it, and the one shown stays until the next arrives:

- **Text:** the first 200 lines of the file's first 64 KiB, read as UTF-8, its tabs expanded to the editor's tab stops (`editor.tab-size`). Lines are cut at the box's edge. Highlighting comes with syntax highlighting in Phase 6.
- **Binary files**, with a NUL byte in their first 8 KiB as git decides, show `Binary file`.
- **Empty files** show `Empty file`, as do named pipes, sockets, and devices, which are never opened: opening a pipe waits until another program writes to it ([findings/0041](../findings/0041-opening-a-pipe-froze-termde.md)).
- **A file that cannot be read** says why, such as `Could not read the file: Access to the path '…' is denied.`

## Opening the file
- **Enter** opens the file in the current tab, in place of the file it shows, as Vim's `:e` does: that file's buffer stays open without a tab, with any unsaved changes, which quitting still asks about, and opening it again shows it ([workbench.md](workbench.md#tabs)). A file that already has a tab shows that tab, and when the current tab is not a file's, such as the key bindings', or no tab is open, the file gets a tab of its own.
- **Ctrl+T** opens it in a new tab, after the others.

A file that looks binary asks first, as Open File does ([editor.md](editor.md#file-commands)).

## Ctrl+F and the find bar
While the finder is on, the standard preset gives it Ctrl+F, and the find bar for the current file moves to Ctrl+Shift+F. Terminals send Ctrl+Shift+F only with the kitty keyboard protocol, which termde uses where the terminal supports it, and many terminals keep it for their own search ([findings/0011](../findings/0011-chords-taken-before-termde.md)), so the find bar also opens with Ctrl+H (with the replacement's row), F3 and Shift+F3, Edit > Find, and the command palette ([editor.md](editor.md#find-and-replace)).

Either key can be bound to something else, in `[[keys.bindings]]` of `config.toml` or a workspace's `.termde/settings.toml`, whose bindings win over the preset's ([configuration.md](configuration.md#key-bindings)). To keep Ctrl+F for the find bar and open the finder with Ctrl+K Ctrl+F:

```toml
[[keys.bindings]]
keys = "ctrl+f"
command = "find.open"

[[keys.bindings]]
keys = "ctrl+k ctrl+f"
command = "fileFinder.open"
```

A binding applies only where its command does: `find.open` works in an editor's text and in the find bar, so with the first binding alone, Ctrl+F opens the find bar there, and the finder everywhere else, as in the Explorer.

## Turning it off
```toml
[extensions.file-finder]
enabled = false
```

Turned off in `config.toml` or a workspace's settings, the finder goes at once, without a restart: its commands leave the command palette and the File menu, its keys are taken away, Ctrl+F opens the find bar again, and Ctrl+T is free. Turned on again, it all comes back. Another extension can take its place: turn it off, and bind Ctrl+F to the other's command.

## Built as an extension
The finder is written only against `Termde.Sdk`, as a plugin would be, in its own project, `extensions/Termde.Extensions.FileFinder`; the architecture tests check that it references no other part of termde, and that nothing but the application references it. It uses:

| From the SDK | For |
|---|---|
| `IExtension` (`Termde.Sdk/Extensions`) | Its id, `file-finder`, which names its setting, and its name and description |
| `ICommandContributor`, `IKeyBindingContributor`, `IPresetKeyBindingContributor`, `IMenuContributor` | Its two commands, Ctrl+T in every preset, Ctrl+F and Ctrl+Shift+F in the standard preset, and File > Go to File |
| `IWorkspaceFiles`, `IWorkspace` | The files, and whether to name their folders |
| `IDialogService.PickAsync` | The list, with its `Id` (`fileFinder`, in the context key `pickList` while it is open) and its `Preview` ([workbench.md](workbench.md#dialogs)) |
| `IWorkbench.AcceptDialog` | Ctrl+T answering the list as Enter does, after noting that the file goes in a new tab |
| `IFileOpener` | Opening the file in the current tab (`EditorPlacement.ActiveTab`) or a new one (`OwnTab`) |
| `ISettings` | The editor's tab size, found by its key, `editor.tab-size`, as the core defines it |

**Extensions** are added to the container as extensions only, never as the contributors they are, in `TermdeHost.AddExtensions`:

```csharp
services.AddSingleton<IExtension, FileFinderExtension>();
```

`ExtensionHost` (`Termde.Core/Extensions`) runs them:

- **Settings:** each extension gets `extensions.<id>.enabled`, true by default (`ExtensionHost.EnabledSetting`), and the settings it contributes itself, all registered whether it is on or off.
- **Commands:** when the host starts, after the built-in commands are registered (`ExtensionLoading`), the commands of each extension that is on are registered. When its setting turns it off, they are taken away (`ICommandRegistry.Register`'s registrations disposed); when it turns it on, they come back. An extension one of whose commands is refused, as when its id is taken, stays off, its other commands taken back, and the log says why.
- **Key bindings:** the host is the last contributor of both binding layers, so an extension's binding wins over a built-in one for the same keys in the same layer, as the finder's Ctrl+F does over find's. Only extensions that are on contribute. Turning one on or off publishes `ExtensionsChanged`, and `DefaultLayer` and `PresetLayer` (`Termde.Core/Keymaps`) fill their layers again.
- **Menu items:** every extension's, since a menu shows an item only while its command is registered.

The configuration loads after the extensions start, so one the user turned off is on for a moment while termde starts, and turned off before anything is drawn. Phase 17's `plugin-loader` loads the built-in extensions like any plugin, and `plugin-manager-view` lists, turns off, and replaces them.

## What comes later
The Vim preset has no key for the finder, whose Ctrl+F is Vim's own; the command palette opens it, and any key can be bound to it. Still to come are highlighting in the preview and a list of the open buffers, which finds those without a tab (Phase 8's `:ls`).

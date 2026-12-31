# Buffers
The buffers termde has open: `BufferManager` and `EditorBuffer` in `Termde.Core/Buffers`. A buffer is a file open for editing (its `TextFile`: the text, its undo history, and how it is stored, see [files.md](files.md)) with a number and a place in the order of use. Editors show buffers ([editor.md](editor.md)), one editor for each buffer for now; the model lets several editors show one buffer, for split panes later.

Use the manager and its buffers on the editor loop. Changes it finds on disk, the terminal regaining focus, and setting changes are posted there.

## Numbers, names, and order
- **Numbers** start at 1, in the order buffers open, and are never reused while termde runs, so a number always means the same buffer, as in Vim (`:ls`, `:b 3`). `Buffers` lists the open buffers by number; `TryGet(id, out buffer)` finds one.
- **Names**: a buffer with a file is named by its file name; an untitled buffer is `Untitled-1`, `Untitled-2`, and so on, taking the lowest number no open untitled buffer has, as VS Code does.
- **Order of use**: `RecentlyUsed` lists the buffers the most recently used first. Opening, creating, and `Activate` (as showing a buffer in an editor does) put a buffer first. When a tab closes, the editor area shows the view shown before it, which for buffers is this order ([workbench.md](workbench.md#tabs)).

## Opening and closing
| Method | What it does |
|---|---|
| `Open(path, allowBinary)` | Opens a file, or the buffer already open for it (the same file through a symbolic link included), and makes it the most recent. A file that does not exist opens empty, and saving creates it; a folder throws `IOException`, a binary file `NotTextFileException` unless allowed. The file's warnings (an encoding it was not valid in, mixed line endings) are posted as notifications |
| `CreateUntitled()` | Creates an empty untitled buffer |
| `Find(path)` | The buffer open for a file, or null |
| `SaveAsync(buffer, overwrite)` | Saves the buffer's file (see [files.md](files.md), "Saving") and marks it in sync with the disk |
| `SaveAsAsync(buffer, path)` | Saves under another path, which becomes the buffer's file; refused when another buffer has that file open |
| `Reload(buffer, encoding)` | Reads the buffer's file again, as one edit Undo takes back, optionally in an encoding chosen ([Files changed on disk](#files-changed-on-disk)) |
| `ChangeEncoding(buffer, encoding)`, `ChangeLineEnding(buffer, lineEnding)` | Change what the next save writes: the encoding leaves the buffer as it is, and a new line ending marks it modified |
| `MoveAsync(source, target, move)`, `DeleteAsync(path, delete)` | Move or delete a file or folder with the buffers of its files ([Files moved and deleted by termde](#files-moved-and-deleted-by-termde)) |
| `FindAtOrBelow(path)` | The buffers open for a file, or for the files in a folder, by number |
| `Close(buffer, discardChanges)` | Closes a buffer and disposes its file; a buffer with unsaved changes needs `discardChanges` (Vim's `:bd!`), and one being saved or moved cannot close |

`Changed` reports what happens to buffers (`BufferChange`): `Opened`, `Closed`, `Activated`, `PathChanged` (saved under another name, or its file moved), `Saved`, `ModifiedChanged`, `DiskStateChanged`, and `PropertiesChanged` (the file became read-only or writable, or a reload or save changed its encoding or line ending; the status bar shows all three). Its handlers must not edit buffers, since it can be raised while a buffer reports an edit.

## Unsaved changes
`HasUnsavedChanges` tells whether quitting must ask, and `GetUnsaved()` lists the buffers with unsaved changes, by number, for the question ([editor.md](editor.md#file-commands)): closing a tab and quitting ask whether to save them, then close with `discardChanges` or save first. A buffer is modified when its undo history is not at the step that was saved (`UndoHistory.IsModified`), which includes an untitled buffer with text and a buffer whose file was deleted on disk.

Each buffer's undo history keeps `editor.undo-limit` steps (1,000 by default, Vim's `undolevels`); changing the setting applies to the open buffers at once.

## Files changed on disk
The manager watches the files of the open buffers, and checks them all when the terminal regains focus, because watchers can miss changes (network file systems, a sleeping laptop). `CheckAll()` checks them on demand (Vim's `:checktime`).

| On disk | The buffer has no unsaved changes | The buffer has unsaved changes |
|---|---|---|
| The file changed | Reloaded, as one edit that can be undone; nothing is posted | `DiskState.Changed`, and the user is asked what to do |
| The file was deleted | `DiskState.Deleted`, with a warning; the buffer stays open and becomes modified, so closing it asks, and saving writes the file again | The same |

For a buffer in `DiskState.Changed`, the user's choices are:
- `Reload(buffer)` reads the file again: one edit that can be undone, after which the buffer is saved.
- `KeepChanges(buffer)` keeps the buffer's text; the buffer stays modified, and the next save overwrites the file without asking again. A later change on disk is noticed again.
- Saving without choosing fails with `FileChangedOnDiskException`, so the save command asks whether to overwrite.

The question is a dialog ([workbench.md](workbench.md#dialogs)), asked once for each buffer that comes into conflict with its file (`DiskChangeConfirmation`, in `Termde.Core/Editors`):

```
┌─ File Changed on Disk ───────────────────────────────────┐
│ a.txt changed on disk while it had unsaved changes.      │
│ Reload it from the disk, or keep your changes and save   │
│ over it?                                                 │
│                                                          │
│             [ Reload ]  [ Keep My Changes ]              │
└──────────────────────────────────────────────────────────┘
```

Reload calls `Reload`, and Keep My Changes, selected when the dialog opens since it loses nothing, `KeepChanges`. Escape decides later: the buffer stays marked, its tab says `(changed on disk)`, and it is not asked about again while it stays marked; saving it asks whether to overwrite the file or reload it, and Revert File reloads it ([editor.md](editor.md#file-commands)). A reload that fails leaves the buffer marked, with an error that says why. The question is taken back when the buffer closes, or when its file stops being in conflict before it is answered (deleted, or put back as it was).

A file that cannot be read again (it became binary, or unreadable) leaves the buffer's text as it is, marked `Changed`, with a warning. `Reload` is also Revert File, Reopen with Encoding (with the encoding chosen), and Vim's `:e!` (Phase 8).

**Watching.** On Linux every `FileSystemWatcher` takes one of the user's inotify instances, often limited to 128 (`findings/0027`), so the files of one folder share one watcher of that folder (`FileSetWatcher`), whatever their number. A watcher sees a file written, replaced by a rename (as safe saves do), or deleted, and the checks run once the folder has been quiet for 150 ms, so a burst of writes is checked once. termde's own saves are not mistaken for changes: a check skips a buffer while it is being saved, and a save records the file as it wrote it, so the check after it finds nothing.

## Files moved and deleted by termde
A file that another program renames looks deleted, as above, since nothing says where it went. When termde moves or deletes files itself, as the Explorer's commands do ([explorer.md](explorer.md#files-and-folders)), it goes through the manager, which is given the work on the disk as a function:

```csharp
await buffers.MoveAsync(source, target, () => Task.Run(() => FileOperations.Move(source, target)));
await buffers.DeleteAsync(path, () => trash.MoveToTrashAsync(path, cancellationToken));
```

1. Each buffer of a file at or below the path is **held** (`TextFile.HoldAsync`): a save under way is waited for, and one asked for meanwhile waits for the end and goes where the file is then. Checks for changes on disk skip it, and it cannot close. Its text can still be edited.
2. The work is done. When it fails, the exception reaches the caller and the buffers are let go as they were.
3. **After a move** each buffer takes its new path, with its text, undo history, unsaved changes, encoding, and line ending; the new place's `.editorconfig` applies, `Changed` reports `PathChanged`, and the file is watched there. **After a deletion** the buffers without unsaved changes close, and the others stay open in `DiskState.Deleted`.
4. The buffers that stay are checked, for what happened on disk meanwhile.

`MoveAsync` refuses, before anything is done, a target that another buffer has open, which may be a file not on disk yet.

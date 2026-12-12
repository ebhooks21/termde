# 0017: Files on /tmp and other internal mounts cannot be moved to the trash

- **Date:** 2026-12-08
- **Status:** Resolved
- **Found in:** Phase 1, `platform-services`

## Context
`FreedesktopTrash` moves an item into the home trash (`~/.local/share/Trash`) with rename(2). An item on another file system cannot be renamed there (EXDEV), so termde asks gio(1), or trash-put(1), to put it in the trash directory at the top of its own file system, as the freedesktop.org Trash specification describes.

## Symptoms
Trashing `/tmp/termde-crossfs-check.txt` on a system where `/tmp` is a tmpfs and the home directory is on ext4:
```
IOException: /tmp/termde-crossfs-check.txt could not be moved to the trash by gio: gio: file:///tmp/termde-crossfs-check.txt: Trashing on system internal mounts is not supported
```
The file stays where it was and the home trash holds nothing for it.

## Cause
GLib refuses to create trash directories on mounts it considers internal to the system (tmpfs at `/tmp`, `/run`, `/dev/shm`, and other virtual file systems), because their contents do not survive a reboot. The home trash cannot take the item either: renaming across file systems is impossible, and copying would defeat the purpose (a large tree would be duplicated before the original is deleted). File managers behave the same way; GNOME Files offers to delete such files permanently.

`/tmp` is a tmpfs by default on Arch (and Manjaro, this machine), Fedora, and Debian 13, so this is common, not an edge case.

## Resolution
Nothing to change in the trash: the error is correct and says why. The caller must handle it, as the `ITrash` contract states. The Explorer's Delete (Phase 5, `file-operations`) does: when `MoveToTrashAsync` fails, it asks whether to delete the item permanently, naming the item and the reason, with Cancel selected (`ExplorerFileActions.DeleteAsync`). A helper that does not finish within its time was not among the failures `ITrash` promises, a `TimeoutException` rather than an `IOException`, and now is. `ExplorerFileCommandsTests.WhatTheTrashRefusesIsOfferedToBeDeleted` checks the question, and the pseudo-terminal checks answer it for a file the trash really cannot take.

## References
- freedesktop.org Trash specification 1.0: "Trash directories" (home trash and `$topdir/.Trash-$uid`)
- GLib's local file trash implementation (`gio/glocalfile.c`), the source of the error message

# 0027: Each FileSystemWatcher takes an inotify instance of its own on Linux

- **Date:** 2026-12-09
- **Status:** Resolved
- **Found in:** Phase 2, `buffer-manager`

## Context
Choosing how the buffer manager watches the files of open buffers. The configuration's `FileChangeWatcher` makes one `FileSystemWatcher` per file, which is fine for its two files; an editor can have hundreds of files open.

## Symptoms
A small program made 200 watchers of one folder and counted the process's inotify file descriptors (`/proc/self/fd` links to `anon_inode:inotify`):

```
before: 0; max_user_instances 1024
after 200 watchers: 200
```

Each watcher took an inotify instance of its own. The limit is per user, across every program (`fs.inotify.max_user_instances`): 1024 on the machine measured, but 128 by default on many distributions, shared with other editors, file managers, and build tools. Past it, creating a watcher fails with an `IOException`, and a file would silently stop being watched.

## Cause
.NET's Linux `FileSystemWatcher` calls `inotify_init` for every instance rather than sharing one instance across the process. Watches within an instance (`max_user_watches`) are far more plentiful.

## Resolution
`FileSetWatcher` (`src/Termde.Core/Files/FileSetWatcher.cs`) watches a changing set of files with one `FileSystemWatcher` per folder, shared by every open file in it and stopped with the folder's last file, and reports which files changed. The buffer manager uses it; checks when the terminal regains focus cover anything a watcher misses. `FileSetWatcherTests.FoldersShareAWatcher` checks the sharing.

## References
- `docs/buffers.md`, "Files changed on disk"
- [inotify(7)](https://man7.org/linux/man-pages/man7/inotify.7.html), "/proc interfaces"

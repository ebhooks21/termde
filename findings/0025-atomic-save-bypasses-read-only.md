# 0025: Saving by renaming a temporary file gets around a read-only file's permissions

- **Date:** 2026-12-09
- **Status:** Resolved
- **Found in:** Phase 2, `file-io-encoding`

## Context
Designing atomic saves: the new contents are written to a temporary file beside the old one, which then replaces it in one rename, so a crash or a full disk never leaves half a file.

## Symptoms
On Linux and macOS, a file with mode `0444` in a folder the user can write is replaced without complaint:

```
$ chmod 444 notes.txt
$ echo new > .notes.txt.tmp && mv -f .notes.txt.tmp notes.txt   # what an atomic save does
$ cat notes.txt
new
```

The replacement also gets the temporary file's owner and the user's default permissions unless they are copied, and a file with other hard links is parted from them: the other names keep the old contents.

## Cause
Renaming and deleting are permissions of the folder, not of the file, so `rename(2)` succeeds whatever the file's own mode says. The renamed file is a new inode, with its own owner, mode, and link count.

## Resolution
`SafeFileWriter.Write` (`src/Termde.Core/Files/SafeFileWriter.cs`) refuses an existing file the user may not write before anything else: `access(2)` with `W_OK` on Linux and macOS (which also covers read-only file systems and the root user), the read-only attribute on Windows (`UnixFileSystem.CanWrite`, `SafeFileWriter.IsReadOnly`). It then:
- copies the file's Unix mode to the temporary file, and on Linux its owner and group (read with `statx(2)`, set with `chown(2)`);
- writes in place instead when the file has more than one hard link, when its owner cannot be kept, or when the folder cannot be written;
- follows symbolic links, so the file they lead to is replaced and the link stays.

`TextFile.IsReadOnly` shows the state when the file is opened, and `CheckDisk` updates it. Tests: `SafeFileWriterTests` and `TextFileTests.ReadOnlyFilesAreNotSaved`, which skip when the user can write any file, as root can.

## References
- `docs/files.md`, "Saving"
- [rename(2)](https://man7.org/linux/man-pages/man2/rename.2.html), [access(2)](https://man7.org/linux/man-pages/man2/access.2.html), [statx(2)](https://man7.org/linux/man-pages/man2/statx.2.html)

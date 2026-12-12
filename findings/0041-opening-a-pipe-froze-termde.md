# 0041: Opening a named pipe froze termde

- **Date:** 2026-12-12
- **Status:** Resolved
- **Found in:** Phase 5, `file-operations`

## Context
The Explorer shows every entry of a folder, named pipes, sockets, and devices among them, and Enter opens the one selected. The command line and Open File can name one too.

## Symptoms
With a pipe in the folder (`mkfifo pipe`), opening it stopped termde: nothing was drawn, and no key did anything, Ctrl+Q included. It went on as soon as another program wrote to the pipe (`echo > pipe`).

## Cause
Opening a pipe for reading waits until a program opens it for writing (`fifo(7)`), and `TextFile.Open` reads on the editor loop, so the whole program waited. .NET's `File.Exists` is true for pipes, sockets, and devices, so nothing had told them from files. A device is as bad: `/dev/zero` never ends.

## Resolution
`SpecialFiles.IsSpecial` reads the type of what is at a path, through links, with `statx` before anything opens it, and `TextFile` refuses what is neither a file nor a folder: `It is a pipe, a socket, or a device, not a file with text.` `SafeFileWriter` refuses to save to one in the same way, and copying a folder leaves them out (`src/Termde.Core/Files/SpecialFiles.cs`, `TextFile.cs`, `SafeFileWriter.cs`, and `FileOperations.cs`). `TextFileTests.PipesAndDevicesAreRefused` checks a pipe, a link to one, `/dev/zero`, and saving over a pipe.

The type is known on Linux only; on macOS the check finds nothing until Phase 16.

## References
- fifo(7), statx(2)

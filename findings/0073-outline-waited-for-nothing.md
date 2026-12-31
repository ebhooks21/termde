# 0073: The outline waited for files it did not have to read

- **Date:** 2026-12-31
- **Status:** Resolved
- **Found in:** Phase 9, `lsp-navigation`

## Context
Lists of places show lines of files. `CodeLines.ReadAsync` takes them from the open files, and reads the others from disk on another thread.

## Symptoms
`TheOutlineIsListed` failed in some runs of the whole core suite: no list was open yet when the test looked for it.

## Cause
`ReadAsync` went to another thread and back also when there was no file to read. The outline is always of an open file, so it always waited for nothing, for as long as the machine was busy.

## Resolution
`ReadAsync` returns at once when every file is open.

## References
- `src/Termde.Core/Navigation/CodeLines.cs` (`ReadAsync`)
- `tests/Termde.Core.Tests/Navigation/CodeNavigationTests.cs` (`TheOutlineIsListed`)

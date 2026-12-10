# 0031: Reloading an unmodified buffer reported it modified, then saved

- **Date:** 2026-12-10
- **Status:** Resolved
- **Found in:** Phase 3, `status-bar`

## Context
`status-bar` added a test that a file reloaded from disk with another line ending reports `BufferChangeKind.PropertiesChanged` and nothing else. The buffer had no unsaved changes before the reload and none after it.

## Symptoms
`BufferManager.Changed` reported `ModifiedChanged` twice before `PropertiesChanged`: once as the buffer became modified, and once as it stopped being modified. Nothing on screen showed it, because `EditorService` posts its refresh to the loop, and by the time the refresh ran the buffer was unmodified again. But a handler that acts at once, such as one that draws a modified marker or asks about unsaved changes, would have seen a buffer with unsaved changes that never existed.

## Cause
`TextFile.Reload` puts the file's text in as an edit that can be undone, inside an undo transaction, then calls `UndoHistory.MarkSaved`. Those were two changes of the history, and `UndoHistory` raises `Changed` after each change that alters `CanUndo`, `CanRedo`, or `IsModified`. The edit, still inside the transaction, made the text modified (an open transaction's edits count), and the save point made it unmodified again. `BufferManager` turns each change of `IsModified` into `ModifiedChanged`.

## Resolution
`UndoHistory.RecordSaved(edit)` (`src/Termde.Core/Text/UndoHistory.cs`) runs the edits in a transaction and moves the save point to their result, all as one change of the history. `UndoHistory.Update` now counts the changes running one inside another and raises `Changed` only when the outermost ends, comparing what it reports before and after. So a reload raises `Changed` once, for `CanUndo`, and `IsModified` is never true on the way. `TextFile.Reload` (`src/Termde.Core/Files/TextFile.cs`) records the reload this way, after reading the file's encoding, line ending, and `.editorconfig`, so the one change is reported with the file already up to date. `UndoHistoryTests.EditsRecordedAsSavedAreReportedOnce`, `TextFileTests.ReloadingIsAnEditThatCanBeUndone`, and `BufferManagerTests.UnmodifiedBuffersReload` and `FilePropertyChangesAreReported` check it; the last three failed before the change.

## References
- `docs/text.md` ("Undo and redo") and `docs/files.md` ("Changes on disk").

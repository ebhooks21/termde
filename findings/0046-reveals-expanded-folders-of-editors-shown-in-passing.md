# 0046: Restoring a session expanded the folders of editors that were on top only in passing

- **Date:** 2026-12-29
- **Status:** Resolved
- **Found in:** Phase 5, `session-persistence`

## Context
Restoring a workspace's session opens each file of its tabs in turn, then shows them again in the order they were last shown, so the one that was on top ends on top. The Explorer selects the active editor's file whenever another editor comes to the top (`explorer.auto-reveal`), expanding the folders down to it. The per-commit checks run the Core tests five times for each commit.

## Symptoms
One run in twenty of `SessionRoundTripTests.ClosingAndReopeningRestoresTheSession` timed out waiting for the Explorer's rows. With the rows put in the failure, it reproduced once in 25 runs of the Core tests:

```
DIAG rows: ▸ .termde | ▾ docs |     c.md | ▾ src |   ▾ lib |       b.cs |     a.cs ;
expanded: .../docs, .../src, .../src/lib ; selected: .../src/a.cs
```

`docs` was expanded though the session had only `src` and `src/lib`. `docs/c.md` was one of the files restored, not the one on top.

## Cause
`Workbench.Publish` raises `ActiveEditorChanged` at once, so each editor the restore shows started a reveal of its file. Each reveal cancels the one before it (`FileExplorer.RevealAsync`). But `Workbench.RevealTreeItemAsync` checks for cancellation only after it has awaited something, and it awaits only the children it does not have yet. When the tree already had the folder's entries, the reveal of `docs/c.md` expanded `docs` there and then, before awaiting `docs`'s own entries. The next editor's reveal cancelled it, but `docs` stayed expanded.

Usually the tree did not have the entries yet, since the restore runs straight after the Explorer opens, and every reveal waited for them and then stopped when it saw it was cancelled. But `FileExplorer.GetChildrenAsync` lists the folder in `Task.Run`. When the thread pool finished the listing before the `await` looked at it, the `await` went on without posting, as it does for any finished task. The entries were in the tree inside `OpenTreeView`, before the restore began.

Opening several files named on the command line (`FileOpening`) did the same, in the same rare case.

## Resolution
`FileExplorer.OnActiveEditorChanged` (`src/Termde.Core/Explorer/FileExplorer.cs`) no longer reveals at once. It posts one reveal to the loop, and a change while one is posted adds nothing. When the loop runs it, it reveals the file of the editor on top then (`RevealActiveFile`). Editors shown one after another in one go, as a session restores them or the command line opens them, make one reveal, of the one left on top. An editor shown on its own is revealed as before, a moment later. Reveal Active File and the reveal after a rename or move still reveal at once, since each reveals one file.

`FileExplorerTests.EditorsShownInOneGoRevealOnlyTheLast` lists the tree first, then opens two files in one go. It failed every time before the change and passes after it. The Core tests then passed in 25 runs.

An explicit reveal still expands as it goes, even when a later one cancels it (`TheLastFileRevealedIsSelected`): that is what a reveal asked for does. Follow an event that can fire several times in one action by posting the work once, rather than starting it on each.

## References
- `Workbench.RevealTreeItemAsync`: expands each folder on the path, and awaits only the entries it lacks.
- [await and completed tasks](https://learn.microsoft.com/dotnet/csharp/asynchronous-programming/task-asynchronous-programming-model): an `await` on a task that has already finished goes on at once, on the same thread, without posting to the context.

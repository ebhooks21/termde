# 0061: A list made anew in the editor input's view published forever

- **Date:** 2026-12-30
- **Status:** Resolved
- **Found in:** Phase 8, `ex-command-line`

## Context
`VimEngine.View` makes an `EditorInputView`, a record, each time it is read. After anything changed in the workbench, the engine compares the view before and after it brings its mode in line, and asks for a redraw when they differ. A redraw is a change in the workbench too.

## Symptoms
The first test that completed a command ended the test process with a stack overflow: `Workbench.Publish`, `VimEngine.Settle`, `Workbench.RefreshEditorInput`, and `Workbench.Publish` again.

## Cause
The view got the choices of the completion as a list made each time it was read. Records compare a list by reference, so two views of the same state were never equal, and each redraw asked for the next.

## Resolution
- The completion makes the list of titles once, and the view hands out that one.
- `docs/vim-mode.md` says that what `View` returns must be equal until something changes.

## References
- `src/Termde.Core/Vim/VimEngine.CommandLine.cs` (`LineCompletion.Titles`)
- `src/Termde.Core/Vim/VimEngine.cs` (`Settle`)

# 0036: Typing over a closing bracket split the typing's undo step

- **Date:** 2026-12-11
- **Status:** Resolved
- **Found in:** Phase 4, `editing-behaviors`

## Context
`editing-behaviors` makes brackets and quotes close themselves, as VS Code does: typing `(` inserts `()` with the cursor between them, and typing `)` there goes over the `)` the editor added rather than inserting another. Since `standard-keymap`, a run of typing is one undo step: each typed character is an edit with the merge key `type`, and `UndoHistory` merges it into the last step when that has the same key and nothing came between, including the cursor moving: the new step's selections before must be the last step's selections after (`UndoHistory.CanMerge`).

## Symptoms
In `EditorTypingTests.BracketsCloseThemselves`, typing `f`, `(`, `[`, `x`, `]`, `)`, `)` gave `f([x]))`, as expected, but one undo left `f([x])` instead of taking back the whole run:

```
Assert.Equal() Failure: Strings differ
Expected: ""
Actual:   "f([x])"
```

Typing `]` and `)` over the closing brackets made no edit; they only moved the cursor past each one. The next `)`, an edit, then started a step of its own, so undo took back the run in two pieces, split where the closing brackets were typed over.

## Cause
A closing character typed over is part of the typing, but to the history it looked like any other cursor move: the step before it ended with the cursor before the `]`, and the next edit started with the cursor after the `)`. `CanMerge` saw selections that had moved, and rightly for a move by the arrow keys or a click, it started a new step. Nothing told it that this move was typing.

## Resolution
`UndoHistory.MoveSelectionsAfter(from, to)` (in `src/Termde.Core/Text/UndoHistory.cs`) moves the selections the last step ends with, but only when they are the ones the cursors moved from and nothing came between (no `Break`, no open transaction). `Editor.Land` calls it when an edit only moves the cursors (`src/Termde.Core/Editors/Editor.Editing.cs`), which typing over a closing character is the only use of. The next typed character then merges, and redo puts the cursor after the closing character. Moves by keys and clicks still go through `MoveTo`, which breaks the run as before. `UndoHistoryTests.ACursorMovedWithinTypingKeepsItOneStep` and `EditorTypingTests.BracketsCloseThemselves` check this.

## References
- `docs/editor.md` ("Typing help": all of it is part of the typing's undo step).
- VS Code's `editor.autoClosingOvertype`, whose default `auto` types over only the closing characters it added.

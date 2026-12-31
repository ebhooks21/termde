# 0064: An undo group took longer with each edit

- **Date:** 2026-12-31
- **Status:** Resolved
- **Found in:** Phase 8, `ex-commands-core`

## Context
All that a line of Vim's command line does is one undo group, as a macro is, and `:g/a/s/a/b/` makes one edit for each line with a match.

## Symptoms
`:g/a/s/a/bc/` on 20,000 lines took 12.7 seconds, and 3.8 on 5,000. `:g/a/d` on 20,000 took 1.5: its edits touch, so they are one changed range.

## Cause
Each edit merged into the group's step at once. That composed the step's ranges with the new one, and then compared the text of ranges of the same length, going through all ranges there were. The time grew with the square of the number of edits. Macros and long Insert sessions paid the same.

## Resolution
A step with 64 ranges or more keeps its newest ones apart, and composes them with the others only once their number squared is more than that of the others, or when the ranges are needed. The end of a group composes them too, and drops the step when the edits came back to the text they started with.

The tests then showed a second cost: the time was up to ten times as long beside other tests. Each step of `:g` also published a snapshot of the whole window, 40 to 95 KB for each line, and the hundreds of garbage collections that took stop every thread. The workbench now holds what the editor shows until `:g` is done or asks something (`Workbench.HoldsEditorView`). With both changes the 20,000 lines take about a second.

## References
- `src/Termde.Core/Views/Workbench.Editors.cs` (`HoldsEditorView`)
- `src/Termde.Core/Text/UndoHistory.cs` (`UndoStep.Follow`)
- `tests/Termde.Core.Tests/Text/UndoHistoryTests.cs` (`AGroupMayHaveManyEdits`)
- `tests/Termde.Core.Tests/Vim/VimTextCommandTests.cs` (`ManyLinesAreFast`)

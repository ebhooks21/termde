# 0047: Status messages were cut short once the status bar had more segments

- **Date:** 2026-12-29
- **Status:** Resolved
- **Found in:** Phase 6, `filetype-detection`

## Context
`filetype-detection` adds two segments at the right of the status bar, the indentation in effect (`Spaces: 4`) and the file type (`Plain Text`), between the cursor's line and column and the encoding. With an editor open, the right end now takes about 56 cells instead of about 29.

## Symptoms
At 80 columns, a status message beside an editor's status showed only its first few words. The pseudo-terminal check of trusting a workspace failed: it waited for `Trusted Shop: its settings apply` in the status bar, and the bar showed `Trusted Shop: i…`. In `WorkspaceCommandsTests.InitializeMakesTheFolderAWorkspace`, at 100 columns, the message `shop is a workspace now: its file is open to edit` came out as `shop is a workspace now: its file is…`.

## Cause
`StatusBarLayout` first cuts every segment that may be shortened down to 10 cells. Only then does it leave segments out, the lowest priority first, until the rest fit at their shortest. After that, the cells left over go back to the shortened segments, the highest priority first. A message has the highest priority (300), and the encoding has the lowest (25). But a message may be shortened, so at its shortest it takes only 12 cells, and everything fitted without leaving anything out. The message got the cells left over, and those were too few to show it.

That order suits the file's path. The path is shortened from its start, keeping the file's name, so the segments after it can stay. It does not suit a message, which has to be read whole, and is gone after five seconds anyway.

## Resolution
`StatusSegment` has a new property, `KeepWhole` (`src/Termde.Sdk/Views/StatusBarView.cs`). While a segment of lower priority is still in the bar, `StatusBarLayout.Shortest` counts a segment kept whole at its full width. So the segments below it are left out before it is shortened. Once none is left, it is shortened as before. The workbench's message and the icon bar's selection keep themselves whole (`Workbench.ShowStatusMessage`, `Workbench.IconBar.cs`). The path does not, so a narrow window still cuts the path before it leaves anything out.

`StatusBarLayoutTests.ASegmentKeptWholeLeavesTheLessImportantOutFirst` covers the order. The workspace test at 100 columns and the pseudo-terminal check at 80 see the messages whole again.

## References
- `docs/workbench.md`, "Status bar" and "Adding segments"

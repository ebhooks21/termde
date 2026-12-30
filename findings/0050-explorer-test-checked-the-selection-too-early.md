# 0050: An Explorer test checked the selection before the command made it

- **Date:** 2026-12-30
- **Status:** Resolved
- **Found in:** Phase 6, `syntax-highlighting`, while verifying its commits; the test is from Phase 5

## Context
The core's tests ran again and again while the pseudo-terminal checks and another build kept the machine busy.

## Symptoms
`ExplorerFileCommandsTests.InsertCreatesAFileWhereTheSelectionIs` failed in one run of five on a commit that does not touch the Explorer, and passed in the others.

## Cause
The test, not the Explorer. After New File makes the folder `src/docs`, the test waited until the tree showed the row `docs`, then checked at once that it was selected. Two things show that row: the command, which refreshes the folder and then selects the new one, and the watching of the disk, about 100 ms after the change. On a busy machine the watching can be first, and then the selection is still where it was.

With a delay of 300 ms put before the command's refresh, the test failed 3 times of 3, with `src/a.txt` selected instead of `src/docs`.

## Resolution
The test waits until the folder is selected. With the same delay it passed 3 times of 3.

A row in the tree does not say that the command that made it is done. Wait for what the test is about to check.

## References
- `findings/0044`, another race between a test and the watching of the disk
- `ExplorerFileActions.CreateAsync`

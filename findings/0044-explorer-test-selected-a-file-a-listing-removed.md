# 0044: An Explorer test selected a file that an older listing then removed

- **Date:** 2026-12-16
- **Status:** Resolved
- **Found in:** Phase 5, `file-finder`, in a test from `file-operations`

## Context
Each commit is built and tested in a worktree of its own before a feature is handed over, the core's tests five times ([0042](0042-two-tests-depended-on-the-thread-pool.md)). In `file-finder` one of those 30 runs failed in an Explorer test that the feature did not change.

## Symptoms
```
failed Termde.Core.Tests.Explorer.ExplorerFileCommandsTests.FailuresAreReported (330ms)
  Assert.Equal() Failure: Strings differ
                                               ↓ (pos 34)
  Expected: "/tmp/termde-explorer-files-AS9ji8/c.txt"
  Actual:   "/tmp/termde-explorer-files-AS9ji8/d.txt"
    at Termde.Core.Tests.Explorer.ExplorerFileCommandsTests.Select(String[] paths)
    at Termde.Core.Tests.Explorer.ExplorerFileCommandsTests.FailuresAreReported()
```

The other 29 runs passed.

## Cause
The test, not the Explorer. To check that a copy and a rename report a file that went before they ran, the test deletes `c.txt`, has the copy fail, writes `c.txt` again, and selects it. The Explorer watches its folders on the real clock, 100 ms after a change: the deletion's change lists the folder on the thread pool, and the answer comes back to the editor's loop. When that listing ran after the copy failed and before `c.txt` was written again, but came back only after the next step had begun, the order was:

1. The tree still showed `c.txt`, as no listing had come back since it went, so revealing it selected it at once.
2. The test loop runs everything posted before it returns, and the listing came back then, without `c.txt`. The tree removed it, and its selection moved to the next row, `d.txt`.

Each listing was right when it was taken, and the next one, from writing `c.txt` again, shows it once more; a file deleted and written again in a few milliseconds is gone from the tree for that long in termde too. Sleeping 300 ms before running what was posted after the copy failed, and 300 ms after it, made the test fail 3 times of 3, with the message above.

## Resolution
After the copy fails, the test waits until the tree shows `c.txt` gone, then writes it, and waits until the tree shows it again before selecting it. With the same sleeps it passed 3 times of 3, and the core's tests passed 5 runs of 5 without them. The other tests that delete files under the Explorer already wait for its rows.

When a test changes the disk under a tree that watches it, wait for the tree to show each change before the next step that relies on it.

## References
- `FileExplorer.OnDiskChanged` and `Workbench.LoadChildrenAsync`: a listing that comes back before a later one is shown, and an older one after it is dropped.

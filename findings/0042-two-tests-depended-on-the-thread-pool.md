# 0042: Two tests failed when the thread pool was busy, or very quick

- **Date:** 2026-12-12
- **Status:** Resolved
- **Found in:** Phase 5, `file-operations`; one of them failed once in `file-tree`

## Context
Each commit is built and tested in a worktree of its own before a feature is handed over, the core's tests five times. In `file-tree` one test of 1,036 failed once there, its name was lost, and 162 more runs did not bring it back.

## Symptoms
In one commit's worktree, every run of the core's tests failed, 9 of 9, while the branch passed in the repository's own folder:

```
failed Termde.Core.Tests.Text.TextBufferTests.SnapshotsNeverChange
  Assert.True() Failure
```

The old commit, built again in a folder with the name it had then, failed in 2 of 20 runs, in another test, which is most likely the one that failed in `file-tree`:

```
failed Termde.Core.Tests.Files.TextFileTests.SavesUnderWayShow
  Assert.Throws() Failure: No exception was thrown
  Expected: typeof(System.InvalidOperationException)
```

## Cause
Both tests assumed when the thread pool runs work; the code they test is right.

- `SnapshotsNeverChange` read a snapshot in a `Task.Run` while the test edited the buffer, then checked that it had been read. Other tests running at the same time block the pool's threads, as those that wait for programs do, and the pool adds threads slowly, so the reader started only once the 20,000 edits were over, and read nothing. With a larger pool (`DOTNET_ThreadPool_ForceMinWorkerThreads=40`) the same binaries passed 4 of 4 runs. That it failed in one folder every time and in another never suggests that the order of the tests goes by the folder, so each ran beside the same tests each time; this was not checked further.
- `SavesUnderWayShow` started a save and checked that it was under way. The save writes on the pool and awaits that; when the write ends before the `await` is reached, the save goes on without waiting and is over when it returns.

## Resolution
`SnapshotsNeverChange` reads on a thread of its own, and edits only once it has read. `SavesUnderWayShow` saves again until a save is under way. In the folder where every run had failed, 12 of 12 passed, and 40 runs of the two test classes alone passed too.

When a test needs work to run beside it, give the work its own thread (`TaskCreationOptions.LongRunning`) and wait for a sign that it started; when it needs work that is not over, check that it is not.

## References
- https://learn.microsoft.com/dotnet/core/runtime-config/threading (the pool's least number of threads)

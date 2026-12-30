# 0045: What the startup awaited resumed on the thread pool, beside the startup

- **Date:** 2026-12-29
- **Status:** Resolved
- **Found in:** Phase 5, `session-persistence`

## Context
termde restores a workspace's session as the host starts: `SessionRestoring`, a hosted service, opens the editors and puts the layout and the Explorer's folders back. The terminal checks quit termde in a workspace and open it again there.

## Symptoms
The second start crashed before its first frame, and the check waiting for the Explorer failed:

```
CRT Termde.App.Program: termde stopped because of an unexpected error
System.NullReferenceException: Object reference not set to an instance of an object.
   at Termde.Core.Views.Workbench.TreeRowText(TreeNode node, IconStyle style, Int32 width) in .../Workbench.Trees.cs:line 808
   at Termde.Core.Views.Workbench.BuildTree(TreeOpenView tree, WorkbenchRegion region)
   at Termde.Core.Views.Workbench.Publish()
   at Termde.Core.Views.Workbench.ShowBuffer(EditorBuffer buffer, EditorPlacement placement)
   at Termde.Core.Editors.EditorSession.Open(String path)
   at Termde.Core.Sessions.SessionService.Restore()
   at Termde.App.Hosting.SessionRestoring.StartAsync(CancellationToken cancellationToken)
```

A row of the tree had no item, which only its root, never a row, lacks.

## Cause
The hosted services start on the main thread, which becomes the editor's loop thread, but the loop's synchronization context is put in place only when the frontend starts (`TerminalFrontend.Run`). Until then there is none, so an `await` begun during the startup resumes on the thread pool.

`IconBarRegistration` shows the Explorer, which asks for the folder's entries: `FileExplorer.GetChildrenAsync` lists the folder in `Task.Run` and awaits it, and `Workbench.LoadChildrenAsync` awaits that. Both resumed on the thread pool, where the workbench put the entries in the tree and rebuilt its rows while the main thread went on starting. Restoring the session publishes a snapshot for each editor it opens, and building one reads the tree's rows. One thread read the list of rows while the other cleared and refilled it, and the reader found an empty slot.

The race was there before sessions: `FileOpening` publishes too, after the Explorer opens. It opens only the files named on the command line, so its window was a few milliseconds, and nothing had hit it.

## Resolution
`Program.RunHost` puts an `EditorLoopSynchronizationContext` (`src/Termde.Core/Threading/EditorLoopSynchronizationContext.cs`) on the main thread before the host starts. It posts work to the editor's loop, which holds work posted before it runs (`EditorLoop`). So what the startup awaited waits for the loop and runs on its thread, as everything that changes the workbench must. The frontend replaces the context while it runs and puts this one back after. The previous context is restored before the host stops. No hosted service awaits during its start, so nothing waits on the loop before the loop runs. The Explorer's first entries now show in the frame after the first, once the loop runs the listing's answer.

The session's terminal checks then passed, and so did all the others.

When work starts before the loop runs, make sure what it awaits resumes on the loop: the editor's state belongs to one thread from the first hosted service on.

## References
- `TerminalFrontend.Run`: attaches the loop's context with `EditorLoop.Attach`, which posts the work held until then.
- [SynchronizationContext and await](https://learn.microsoft.com/dotnet/api/system.threading.synchronizationcontext): an `await` resumes through the context that was current when it began, or on the thread pool when there was none.

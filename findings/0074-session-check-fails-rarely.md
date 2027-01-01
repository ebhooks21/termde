# 0074: The check that a workspace reopens as it was fails rarely

- **Date:** 2026-12-31
- **Status:** Resolved
- **Found in:** Phase 9, `lsp-navigation` and `lsp-semantic-tokens`

## Context
The terminal checks quit termde in a workspace, start it there again, and compare the tabs, the cursor, the scroll position, and the focus.

## Symptoms
"reopening the workspace restores its tabs, a.txt on top with its cursor and scroll position, the editor with the focus" failed in two runs of all the checks beside all the test suites. The checks after it, in the same termde, passed both times. It then passed in 60 runs of its section, 30 of them beside the test suites, and in another run of everything.

## Cause
The check, not termde. It waits for the cursor's position in the status bar, among others, right after Escape answers whether the workspace is trusted. termde then says for 5 seconds that the workspace is restricted, and that message leaves no room for the segments around the position. The check waited 5 seconds too: it passed after 4.93 of them on an idle machine, and ran out of time on a busy one.

## Resolution
The check waits up to 15 seconds. That it writes the screen when it fails, added when this was found, showed the message at the third failure, in the first full run of `vcs-provider-git`.

## References
- `tests/pty/terminal_lifecycle_check.py` (session persistence)
- `src/Termde.App/Hosting/SessionRestoring.cs`

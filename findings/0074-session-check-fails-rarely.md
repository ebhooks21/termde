# 0074: The check that a workspace reopens as it was fails rarely

- **Date:** 2026-12-31
- **Status:** Open
- **Found in:** Phase 9, `lsp-navigation` and `lsp-semantic-tokens`

## Context
The terminal checks quit termde in a workspace, start it there again, and compare the tabs, the cursor, the scroll position, and the focus.

## Symptoms
"reopening the workspace restores its tabs, a.txt on top with its cursor and scroll position, the editor with the focus" failed in two runs of all the checks beside all the test suites. The checks after it, in the same termde, passed both times. It then passed in 60 runs of its section, 30 of them beside the test suites, and in another run of everything.

## Cause
Not known. The window's size is set before the session is restored, so the scroll position does not depend on which comes first. The check compares five things and did not say which was wrong.

## Resolution
None yet. The check now writes the top row it expected, the cursor, and the screen when it fails, so the next failure says which it is.

## References
- `tests/pty/terminal_lifecycle_check.py` (session persistence)
- `src/Termde.App/Hosting/SessionRestoring.cs`

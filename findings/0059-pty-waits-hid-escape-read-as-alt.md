# 0059: A terminal check hid that Escape was read as Alt

- **Date:** 2026-12-30
- **Status:** Resolved
- **Found in:** Phase 8, `ex-command-line`

## Context
`tests/pty/terminal_lifecycle_check.py` runs termde in a pseudo-terminal, sends keys, and reports whether the screen shows what they should do. Between checks it waits for the screen with `wait_for_screen`, which returns false after a timeout.

## Symptoms
The first checks of the command line failed: `:` was typed into the file. The screen showed Insert mode, though the lines before had sent Escape and `u`, and the checks before had passed since `vim-insert-mode-keys`.

## Cause
- The script sent `b"\x1bu"` in one write. A terminal sends Alt+U as those two bytes, so termde read it as Alt+U, as it must, and stayed in Insert mode.
- The wait after it ran into its timeout, and as it was no `report`, nothing said so. The checks that followed send Escape themselves, so they passed.

## Resolution
- Escape is sent alone, and the mode awaited before the next keys.
- What `u` takes back there is a check of its own now.
- When writing such a check: never send a key in the same write after Escape, and `report` a wait whose result later keys depend on.

## References
- `tests/pty/terminal_lifecycle_check.py`, section "Vim mode"

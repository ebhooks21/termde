# 0063: Two checks failed on a busy machine

- **Date:** 2026-12-30
- **Status:** Resolved
- **Found in:** Phase 8, `ex-parser`

## Context
The unit tests and the pseudo-terminal checks run side by side, which keeps every processor busy.

## Symptoms
- `KeyPlayerTests.CtrlCEndsAnEndlessMacro` failed once: fewer than 1,000 keys had been played.
- "a file the trash cannot take is offered to be deleted permanently" failed once, and in 4 of 370 runs beside the unit tests. Ctrl+Q after it did not exit, which looked as if termde no longer took keys.

## Cause
Both were the checks' own.
- The test pressed Ctrl+C after one turn of the player, 20 ms, and expected 1,000 keys in it.
- The Explorer selects the open file a moment after it lists it. The check pressed Delete as soon as the file was listed; with nothing selected Delete does nothing. The keys for the question went to the editor, whose unsaved change Ctrl+Q then asked about.

## Resolution
- The test presses Ctrl+C once enough keys were played.
- The check waits until the file is shown selected. 130 runs beside the unit tests had no failure.

## References
- `tests/Termde.Core.Tests/Keymaps/KeyPlayerTests.cs`
- `tests/pty/terminal_lifecycle_check.py` ("the Explorer's files")
- `findings/0059` for another check that did not wait

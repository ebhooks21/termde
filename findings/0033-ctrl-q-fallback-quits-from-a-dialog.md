# 0033: Ctrl+Q's fallback quit termde while a dialog was open

- **Date:** 2026-12-10
- **Status:** Resolved
- **Found in:** Phase 3, `dialog-framework`

## Context
Since `keymap-system`, Ctrl+Q quits even when no binding for it can run (`TerminalFrontend.OnKeysNotBound`): until the command palette exists (Phase 4), it is the only way out, so it must work when the user removed its binding or the quit command is missing. `dialog-framework` makes dialogs modal: while one is open, every command but the dialog's own is disabled (`CommandDefinition.AvailableInDialogs`), so the keys bound to them do nothing.

## Symptoms
The pseudo-terminal check of the first dialog, the question about a file changed on disk while its buffer had unsaved changes, pressed Ctrl+Q, F10, and Left while the dialog was open, expecting the first two to do nothing. termde exited with 0 instead, the dialog still on its last frame:

```
[FAIL] the dialog is modal: Ctrl+Q and F10 do nothing, and Left selects Reload
```

The unit tests had not caught it: `WorkbenchDialogTests.ADialogIsModal` checks the modality with a test command, and the frontend's tests opened no dialog.

## Cause
With the quit command disabled by the open dialog, its binding does not apply, so the key input publishes `KeysNotBound` for `ctrl+q`, which is exactly what the fallback watches for. It could not tell a binding held back on purpose from one that is missing. Once Phase 4 asks about unsaved changes on quit, pressing Ctrl+Q again at that question would have quit and lost them.

## Resolution
The fallback quits only while no dialog is open (`_workbench.Current.Dialog is null`, in `src/Termde.Tui/TerminalFrontend.cs`): an open dialog is closed with Escape, so it is never the only way out. `TerminalFrontendTests.CtrlQWaitsForAnOpenDialog` checks that Ctrl+Q waits while a dialog is open and quits once it is answered, and the pseudo-terminal check "the dialog is modal" checks it in a real terminal.

## References
- `docs/keymaps.md` ("What the terminal sends") and `docs/workbench.md` ("Dialogs").

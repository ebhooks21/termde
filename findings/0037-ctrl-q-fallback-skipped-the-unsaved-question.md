# 0037: Ctrl+Q's fallback would have quit past the question about unsaved changes

- **Date:** 2026-12-11
- **Status:** Resolved
- **Found in:** Phase 4, `file-commands`

## Context
`file-commands` makes quitting ask about unsaved changes: the quit command (`ApplicationCommands`) awaits `FileActions.ConfirmQuitAsync` (Save All, Don't Save, or Cancel) and publishes `QuitRequested` only after it. Since `keymap-system`, Ctrl+Q also quits when no binding for it can run (`TerminalFrontend.OnKeysNotBound`), because until the command palette exists it is the only way out; `findings/0033` already kept that fallback from quitting while a dialog is open.

## Symptoms
Found by reading the fallback while wiring the question, before any test failed: with Ctrl+Q unbound (a `[[keys.bindings]]` entry with `keys = "ctrl+q"` and `command = "-app.quit"`, as someone who moved quitting to another key would write) and a buffer with unsaved changes, Ctrl+Q posted `FrontendEvent.QuitRequested` at once, so termde would have exited without asking, and the changes would have been lost. `TerminalFrontendTests.CtrlQQuitsWithoutAWorkingQuitCommand("unbound")` passed throughout, since it only checks that termde quits.

## Cause
The fallback quit directly. It was written when quitting asked nothing, so going around the quit command lost nothing; once the quit command asks, going around it skips the question.

## Resolution
The fallback runs the quit command first, as a program would (`ICommandDispatcher.ExecuteAsync` with `CommandSource.Program`, which ignores the bindings), so the question is asked as from the menu; it quits at once only when that command does not run (missing or disabled) or fails. `TerminalFrontend` takes an `ICommandDispatcher` for it (`src/Termde.Tui/TerminalFrontend.cs`, `QuitWithoutABindingAsync`). `TerminalFrontendTests.CtrlQWithoutABindingRunsTheQuitCommand` checks that an unbound Ctrl+Q runs the quit command and that termde stays when the command does not quit; the four cases of `CtrlQQuitsWithoutAWorkingQuitCommand` still quit.

A related gap, found at the same time: questions open on the loop after the key that asked for them (`IDialogService` posts them), so a key pressed twice in one batch of input, as when it is held down, ran its command twice before the first question opened, and Ctrl+W, Ctrl+Q, or Ctrl+S on an untitled buffer asked twice. `FileActions` now asks each close, quit, and Save As question once at a time (`FileCommandsTests.AKeyPressedTwiceAsksOnce`).

## References
- `findings/0033` (the fallback and open dialogs).
- `docs/keymaps.md` ("What the terminal sends") and `docs/editor.md` ("File commands").

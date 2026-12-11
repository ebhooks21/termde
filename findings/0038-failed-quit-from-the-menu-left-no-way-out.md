# 0038: A quit command that failed from the menu or the palette would have left no way out

- **Date:** 2026-12-11
- **Status:** Resolved
- **Found in:** Phase 4, `command-palette`

## Context
Since `keymap-system`, Ctrl+Q quit even when no binding for it could run (`TerminalFrontend.OnKeysNotBound`), because until the command palette existed it was the only sure way out; `findings/0037` made that fallback run the quit command first. Separately, when the quit command run from a key failed (it threw, or its arguments were wrong), the frontend quit anyway (`TerminalFrontend.OnCommandExecuted`), so a broken quit command could not trap the user. The plan for `command-palette` removes the fallback: with File > Quit and the palette both reaching Quit, an unbound Ctrl+Q should do nothing, as any key does.

## Symptoms
Found by reading the frontend while removing the fallback, before any test failed: the rescue for a failed quit command checked `CommandSource.KeyBinding` only. With Ctrl+Q unbound and the quit command failing (a bug that makes its handler throw, say; a save that fails as expected is reported, and only cancels the quit), File > Quit and the palette's File: Quit would each report the failure and leave termde running, and with the fallback gone nothing else would quit; the only way out would be to kill termde from another terminal. Before this feature the fallback hid the gap, since Ctrl+Q still quit. No test covered a failed quit from the menu or the palette.

## Cause
The rescue was written when keys were the only way the user ran the quit command that mattered: the fallback covered the rest. Its condition named the key binding source rather than saying what it meant, a quit the user asked for.

## Resolution
`TerminalFrontend.OnCommandExecuted` quits when the quit command fails from any source but `CommandSource.Program`: a key, a menu, the palette, and later the Vim command line and the mouse. Run by code, a failure is the code's to handle (`src/Termde.Tui/TerminalFrontend.cs`). `TerminalFrontendTests.AFailedQuitCommandQuitsWhenTheUserRanIt` checks the menu and the palette quit, and code does not; `CtrlQQuitsWhenTheQuitCommandFails` still checks the key, and `CtrlQWithoutABindingDoesNothing` that the fallback is gone.

## References
- `findings/0033` and `findings/0037` (the fallback).
- `docs/keymaps.md` ("What the terminal sends").

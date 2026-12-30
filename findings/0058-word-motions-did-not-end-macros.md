# 0058: Word motions at the text's end did not end a macro

- **Date:** 2026-12-30
- **Status:** Resolved
- **Found in:** Phase 7, `vim-insert-mode-keys` (there since `vim-registers-marks-macros`)

## Context
A command that fails ends the macro being played, so `100@a` works through a text to its end. Random keys are compared with Vim to find where the two differ.

## Symptoms
`w` on the text's last character did not end the macro, and the keys after it still ran:

```
qawxq@a on "|a bc"
Vim:    "a |c"
termde: "a| "
```

`5e` with fewer than five words left went to the last one, as in Vim, but did not end the macro either.

## Cause
A motion failed when it went nowhere (`VimMotion.MustMove`), which was seen by comparing its target with the cursor. `w` at the end of the text gives the place after the last character, which operators need. The cursor is put back on the last character only later, so the target was never the cursor's place. For a count that runs out, "went nowhere" was the wrong question altogether: Vim goes as far as it can and fails.

The earlier comparisons had no `w` at a text's end with a change after it.

## Resolution
- `VimTarget.RunsOut` says that the text ended before the count did. `w`, `W`, `e`, and `E` set it, and `VimEngine.Move` goes there and then fails.
- The compatibility suite has the cases.

## References
- `src/Termde.Core/Vim/VimMotions.cs`, `src/Termde.Core/Vim/VimEngine.cs`
- `tests/Termde.Core.Tests/Vim/VimCompatibilityTests.cs`

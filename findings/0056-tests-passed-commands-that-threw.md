# 0056: Vim's tests passed commands that threw

- **Date:** 2026-12-30
- **Status:** Resolved
- **Found in:** Phase 7, `vim-registers-marks-macros`

## Context
The tests of Vim mode press keys in a workbench and compare the text and cursor after them (`VimTestKit`).

## Symptoms
After marks began to follow the text, one case of 826 failed, with the text right and only the cursor wrong:

```
<C-v>jlAXY<Esc>u
Expected: "abc|d\nabcd"
Actual:   "a|bcd\nabcd"
```

Undo put the text back and then nothing happened, though no error was shown anywhere.

## Cause
The marks looked up an offset of the text before the change in the text after it, which can be past its end, and threw `ArgumentOutOfRangeException` from the buffer's `Changed` event. The command dispatcher catches what a command throws, logs it, and posts a notification, as it should for the user. The tests looked at neither, so a command that threw passed for one that does nothing, and only cases where that differs failed.

The offset itself was a misreading: a `TextChangeSet` lists its changes from the end of the text to its start, and their offsets hold in the text before the edit, not after all of it.

## Resolution
- `VimFileMarks` works out where each change's text is after the others.
- `VimTestKit.Press` fails when a notification says that a command failed. It found another case at once: marks taken after `<` had made the text shorter.

## References
- `src/Termde.Core/Vim/VimMarks.cs`, `tests/Termde.Core.Tests/Vim/VimTestKit.cs`
- `src/Termde.Core/Commands/CommandDispatcher.cs`

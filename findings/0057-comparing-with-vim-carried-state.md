# 0057: Comparing with Vim carried state from case to case

- **Date:** 2026-12-30
- **Status:** Resolved
- **Found in:** Phase 7, `vim-search`

## Context
`tests/vim/compare_with_vim.py` runs the cases of the compatibility suite in one Vim, one after another, and prints those where Vim does something else than the suite says. Random keys are compared the same way.

## Symptoms
With searches among the random keys, about one case in ten differed, and the same keys gave other results alone:

```
/a<CR> on "|ab\n\nab line ab\nq ab"
Vim, among others: "ab\n\nab line ab\n|q ab"
Vim, alone:        "ab\n\n|ab line ab\nq ab"
```

A case of the suite that searched for `o\nb` was given to Vim with a line break in place of `\n`, which a search ends at.

## Cause
- Setting the last pattern (`let @/ = ''`) does not reset the offset of the last search, such as `/e`, which the next search without one took over. `.` likewise repeated a change of an earlier case.
- The script read the escapes of a C# string by replacing `\n` first, so `\\n`, a backslash and an n, became a backslash and a line break.
- In a macro run by `feedkeys`, a search that is the very last thing went one match too far. This is of how the random comparison ran macros, not of Vim's macros.

## Resolution
- Before each case the script makes a search that finds nothing, which forgets the offset, and then clears the pattern.
- Escapes are read one by one, from the left.
- A case that repeats with `.` must make its change first, and random macros end with a key that changes nothing.
- After that, 4 of 1,200 random runs of searches differed, all with a count and an offset from a match without characters.

## References
- `tests/vim/compare_with_vim.py`
- `tests/Termde.Core.Tests/Vim/VimCompatibilityTests.cs`

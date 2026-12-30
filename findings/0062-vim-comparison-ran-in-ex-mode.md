# 0062: The comparison with Vim ran in Ex mode

- **Date:** 2026-12-30
- **Status:** Resolved
- **Found in:** Phase 8, `ex-parser`

## Context
`tests/vim/compare_with_vim.py` runs the cases of the compatibility suite in Vim, whose answers are the expected results. It started Vim with `-es`, to run a script without a terminal.

## Symptoms
Asked for `:99` in a file of six lines, Vim left the cursor where it was; typed by hand, it goes to the last line. `:3,1`, `:-1`, and `:3,+1` differed in the same way.

## Cause
`-e` starts Vim in Ex mode, and the keys the script feeds are still read as there. A command line with only lines in it is then `:print`, which refuses lines that are not in the file or are backward. Commands with a name, searches, and Normal mode's keys do the same in both, so no earlier case showed it.

## Resolution
- The script starts Vim in Normal mode (`vim -n --not-a-term -S`), with no input and its output dropped.
- All 1,245 cases from before had the same answers in both.
- A text that ends in `'<` before `<CR>` must be written `'<lt><CR>` in a case, or the keys mean something else in the suite and in Vim.

## References
- `tests/vim/compare_with_vim.py`
- `tests/Termde.Core.Tests/Vim/VimCompatibilityTests.cs`
- `:help Ex-mode`

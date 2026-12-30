# 0053: Vim without a screen has no view to compare with

- **Date:** 2026-12-30
- **Status:** Resolved
- **Found in:** Phase 7, `vim-motions`

## Context
`tests/vim/compare_with_vim.py` runs the cases of the Vim compatibility suite in the installed Vim, in its silent Ex mode (`vim -es`), which needs no terminal.

## Symptoms
In a text of three lines with the cursor on the last, `H` left the cursor there, and `dH` deleted only that line, where termde went to and deleted from the first line. In a Vim shown in a terminal both do as termde does. Setting the window's top line in the script (`winrestview`) made no difference.
The script also counted the cursor's column in bytes, so in text such as `é|a` it began and ended in the wrong place.

## Cause
In silent Ex mode Vim did not keep the top line given to it, so motions that go by the lines in view (`H`, `M`, `L`) and scrolling have nothing reliable to go by. The columns came from `cursor()` and `col()`, which count bytes.

## Resolution
What depends on the view is in `VimScrollingTests` instead, with expectations taken from a Vim in a pseudo-terminal, in a window of 10 rows. The script now uses `setcursorcharpos()` and `charcol()`, and forgets the character last found between cases, which `;` would otherwise find again.

## References
- `tests/Termde.Core.Tests/Vim/VimScrollingTests.cs`, `tests/vim/compare_with_vim.py`
- [docs/vim-mode.md](../docs/vim-mode.md), "How it works"

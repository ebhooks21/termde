# 0065: The comparison with Vim ended without results

- **Date:** 2026-12-31
- **Status:** Resolved
- **Found in:** Phase 8, `ex-commands-core`

## Context
`tests/vim/compare_with_vim.py` runs every case of the compatibility suite in one Vim, which writes the results to a file at its end.

## Symptoms
With 335 cases for `:s`, `:g`, and the like added, there was no file of results. Any one of the cases, or a part of them, worked.

## Cause
Vim showed so many messages one after another that it stopped at `-- More --` to wait for a key, and there was no one to press it. It also waits a moment after some messages, so the run took 39 of the 60 seconds it may take.

## Resolution
The script sets `nomore`, and runs the cases in parts of 100, eight at the same time, which takes about 15 seconds.

## References
- `tests/vim/compare_with_vim.py`
- `findings/0062` for the mode the script runs in

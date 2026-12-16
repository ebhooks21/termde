# 0043: The pick list's filter was too slow for a workspace's files

- **Date:** 2026-12-16
- **Status:** Resolved
- **Found in:** Phase 5, `file-finder`

## Context
The File Finder filters every file of the workspace, up to 100,000 of them, with the pick list's fuzzy filter, on the editor's loop thread at each key typed. The filter had been written for lists of a few hundred items: commands, menu items, and a folder's entries.

## Symptoms
Measured on 100,000 paths from `/usr/share`, in a Release build, the time of `FuzzyMatcher.Filter` for one query:

| Query | Matches | First run | Warm |
|---|---|---|---|
| `i` | 72,784 | 365 ms | 117 to 155 ms |
| `icon` | 15,254 | 259 ms | 62 to 86 ms |
| `doc readme` | 691 | 218 ms | 48 to 57 ms |
| `zzz` | 45 | 103 ms | 14 to 18 ms |

The first runs are those of the first keys typed after termde starts, before the JIT has optimized the code. While the loop filters, no key is handled and nothing is drawn, so typing in the finder of a large repository lagged by up to a third of a second per key.

## Cause
`Filter` called `Match` for every text, which works out the best way to match each word with a table of scores as large as the word times the text, allocated for each text, then traces the table back to find the characters matched, allocating a list for them. Only the rows on screen show those characters, yet they were found for every match: 72,784 of them for `i`.

## Resolution
`Filter` now works out only the scores, in two rows of scores reused from text to text, and sorts the indexes and scores without a stable sort's extra work; the pick list finds the characters matched, with `Match`, only for the rows it shows (`src/Termde.Core/Text/FuzzyMatcher.cs`, `src/Termde.Core/Views/Workbench.Dialogs.cs`). On the same paths:

| Query | First run | Warm |
|---|---|---|
| `i` | 85 ms | 54 to 56 ms |
| `icon` | 63 ms | 33 to 38 ms |
| `doc readme` | 46 ms | 32 to 33 ms |
| `zzz` | 14 ms | 12 to 13 ms |

A typical repository of a few thousand files filters in a few milliseconds. `FuzzyMatcherTests.FilteringScoresAsMatchingDoes` checks that the two ways give the same scores. If lists this long need to filter faster still, the next steps are filtering only the previous matches while the query grows, as fzf does, and filtering off the loop thread.

## References
- fzf's algorithm: https://github.com/junegunn/fzf/blob/master/src/algo/algo.go

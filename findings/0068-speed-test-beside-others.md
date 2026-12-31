# 0068: A speed test failed now and then in the whole suite

- **Date:** 2026-12-31
- **Status:** Resolved
- **Found in:** Phase 9, `lsp-client-core`; the test came with Phase 8

## Context
`ManyLinesAreFast` runs `:g` and `:s` on 20,000 lines and fails when one takes 20 seconds or more. It ran beside the other tests of `Termde.Core.Tests`, in the same process.

## Symptoms
In some runs of the whole suite one of its cases failed, a different one each time: `:g/a/m0` after 20.0 seconds twice, and `:g/a/s/a/bc/` after 25.3 on main, without this phase's changes. Alone, `:g/a/m0` takes under 1 second, and under 2 with every processor kept busy by other programs.

## Cause
The time measured included what the tests beside it did to it. Load from other programs does not slow it nearly as much, so it is something the tests of one process share; the garbage collector, which stops all of them, is likely, but was not measured.

## Resolution
The test is in a class of its own, `VimSpeedTests`, in a collection with `DisableParallelization`, which xUnit runs by itself after the others. The limit stays at 20 seconds. Other tests that measure time belong in such a collection too.

## References
- `tests/Termde.Core.Tests/Vim/VimSpeedTests.cs`

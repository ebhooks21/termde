# 0060: A changed setting could be used before it applied

- **Date:** 2026-12-30
- **Status:** Resolved
- **Found in:** Phase 8, `ex-command-line`

## Context
`SettingChanger.ChangeAsync` writes a setting to its file and promises that the value is in use when it returns. `ConfigurationWriter` writes on another thread, which then posts the new values to the editor's loop, where they are applied.

## Symptoms
A test that plays a macro with `:set vim.smart-case!` twice failed once in some twenty runs of the suite: the second one read the old value, so both set the same. Playing it 1,200 times on 8 threads at once showed it twice.

## Cause
The caller went on after its `await`, which normally comes to the loop after the new values. When the write was done before the caller got to the `await`, there was nothing to wait for, and it went on at once, with the new values still waiting in the loop.

## Resolution
- `ChangeAsync` always goes on through the loop (`ConfigureAwaitOptions.ForceYielding`), so after the values posted before it.
- None of 6,000 runs of the same showed it after that. No test forces the order, as it depends on when a thread is done; `AMacroGoesOnAfterACommand` is the one that found it.

## References
- `src/Termde.Core/Configuration/SettingChanger.cs`
- `src/Termde.Core/Configuration/ConfigurationWriter.cs`
- `tests/Termde.Core.Tests/Vim/VimCommandLineTests.cs`

# 0026: The platform compatibility analyzer does not count xUnit skips as guards

- **Date:** 2026-12-09
- **Status:** Resolved
- **Found in:** Phase 2, `file-io-encoding`

## Context
Writing tests for safe saves that set and check Unix file modes, skipped on Windows with xUnit v3's `Assert.SkipWhen`.

## Symptoms
The build failed, as warnings are errors:

```
tests/Termde.Core.Tests/Files/SafeFileWriterTests.cs(75,9): error CA1416: This call site is reachable on all platforms. 'File.SetUnixFileMode(string, UnixFileMode)' is unsupported on: 'windows'.
```

The call came right after `Assert.SkipWhen(OperatingSystem.IsWindows(), "...")`, which ends the test on Windows.

## Cause
CA1416 follows `if` statements on `OperatingSystem.Is...()` calls and methods marked as guards, but not methods that throw on a condition, so it does not know `Assert.SkipWhen` stops the test.

## Resolution
Tests that call Unix-only APIs carry `[UnsupportedOSPlatform("windows")]` as well as the skip, as `FreedesktopTrashTests` does; helpers used on every system test `OperatingSystem.IsWindows()` in an `if` (`SafeFileWriterTests.MakeReadOnly`). No suppression is needed.

## References
- [CA1416: Validate platform compatibility](https://learn.microsoft.com/dotnet/fundamentals/code-analysis/quality-rules/ca1416)

# 0007: SIGTERM and SIGHUP leave the terminal on the alternate screen with mouse reporting on

- **Date:** 2026-12-06
- **Status:** Resolved
- **Found in:** Phase 0, `spectre-tui-spike`

## Context
The spike restores the terminal (reporting modes off, alternate screen left, raw mode off) when its screens return normally. The harness also ends it with SIGTERM, as `kill` does, to check the other exit paths.

## Symptoms
The process ended with exit status "killed by signal 15". The terminal settings were back to line mode, but the alternate screen and mouse, paste, and focus reporting were still on: the shell prompt would appear on the alternate screen, and every mouse movement would print escape sequences. The `AppDomain.ProcessExit` handler that was meant to restore the terminal never ran.

## Cause
In a console application that does not use the .NET Generic Host, .NET's default handling of SIGTERM and SIGHUP restores only the terminal settings it saved at startup (`UninitializeTerminal`) and then re-raises the signal, ending the process. No managed code runs: not `ProcessExit`, not `finally` blocks, not `Dispose`. The escape sequences that undo the alternate screen and the reporting modes are never written.

## Resolution
The spike registers `PosixSignalRegistration` handlers for SIGTERM and SIGHUP that write the restore sequences (reporting off, cursor shown, alternate screen left, and the kitty keyboard pop when it was pushed) and turn raw mode off, then let the default handling end the process (`spikes/SpectreTuiSpike/Program.cs`, `RestoreOnUnexpectedExit`). On Windows the same registrations cover closing the console window (SIGHUP) and logoff or shutdown (SIGTERM). The harness confirms the terminal is fully restored after SIGTERM.

For termde (Phase 1 `application-host`), the handlers should instead cancel the default, post a shutdown event to the event loop so unsaved work can be written to a recovery file, restore the terminal through the normal path, and exit, with a short timeout that falls back to the direct restore. Done there, for SIGTERM, SIGHUP, SIGINT, and SIGQUIT: `TermdeHostLifetime` (`src/Termde.App/Hosting/TermdeHostLifetime.cs`) stops the application, the event loop ends and restores the terminal, and the exit code is 128 plus the signal number; after a 3-second grace period or a second signal it restores the terminal directly and exits. Checked by `tests/pty/terminal_lifecycle_check.py`.

## References
- [dotnet/runtime `pal_signal.c`](https://github.com/dotnet/runtime/blob/main/src/native/libs/System.Native/pal_signal.c): default handling of termination signals
- [PosixSignalRegistration](https://learn.microsoft.com/dotnet/api/system.runtime.interopservices.posixsignalregistration)

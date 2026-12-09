# 0006: .NET turns raw mode off when the process is resumed (SIGCONT)

- **Date:** 2026-12-06
- **Status:** Resolved
- **Found in:** Phase 0, `spectre-tui-spike`

## Context
The spike puts the terminal in raw mode itself (termios `cfmakeraw`) so that Ctrl+C, Ctrl+Z, Ctrl+S, and Ctrl+Q reach the editor as keys. The harness stops the process with SIGSTOP, resumes it with SIGCONT (as a shell does after Ctrl+Z and `fg`), and then reads the terminal settings.

## Symptoms
After SIGCONT the terminal was back in line mode with echo and signal keys on, so the editor stopped receiving keys until Enter was pressed, and Ctrl+Q (quit) was swallowed by flow control. The first attempt registered a `PosixSignalRegistration` for SIGCONT that re-applied raw mode, and raw mode was still lost.

## Cause
.NET's native console layer (`pal_console.c`, `pal_signal.c` in dotnet/runtime) saves the terminal settings the first time the console, a process, or a signal registration is used. Its default SIGCONT handling calls `ReinitializeTerminal`, which applies those saved settings again. The managed SIGCONT handlers run first, and the default handling runs after them unless a handler sets `PosixSignalContext.Cancel`, so re-applying raw mode in the handler was immediately undone.

## Resolution
The SIGCONT handler re-applies raw mode and sets `context.Cancel = true` so .NET's default handling is skipped (`spikes/SpectreTuiSpike/Program.cs`, `OnResume`). With that, raw mode survives a stop and resume. The `--no-sigcont` option leaves the handler out to show the problem. termde's Phase 1 `application-host` must do the same and redraw the whole screen after resuming. Done there: `UnixTerminalDevice.OnResumeSignal` (`src/Termde.Tui/Terminal/Unix/UnixTerminalDevice.cs`) re-applies raw mode and cancels the default while raw mode is on, the device registers its handlers before entering raw mode, and `TerminalFrontend` takes the screen back and redraws; checked by `tests/pty/terminal_lifecycle_check.py`.

## References
- [dotnet/runtime `pal_signal.c`](https://github.com/dotnet/runtime/blob/main/src/native/libs/System.Native/pal_signal.c): `SystemNative_HandleNonCanceledPosixSignal`
- [PosixSignalRegistration](https://learn.microsoft.com/dotnet/api/system.runtime.interopservices.posixsignalregistration)

# 0013: Closing the terminal crashed termde: writes to a hung-up terminal fail

- **Date:** 2026-12-08
- **Status:** Resolved
- **Found in:** Phase 1, `application-host`

## Context
A pseudo-terminal check runs termde as the session leader of a pseudo-terminal (as a terminal emulator runs its shell) and closes the terminal's master side, which is what happens when a terminal window is closed.

## Symptoms
termde ended with SIGABRT (exit status -6 in Python, 134 in a shell) instead of exit code 129. The log showed, in order:
```
WRN Termde.Tui.Terminal.Unix.UnixTerminalDevice: Terminal input ended (errno 0, 0 means end of input)
INF Termde.App.Hosting.TermdeHostLifetime: Received Hangup: stopping
CRT Termde.App.Program: termde stopped because of an unexpected error
System.IO.IOException: Writing to the terminal failed (errno 5).
   at Termde.Tui.Terminal.TerminalSession.Resume()
   at Termde.Tui.TerminalFrontend.HandleEventsUntilExit()
CRT Termde.App.Hosting.TermdeHostLifetime: Unhandled exception: the process is ending
System.IO.IOException: Input/output error
   at System.ConsolePal.Write(...)
   at Termde.App.Program.RunHost(...)
```

## Cause
Two failures in a row:
1. When a terminal hangs up, Linux sends the session leader SIGHUP **and SIGCONT** (`tty_signal_session_leader` in the kernel's `tty_jobctrl.c`). The SIGCONT queued a resume, and the resume redraw wrote to the terminal, which fails with EIO once it is gone. The IOException left the event loop as an unexpected error.
2. The top-level error handler then told the user about the error on standard error, which is the same dead terminal, so `Console.Error.WriteLine` threw again, outside any handler, and the runtime aborted the process.

Under a shell, the shell is the session leader and passes SIGHUP on to its jobs, but every write to the terminal fails with EIO the same way, so the same crash was possible from a resize or any other redraw.

## Resolution
- A frame that cannot be written means the terminal is gone: `TerminalFrontend.Redraw` catches the IOException, logs it, and the loop ends with `FrontendExitReason.TerminalClosed`, like the end of input (`src/Termde.Tui/TerminalFrontend.cs`).
- Messages to the user after a crash go through `Program.TellUser`, which ignores a failed write; the log file has the details (`src/Termde.App/Program.cs`).
- `TerminalSession.Restore` already ignored a failed write of the restore sequence.

termde now exits with 129 (128 + SIGHUP) after a hang-up, and the log ends with "termde exiting with code 129". Covered by `TerminalFrontendTests.FailedFrameEndsTheLoopAsTerminalClosed` and the pseudo-terminal hang-up check.

## References
- Linux `drivers/tty/tty_jobctrl.c`: `tty_signal_session_leader` sends SIGHUP and SIGCONT
- [findings/0007](0007-termination-signals-leave-terminal-broken.md): termination signals

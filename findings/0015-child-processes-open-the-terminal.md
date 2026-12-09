# 0015: External programs can open termde's terminal even with every stream redirected

- **Date:** 2026-12-08
- **Status:** Resolved
- **Found in:** Phase 1, `platform-services`

## Context
The process runner redirects standard input, output, and error for every program it starts (git, dotnet, make, the clipboard tools), so a program's output goes to termde and never to the screen. The question was whether that is enough to keep a program off the terminal while termde draws on it in raw mode.

## Symptoms
It is not. A program started with .NET's `Process` and all three streams redirected can still open `/dev/tty`, its controlling terminal, which is termde's terminal. Run inside a pseudo-terminal, this probe printed `can-open-tty`:
```
/bin/sh -c 'if : >/dev/tty 2>/dev/null; then echo can-open-tty; else echo no-tty; fi'
```
Programs do this on purpose: git opens `/dev/tty` to ask for a user name and password when no credential helper answers, ssh for host key confirmations and passphrases, gpg (pinentry-curses) for passphrases, and sudo for passwords. Such a prompt would draw over termde's screen and compete with termde for the keys, with the terminal in raw mode (no echo, no line editing), leaving the program waiting for an answer the user cannot give.

## Cause
Redirecting streams changes file descriptors 0, 1, and 2 only. The child stays in termde's session, so the terminal is still its controlling terminal, and opening `/dev/tty` always gives the calling process its controlling terminal, whatever its descriptors point to.

## Resolution
On Linux, `ProcessRunner` starts every program through util-linux's `setsid(1)`, which calls setsid(2) and then runs the program in place. The program gets a new session without a controlling terminal, so opening `/dev/tty` fails with ENXIO ("No such device or address") and the program falls back to its non-interactive behavior (git fails with "could not read Username for '<url>': No such device or address" instead of prompting). termde will supply credentials through askpass helpers (`GIT_ASKPASS`, `SSH_ASKPASS`) in Phase 10. setsid only forks when the caller is a process group leader, which a child of termde never is, so the process id `Process` reports is the program's own and stopping the process tree still works.

Checked from a pseudo-terminal: the same probe through the runner fails with `/bin/sh: line 1: /dev/tty: No such device or address`, and `/proc/PID/stat` shows the program as its own session leader with `tty_nr` 0, while termde's session has the pseudo-terminal. `ProcessRunnerTests.ProgramHasItsOwnSession` checks the session in CI. When setsid is missing (it is part of util-linux, present on every common distribution), programs run without this protection and termde logs a warning once.

Files: `src/Termde.Core/Platform/Processes/ProcessRunner.cs`.

## References
- setsid(1) and setsid(2) man pages; tty(4): "It is a synonym for the controlling terminal of a process, if any."
- git credential prompting: `GIT_TERMINAL_PROMPT`, `GIT_ASKPASS` (git(1), gitcredentials(7))

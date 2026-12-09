# 0016: Clipboard tools keep running after copying and hold the output pipes open

- **Date:** 2026-12-08
- **Status:** Resolved
- **Found in:** Phase 1, `platform-services`

## Context
termde copies to the system clipboard by running a tool (xclip, xsel, or wl-copy) with the text on its standard input. The process runner normally returns when the program has exited **and** both of its outputs have reached their end, so that no output is lost.

## Symptoms
After a copy through the runner, the clipboard is served by a background xclip that still holds the copy command's pipes:
```
xclip 23075: /usr/bin/xclip -selection clipboard -in
  fd 0 pipe:[101394]
  fd 1 pipe:[101395]
  fd 2 pipe:[101396]
  fd 3 socket:[100512]
```
Waiting for the end of the output would mean waiting until another program takes the clipboard, which may be never.

## Cause
X11 and Wayland have no clipboard storage: the program that copied must answer every paste request itself. So xclip, xsel, and wl-copy fork, the parent exits at once, and the child keeps serving the clipboard. The child inherits the parent's standard output and error, so the pipes stay open as long as the clipboard holds that text.

The pipes are still the right choice: without redirection, the child would inherit termde's own descriptors, which are the terminal.

## Resolution
- `ProcessRequest.DiscardOutput` runs a program without reading its output and returns as soon as it exits; `CommandClipboard` uses it for copying. A copy through xclip takes about 8 ms.
- For every other program, `ProcessRunner` waits at most `OutputDrainTimeout` (1 second) for the outputs to end after the program exits, then returns what it has read and logs a warning, so a program that leaves any background process behind cannot block termde. Output that arrives after that is dropped, and the line callback is never called after the run returns.

Covered by `ProcessRunnerTests.BackgroundProcessHoldingOutputDoesNotBlock` and `NoLinesAfterCancellation`, and checked with a real copy and paste through xclip.

Files: `src/Termde.Core/Platform/Processes/ProcessRunner.cs`, `src/Termde.Core/Platform/Processes/ProcessRequest.cs`, `src/Termde.Core/Platform/Clipboard/CommandClipboard.cs`.

## References
- xclip(1), `-silent`: "fork into the background to wait for requests, no informational output, errors only (default)"
- wl-copy(1), `--foreground`: wl-copy forks into the background by default

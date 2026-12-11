# 0035: The pseudo-terminal checks ran with the desktop's display, so copies would reach its clipboard

- **Date:** 2026-12-11
- **Status:** Resolved
- **Found in:** Phase 4, `clipboard-integration`

## Context
`clipboard-integration` adds Ctrl+C, Ctrl+X, and Ctrl+V, and puts text selected with the mouse in the primary selection. The pseudo-terminal checks (`tests/pty/terminal_lifecycle_check.py`) run the built termde as a user would, and the new checks copy, cut, paste, drag to select, and middle-click. termde chooses its clipboard when it starts (`CommandClipboard.Detect`): `wl-copy` and `wl-paste` when `WAYLAND_DISPLAY` is set, `xclip` or `xsel` when `DISPLAY` is, and OSC 52 to the terminal otherwise.

## Symptoms
The checks started termde with the script's own environment (`os.environ`), changing only `TERM` and the XDG folders. Run from a desktop session, as they are during development, termde had `DISPLAY` (here `:0`, with `xclip` and `xsel` installed), so it chose `xclip`, and the clipboard checks would have:

- written their test text over whatever the developer had on the desktop's clipboard and primary selection, every run, without a word;
- read back whatever the developer copied while the checks ran, making them fail for no fault of termde's;
- passed or failed by what the machine had installed, and checked nothing on a machine without a display, such as CI, where termde uses OSC 52.

Once the display was taken away, the copies came out as OSC 52, and a second problem showed: the checks' screen emulator did not know the sequence and drew its payload as text, so after Ctrl+X the first editor row read `    1 one two52;c;dGhyZWUK` and the check of that row failed.

## Cause
The checks kept the user's configuration out from their start (each run gets its own `XDG_CONFIG_HOME` and `XDG_STATE_HOME`), but until this feature nothing termde did reached outside the terminal and those folders, so the rest of the environment was passed through. The screen emulator handled only CSI sequences: for any other escape it skipped two characters, the Escape and the `]`, and the rest of an OSC string became text.

## Resolution
`Termde.__init__` in `tests/pty/terminal_lifecycle_check.py` removes `DISPLAY` and `WAYLAND_DISPLAY` from termde's environment, so termde never runs a clipboard tool there and always copies with OSC 52, which the checks read in the output bytes (`Ctrl+C copies the selection, to the terminal's clipboard with OSC 52 when there is no clipboard tool`). The primary selection is then kept inside termde too, so the checks never touch the desktop's either. The emulator passes over control strings (OSC, DCS, APC, PM, and SOS, ended by BEL or ST), as terminals that do not use them do (`Screen.CONTROL_STRING`). The script's header says the desktop's clipboard is never touched.

The `wl-copy`, `xclip`, and `xsel` paths are covered by `ClipboardTests` (the arguments for the clipboard and the primary selection, against a fake process runner); running them for real needs a display of the checks' own, such as Xvfb, which this machine does not have.

## References
- `docs/editor.md` ("The clipboard").
- [xterm's control sequences](https://invisible-island.net/xterm/ctlseqs/ctlseqs.html), "Operating System Commands" (OSC 52 and how control strings end).

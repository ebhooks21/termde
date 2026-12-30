# 0051: Terminals with 16 colors were sent 256-color codes

- **Date:** 2026-12-30
- **Status:** Resolved
- **Found in:** Phase 6, `colorscheme-system`; the detection is from Phase 1 and had only been described, not checked

## Context
Colorschemes use exact colors, which must be brought down to what the terminal shows. `docs/themes.md` said Spectre.Console found this from `COLORTERM`, `TERM`, and `NO_COLOR`. A pseudo-terminal check ran termde with `TERM=xterm` and then `TERM=linux`, without `COLORTERM`, to see 16 colors.

## Symptoms
Every value of `TERM` tried gave the same 256-color codes (`ESC[48;5;234m`): `xterm`, `xterm-16color`, `linux`, `screen`, `ansi`, `vt100`, and even `xterm-direct`, which has true color. The 16-color fallback was never used. The default theme hid it, as its colors are among the first 16, which such terminals mostly understand in either form.

## Cause
On Linux, `AnsiCapabilities.Create` in Spectre.Console.Ansi was seen to report no colors for `NO_COLOR`, true color for `COLORTERM=truecolor`, and 256 colors for everything else, whatever `TERM` says.

## Resolution
`TerminalColors.Choose` corrects the guess of 256 by `TERM`: 16 colors for the Linux console and names known for them (`linux`, `*-16color`, `vt100`, and others), and true color for `*-direct` and the terminals whose name says who they are (`alacritty`, `foot`, `xterm-kitty`, `xterm-ghostty`, `wezterm`), as over SSH, which seldom passes `COLORTERM` on. `dumb` and `*-mono` have none. Any other name keeps 256, as a plain `xterm` has them today. `TerminalColorsTests` covers the names, and the pseudo-terminal checks run a colorscheme in 256 colors, in 16, and with `NO_COLOR`.

## References
- `Termde.Tui/Rendering/TerminalColors.cs`
- [docs/colorschemes.md](../docs/colorschemes.md), "Terminals with fewer colors"

# 0011: Some key chords never reach termde: the window manager and the terminal take them first

- **Date:** 2026-12-07
- **Status:** Resolved
- **Found in:** Phase 0, `spectre-tui-spike`

## Context
The developer ran the spike's key inspector (`keys` mode) in WezTerm 20260716-195552-76b606ec, the daily terminal, under the i3 window manager on Manjaro Linux (logs `keys-WezTerm-20261207-000343.log` and `keys-WezTerm-20261207-000535.log`).

## Symptoms
30 of the 35 checklist items arrived. These did not:

| Chord | What happened | Taken by |
|---|---|---|
| Alt+Left (and other Alt chords i3 binds) | Nothing arrived | i3: Alt is its modifier key (`Mod1`) |
| Ctrl+Shift+Right | Nothing arrived | WezTerm: `ActivatePaneDirection` (all Ctrl+Shift+arrows, by default) |
| Ctrl+Shift+P | Nothing arrived | WezTerm: its own command palette (default) |
| Ctrl+Backspace | Arrived as `\x08`, the same byte as Ctrl+H | Not taken; the legacy encoding cannot tell them apart |
| Paste (bracketed) | Not tried: Ctrl+V arrived as the Ctrl+V key (`\x16`), which is correct, but the terminal's own paste is Ctrl+Shift+V | |

Alt chords that i3 does not bind still arrive: Alt+x came through as `\ex`. `wezterm show-keys` lists WezTerm's defaults, including Ctrl+Shift+V (paste), Shift+Insert and middle click (paste the primary selection), and Ctrl+Shift+Alt+arrows (resize pane). With mouse reporting on, middle click reached the spike as a mouse event instead of pasting.

## Cause
Keys pass through the window manager and then the terminal before the application sees them, and each can keep chords for itself. Tiling window managers commonly use Alt as their modifier, and terminals with tabs, panes, and palettes bind several Ctrl+Shift chords. Separately, without the kitty keyboard protocol (which WezTerm only enables with `enable_kitty_keyboard = true`), Ctrl+Shift+letter and Ctrl+letter, and Ctrl+Backspace and Ctrl+H, send the same bytes.

## Resolution
Recorded in `plan.md`:
- Phase 1 `keymap-system`: every default binding must work without Alt and without Ctrl+Shift chords; Alt and Ctrl+Shift bindings are only offered as alternatives. F10 is the reliable way into the menu bar, with Alt+letter as an extra.
- Phase 4 `standard-keymap` and Decisions (Ctrl+Left/Right): word-wise selection needs a default other than Ctrl+Shift+Left/Right.
- Phase 4 `clipboard-integration`: termde pastes the primary selection itself on middle click, because mouse reporting takes middle click away from the terminal; holding Shift bypasses mouse reporting in most terminals for the terminal's own selection.
- Candidate Additions: a built-in key inspector, so users can see which keys their setup delivers.

## References
- [findings/0003](0003-spectre-tui-spike-results.md): spike results
- [WezTerm default key assignments](https://wezterm.org/config/default-keys.html)
- [WezTerm `enable_kitty_keyboard`](https://wezterm.org/config/lua/config/enable_kitty_keyboard.html)

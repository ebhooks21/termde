# 0034: Ctrl+2 to Ctrl+8 arrive as other keys, not as nothing

- **Date:** 2026-12-10
- **Status:** Resolved
- **Found in:** Phase 4, `standard-keymap`

## Context
The standard preset needed a key to start selection mode (selecting by word without Ctrl+Shift or Alt, which terminals and window managers often take: `findings/0011`). Ctrl+Space, the usual mark key, is kept for completion in Phase 9, so the choice was nano's mark key, Ctrl+6. The keymap's checks (`KeyChordLimits.DescribeTerminalLimit`, since `keymap-system`) note every chord most terminals cannot report, and the host test `StartingTheHostSetsTheDefaultKeyBindings` expects the built-in bindings to give no note at all (`No problems found.`).

## Symptoms
Binding `ctrl+6` to `editor.toggleSelectionMode` in the standard preset gave a note among the problems `--list-keys` lists, saying that the key never arrives, in place of `No problems found.`:

```
ctrl+6 (editor.toggleSelectionMode) may not work: Most terminals send no key of its own for ctrl+6, unless they use the kitty keyboard protocol.
```

That was wrong for Ctrl+6: in xterm, Konsole, Alacritty, and WezTerm without the kitty keyboard protocol, it sends the control character 0x1E, which termde reads as `ctrl+^`, so a binding of `ctrl+^` does work there. Binding both `ctrl+6` and `ctrl+^` kept the note on `ctrl+6`, though the key then works in every terminal.

## Cause
Terminals keep the VT220's keyboard, on which Ctrl with a digit types the control characters that have no letter: Ctrl+2 types NUL (`ctrl+space`, also `ctrl+@`), Ctrl+3 Escape, Ctrl+4 0x1C (`ctrl+\`), Ctrl+5 0x1D (`ctrl+]`), Ctrl+6 0x1E (`ctrl+^`), Ctrl+7 0x1F (`ctrl+_`), and Ctrl+8 DEL (`backspace`). Only Ctrl+1, Ctrl+9, and Ctrl+0 send the digit alone, or nothing. `DescribeTerminalLimit` treated every Ctrl with a digit like those three. And it looked at each chord alone, so it could not see that the same binding was there for the chord sent instead.

## Resolution
`KeyChordLimits.SentInstead` (in `src/Termde.Core/Keymaps/KeyChordLimits.cs`) gives the chord a terminal sends in place of one it cannot report, for Ctrl+2 to Ctrl+8 and for the chords it already described (Ctrl+Shift with a letter, `ctrl+i`, `ctrl+enter`, and the rest), and the note names it: `Most terminals send ctrl+6 as ctrl+^, unless they use the kitty keyboard protocol.` `Keymap.CheckChords` gives no note for a chord when the same layer binds the same command, with the same condition and arguments, to the keys with that chord replaced by the one sent instead. The standard preset binds both `ctrl+6` and `ctrl+^`, so selection mode works in every terminal, with the kitty keyboard protocol or without it. `KeymapTests.KnowsWhatTerminalsSendInstead` and `AChordBoundWithWhatTerminalsSendInsteadNeedsNoNote` check this, and the pseudo-terminal checks send both 0x1E and the kitty protocol's `CSI 54;5u`.

## References
- `docs/keymaps.md` ("Checking bindings", "What the terminal sends") and `docs/editor.md` ("Selecting").
- [Kitty keyboard protocol](https://sw.kovidgoyal.net/kitty/keyboard-protocol/), "Legacy ctrl mapping of ASCII keys", which lists what Ctrl with each key sends without the protocol.

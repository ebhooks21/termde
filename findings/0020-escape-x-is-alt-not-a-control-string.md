# 0020: Escape followed by X or ^ is an Alt chord, not a control string

- **Date:** 2026-12-09
- **Status:** Resolved
- **Found in:** Phase 1, `input-pipeline`

## Context
The input parser recognizes the control strings a terminal sends as replies: DCS (`ESC P`), OSC (`ESC ]`), and APC (`ESC _`), each ending with ST (`ESC \`) or BEL. ECMA-48 defines two more introducers, SOS (`ESC X`) and PM (`ESC ^`), and the first version of the parser treated all five alike.

## Symptoms
The parser test for Alt+Shift+X failed: the input `ESC X` gave no key at all.

```
failed ParsesLegacyKeys(input: "\x1bX", expected: "alt+shift+x")
  Expected: [alt+shift+x]
  Actual:   []
```

In a terminal, Alt+Shift+X (and Alt+^) would have waited as an unfinished string, swallowing every key after it until an `ESC \` or the string limit, so the keyboard would have seemed dead.

## Cause
Terminals send Alt with a key as Escape followed by the key, so `ESC X` is Alt+Shift+X and `ESC ^` is Alt+^ (Alt+Shift+6 on a US layout). No terminal sends SOS or PM as input, so the two readings never compete in practice; the parser only has to choose the key. `ESC P`, `ESC ]`, and `ESC _` collide in the same way with Alt+Shift+P, Alt+], and Alt+Shift+-, but those introducers start real replies (DCS for XTGETTCAP, OSC for colors, APC for kitty graphics), so they stay strings; the escape timeout settles a lone `ESC P` as the key when nothing follows within it.

## Resolution
`TerminalInputParser.ParseOne` treats only `P`, `]`, and `_` after Escape as control strings; `X` and `^` are Alt chords. The parser tests cover both keys. With the kitty keyboard protocol, Alt chords arrive as CSI u sequences and none of this applies.

## References
- ECMA-48, section 8.3 (control strings): https://ecma-international.org/publications-and-standards/standards/ecma-48/
- xterm control sequences, "Device-Control functions" and "Operating System Commands": https://invisible-island.net/xterm/ctlseqs/ctlseqs.html

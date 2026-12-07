# 0009: Scrolling rewrites the whole screen, about 12 KB per frame at 120×40

- **Date:** 2026-12-06
- **Status:** Open
- **Found in:** Phase 0, `spectre-tui-spike`

## Context
The `bench` mode moves the cursor down one line per frame through a 10,000-line file (the view scrolls one line per frame once the cursor reaches the bottom), and pages down 200 times, counting the bytes Spectre.Tui writes.

## Symptoms
| Measurement (120×40, truecolor) | Bytes per frame |
|---|---|
| Unchanged frame | 13 (cursor show or hide only) |
| Cursor down one line (mostly one-line scrolls) | 12,354 |
| Page down | 13,046 |
| First full frame | 16,118 |

In WezTerm at 247×67, a one-line scroll costs 20,144 bytes and a page down 16,928.

A one-line scroll costs almost as much as redrawing the whole screen. Time is not the problem (about 1 ms per frame including the write), but over a slow SSH connection, holding an arrow key at 30 repeats a second sends about 370 KB/s.

## Cause
Spectre.Tui's `Renderer` compares the new frame with the previous one cell by cell and writes every changed cell. After a scroll, every row's content has moved, so nearly every cell differs. The renderer does not use the terminal's scroll regions (`DECSTBM` with `SU`/`SD`), which can move a block of lines with a few bytes.

## Resolution
Accepted for now: local terminals handle this easily. Revisit in Phase 19 (performance), with remote use (SSH and the Phase 18 client/server mode) as the trigger. Options: scroll the editor region with `DECSTBM` and `SU`/`SD` before Spectre.Tui draws the frame (and shift its previous buffer to match), or contribute scroll-region support to Spectre.Tui.

## References
- [findings/0003](0003-spectre-tui-spike-results.md): spike results
- [XTerm control sequences: DECSTBM, SU, SD](https://invisible-island.net/xterm/ctlseqs/ctlseqs.html)

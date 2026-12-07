# 0008: Spectre.Tui's `SetString` replaces the whole cell style, so highlighting erased the current-line background

- **Date:** 2026-12-06
- **Status:** Resolved
- **Found in:** Phase 0, `spectre-tui-spike`

## Context
The spike's editor pane paints a background on the cursor line, then draws syntax-highlighted text over it with `SetLine` (which calls `SetString` per span).

## Symptoms
The highlighted text on the cursor line showed the default background instead of the current-line background; only the empty cells after the end of the line kept it.

## Cause
In Spectre.Tui 0.14.0, writing text sets each cell's whole `Style` (foreground, background, and decoration). There is no layering: a span with no background resets the background that was painted before. `SetStyle` on an area does the same.

## Resolution
In the spike, `SampleDocument.Highlight` takes the background for the line and puts it on every span. The terminal cursor's column is found by drawing the text before it (`SetString` returns where drawing ended, which accounts for wide characters) and set with `SetCursorPosition`. For termde (Phase 3 `editor-view` and Phase 6 highlighting): resolve every layer (theme background, current line, selection, search matches, diagnostics, syntax colors) into one final style per span before calling Spectre.Tui, instead of drawing layers on top of each other.

## References
- [findings/0003](0003-spectre-tui-spike-results.md): spike results

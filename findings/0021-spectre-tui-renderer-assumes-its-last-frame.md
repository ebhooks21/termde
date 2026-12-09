# 0021: Spectre.Tui's renderer writes only what changed, starting from a blank screen

- **Date:** 2026-12-09
- **Status:** Resolved
- **Found in:** Phase 1, `frontend-boundary`

## Context
Replacing the placeholder screen with Spectre.Tui's `Renderer` (0.14.0), and moving the tests and the pseudo-terminal checks from the placeholder's text to the workbench.

## Symptoms
- The output of a frame is not the text on screen. A space in the default style is never written, so the hint `Quit  ctrl+q` arrives as `Quit`, a cursor move, and `ctrl+q`, and searching the output for the line fails. A cell that did not change is not written either, so the second frame of a screen shows almost nothing of it.
- A new renderer's first frame writes only the cells that are not blank. Whatever is already on the screen stays where the frame has blanks.
- The renderer keeps its previous frame, so it never repaints a cell it believes is already right: after a resume, text the shell wrote while termde was stopped (`[1]+ Stopped`) would stay.

## Cause
`Renderer.Draw` compares the new frame with the previous one cell by cell and writes the cells that differ (`SwapChain.Diff`). Its previous buffer starts blank, and after a resize it is reset to blank and the terminal is cleared. The renderer cannot know that something else wrote to the screen.

## Resolution
- `TerminalFrontend` clears the screen whenever it creates a renderer, and creates a new one after a resize and after a resume (`src/Termde.Tui/TerminalFrontend.cs`), so the blank previous frame is true.
- The tests read the screen instead of the output: `TerminalScreen` (`tests/Termde.Tui.Tests`) and the `Screen` class in `tests/pty/terminal_lifecycle_check.py` apply the output to a grid of characters. `CellTerminal` keeps each cell's symbol and style for the renderer's own tests.

## References
- [findings/0009](0009-scrolling-rewrites-whole-screen.md): the same cell-by-cell comparison makes scrolling expensive
- Spectre.Tui 0.14.0: `src/Spectre.Tui/Rendering/Renderer.cs`, `SwapChain.cs`

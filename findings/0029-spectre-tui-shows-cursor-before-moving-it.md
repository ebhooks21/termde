# 0029: Spectre.Tui shows the cursor before moving it, and leaves it on while drawing

- **Date:** 2026-12-10
- **Status:** Resolved
- **Found in:** Phase 3, `editor-view`

## Context
`editor-view` shows the text cursor for the first time. Spectre.Tui 0.14.0 lets a frame set a cursor position (`RenderContext.SetCursorPosition`), and its `Renderer.Draw` then calls `ITerminal.ShowCursor(position)` after writing the frame's cells, or `HideCursor()` when the frame set none. Before using it, an F# script ran the renderer over an `AnsiTerminal` whose `Flush` printed each frame's bytes, to see what reaches the terminal.

## Symptoms
A frame that writes `ab` at the top left and puts the cursor at column 2 of row 1 wrote:

```
ESC[1;1H ESC[0m ab ESC[?25h ESC[2;3H
```

`AnsiTerminal.ShowCursor` writes "show the cursor" (`ESC[?25h`) first and the move (`ESC[2;3H`) after it, so the terminal shows the cursor at the cell after the last one drawn, then moves it. A terminal that paints between the two sequences, as a slow connection or a large frame can make it do, flashes the cursor in the wrong cell.

The next frame wrote its cells with the cursor still shown, so a terminal that paints while the frame arrives moves the visible cursor with each cell drawn, until the frame's end puts it back.

## Cause
Spectre.Tui's `AnsiTerminal.ShowCursor(Position?)` (in `Spectre.Tui/AnsiTerminal.cs`) calls `_writer.ShowCursor()` before `_writer.CursorPosition(...)`, and nothing hides the cursor at the start of a frame. Most full-screen programs hide the cursor while they draw and show it last, after moving it.

`ShowCursor` and `HideCursor` are virtual; `MoveTo` is not, but it is public, so a subclass can move first.

## Resolution
`SessionTerminal` (`src/Termde.Tui/Rendering/SessionTerminal.cs`) overrides `ShowCursor` to move the cursor first (`MoveTo`) and then call `base.ShowCursor(null)`, which writes only `ESC[?25h`, so a frame ends with `ESC[2;3H ESC[?25h`. It remembers whether the last frame showed the cursor, and when it did, its `Flush` puts `ESC[?25l` before the next frame's output, so the cursor is hidden while cells are drawn. The cursor's shape (DECSCUSR, `ESC[n q`) is written in the same place when it changes, so a frame stays one write. `SessionTerminalTests` checks the bytes, and the pseudo-terminal checks look for the move followed by the show and never the show followed by the move.

## References
- Spectre.Tui 0.14.0: `src/Spectre.Tui/AnsiTerminal.cs` (`ShowCursor`, `HideCursor`, `MoveTo`) and `src/Spectre.Tui/Rendering/Renderer.cs` (`Draw`).
- xterm control sequences: DECTCEM (`CSI ? 25 h`, `CSI ? 25 l`) and DECSCUSR (`CSI Ps SP q`).
- `docs/editor.md` ("The cursor").

# 0070: Spectre.Tui has no color for underlines

- **Date:** 2026-12-31
- **Status:** Resolved
- **Found in:** Phase 9, `lsp-diagnostics`

## Context
Problems are underlined in red, yellow, or another color, while the code keeps its own colors.

## Symptoms
Spectre.Console's `Style`, which Spectre.Tui 0.14 draws with, has a foreground, a background, and a set of attributes. There is no color for the underline, though most terminals have had one for years (SGR 58).

## Cause
The style is a type of the library, and its renderer compares and writes only those three parts. Sequences written by termde beside the renderer would not follow the cells it skips or moves.

## Resolution
Three attributes termde never uses (slow blink, rapid blink, and conceal) stand for a number from 1 to 7, so the renderer sees that two cells differ. `TuiTheme` numbers the underline colors of the theme, and `SessionTerminal`, through which every frame goes, writes the color in place of those attributes: `ESC[58:5:1m` or `ESC[58:2::223:160:110m`. The colons keep terminals that do not know the sequence from reading its parts as other attributes, such as 5 for blink. It is written only where termde uses exact colors; elsewhere the attributes are left out, and the line has the text's color. When the colors change with the theme, everything is drawn again.

An eighth color in one theme is not shown. If Spectre.Tui gets underline colors, all of this can go.

## References
- `src/Termde.Tui/Rendering/TuiTheme.cs`, `src/Termde.Tui/Rendering/SessionTerminal.cs`
- `tests/Termde.Tui.Tests/SessionTerminalTests.cs` (`UnderlinesHaveTheirColors`)

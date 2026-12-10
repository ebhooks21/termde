# 0028: The first Unicode icons were drawn from fallback fonts and looked small

- **Date:** 2026-12-10
- **Status:** Resolved
- **Found in:** Phase 3, `icon-bar`

## Context
The developer reviewed the `icon-bar` branch in WezTerm, whose configuration sets the font to Droid Sans Mono at 9 points (`font_size = 9.0`). The icon bar was 4 columns wide (a space, the two-cell icon slot, and its border) and drew the default `unicode` icon style: `▤` for Explorer and `⎇` for Source Control.

## Symptoms
The icons and the icon bar looked a little small. The developer asked whether the size is tied to the font size, and whether termde can set its own font sizes.

`wezterm ls-fonts --text` showed that neither icon comes from the configured font:

| Glyph | Drawn from |
|---|---|
| `▤` U+25A4 | Droid Sans Fallback, a Chinese, Japanese, and Korean font (through fontconfig) |
| `⎇` U+2387 | Adwaita Mono |
| `≡` U+2261, `■` U+25A0, `◆` U+25C6, `●` U+25CF | JetBrains Mono, which WezTerm builds in as its own fallback, with matching cell metrics |
| `±` U+00B1, `Ψ` U+03A8 | Droid Sans Mono, the configured font |
| `☰` U+2630 | Overpass Nerd Font Propo, proportional, spread over 2 cells |

Of the 107 monospaced font families installed (`fc-list ':spacing=mono:charset=...'`), 6 have `▤` and 1 has `⎇`, while 30 have `≡`, 101 have `◆`, and 105 have `±`.

## Cause
A terminal program puts characters in a grid of cells; the terminal chooses the font and its size, and termde cannot change either. Every cell in the grid is the same size, so no region can use a larger font. The two icons were not in the terminal's font, so the terminal drew them from fallback fonts designed to other metrics, which look smaller or off center in a cell: the same cause as the Nerd Font icons in `findings/0012`.

Larger glyphs are possible only in some terminals: kitty's text sizing protocol (OSC 66) draws text over several cells in kitty and foot, but not WezTerm, and DEC double-width and double-height lines double whole rows, editor text included.

## Resolution
- `src/Termde.Core/Views/SidePanelViews.cs`: the Unicode icons are now `≡` for Explorer and `±` for Source Control, which most monospaced fonts have; the Nerd Font and ASCII icons are unchanged.
- `src/Termde.Core/Views/WorkbenchLayoutCalculator.cs`, `src/Termde.Tui/Rendering/WorkbenchRenderer.cs`: the icon bar is 6 columns wide instead of 4, with each icon centered in its 5 columns of content (two spaces, the icon slot, a space), so the entries read as larger buttons. The icon bar now needs 26 columns, and the side panel starts at column 6.
- `docs/workbench.md`: explains that the terminal's font and size draw the icons, that Unicode icons should be symbols most monospaced fonts have, and WezTerm's `use_cap_height_to_scale_fallback_fonts`, which sizes fallback glyphs to match the font.
- termde has no font size setting of its own: Ctrl+= and Ctrl+- in WezTerm, or `font_size`, change the size of everything. A graphical frontend over the Phase 18 protocol could have its own fonts.

## References
- [findings/0012](0012-nerd-font-icons-depend-on-terminal-font.md): Nerd Font icons drawn small, from fallback fonts
- [kitty: the text sizing protocol](https://sw.kovidgoyal.net/kitty/text-sizing-protocol/)
- [OSC 66 text sizing support](https://terminfo-dev.pages.dev/extensions/osc66-text-sizing)
- [WezTerm `use_cap_height_to_scale_fallback_fonts`](https://wezterm.org/config/lua/config/use_cap_height_to_scale_fallback_fonts.html)
- [WezTerm `allow_square_glyphs_to_overflow_width`](https://wezterm.org/config/lua/config/allow_square_glyphs_to_overflow_width.html)
- [WezTerm fonts and fallback](https://wezterm.org/config/fonts.html)

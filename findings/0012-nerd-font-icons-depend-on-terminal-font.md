# 0012: Nerd Font icons drawn small and unevenly: they depend on the terminal's fonts

- **Date:** 2026-12-07
- **Status:** Resolved
- **Found in:** Phase 0, `spectre-tui-spike`

## Context
The developer looked at the spike's `layout` mode in WezTerm 20260716-195552-76b606ec (no WezTerm configuration file, so the default font) and switched the icon bar between its Nerd Font, Unicode, and ASCII styles with F3; F6 shows the width table, which includes Nerd Font and Powerline glyphs.

## Symptoms
The Nerd Font icons were small and did not appear to have good spacing. No other width problems were reported.

`wezterm ls-fonts --text` for the spike's four icon bar glyphs:

| Glyph | Drawn from | Advance |
|---|---|---|
| U+F07B folder, U+F0E8 sitemap, U+F1B2 cube | Overpass Nerd Font Propo (found through fontconfig fallback) | about 8.0 px |
| U+E0A0 branch | JetBrains Mono (WezTerm's default font) | 7 px (one cell) |

## Cause
WezTerm's default font, JetBrains Mono, has no Nerd Font icons apart from the Powerline symbols, so the other icons come from whatever font fontconfig offers as a fallback. Here that was a proportional ("Propo") sans-serif Nerd Font with different metrics, squeezed into one 7 px cell. The machine has monospaced Nerd Fonts installed (Hack, FiraMono, DroidSansM, OverpassM, each with a Mono variant), but nothing in the terminal's configuration selects one. How icons look depends entirely on the terminal's font setup, which termde cannot see or control.

## Resolution
Recorded in `plan.md`:
- Phase 3 `icon-bar`: every icon gets a two-cell slot (the icon, then a space), the common layout for Nerd Font icons in terminal tools. It keeps neighbors from crowding the icon, and lets terminals that allow it draw a square icon across both cells (WezTerm: `allow_square_glyphs_to_overflow_width`).
- Open decision: the default icon style. Recommended: plain Unicode by default, with Nerd Font icons as an opt-in setting, documented with the terminal font requirement.
- Decided 2026-12-10 with Phase 3 `icon-bar`, as recommended: the setting `workbench.icon-style` is `unicode` by default, or `nerd-font` or `ascii`; `docs/workbench.md` gives the font requirement.

For the developer's own setup: configuring WezTerm with a Nerd Font as the font or as its fallback (for example `config.font = wezterm.font_with_fallback { 'JetBrains Mono', 'Hack Nerd Font Mono' }`) makes the icons come from a monospaced font with matching metrics.

## References
- [findings/0003](0003-spectre-tui-spike-results.md): spike results
- [Nerd Fonts: Mono and Propo variants](https://github.com/ryanoasis/nerd-fonts#font-variations)
- [WezTerm `allow_square_glyphs_to_overflow_width`](https://wezterm.org/config/lua/config/allow_square_glyphs_to_overflow_width.html)
- [WezTerm font fallback](https://wezterm.org/config/fonts.html)

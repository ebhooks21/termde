# 0003: Spectre.Tui spike results

- **Date:** 2026-12-06
- **Status:** Resolved (Linux confirmed by the automated checks and WezTerm; checks in other terminals deferred, see below)
- **Found in:** Phase 0, `spectre-tui-spike`

## Context
The spike (`spikes/SpectreTuiSpike`, run instructions in [spikes/README.md](../spikes/README.md)) tests whether Spectre.Tui 0.14.0 can carry termde's interface and input. It has four modes: a mock of the termde window (`layout`), a key and mouse inspector (`keys`), a benchmark (`bench`), and a `Console.ReadKey` comparison (`readkey`). `spikes/harness/pty_harness.py` runs every mode in a Linux pseudo-terminal at 120×40 with `TERM=xterm-256color` and makes 35 automated checks; all pass. The manual checks in real terminals are listed below and in the spike README.

This finding is the summary; the individual issues are findings 0004 to 0012.

## What Spectre.Tui provides, and what termde builds
| Area | Spectre.Tui 0.14.0 | termde |
|---|---|---|
| Rendering | Double-buffered cells; each frame is compared with the last and only changed cells are written | Use it |
| Layout and widgets | `Layout` rows and columns with fixed or proportional sizes and visibility; box, popup, paragraph, tabs, table, and list widgets; borders | Use it |
| Text width | Cell widths from the Wcwidth tables; `SetString` returns where the text ended | Use it (real terminals pending) |
| Color | Color system detection through Spectre.Console (truecolor detected from `COLORTERM`) | Use it |
| Terminal output | `AnsiTerminal` (subclassable) and `FullscreenMode` (alternate screen) | Subclass it to add mouse, paste, and focus reporting and the kitty keyboard protocol |
| Input | Spectre.Tui.App: `Console.ReadKey`, no mouse, paste, or focus; Ctrl+C quits (0004) | Own raw-mode reader and VT parser |
| Event loop | Spectre.Tui.App: fixed frame rate with busy polling, about 40% of a core while idle (0005) | Own on-demand loop driving Spectre.Tui's `Renderer` |
| Screens | Spectre.Tui.App: screen stack with transparent popups | Own, small: it belongs to the event loop |
| Terminal lifecycle | Nothing beyond entering and leaving the alternate screen | Raw mode; resume after suspend (0006); termination signals (0007); resize through SIGWINCH |

So termde references `Spectre.Tui` but not `Spectre.Tui.App`. The spike used Spectre.Tui.App only to try its screen stack and to measure its loop.

## Automated results (Linux pseudo-terminal)
**Input** (own reader and parser): all 34 test sequences decoded correctly: Ctrl, Shift, and Alt with arrows; Ctrl+S, C, V, Z, Y, P, and Space; Alt+x; Shift+Tab; Home, End, Page Down, Delete; F1, F5, F10, F12; mouse press, drag, release, right click, and wheel in SGR encoding; bracketed paste; focus out and in; and the kitty keyboard forms of Ctrl+Shift+P and Ctrl+Backspace. A lone Escape is reported after the 25 ms timeout, and a sequence split across two reads still decodes as one key.

**Terminal lifecycle:**
- Raw mode stays on after a child process with redirected output (`git --version`) and after one that shares the terminal (`sh -c true`).
- Raw mode survives suspend and resume (SIGSTOP, SIGCONT), but only after the fix in 0006.
- The terminal is fully restored on Ctrl+Q and on SIGTERM; the SIGTERM case needed the fix in 0007.
- SIGWINCH arrives on resize, and `Console.WindowWidth` and `WindowHeight` already report the new size inside the handler.

**Layout and widgets:** the full frame renders (menu bar, icon bar, side panel tree, tab strip, editor with line numbers, current-line highlight, and scrollbar, status bar, command line). Tabs switch with Ctrl+Right, the wheel scrolls, dragging the side panel border resizes it, the palette popup opens over the layout and filters as you type, and the frame redraws correctly after a resize to 100×30. Styles do not layer, so highlighting must carry the line's background (0008).

**Rendering performance** (Release build; Debug is the same within noise):

| Measurement | Bytes per frame | Average | 95th percentile | Maximum |
|---|---|---|---|---|
| Unchanged full layout | 13 | 1.23 ms | 3.65 ms | 7.2 ms |
| Cursor down one line through 10,000 lines (scrolls) | 12,354 | 1.22 ms | 2.06 ms | 3.9 ms |
| Page down | 13,046 | 1.06 ms | 1.81 ms | 2.6 ms |
| First frame (includes JIT compilation) | 16,118 | 70 ms | | |

Times include writing to the terminal. Every frame fits easily in the 16 ms budget. Scrolling rewrites nearly the whole screen because the renderer does not use scroll regions (0009). The first output appears 65 to 80 ms after launch (Debug build, including .NET startup).

**Idle CPU:** 0.2 to 0.4% of a core with on-demand rendering, against 39 to 43% under Spectre.Tui.App at 60 FPS (0005).

**Character widths** as Spectre.Tui calculates them: CJK, kana, Hangul, and emoji 2 per character; emoji with skin tone, a ZWJ family, a flag, and a heart with VS16 2 each (one grapheme cluster each); combining accents 0; box drawing, arrows, Nerd Font, and Powerline glyphs 1. These are the modern grapheme-cluster widths. A terminal that disagrees draws that row out of line; the harness's emulator (pyte) does not handle ZWJ sequences, so whether real terminals agree is part of the manual checks.

## Terminal checks (manual)
| Terminal | Keys checklist | `--kitty` | Mouse, paste, focus | Widths (F6) | Notes |
|---|---|---|---|---|---|
| WezTerm 20260716 (daily), i3 | 30 of 35; the rest taken by i3 or WezTerm, or not distinguishable (0011) | Not available: WezTerm needs `enable_kitty_keyboard = true` | Mouse and focus work; paste not tried | Nerd Font icons small and unevenly spaced: font fallback (0012); no other problems reported | See below |
| Alacritty | Deferred to Phase 4 | | | | |
| Konsole | Deferred to Phase 4 | | | | |
| tmux | Deferred to Phase 4 | | | | Not installed on the development machine |
| Windows Terminal | Deferred to the first available Windows machine, at the latest Phase 15 | | | | The spike's Windows code builds but has never run |

Expected without the kitty keyboard protocol: Ctrl+Shift+P arrives as Ctrl+P, and Ctrl+Backspace as Backspace or Ctrl+H (these are the same bytes in the legacy encoding).

**WezTerm** (2026-12-07, 247×67, logs `*-WezTerm-20261207-*.log`). The developer reported that most things worked:
- Arrived and decoded correctly: Ctrl+Left/Right, Shift+Right, Ctrl+S, C, V, Z, Y, P, and Space, Alt+x, a lone Escape, Shift+Tab, Backspace, Home and End (sent in the SS3 form `\eOH` and `\eOF`), Page Down, Delete, F1, F5, F10, F12, mouse left, right, and middle press and release, drag, wheel, and focus out and in.
- Did not arrive: Alt+Left (i3 uses Alt as its modifier), Ctrl+Shift+Right and Ctrl+Shift+P (WezTerm's default pane and palette bindings). Ctrl+Backspace arrived as Ctrl+H. See findings/0011.
- The terminal answered the version query (`>|WezTerm 20260716-195552-76b606ec`) and not the kitty keyboard query; Spectre.Tui detected truecolor.
- Raw mode was still on at every exit.

Benchmark in WezTerm at 247×67 (Debug build). WezTerm reads output fast: writing takes about 0.1 ms of each frame.

| Measurement | Bytes per frame | Average | 95th percentile | Maximum |
|---|---|---|---|---|
| Unchanged full layout | 13 | 2.08 ms | 4.11 ms | 15.0 ms |
| Cursor down one line (scrolls) | 20,144 | 2.43 ms | 3.75 ms | 6.9 ms |
| Page down | 16,928 | 2.09 ms | 3.35 ms | 3.8 ms |
| First frame (includes JIT compilation) | 35,550 | 88 ms | | |

Idle: 0.4% of a core on demand, against 54% under Spectre.Tui.App at 60 FPS. Frame time grows with the number of cells (2.2 times the cells of 120×40, about twice the time) and stays well under 16 ms.

## Decisions
Confirmed on Linux by the automated checks and WezTerm; the deferred terminal checks can still change details, mainly key binding defaults. Recorded in `plan.md` under Decisions:
- **Go on Spectre.Tui for rendering**: buffers, frame comparison, layout, widgets, widths, and color detection, kept inside `Termde.Tui` with the version pinned.
- **Input**: termde's own raw-mode reader and VT input parser (Phase 1 `input-pipeline`), with optional kitty keyboard protocol support. Spectre.Tui.App's input is not used.
- **Event loop**: termde's own on-demand loop drives Spectre.Tui's `Renderer` without a target frame rate. Spectre.Tui.App's loop is not used.
- **Lifecycle**: SIGCONT re-applies raw mode and cancels .NET's default handling; SIGTERM and SIGHUP restore the terminal (Phase 1 `application-host`).
- **Default key bindings** work without Alt and without Ctrl+Shift chords, which window managers and terminals often take for themselves (findings/0011).
- **Icons** get a two-cell slot; whether Nerd Font icons are the default is an open decision, with plain Unicode recommended (findings/0012). Decided 2026-12-10, as recommended (Phase 3 `icon-bar`).

## References
- Spike code: `spikes/SpectreTuiSpike/`; harness: `spikes/harness/pty_harness.py`
- [Spectre.Tui](https://github.com/spectreconsole/spectre.tui) 0.14.0
- Findings [0004](0004-spectre-tui-app-input-not-enough.md), [0005](0005-spectre-tui-app-idle-cpu.md), [0006](0006-dotnet-sigcont-turns-raw-mode-off.md), [0007](0007-termination-signals-leave-terminal-broken.md), [0008](0008-setstring-replaces-cell-style.md), [0009](0009-scrolling-rewrites-whole-screen.md), [0010](0010-libraryimport-char-field-not-blittable.md), [0011](0011-chords-taken-before-termde.md), [0012](0012-nerd-font-icons-depend-on-terminal-font.md)

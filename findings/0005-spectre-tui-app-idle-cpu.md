# 0005: Spectre.Tui.App uses about 40% of a CPU core while idle

- **Date:** 2026-12-06
- **Status:** Resolved
- **Found in:** Phase 0, `spectre-tui-spike`

## Context
The spike's `bench` mode measures the process CPU time over 3 seconds with nothing happening on screen, once under Spectre.Tui.App's `Application` (target 60 FPS, the spike's layout screen) and once with on-demand rendering (only the input thread running, which is all an idle on-demand loop does).

## Symptoms
| Idle for 3 s | CPU time | Share of one core |
|---|---|---|
| Spectre.Tui.App at 60 FPS | 1171 to 1299 ms | 39 to 43% |
| On-demand rendering | 5 to 13 ms | 0.2 to 0.4% |
| Spectre.Tui.App at 60 FPS, WezTerm at 247×67 | 1620 ms | 54% |
| On-demand rendering, WezTerm at 247×67 | 11 ms | 0.4% |

The first two rows are from the Linux pseudo-terminal at 120×40; Debug and Release builds give the same results there. For comparison, drawing the full unchanged layout directly through Spectre.Tui's `Renderer` takes about 1.2 ms per frame, so 60 frames a second accounts for only about 7% of a core.

## Cause
`Application.RunAsync` (`Spectre.Tui.App/Application.cs`) calls `Renderer.Draw` in a loop. When more than 2 ms remain before the next frame it waits with `Task.Delay(1)`, and within the last 2 ms it spins without waiting. Every pass through the loop also calls the terminal's `GetSize`. The renderer redraws at the target frame rate whether or not anything changed. Spectre.Tui.App's default input reader also polls the keyboard every 10 ms (see findings/0004).

## Resolution
termde does not use Spectre.Tui.App's application loop. The frontend drives Spectre.Tui's `Renderer` directly with no target frame rate (`NoTargetFps`) from its own event loop, which blocks until there is input, a resize (SIGWINCH on Linux and macOS, a buffer-size event on Windows), or a core event, and then draws one frame. Recorded in `plan.md` (Decisions, and Phase 1 `frontend-boundary`).

## References
- [findings/0003](0003-spectre-tui-spike-results.md): spike results

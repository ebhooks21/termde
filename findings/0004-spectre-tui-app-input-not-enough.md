# 0004: Spectre.Tui.App's built-in input cannot support an IDE

- **Date:** 2026-12-06
- **Status:** Resolved
- **Found in:** Phase 0, `spectre-tui-spike`

## Context
The plan asked whether Spectre.Tui.App's key messages are enough for termde or whether a custom raw input reader is needed. The spike read the Spectre.Tui.App 0.14.0 source and ran its `readkey` mode, which logs what `Console.ReadKey` (the API Spectre.Tui.App reads keys with) reports for the sequences real terminals send.

## Symptoms
From the source (`Spectre.Tui.App/Input/InputReader.cs`, `InputPump.cs`, `KeyMapper.cs`):
- Keys are read with `Console.KeyAvailable` and `Console.ReadKey`, polled every 10 ms.
- The reader handles `Console.CancelKeyPress` by quitting the application, so Ctrl+C ends the program instead of reaching a key binding.
- Ctrl+letter chords arrive as `Key.None` with the control character as the character (for example 0x13 for Ctrl+S), not as a letter with the Ctrl modifier.
- There are no mouse, paste, or focus messages.

From the `readkey` mode in a pseudo-terminal (`TERM=xterm-256color`), with `Console.TreatControlCAsInput` set:

| Sent | `Console.ReadKey` reported |
|---|---|
| Ctrl+Left `\e[1;5D` | LeftArrow, Control (correct) |
| Ctrl+S `\x13`, Ctrl+P `\x10` | S or P with the control character, Control (correct) |
| Alt+x `\ex` | X, Alt (correct) |
| Shift+Tab `\e[Z` | Tab, Shift (correct) |
| Mouse click `\e[<0;10;5M` | Ten separate keys: Escape, `[`, `<`, `0`, `;`, `1`, `0`, `;`, `5`, `M` |
| Bracketed paste `\e[200~hi\e[201~` | Escape, `[`, `2`, `0`, `0`, `~`, `h`, `i`, then the end marker as six more keys |
| Focus in `\e[I` | PageUp |

## Cause
`Console.ReadKey` decodes keyboard sequences from the terminfo database and knows nothing of mouse reports, bracketed paste, or focus reports, so it passes them through as typed characters (or, for `\e[I`, mistakes them for a key). Spectre.Tui.App adds Ctrl+C handling and its own key mapping on top.

## Resolution
The spike uses its own input stack, plugged into Spectre.Tui.App through `ApplicationSettings.InputReader`:
- `spikes/SpectreTuiSpike/Terminal/RawMode.cs`: raw mode through termios `cfmakeraw` on Linux and macOS (no echo, no line buffering, no signal keys, no flow control) and `SetConsoleMode` with virtual terminal input on Windows.
- `spikes/SpectreTuiSpike/Input/RawInputReader.cs`: a background thread that waits on standard input (`poll`, or `WaitForSingleObject` on Windows), reads bytes, and resolves a lone Escape after a timeout (25 ms by default).
- `spikes/SpectreTuiSpike/Input/VtInputParser.cs`: decodes control bytes, CSI and SS3 keys with xterm modifiers, SGR mouse, bracketed paste, focus reports, the kitty keyboard protocol, xterm modifyOtherKeys, and terminal replies, including sequences split across reads.

The automated harness confirmed all 34 test sequences, a lone Escape, and a sequence split across two reads. termde builds the same design in the Phase 1 `input-pipeline` feature.

## References
- [findings/0003](0003-spectre-tui-spike-results.md): spike results
- [XTerm control sequences: mouse tracking, bracketed paste, focus](https://invisible-island.net/xterm/ctlseqs/ctlseqs.html)
- [Kitty keyboard protocol](https://sw.kovidgoyal.net/kitty/keyboard-protocol/)

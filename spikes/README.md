# Spikes
Throwaway prototypes that answer a question before the real feature is built. Spikes are not part of `Termde.slnx`, so CI does not build them, and their code is not reused as-is. Results are written up in `findings/` and the decisions go into `plan.md`.

| Spike | Question | Results |
|---|---|---|
| `SpectreTuiSpike/` | Can Spectre.Tui carry termde's interface and input? (Phase 0) | [findings/0003](../findings/0003-spectre-tui-spike-results.md) |

## SpectreTuiSpike
A mock of the termde window built with Spectre.Tui 0.14.0, plus a key and mouse inspector and a benchmark. It replaces Spectre.Tui.App's input with its own raw-mode reader and VT parser (`Input/`, `Terminal/`).

### Running it
Run from the repository root; logs are written to `logs/spectre-tui-spike/` (ignored by git), one file per run, named after the mode and the terminal.

```sh
dotnet build spikes/SpectreTuiSpike
dotnet spikes/SpectreTuiSpike/bin/Debug/net10.0/SpectreTuiSpike.dll [mode] [options]
```

| Mode | What it does |
|---|---|
| `layout` (default) | Mock IDE window: menu bar, icon bar, side panel, tabs, a 10,000-line editor, status bar |
| `keys` | Key and mouse inspector: shows the raw bytes of every input, ticks off a checklist, writes everything to the log |
| `bench` | Frame times and output size while scrolling, and idle CPU with on-demand rendering versus Spectre.Tui.App |
| `readkey` | Logs what `Console.ReadKey` (Spectre.Tui.App's default input) reports, for comparison |

| Option | Effect |
|---|---|
| `--kitty` | Request the kitty keyboard protocol (makes Ctrl+Shift+P and Ctrl+Backspace distinguishable where supported) |
| `--esc-timeout N` | Escape key timeout in milliseconds (default 25) |
| `--no-sigcont` | Do not re-apply raw mode after the process is resumed (shows the problem in findings/0006) |

Keys in `layout` mode: Ctrl+Q quits, Ctrl+P (or F1) opens the palette, Ctrl+B toggles the side panel, Ctrl+Left/Right switch tabs, Ctrl+Home/End jump to the top or bottom, F3 cycles the icon style (Nerd Font, Unicode, ASCII), F4 toggles Vim mode (status line plus command line), F5 and F7 run child processes, and F6 shows the character width table. The mouse works on the menu, tabs, tree, editor text, wheel, and the side panel border (drag it).

### Automated checks (Linux)
`harness/pty_harness.py` runs every mode inside a pseudo-terminal, sends the byte sequences real terminals send, reads the screen back through the [pyte](https://github.com/selectel/pyte) terminal emulator, and checks the terminal settings from the outside: 35 checks covering input decoding, raw mode across child processes, suspend and resume, termination signals, resize, the layout, the palette, and the benchmark.

```sh
python3 -m venv /tmp/pyte-venv && /tmp/pyte-venv/bin/pip install pyte
dotnet build spikes/SpectreTuiSpike
/tmp/pyte-venv/bin/python spikes/harness/pty_harness.py
```

### Manual checks in real terminals
The harness cannot judge what a real terminal sends or draws. Run these in each terminal (the developer's daily terminal, WezTerm, plus Alacritty and Konsole, and Windows Terminal on a Windows machine), then hand back the logs:

1. **`keys`**: work through the checklist on the left. Paste with the terminal's own paste shortcut, switch to another window and back for focus, and drag with the mouse. Ctrl+Shift+P and Ctrl+Backspace are expected to stay unticked here. Quit with Ctrl+Q; the log ends with a summary of what was and was not seen.
2. **`keys --kitty`**: the header shows whether the terminal supports the kitty keyboard protocol. If it does, check that Ctrl+Shift+P and Ctrl+Backspace now tick off, and that Escape, Enter, Tab, and Backspace still work.
3. **`layout`**: look for wrong colors, broken borders, or flicker while holding Page Down or scrolling with the wheel; resize the window; drag the side panel border; press F3 to compare the icon styles; press F6 and check that every `|` in the width table lines up (note the rows that do not); press F5 and F7 and confirm the keys still work afterwards.
4. **`bench`**: once per terminal, to compare frame times when a real terminal reads the output.
5. Note any key the terminal kept for itself (for example Ctrl+Shift+P opens Windows Terminal's own palette).

On Windows, run the same commands in Windows Terminal (the log path is the same, relative to the repository root).

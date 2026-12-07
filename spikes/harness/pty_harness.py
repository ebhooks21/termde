"""
pty_harness.py
Author: Eric Hooks, 2026
Purpose: Runs the Spectre.Tui spike inside a pseudo-terminal and checks it automatically:
sends the byte sequences real terminals send for keys, mouse, paste, and focus; reads the
rendered screen back through the pyte terminal emulator; checks the terminal's raw-mode
settings during the run, after suspend/resume, after child processes, and after exit.

Linux only. Requires the pyte package (pip install pyte) and a built spike:
    dotnet build spikes/SpectreTuiSpike
    python3 spikes/harness/pty_harness.py
"""

import fcntl
import glob
import os
import pty
import signal
import struct
import sys
import termios
import threading
import time

import pyte

# Path of the built spike, relative to the repository root (the harness runs from there)
SPIKE_DLL = "spikes/SpectreTuiSpike/bin/Debug/net10.0/SpectreTuiSpike.dll"
LOG_DIR = "logs/spectre-tui-spike"

# Byte sequences an xterm-compatible terminal sends, and the checklist label each satisfies
KEY_SEQUENCES = [
    (b"\x1b[1;5D", "Ctrl+Left"),
    (b"\x1b[1;5C", "Ctrl+Right"),
    (b"\x1b[1;2C", "Shift+Right"),
    (b"\x1b[1;6C", "Ctrl+Shift+Right"),
    (b"\x1b[1;3D", "Alt+Left"),
    (b"\x13", "Ctrl+S"),
    (b"\x03", "Ctrl+C"),
    (b"\x16", "Ctrl+V"),
    (b"\x1a", "Ctrl+Z"),
    (b"\x19", "Ctrl+Y"),
    (b"\x10", "Ctrl+P"),
    (b"\x1b[112;6u", "Ctrl+Shift+P (distinct)"),  # kitty keyboard protocol form
    (b"\x00", "Ctrl+Space"),
    (b"\x1bx", "Alt+x"),
    (b"\x1b[Z", "Shift+Tab"),
    (b"\x7f", "Backspace"),
    (b"\x1b[127;5u", "Ctrl+Backspace (distinct)"),  # kitty keyboard protocol form
    (b"\x1b[H", "Home"),
    (b"\x1b[F", "End"),
    (b"\x1b[6~", "Page Down"),
    (b"\x1b[3~", "Delete"),
    (b"\x1bOP", "F1"),
    (b"\x1b[15~", "F5"),
    (b"\x1b[21~", "F10"),
    (b"\x1b[24~", "F12"),
    (b"\x1b[<0;10;5M", "Mouse left click"),
    (b"\x1b[<32;11;5M", "Mouse drag"),
    (b"\x1b[<0;11;5m", "Mouse release"),
    (b"\x1b[<2;20;6M", "Mouse right click"),
    (b"\x1b[<64;30;10M", "Wheel up"),
    (b"\x1b[<65;30;10M", "Wheel down"),
    (b"\x1b[200~hello\r\nworld\x1b[201~", "Paste (bracketed)"),
    (b"\x1b[O", "Focus out (switch window)"),
    (b"\x1b[I", "Focus in (come back)"),
]


class SpikeProcess:
    """The spike running in a pseudo-terminal, with its screen mirrored by pyte."""

    def __init__(self, args, cols=120, rows=40, emulate=True):
        self.cols, self.rows = cols, rows
        # pyte is slow; without it the output is drained as fast as a real terminal would
        self.emulate = emulate
        self.screen = pyte.Screen(cols, rows)
        self.stream = pyte.ByteStream(self.screen)
        self.lock = threading.Lock()
        self.output = bytearray()
        self.started = time.monotonic()
        self.first_output = None

        env = dict(os.environ, TERM="xterm-256color", COLORTERM="truecolor")
        for name in ("TERM_PROGRAM", "TERM_PROGRAM_VERSION", "TMUX", "KONSOLE_VERSION", "ALACRITTY_WINDOW_ID", "WEZTERM_EXECUTABLE", "VTE_VERSION"):
            env.pop(name, None)
        env["TERM_PROGRAM"] = "ptyharness"

        self.pid, self.fd = pty.fork()
        if self.pid == 0:
            os.execvpe("dotnet", ["dotnet", SPIKE_DLL] + args, env)

        self.set_size(cols, rows)
        self.reader = threading.Thread(target=self._read, daemon=True)
        self.reader.start()

    def _read(self):
        """Drains the terminal output so the spike never blocks on a full buffer."""
        while True:
            try:
                data = os.read(self.fd, 65536)
            except OSError:
                return
            if not data:
                return
            with self.lock:
                if self.first_output is None:
                    self.first_output = time.monotonic()
                self.output.extend(data)
                if self.emulate:
                    self.stream.feed(data)

    def set_size(self, cols, rows):
        """Resizes the pseudo-terminal; the kernel sends SIGWINCH to the spike."""
        self.cols, self.rows = cols, rows
        fcntl.ioctl(self.fd, termios.TIOCSWINSZ, struct.pack("HHHH", rows, cols, 0, 0))
        with self.lock:
            self.screen.resize(rows, cols)

    def send(self, data, pause=0.03):
        os.write(self.fd, data)
        time.sleep(pause)

    def text(self):
        with self.lock:
            return list(self.screen.display)

    def wait_for(self, needle, timeout=10.0):
        """Waits until the screen shows the text, returning True if it did."""
        deadline = time.monotonic() + timeout
        while time.monotonic() < deadline:
            if any(needle in line for line in self.text()):
                return True
            time.sleep(0.05)
        return False

    def raw_mode_active(self):
        """True when the terminal is in raw mode: no canonical input, echo, signals, or flow control."""
        iflag, _, _, lflag, *_ = termios.tcgetattr(self.fd)
        return not (lflag & (termios.ICANON | termios.ECHO | termios.ISIG)) and not (iflag & termios.IXON)

    def cooked_mode_restored(self):
        iflag, _, _, lflag, *_ = termios.tcgetattr(self.fd)
        return bool(lflag & termios.ICANON) and bool(lflag & termios.ECHO) and bool(lflag & termios.ISIG)

    def wait_exit(self, timeout=15.0):
        deadline = time.monotonic() + timeout
        while time.monotonic() < deadline:
            pid, status = os.waitpid(self.pid, os.WNOHANG)
            if pid != 0:
                time.sleep(0.2)
                return os.waitstatus_to_exitcode(status)
            time.sleep(0.05)
        os.kill(self.pid, signal.SIGKILL)
        return None


def newest_log(prefix):
    files = sorted(glob.glob(os.path.join(LOG_DIR, prefix + "*.log")), key=os.path.getmtime)
    return files[-1] if files else None


def report(name, ok, detail=""):
    print(f"[{'PASS' if ok else 'FAIL'}] {name}{(': ' + detail) if detail else ''}")
    return ok


def dump(title, lines):
    print(f"----- {title} -----")
    for line in lines:
        print(line.rstrip())
    print("-" * (len(title) + 12))


def check_keys(extra_args, label):
    """Key inspector: every sequence is recognized, raw mode holds, and the terminal is restored."""
    print(f"\n=== keys mode {label} ===")
    spike = SpikeProcess(["keys"] + extra_args)
    results = []
    results.append(report("starts and draws", spike.wait_for("key and mouse inspector")))
    if spike.first_output:
        print(f"       first output after {(spike.first_output - spike.started) * 1000:.0f} ms (includes .NET startup)")
    results.append(report("raw mode active while running", spike.raw_mode_active()))

    for data, _ in KEY_SEQUENCES:
        spike.send(data)

    # A lone Escape needs the timeout to pass before it counts as the Escape key
    spike.send(b"\x1b", pause=0.2)

    # A sequence split across two reads must still parse as one key
    spike.send(b"\x1b[1;", pause=0.005)
    spike.send(b"5D", pause=0.1)

    # Suspend and resume: .NET restores its saved terminal settings on SIGCONT
    os.kill(spike.pid, signal.SIGSTOP)
    time.sleep(0.2)
    os.kill(spike.pid, signal.SIGCONT)
    time.sleep(0.4)
    raw_after_resume = spike.raw_mode_active()
    if "--no-sigcont" in extra_args:
        report("raw mode after SIGCONT without re-applying (observation)", True, "kept" if raw_after_resume else "LOST: .NET restored its saved settings")
    else:
        results.append(report("raw mode active after SIGSTOP/SIGCONT", raw_after_resume))

    screen = spike.text()
    if raw_after_resume:
        spike.send(b"\x11", pause=0.3)  # Ctrl+Q
        code = spike.wait_exit()
        results.append(report("exits cleanly on Ctrl+Q", code == 0, f"exit code {code}"))
    else:
        # Without raw mode the terminal swallows Ctrl+Q (flow control), so end the process
        # the way a closing terminal or a kill command would
        os.kill(spike.pid, signal.SIGTERM)
        code = spike.wait_exit()
        results.append(report("exits on SIGTERM", code is not None, f"exit code {code}"))
    results.append(report("terminal restored after exit", spike.cooked_mode_restored()))
    tail = bytes(spike.output[-200:])
    results.append(report("alternate screen exited and reporting modes turned off", b"\x1b[?1049l" in tail and b"\x1b[?1000l" in tail))

    log = newest_log("keys-ptyharness")
    with open(log, encoding="utf-8") as handle:
        content = handle.read()
    missing = [name for _, name in KEY_SEQUENCES if f"CHECK {name}\n" not in content]
    escape_ok = "CHECK Escape (alone)\n" in content
    results.append(report("every key, mouse, paste, and focus sequence recognized", not missing, f"missing: {missing}" if missing else f"{len(KEY_SEQUENCES)} sequences"))
    results.append(report("lone Escape resolved after the timeout", escape_ok))
    split_ok = content.count("Ctrl+Left") >= 3  # the original, the CHECK line, and the split one
    results.append(report("sequence split across reads parsed as one key", split_ok))
    sigcont_lines = [line.split("  ", 1)[1] for line in content.splitlines() if "SIGCONT" in line]
    for line in sigcont_lines:
        print(f"       log: {line}")
    if label == "(default)":
        dump("key inspector screen", screen[:20])
    return all(results)


def check_terminate():
    """Ending the spike with SIGTERM while it runs in raw mode still restores the terminal."""
    print("\n=== keys mode ended by SIGTERM ===")
    spike = SpikeProcess(["keys"])
    results = [report("starts and draws", spike.wait_for("key and mouse inspector"))]
    results.append(report("raw mode active while running", spike.raw_mode_active()))
    os.kill(spike.pid, signal.SIGTERM)
    code = spike.wait_exit()
    results.append(report("exits on SIGTERM", code is not None, f"exit code {code}"))
    results.append(report("terminal restored after SIGTERM", spike.cooked_mode_restored()))
    tail = bytes(spike.output[-200:])
    results.append(report("alternate screen exited and reporting modes turned off", b"\x1b[?1049l" in tail and b"\x1b[?1000l" in tail))
    return all(results)


def check_layout():
    """Layout mock: renders, reacts to keys and mouse, survives resize and child processes."""
    print("\n=== layout mode ===")
    spike = SpikeProcess(["layout"])
    results = [report("starts and draws the menu bar", spike.wait_for("Workspace"))]
    time.sleep(0.3)
    dump("layout at 120x40", spike.text())

    spike.send(b"\x1b[1;5C", pause=0.2)  # Ctrl+Right: next tab
    results.append(report("Ctrl+Right switches to the next tab", spike.wait_for("# termde", 2)))
    spike.send(b"\x1b[1;5D", pause=0.2)  # Ctrl+Left: back

    spike.send(b"\x1b[<65;60;10M\x1b[<65;60;10M", pause=0.2)  # wheel down twice: 6 lines
    # The editor starts after the icon bar, side panel, and border (column 32)
    results.append(report("mouse wheel scrolls the editor", spike.text()[2][32:].lstrip().startswith("7 ")))

    # Drag the side panel border (column 32, zero-based 31) to column 45
    spike.send(b"\x1b[<0;32;10M", pause=0.05)
    spike.send(b"\x1b[<32;40;10M", pause=0.05)
    spike.send(b"\x1b[<32;45;10M", pause=0.05)
    spike.send(b"\x1b[<0;45;10m", pause=0.3)
    results.append(report("dragging the side panel border resizes it", spike.wait_for("Side panel width", 2)))

    spike.set_size(100, 30)
    time.sleep(0.5)
    resized = spike.text()
    results.append(report("redraws for a 100x30 terminal", "Ln " in resized[-2] or "Ln " in resized[-1]))
    with open(newest_log("layout-ptyharness"), encoding="utf-8") as handle:
        resize_lines = [line.split("  ", 1)[1].strip() for line in handle if "SIGWINCH" in line]
    results.append(report("SIGWINCH received with the new size", any("100x30" in line for line in resize_lines), "; ".join(resize_lines)))
    dump("layout after resize to 100x30", resized)

    spike.send(b"\x1b[15~", pause=0.1)  # F5: redirected child (git --version)
    results.append(report("redirected child process leaves raw mode intact", spike.wait_for("raw mode still active", 10)))
    spike.send(b"\x1b[18~", pause=0.1)  # F7: child sharing the terminal
    results.append(report("terminal-sharing child process leaves raw mode intact", spike.wait_for("Terminal-sharing child", 10) and spike.wait_for("raw mode still active", 1) and spike.raw_mode_active()))

    spike.send(b"\x10", pause=0.3)  # Ctrl+P: command palette
    spike.send(b"vcs", pause=0.3)
    palette = spike.text()
    results.append(report("command palette opens and filters", any("Commit" in line for line in palette) and not any("NuGet" in line for line in palette)))
    dump("command palette filtered by 'vcs'", palette[6:24])
    spike.send(b"\x1b", pause=0.3)

    spike.send(b"\x1b[17~", pause=0.4)  # F6: width table
    dump("width table (pyte's own widths; check alignment in real terminals)", spike.text()[:20])
    spike.send(b"\x1b", pause=0.3)

    spike.send(b"\x11", pause=0.3)  # Ctrl+Q
    code = spike.wait_exit()
    results.append(report("exits cleanly", code == 0, f"exit code {code}"))
    results.append(report("terminal restored after exit", spike.cooked_mode_restored()))
    return all(results)


def check_bench():
    """Benchmark: runs to completion and prints its measurements."""
    print("\n=== bench mode ===")
    spike = SpikeProcess(["bench"], emulate=False)
    code = spike.wait_exit(60)
    ok = report("benchmark completes", code == 0, f"exit code {code}")
    log = newest_log("bench-ptyharness")
    with open(log, encoding="utf-8") as handle:
        for line in handle:
            if any(word in line for word in ("frame", "Idle", "Terminal size", "redraw", "Cursor", "Page")):
                print("       " + line.split("  ", 1)[1].rstrip())
    return ok


def check_readkey():
    """Console.ReadKey comparison: logs what .NET reports for the same sequences."""
    print("\n=== readkey mode (Console.ReadKey, what Spectre.Tui.App uses by default) ===")
    spike = SpikeProcess(["readkey"])
    spike.wait_for("Console.ReadKey comparison")
    samples = [
        (b"\x1b[1;5D", "Ctrl+Left"), (b"\x13", "Ctrl+S"), (b"\x03", "Ctrl+C"), (b"\x10", "Ctrl+P"),
        (b"\x1bx", "Alt+x"), (b"\x1b[Z", "Shift+Tab"), (b"\x1b[<0;10;5M", "Mouse left click"),
        (b"\x1b[200~hi\x1b[201~", "Paste"), (b"\x1b[I", "Focus in"),
    ]
    for data, name in samples:
        spike.send(b"" + data, pause=0.15)
        print(f"       sent {name}")
    spike.send(b"\x11", pause=0.3)
    spike.wait_exit()
    log = newest_log("readkey-ptyharness")
    with open(log, encoding="utf-8") as handle:
        for line in handle:
            if "ReadKey" in line and "comparison" not in line:
                print("       " + line.split("  ", 1)[1].rstrip())
    return True


def main():
    if not os.path.exists(SPIKE_DLL):
        print(f"Build the spike first: dotnet build spikes/SpectreTuiSpike ({SPIKE_DLL} not found)")
        return 2
    ok = check_keys([], "(default)")
    ok &= check_keys(["--no-sigcont"], "(--no-sigcont experiment)")
    ok &= check_terminate()
    ok &= check_layout()
    ok &= check_bench()
    check_readkey()
    print("\nALL CHECKS PASSED" if ok else "\nSOME CHECKS FAILED")
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main())

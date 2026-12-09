"""
terminal_lifecycle_check.py
Author: Eric Hooks, 2026
Purpose: Runs the built termde inside a pseudo-terminal and checks the terminal lifecycle
from the outside: raw mode, the alternate screen, Ctrl+Q, resize, suspend and resume, the
termination signals (SIGTERM, SIGHUP, SIGINT, SIGQUIT), a real hang-up, the log file, a
key bound in the configuration file, loaded at startup and reloaded live, and the input
pipeline: escape sequences, a lone Escape, bracketed paste, the input and mouse reports, and
the kitty keyboard protocol when the terminal (this script) says it supports it. These are the paths
unit tests cannot reach, because they need a real terminal. Each run gets its own empty
configuration folder (XDG_CONFIG_HOME), so the user's own configuration is never read.

Linux only; Python 3.11 or later; no third-party packages. Run from the repository root:
    dotnet build
    python3 tests/pty/terminal_lifecycle_check.py src/Termde.App/bin/Debug/net10.0/termde
"""

import fcntl
import glob
import os
import select
import shutil
import signal
import struct
import subprocess
import sys
import tempfile
import termios
import time

TERMDE = sys.argv[1]
VERSION = subprocess.run([TERMDE, "--version"], capture_output=True, text=True, check=True).stdout.strip()
TITLE = f"termde {VERSION}"

# What termde writes to take over the terminal and to give it back (TerminalSequences.cs)
ENTER = b"\x1b[?1049h\x1b[?25l"
LEAVE = b"\x1b[0m\x1b[?25h\x1b[?1049l"
INPUT_REPORTS_ON = b"\x1b[?2004h\x1b[?1004h"
INPUT_REPORTS_OFF = b"\x1b[?1004l\x1b[?2004l"
MOUSE_ON = b"\x1b[?1000h\x1b[?1002h\x1b[?1006h"
MOUSE_OFF = b"\x1b[?1006l\x1b[?1002l\x1b[?1000l"
KEYBOARD_QUERY = b"\x1b[?u\x1b[c"
KEYBOARD_PUSH = b"\x1b[>1u"
KEYBOARD_POP = b"\x1b[<u"
results = []
state_dirs = []


def report(name, ok, detail=""):
    results.append(ok)
    print(f"[{'PASS' if ok else 'FAIL'}] {name}{(': ' + detail) if detail else ''}")


class Termde:
    """termde running in a new pseudo-terminal, as the session leader (like a terminal's shell)."""

    def __init__(self, cols=100, rows=30, args=(), config=None):
        self.master, slave = os.openpty()
        fcntl.ioctl(slave, termios.TIOCSWINSZ, struct.pack("HHHH", rows, cols, 0, 0))
        self.original = termios.tcgetattr(slave)
        self.state = tempfile.mkdtemp(prefix="termde-state-")
        self.config_home = tempfile.mkdtemp(prefix="termde-config-")
        self.workspace = tempfile.mkdtemp(prefix="termde-workspace-")
        state_dirs.extend((self.state, self.config_home, self.workspace))
        if config is not None:
            self.write_config(config)
        env = dict(os.environ, TERM="xterm-256color", XDG_STATE_HOME=self.state, XDG_CONFIG_HOME=self.config_home)
        args = (*args, self.workspace)
        self.started = time.monotonic()
        self.pid = os.fork()
        if self.pid == 0:
            os.close(self.master)
            os.login_tty(slave)
            os.execve(TERMDE, [TERMDE, *args], env)
        os.close(slave)
        self.output = bytearray()
        self.first_output = None

    def pump(self, seconds=0.05):
        deadline = time.monotonic() + seconds
        while True:
            left = deadline - time.monotonic()
            if left <= 0:
                return
            ready, _, _ = select.select([self.master], [], [], left)
            if ready:
                try:
                    data = os.read(self.master, 65536)
                except OSError:
                    return
                if not data:
                    return
                if self.first_output is None:
                    self.first_output = time.monotonic()
                self.output.extend(data)

    def wait_for(self, needle, start=0, timeout=10.0):
        deadline = time.monotonic() + timeout
        while time.monotonic() < deadline:
            if needle in self.output[start:]:
                return True
            self.pump(0.05)
        return False

    def send(self, data):
        os.write(self.master, data)
        self.pump(0.2)

    def attrs(self):
        return termios.tcgetattr(self.master)

    def raw(self):
        iflag, _, _, lflag, *_ = self.attrs()
        return not (lflag & (termios.ICANON | termios.ECHO | termios.ISIG)) and not (iflag & termios.IXON)

    def restored(self):
        return self.attrs()[:6] == self.original[:6]

    def wait_exit(self, timeout=10.0):
        deadline = time.monotonic() + timeout
        while time.monotonic() < deadline:
            self.pump(0.05)
            pid, status = os.waitpid(self.pid, os.WNOHANG)
            if pid:
                self.pump(0.1)
                return os.waitstatus_to_exitcode(status)
        os.kill(self.pid, signal.SIGKILL)
        os.waitpid(self.pid, 0)
        return None

    def config_file(self):
        return os.path.join(self.config_home, "termde", "config.toml")

    def write_config(self, text):
        # Written next to the file and renamed over it, as many editors save
        os.makedirs(os.path.dirname(self.config_file()), exist_ok=True)
        with open(self.config_file() + ".tmp", "w") as file:
            file.write(text)
        os.replace(self.config_file() + ".tmp", self.config_file())

    def wait_for_log(self, needle, timeout=5.0):
        deadline = time.monotonic() + timeout
        while time.monotonic() < deadline:
            if needle in self.log_text():
                return True
            self.pump(0.05)
        return False

    def log_text(self):
        files = glob.glob(os.path.join(self.state, "termde", "logs", "termde-*.log"))
        return open(files[0]).read() if len(files) == 1 else ""


def started(t, label):
    ok = t.wait_for(b"Press Ctrl+Q to quit.")
    report(f"{label}: starts and draws the placeholder", ok and ENTER in t.output)
    return ok


print("=== Ctrl+Q, keys, resize, suspend/resume ===")
t = Termde()
if started(t, "normal"):
    print(f"       first output {(t.first_output - t.started) * 1000:.0f} ms after launch")
    report("raw mode while running", t.raw())
    t.send(b"x\x03\x13\x1a")  # x, Ctrl+C, Ctrl+S, Ctrl+Z: keys only, none may stop or suspend termde
    report("Ctrl+C, Ctrl+S, Ctrl+Z arrive as keys (still running)", os.waitpid(t.pid, os.WNOHANG)[0] == 0)

    mark = len(t.output)
    fcntl.ioctl(t.master, termios.TIOCSWINSZ, struct.pack("HHHH", 24, 80, 0, 0))
    # The 3 placeholder lines centered in 24 rows start at row 11 (1-based), the title at column (80 - width) / 2 + 1
    title_at = f"\x1b[11;{(80 - len(TITLE)) // 2 + 1}H{TITLE}".encode()
    report("redraws centered after resize to 80x24", t.wait_for(title_at, start=mark, timeout=3))

    os.kill(t.pid, signal.SIGSTOP)
    time.sleep(0.3)
    termios.tcsetattr(t.master, termios.TCSANOW, t.original)  # what a shell does while termde is stopped
    mark = len(t.output)
    os.kill(t.pid, signal.SIGCONT)
    t.pump(0.5)
    report("raw mode back after SIGSTOP/SIGCONT", t.raw())
    report("screen taken back and redrawn after resume", ENTER in t.output[mark:] and b"Press Ctrl+Q" in t.output[mark:])

    t.send(b"\x11")
    code = t.wait_exit()
    report("Ctrl+Q exits with 0", code == 0, f"exit {code}")
    report("alternate screen left, cursor shown", t.output.endswith(LEAVE) or LEAVE in t.output[-64:])
    report("terminal settings restored exactly", t.restored())
    log = t.log_text()
    report("log file written", "starting: process" in log and "UserQuit" in log and "exiting with code 0" in log)

for sig, code_expected in ((signal.SIGTERM, 143), (signal.SIGHUP, 129), (signal.SIGINT, 130), (signal.SIGQUIT, 131)):
    name = signal.Signals(sig).name
    print(f"=== {name} ===")
    t = Termde()
    if started(t, name):
        os.kill(t.pid, sig)
        code = t.wait_exit()
        report(f"{name}: exits with {code_expected}", code == code_expected, f"exit {code}")
        report(f"{name}: alternate screen left", LEAVE in t.output[-64:])
        report(f"{name}: terminal settings restored exactly", t.restored())
        log = t.log_text()
        report(f"{name}: logged as a graceful stop", "stopping" in log and "StopRequested" in log and f"exiting with code {code_expected}" in log)

BIND_CTRL_T = """
[[keys.bindings]]
keys = "ctrl+t"
command = "app.quit"
"""

print("=== a key bound in config.toml ===")
t = Termde(args=("--log-level", "debug"), config="[keys]\nsequence-timeout = 500\n" + BIND_CTRL_T)
if started(t, "config binding"):
    report("config.toml read at startup", t.wait_for_log("1 settings, 1 key bindings, 0 problems"))
    t.send(b"\x14")  # Ctrl+T
    code = t.wait_exit()
    report("Ctrl+T bound in config.toml quits with 0", code == 0, f"exit {code}")
    report("logged as the user's binding", "ctrl+t runs app.quit (User binding)" in t.log_text())

print("=== configuration reloaded live ===")
t = Termde(args=("--log-level", "debug"))
if started(t, "live reload"):
    t.send(b"\x14")
    report("Ctrl+T does nothing before it is bound", os.waitpid(t.pid, os.WNOHANG)[0] == 0)
    t.write_config(BIND_CTRL_T)
    report("config.toml created in a new folder is read", t.wait_for_log("Reloaded"))
    t.write_config("[[keys.bindings]\n")
    report("a broken edit is reported", t.wait_for_log("is not valid TOML, so none of it was applied"))
    t.send(b"\x14")
    code = t.wait_exit()
    report("Ctrl+T still quits: the last good version stays in effect", code == 0, f"exit {code}")

print("=== input: escape sequences, a lone Escape, paste ===")
SEQUENCE_TO_QUIT = """
[[keys.bindings]]
keys = "escape up ctrl+f5 alt+x"
command = "app.quit"
"""
t = Termde(config=SEQUENCE_TO_QUIT)
if started(t, "input"):
    report("input reports on, mouse reports on, keyboard protocol queried",
           INPUT_REPORTS_ON in t.output and t.wait_for(MOUSE_ON + KEYBOARD_QUERY, timeout=3))
    t.send(b"\x1b[200~\x11\x1b[201~")  # Ctrl+Q inside a paste is text, not a key
    t.pump(0.3)
    report("Ctrl+Q inside a bracketed paste does not quit", os.waitpid(t.pid, os.WNOHANG)[0] == 0)
    t.send(b"\x1b")  # a lone Escape: the escape key after the 50 ms escape timeout
    t.pump(0.2)
    t.send(b"\x1b[A")
    t.send(b"\x1b[15;5~\x1bx")
    code = t.wait_exit()
    report("escape, up, ctrl+f5, alt+x arrive as the bound sequence and quit", code == 0, f"exit {code}")
    report("mouse and input reports off before the screen is given back", (MOUSE_OFF + INPUT_REPORTS_OFF + LEAVE) in t.output[-128:])
    report("no keyboard protocol without a reply", KEYBOARD_PUSH not in t.output and KEYBOARD_POP not in t.output)

print("=== input: the kitty keyboard protocol ===")
t = Termde(args=("--log-level", "debug"), config="""
[[keys.bindings]]
keys = "ctrl+shift+s"
command = "app.quit"
""")
if started(t, "kitty"):
    t.wait_for(KEYBOARD_QUERY, timeout=3)
    mark = len(t.output)
    t.send(b"\x1b[?0u\x1b[?62;22c")  # this terminal supports the protocol
    report("protocol pushed after the terminal's reply", t.wait_for(KEYBOARD_PUSH, start=mark, timeout=3))
    t.send(b"\x1b[115;5u")  # ctrl+s: not the binding
    t.send(b"\x1b[115;6u")  # ctrl+shift+s, which the legacy encoding sends as ctrl+s
    code = t.wait_exit()
    report("ctrl+shift+s told apart from ctrl+s and quits", code == 0, f"exit {code}")
    report("protocol popped before the screen is given back", (KEYBOARD_POP + MOUSE_OFF) in t.output[-160:])
    report("logged as supported", "supports the kitty keyboard protocol (flags 0): using it" in t.log_text())

print("=== hang-up (terminal closed) ===")
t = Termde()
if started(t, "hang-up"):
    os.close(t.master)
    deadline = time.monotonic() + 10
    status = None
    while time.monotonic() < deadline:
        pid, st = os.waitpid(t.pid, os.WNOHANG)
        if pid:
            status = os.waitstatus_to_exitcode(st)
            break
        time.sleep(0.05)
    if status is None:
        os.kill(t.pid, signal.SIGKILL)
    report("exits after the terminal closes", status in (129, 1), f"exit {status}")
    log = t.log_text()
    report("hang-up logged", "Received Hangup" in log or "TerminalClosed" in log, log.splitlines()[-1] if log else "no log")

print(f"\n{sum(results)} of {len(results)} checks passed")
if all(results):
    for state in state_dirs:
        shutil.rmtree(state, ignore_errors=True)
else:
    print("Logs of each run (XDG_STATE_HOME): " + " ".join(state_dirs))
sys.exit(0 if all(results) else 1)

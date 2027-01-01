"""
terminal_lifecycle_check.py
Author: Eric Hooks, 2026
Purpose: Runs the built termde inside a pseudo-terminal and checks the terminal lifecycle
from the outside: raw mode, the alternate screen, Ctrl+Q, resize, suspend and resume, the
termination signals (SIGTERM, SIGHUP, SIGINT, SIGQUIT), a real hang-up, the log file, a
key bound in the configuration file, loaded at startup and reloaded live, the input
pipeline (escape sequences, a lone Escape, bracketed paste, the input and mouse reports, and
the kitty keyboard protocol when the terminal, this script, says it supports it), the
workbench as drawn on screen (the hints, the key bindings view, the status bar, a
notification, and no output while idle), and the layout (the regions and their borders,
panels shown, hidden, and resized by dragging their borders, the focus moved by F6 and by
clicks and shown by the color of the focused region's border, and the wheel scrolling the
view under the pointer), the icon bar (its entries, clicks and keys that switch the side
panel's view, and the icon style changed in the configuration file), the Explorer (the
workspace folder's files, following those made, renamed, and deleted on disk, keys and
clicks that expand folders and open files, the active file revealed, what git ignores dimmed
and left out, icons by type, and one inotify instance for every folder) and its file commands
(a file created, renamed with its tab following, and duplicated, the context menu by a right
click and by Shift+F10, deleting to the trash, the question when the trash is on another file
system, and a path copied), an editor (a file
named on the command line, its gutter, the text cursor's place and shape, keys and clicks
that move it, a drag that selects, the wheel, and the cursor hidden while another region has
the focus), tabs (several files in tabs, scrolling in a narrow window, Ctrl+Left and
Ctrl+Right, clicks that show and close tabs, and a middle click), and the status bar (the
file from the workspace folder, the cursor's line and column, the indentation and file
type, the encoding and line ending, a path shortened in a narrow window, and the read-only
and modified markers after the terminal regains the focus), file types (a Makefile known by
its name, a script by its #! line, a file associated in config.toml, the tab size configured
for a file type, and Change File Type from the command palette), the menu bar (its titles, F10, Alt with a letter, the arrows,
Enter, and Escape, clicks on titles and items, and a click outside a menu), and a dialog
(the question about a file changed on disk while its buffer had unsaved changes: its place,
its buttons, the keys and clicks that answer it, and the keys it holds back), editing with
the standard keys (typing, deleting, undo and redo, selecting by word in selection mode, a
double click, Go to Line, and a bracketed paste), typing help (brackets and quotes closed in
pairs, typed over, and deleted together, and Enter's and a closing bracket's indentation),
find and replace (the find bar opened by Ctrl+F with the File Finder turned off in the
configuration file, with the word at the cursor, the matches counted and marked, typing,
Alt+W and a click on a toggle, Enter, F3, and Shift+F3, Ctrl+H, replacing one match and all
of them in one undo step, and Escape, in the bar and in the editor), the File Finder (Ctrl+F's
large list of the workspace's files without those git ignores, filtering, the preview, Enter
and Ctrl+T, Escape, Ctrl+Shift+F for the find bar as the kitty keyboard protocol sends it,
turning it off and on in the configuration file, and a narrow window), the settings editor
(Edit > Settings, a setting found, switched in place, applied at once, and written into
config.toml, the workspace's settings by Ctrl+W, and a configuration file that is not valid
TOML offered to be opened), syntax highlighting (C# and CMake files in color,
a comment opened by typing coloring the lines below to the end of a long file, and undone),
colorschemes (a user's scheme coloring every cell, changed while termde runs, and kept while its
file is not valid TOML, the picker showing each scheme as its selection moves, Escape, a scheme
chosen and written into config.toml, and exact colors brought down to 256 and 16 colors, or left
out for a terminal that shows none), Vim mode (turned on from the View menu, which writes it
into config.toml, the mode at the left of the status bar, the cursor's shape in each mode, an
operator waiting, typing undone in one step, a Visual selection, a macro recorded, played, and one without an
end stopped by Ctrl+C, a mark, the clipboard's register, a search shown while it is typed,
a word completed, a register typed, and one command run while typing, and off again),
a workspace's session (quit and opened again with its tabs, the
cursor and scroll position, the side panel's width, the Explorer's expanded folders, and
the palette's recent commands back, in .termde/state beside its .gitignore, and a plain
folder that keeps nothing and opens fresh), and the clipboard (Ctrl+C, Ctrl+X, and Ctrl+V
through OSC 52, and the primary selection pasted by a middle click). A small screen
emulator reads what is on screen, the color each cell's text is drawn in, which cells are
in reverse video, and the cursor, because frames rewrite only the cells that changed. These are the paths unit tests cannot reach,
because they need a real terminal. Each run gets its own empty configuration folder
(XDG_CONFIG_HOME), so the user's own configuration is never read, its own data folder
(XDG_DATA_HOME), so nothing goes to the user's trash, and runs without DISPLAY and
WAYLAND_DISPLAY, so the desktop's clipboard is never touched.

Linux only; Python 3.11 or later; no third-party packages. Run from the repository root:
    dotnet build
    python3 tests/pty/terminal_lifecycle_check.py src/Termde.App/bin/Debug/net10.0/termde
"""

import base64
import fcntl
import glob
import json
import os
import re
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
LEAVE = b"\x1b[0m\x1b[0 q\x1b[?25h\x1b[?1049l"
INPUT_REPORTS_ON = b"\x1b[?2004h\x1b[?1004h"
INPUT_REPORTS_OFF = b"\x1b[?1004l\x1b[?2004l"
MOUSE_ON = b"\x1b[?1000h\x1b[?1002h\x1b[?1006h"
MOUSE_OFF = b"\x1b[?1006l\x1b[?1002l\x1b[?1000l"
KEYBOARD_QUERY = b"\x1b[?u\x1b[c"
KEYBOARD_PUSH = b"\x1b[>1u"
KEYBOARD_POP = b"\x1b[<u"
results = []
state_dirs = []

# A configuration without the language servers of the checks' files: those installed here would
# mark their mistakes, which only the checks of language servers expect
NO_SERVERS = "".join(f"[language-servers.{server}]\nenabled = false\n" for server in ("clangd", "pyright", "roslyn-language-server"))


class Screen:
    """The characters on screen after some output, their colors and reverse video, and the cursor: text,
    cursor positions, clears, colors, reverse video, and underlines and their colors set by SGR, the cursor shown and hidden, and its shape (DECSCUSR).
    Control strings, such as OSC 52, are passed over, as terminals that do not use them pass over them."""

    CSI = re.compile(r"\x1b\[([0-9:;?<>=]*)([ -/]*)([@-~])")
    CONTROL_STRING = re.compile(r"\x1b[\]P_^X][^\x07\x1b]*(\x07|\x1b\\)")

    def __init__(self, cols, rows, output=b""):
        self.cols, self.rows = cols, rows
        self.row = self.col = 0
        self.foreground = self.background = None
        self.reverse = False
        self.underline = None
        self.cursor_visible = True
        self.cursor_style = 0
        self.clear()
        self.feed(output)

    def clear(self):
        self.cells = [[" "] * self.cols for _ in range(self.rows)]
        self.colors = [[None] * self.cols for _ in range(self.rows)]
        self.backgrounds = [[None] * self.cols for _ in range(self.rows)]
        self.reversed = [[False] * self.cols for _ in range(self.rows)]
        self.underlines = [[None] * self.cols for _ in range(self.rows)]

    def select_graphic_rendition(self, params):
        """Follows the colors: a palette number, an (r, g, b) tuple, or None for the default."""
        for color in re.findall(r"58:5:(\d+)|58:2::(\d+):(\d+):(\d+)", params):
            self.underline = int(color[0]) if color[0] else tuple(int(part) for part in color[1:])
        codes = [int(p) if p else 0 for p in params.split(";") if ":" not in p]
        i = 0
        while i < len(codes):
            code = codes[i]
            if code == 0:
                self.foreground = self.background = self.underline = None
                self.reverse = False
            elif code == 4:
                self.underline = "text"
            elif code == 39:
                self.foreground = None
            elif code == 49:
                self.background = None
            elif 40 <= code <= 47:
                self.background = code - 40
            elif 100 <= code <= 107:
                self.background = code - 100 + 8
            elif code == 7:
                self.reverse = True
            elif code == 27:
                self.reverse = False
            elif 30 <= code <= 37:
                self.foreground = code - 30
            elif 90 <= code <= 97:
                self.foreground = code - 90 + 8
            elif code in (38, 48) and i + 2 < len(codes) and codes[i + 1] == 5:
                if code == 38:
                    self.foreground = codes[i + 2]
                else:
                    self.background = codes[i + 2]
                i += 2
            elif code in (38, 48) and i + 4 < len(codes) and codes[i + 1] == 2:
                if code == 38:
                    self.foreground = tuple(codes[i + 2:i + 5])
                else:
                    self.background = tuple(codes[i + 2:i + 5])
                i += 4
            i += 1

    def feed(self, data):
        text = bytes(data).decode("utf-8", "replace")
        i = 0
        while i < len(text):
            ch = text[i]
            if ch == "\x1b":
                if control := self.CONTROL_STRING.match(text, i):
                    i = control.end()
                    continue
                m = self.CSI.match(text, i)
                if m is None:
                    i += 2
                    continue
                params, intermediate, final = m.group(1), m.group(2), m.group(3)
                if final == "q" and intermediate == " ":
                    self.cursor_style = int(params or 0)
                elif final in "hl" and params == "?25":
                    self.cursor_visible = final == "h"
                elif final == "H" and not params.startswith("?"):
                    position = [int(p) for p in params.split(";") if p] + [1, 1]
                    self.row, self.col = position[0] - 1, position[1] - 1
                elif (final == "J" and params == "2") or (final == "h" and params == "?1049"):
                    self.clear()
                elif final == "m" and not params.startswith(("?", "<", ">", "=")):
                    self.select_graphic_rendition(params)
                i = m.end()
                continue
            if ch == "\r":
                self.col = 0
            elif ch == "\n":
                self.row += 1
            elif ch >= " ":
                if 0 <= self.row < self.rows and 0 <= self.col < self.cols:
                    self.cells[self.row][self.col] = ch
                    self.colors[self.row][self.col] = self.foreground
                    self.backgrounds[self.row][self.col] = self.background
                    self.reversed[self.row][self.col] = self.reverse
                    self.underlines[self.row][self.col] = self.underline
                self.col += 1
            i += 1

    def line(self, row):
        return "".join(self.cells[row]).rstrip()

    def part(self, row, start, end=None):
        """The text of a row from one column to before another, without spaces at its end."""
        return "".join(self.cells[row][start:end]).rstrip()

    def at(self, column, row):
        """The character in a cell."""
        return self.cells[row][column]

    def color(self, column, row):
        """The foreground color of a cell's text: a palette number, an (r, g, b) tuple, or None for the default."""
        return self.colors[row][column]

    def background_at(self, column, row):
        """The background color of a cell: a palette number, an (r, g, b) tuple, or None for the default."""
        return self.backgrounds[row][column]

    def all_backgrounds(self):
        """Every background color on screen; None among them for cells in the terminal's own."""
        return {color for row in self.backgrounds for color in row}

    def is_reversed(self, column, row):
        """Whether a cell is drawn in reverse video."""
        return self.reversed[row][column]

    def underline_at(self, column, row):
        """The color of the line under a cell: a palette number, an (r, g, b) tuple, "text" for the text's, or None without one."""
        return self.underlines[row][column]

    def cursor(self):
        """Where the cursor is shown, as (column, row), or None while it is hidden."""
        return (self.col, self.row) if self.cursor_visible else None

    def text(self):
        return "\n".join(self.line(row) for row in range(self.rows))


def report(name, ok, detail=""):
    results.append(ok)
    print(f"[{'PASS' if ok else 'FAIL'}] {name}{(': ' + detail) if detail else ''}")


class Termde:
    """termde running in a new pseudo-terminal, as the session leader (like a terminal's shell)."""

    def __init__(self, cols=100, rows=30, args=(), config=None, files=None, data_in=None, setup=None, workspace=None, colorschemes=None, env=None):
        self.cols, self.rows = cols, rows
        self.master, slave = os.openpty()
        fcntl.ioctl(slave, termios.TIOCSWINSZ, struct.pack("HHHH", rows, cols, 0, 0))
        self.original = termios.tcgetattr(slave)
        self.state = tempfile.mkdtemp(prefix="termde-state-")
        self.config_home = tempfile.mkdtemp(prefix="termde-config-")

        # A folder of its own, or one an earlier run opened, to open it again
        self.workspace = workspace or tempfile.mkdtemp(prefix="termde-workspace-")

        # Where the trash is: beside the workspace, or in another folder, as one on another file system
        self.data_home = tempfile.mkdtemp(prefix="termde-data-", dir=data_in)
        state_dirs.extend((self.state, self.config_home, self.workspace, self.data_home))
        if config is not None:
            self.write_config(config)
        for name, text in (colorschemes or {}).items():
            self.write_colorscheme(name, text)
        overrides = env or {}
        env = dict(os.environ, TERM="xterm-256color", XDG_STATE_HOME=self.state, XDG_CONFIG_HOME=self.config_home,
                   XDG_DATA_HOME=self.data_home)

        # Without a display termde uses no clipboard tool, so no check touches the desktop's
        # clipboard, and copies come out as OSC 52, which the checks can see
        env.pop("DISPLAY", None)
        env.pop("WAYLAND_DISPLAY", None)

        # What a check says about the terminal, such as its colors; None takes a variable out
        for name, value in overrides.items():
            env.pop(name, None)
            if value is not None:
                env[name] = value

        # Files of the workspace that are not opened, such as its .termde folder's
        for name, text in (setup or {}).items():
            path = os.path.join(self.workspace, name)
            os.makedirs(os.path.dirname(path), exist_ok=True)
            with open(path, "w", newline="") as file:
                file.write(text)

        # The workspace comes first, and the files to open, written in it, after it
        paths = []
        for name, text in (files or {}).items():
            paths.append(os.path.join(self.workspace, name))
            os.makedirs(os.path.dirname(paths[-1]), exist_ok=True)
            with open(paths[-1], "w", newline="") as file:
                file.write(text)
        args = (*args, self.workspace, *paths)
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

    def resize(self, cols, rows):
        self.cols, self.rows = cols, rows
        fcntl.ioctl(self.master, termios.TIOCSWINSZ, struct.pack("HHHH", rows, cols, 0, 0))

    def screen(self, start=0):
        """What the output from a position on shows on a blank screen of the current size."""
        return Screen(self.cols, self.rows, self.output[start:])

    def wait_for_screen(self, condition, start=0, timeout=5.0):
        deadline = time.monotonic() + timeout
        while time.monotonic() < deadline:
            if condition(self.screen(start)):
                return True
            self.pump(0.05)
        return False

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
        self.replace_file(self.config_file(), text)

    def write_colorscheme(self, name, text):
        self.replace_file(os.path.join(self.config_home, "termde", "colorschemes", name + ".toml"), text)

    @staticmethod
    def replace_file(path, text):
        # Written next to the file and renamed over it, as many editors save
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path + ".tmp", "w") as file:
            file.write(text)
        os.replace(path + ".tmp", path)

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


# In 80 by 24, the default layout: the menu bar on row 0, the icon bar in columns 0 to 5 with its icons in column 2,
# the side panel in 6 to 35 (their borders the last of each), the editor area in 36 to 79 of rows 1 to 22, and the
# status bar on row 23
ICON = 2
ICON_BAR_BORDER = 5
SIDE_PANEL = 6
SIDE_PANEL_BORDER = 35
EDITOR = 36
EDITOR_WIDTH = 80 - EDITOR
BRIGHT_BLACK, CYAN, MAGENTA, BLUE, GREEN, RED = 8, 6, 5, 4, 2, 1
MENU_TITLES = " File  Edit  View  Workspace  Code  Build  Run  VCS  Tools  Help"
# The File menu as it opens from column 0, 36 columns wide
FILE_MENU = ["┌──────────────────────────────────┐", "│ New File                  ctrl+n │", "│ Open File...              ctrl+o │",
             "│ Go to File...             ctrl+f │", "│ Open Folder...                   │", "├──────────────────────────────────┤", "│ Save                      ctrl+s │", "│ Save As...                       │",
             "│ Save All                         │", "├──────────────────────────────────┤", "│ Revert File                      │",
             "│ Reopen with Encoding...          │", "│ Save with Encoding...            │", "│ Change Line Ending...            │",
             "│ Change File Type...              │", "├──────────────────────────────────┤", "│ Close Tab                 ctrl+w │", "├──────────────────────────────────┤",
             "│ Quit                      ctrl+q │", "└──────────────────────────────────┘"]


def centered_in(width):
    """The product line centered in a width, as the editor area's hints show it."""
    return " " * ((width - len(TITLE)) // 2) + TITLE


def mouse(button, column, row, release=False):
    """An SGR mouse report for a 0-based cell."""
    return f"\x1b[<{button};{column + 1};{row + 1}{'m' if release else 'M'}".encode()


def quit_discarding(t):
    """Ctrl+Q with unsaved changes: whether termde asks first, and exits with 0 once Don't Save is pressed."""
    t.send(b"\x11")
    asked = t.wait_for_screen(lambda s: "┌─ Unsaved Changes ─" in s.text() and "[ Don't Save ]" in s.text())
    t.send(b"\x1b[C\r")  # right, enter
    return asked and t.wait_exit() == 0


def started(t, label):
    # The side panel's title, which notifications in the editor area cannot cover
    ok = t.wait_for_screen(lambda screen: "│ Explorer" in screen.text(), timeout=10)
    report(f"{label}: starts and draws the workbench", ok and ENTER in t.output)
    return ok


print("=== Ctrl+Q, keys, resize, suspend/resume ===")
t = Termde()
if started(t, "normal"):
    print(f"       first output {(t.first_output - t.started) * 1000:.0f} ms after launch")
    report("raw mode while running", t.raw())
    t.send(b"x\x03\x13\x1a")  # x, Ctrl+C, Ctrl+S, Ctrl+Z: keys only, none may stop or suspend termde
    report("Ctrl+C, Ctrl+S, Ctrl+Z arrive as keys (still running)", os.waitpid(t.pid, os.WNOHANG)[0] == 0)

    mark = len(t.output)
    t.resize(80, 24)
    # The editor area takes columns 36 to 79 of rows 1 to 22; the 5 lines of hints start at row 9 (0-based)
    centered = centered_in(EDITOR_WIDTH)
    report("repaints centered after resize to 80x24", t.wait_for_screen(lambda screen: screen.part(9, EDITOR) == centered, start=mark, timeout=3))

    os.kill(t.pid, signal.SIGSTOP)
    time.sleep(0.3)
    termios.tcsetattr(t.master, termios.TCSANOW, t.original)  # what a shell does while termde is stopped
    mark = len(t.output)
    os.kill(t.pid, signal.SIGCONT)
    t.pump(0.5)
    report("raw mode back after SIGSTOP/SIGCONT", t.raw())
    report("screen taken back and repainted after resume", ENTER in t.output[mark:] and t.screen(mark).part(9, EDITOR) == centered)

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

print("=== the workbench on screen ===")
t = Termde(cols=80, rows=24)
if started(t, "workbench"):
    report("hints show the keys of Command Palette, Show Key Bindings, and Quit",
           t.wait_for_screen(lambda s: s.part(11, EDITOR).strip() == "Command Palette  ctrl+p" and s.part(12, EDITOR).strip() == "Show Key Bindings  ctrl+k ctrl+s"
                             and s.part(13, EDITOR).strip() == "Quit  ctrl+q"))
    t.pump(0.3)
    idle = len(t.output)
    t.pump(1.0)
    report("nothing written while idle", len(t.output) == idle, f"{len(t.output) - idle} bytes")
    t.send(b"\x0b")  # ctrl+k
    report("the sequence in progress shows at the right of the status bar", t.wait_for_screen(lambda s: s.line(23).endswith(" ctrl+k")))
    t.send(b"\x13")  # ctrl+s
    report("ctrl+k ctrl+s opens the key bindings view",
           t.wait_for_screen(lambda s: s.part(1, EDITOR).startswith(" Key Bindings") and s.part(2, EDITOR).startswith("Keys ")
                             and any(s.part(r, EDITOR).startswith("alt+b ") and s.part(r, EDITOR).endswith(" menu.open") for r in range(3, 23))))
    t.send(b"\x1b")
    report("Escape closes it", t.wait_for_screen(lambda s: s.part(1, EDITOR) == "" and TITLE in s.line(9)))
    t.send(b"\x0bx")
    report("a dropped sequence is reported in the status bar", t.wait_for_screen(lambda s: s.line(23).startswith(" ctrl+k x is not bound to a command")))
    t.send(b"\x11")
    report("Ctrl+Q exits with 0", t.wait_exit() == 0)

print("=== the layout: regions, panels, focus, mouse ===")
t = Termde(cols=80, rows=24)
if started(t, "layout"):
    report("the icon bar's and side panel's borders, Explorer in the side panel, the menu bar on top",
           t.wait_for_screen(lambda s: all(s.at(ICON_BAR_BORDER, r) == "│" and s.at(SIDE_PANEL_BORDER, r) == "│" for r in range(1, 23))
                             and s.part(1, SIDE_PANEL, SIDE_PANEL_BORDER) == " Explorer" and s.line(0) == MENU_TITLES
                             and s.color(SIDE_PANEL_BORDER, 5) == BRIGHT_BLACK))
    t.send(b"\x1b[17~")  # f6
    report("F6 moves the focus to the icon bar: its border is drawn in the focused color",
           t.wait_for_screen(lambda s: s.color(ICON_BAR_BORDER, 5) == CYAN))
    t.send(b"\x1b[17~")
    report("F6 again moves it to the side panel",
           t.wait_for_screen(lambda s: s.color(SIDE_PANEL_BORDER, 5) == CYAN and s.color(ICON_BAR_BORDER, 5) == BRIGHT_BLACK))
    t.send(b"\x02")  # ctrl+b
    report("ctrl+b hides the side panel, and the editor area takes its room",
           t.wait_for_screen(lambda s: s.part(9, SIDE_PANEL) == centered_in(80 - SIDE_PANEL) and s.at(SIDE_PANEL_BORDER, 5) == " "))
    t.send(b"\x02")
    report("ctrl+b shows it again, without the focus",
           t.wait_for_screen(lambda s: s.part(9, EDITOR) == centered_in(EDITOR_WIDTH) and s.color(SIDE_PANEL_BORDER, 5) == BRIGHT_BLACK))
    # Dragged 10 columns right, the side panel is 40 wide and the editor area starts 10 columns later
    t.send(mouse(0, SIDE_PANEL_BORDER, 5) + mouse(32, SIDE_PANEL_BORDER + 10, 5) + mouse(0, SIDE_PANEL_BORDER + 10, 5, release=True))
    narrow = EDITOR + 10
    report("dragging the side panel's border 10 columns right widens it to 40",
           t.wait_for_screen(lambda s: s.at(narrow - 1, 5) == "│" and s.at(SIDE_PANEL_BORDER, 5) == " " and s.part(9, narrow) == centered_in(80 - narrow)))
    t.send(b"\x0a")  # ctrl+j
    report("ctrl+j shows the bottom panel under the editor area, with its border on top and its hints",
           t.wait_for_screen(lambda s: s.part(13, narrow) == "─" * (80 - narrow) and s.part(16, narrow).strip() == "No view to show"
                             and s.part(4, narrow) == centered_in(80 - narrow)))
    t.send(b"\x0b\x13")  # ctrl+k ctrl+s
    report("the key bindings view opens in the editor area, above the bottom panel",
           t.wait_for_screen(lambda s: s.part(1, narrow).startswith(" Key Bindings") and " 1-11 of " in s.line(23)))
    t.send(mouse(65, 60, 6))
    report("the wheel scrolls the view under the pointer by 3 lines", t.wait_for_screen(lambda s: " 4-14 of " in s.line(23)))
    t.send(b"\x1b[17~")
    report("F6 moves the focus to the bottom panel", t.wait_for_screen(lambda s: s.color(60, 13) == CYAN))
    t.send(b"\x1b")
    t.pump(0.3)
    report("Escape leaves the editor area's view open while the bottom panel has the focus", t.screen().part(1, narrow).startswith(" Key Bindings"))
    t.send(mouse(0, 60, 8) + mouse(0, 60, 8, release=True))
    report("a click in the editor area gives it the focus", t.wait_for_screen(lambda s: s.color(60, 13) == BRIGHT_BLACK))
    t.send(b"\x1b")
    report("Escape closes the view there", t.wait_for_screen(lambda s: s.part(1, narrow) == "" and s.part(4, narrow) == centered_in(80 - narrow)))
    t.send(b"\x11")
    report("Ctrl+Q exits with 0", t.wait_exit() == 0)

print("=== the icon bar ===")
t = Termde(cols=80, rows=24)
if started(t, "icon bar"):
    # Entries every two rows from row 1, each icon centered in column 2
    report("Explorer and Source Control, Explorer active",
           t.wait_for_screen(lambda s: s.at(ICON, 1) == "≡" and s.at(ICON, 3) == "±" and s.color(ICON, 1) is None
                             and s.color(ICON, 3) == BRIGHT_BLACK and s.part(1, 0, ICON_BAR_BORDER) == "  ≡"))
    t.send(mouse(0, ICON, 3) + mouse(0, ICON, 3, release=True))
    report("a click on Source Control shows its view in the side panel, with the focus",
           t.wait_for_screen(lambda s: s.part(1, SIDE_PANEL, SIDE_PANEL_BORDER) == " Source Control" and s.color(ICON, 3) is None
                             and s.color(ICON, 1) == BRIGHT_BLACK and s.color(SIDE_PANEL_BORDER, 5) == CYAN))
    t.send(mouse(0, 4, 4) + mouse(0, 4, 4, release=True))
    report("a click on the active entry, at the right of the row below its icon, hides the side panel",
           t.wait_for_screen(lambda s: s.part(9, SIDE_PANEL) == centered_in(80 - SIDE_PANEL)))
    t.send(b"\x1b[17~")
    report("F6 reaches the icon bar, and the status bar shows the entry selected",
           t.wait_for_screen(lambda s: s.color(ICON_BAR_BORDER, 5) == CYAN and s.line(23) == " Source Control"))
    t.send(b"\x1b[A")  # up
    report("Up selects Explorer", t.wait_for_screen(lambda s: s.line(23) == " Explorer"))
    t.send(b"\r")
    report("Enter shows Explorer in the side panel again",
           t.wait_for_screen(lambda s: s.part(1, SIDE_PANEL, SIDE_PANEL_BORDER) == " Explorer" and s.color(SIDE_PANEL_BORDER, 5) == CYAN))
    t.write_config('[workbench]\nicon-style = "ascii"\n')
    report("icon-style = \"ascii\" in config.toml draws letters at once", t.wait_for_screen(lambda s: s.at(ICON, 1) == "F" and s.at(ICON, 3) == "G"))
    t.write_config('[workbench]\nicon-style = "nerd-font"\n')
    report("and \"nerd-font\" Nerd Font glyphs", t.wait_for_screen(lambda s: s.at(ICON, 1) == "\uf07b" and s.at(ICON, 3) == "\ue0a0"))
    t.send(b"\x11")
    report("Ctrl+Q exits with 0", t.wait_exit() == 0)

print("=== the Explorer ===")
t = Termde(cols=80, rows=24, files={"README.md": "# Read me\n"})
if started(t, "explorer"):
    def row(s, line):
        """A row of the side panel under its title, counted from 0."""
        return s.part(2 + line, SIDE_PANEL, SIDE_PANEL_BORDER)

    def shows(s, *rows):
        """Whether the tree's rows are these, and no more."""
        return all(row(s, line) == text for line, text in enumerate((*rows, "")))

    def inside(*names):
        return os.path.join(t.workspace, *names)

    def write(text, *names):
        os.makedirs(os.path.dirname(inside(*names)), exist_ok=True)
        with open(inside(*names), "w") as file:
            file.write(text)

    def inotify_instances():
        """How many inotify instances termde has, of the few a user may have (findings/0027)."""
        links = [os.readlink(fd) for fd in glob.glob(f"/proc/{t.pid}/fd/*") if os.path.islink(fd)]
        return links.count("anon_inode:inotify")

    report("the Explorer lists the workspace folder, with the active file marked, the focus in the editor",
           t.wait_for_screen(lambda s: shows(s, "  README.md") and not s.is_reversed(SIDE_PANEL + 2, 2) and s.cursor() is not None))
    write("class A { }\n", "src", "a.cs")
    write("class B { }\n", "src", "deep", "b.cs")
    report("folders made while it is open appear, before the files, in the folders' color",
           t.wait_for_screen(lambda s: shows(s, "▸ src", "  README.md") and s.color(SIDE_PANEL + 2, 2) == BLUE and s.color(SIDE_PANEL + 2, 3) is None))
    t.send(b"\x1b[17~\x1b[17~")  # f6 twice: the icon bar, then the side panel
    report("with the focus, the selected row is in reverse video to the panel's border",
           t.wait_for_screen(lambda s: s.is_reversed(SIDE_PANEL, 3) and s.is_reversed(SIDE_PANEL_BORDER - 1, 3) and not s.is_reversed(SIDE_PANEL, 2)))
    t.send(b"\x1b[A\x1b[C")  # up, right
    report("Up selects the folder and Right expands it", t.wait_for_screen(lambda s: shows(s, "▾ src", "  ▸ deep", "    a.cs", "  README.md") and s.is_reversed(SIDE_PANEL, 2)))
    write("", "src", "new.cs")
    report("a file made in an expanded folder appears", t.wait_for_screen(lambda s: shows(s, "▾ src", "  ▸ deep", "    a.cs", "    new.cs", "  README.md")))
    os.rename(inside("src", "new.cs"), inside("src", "0.cs"))
    report("renamed, it moves to its place", t.wait_for_screen(lambda s: shows(s, "▾ src", "  ▸ deep", "    0.cs", "    a.cs", "  README.md")))
    os.remove(inside("src", "0.cs"))
    report("and deleted, it goes", t.wait_for_screen(lambda s: shows(s, "▾ src", "  ▸ deep", "    a.cs", "  README.md")))
    t.send(b"\x1b[B\x1b[B ")  # down, down, space
    report("Space opens a file and keeps the focus in the tree",
           t.wait_for_screen(lambda s: "class A { }" in s.part(1, EDITOR) + s.part(2, EDITOR) and s.is_reversed(SIDE_PANEL, 4) and s.cursor() is None))
    t.send(b"\r")
    report("Enter gives the editor the focus", t.wait_for_screen(lambda s: s.cursor() is not None and not s.is_reversed(SIDE_PANEL, 4)))
    before = inotify_instances()
    t.send(mouse(0, SIDE_PANEL + 4, 3) + mouse(0, SIDE_PANEL + 4, 3, release=True))
    report("a click on a folder expands it", t.wait_for_screen(lambda s: shows(s, "▾ src", "  ▾ deep", "      b.cs", "    a.cs", "  README.md")))
    report("watching it takes no inotify instance of its own", before > 0 and inotify_instances() == before, f"{before} and then {inotify_instances()}")
    t.send(mouse(0, SIDE_PANEL + 4, 2) + mouse(0, SIDE_PANEL + 4, 2, release=True))
    report("a click on an expanded folder collapses it", t.wait_for_screen(lambda s: shows(s, "▸ src", "  README.md")))
    t.send(b"\x1b[17~\x1b[1;5C")  # f6 to the editor, ctrl+right: the other tab
    report("the file of the tab shown is selected", t.wait_for_screen(lambda s: "# Read me" in s.text() and shows(s, "▸ src", "  README.md")))
    t.send(b"\x1b[1;5C")
    report("and the folders down to it are expanded",
           t.wait_for_screen(lambda s: "class A { }" in s.text() and shows(s, "▾ src", "  ▾ deep", "      b.cs", "    a.cs", "  README.md")))
    subprocess.run(["git", "init", "-q", t.workspace], check=True)
    write("", "bin", "a.dll")
    write("bin/\n", ".gitignore")

    def unknown(text):
        """A row of something git does not know: it has a U at its end."""
        return text.ljust(SIDE_PANEL_BORDER - SIDE_PANEL - 1) + "U"

    report("what git ignores is dimmed, .git is not shown, and the rest is not known to git",
           t.wait_for_screen(lambda s: shows(s, "▸ bin", *map(unknown, ("▾ src", "  ▾ deep", "      b.cs", "    a.cs", "  .gitignore", "  README.md"))) and s.color(SIDE_PANEL + 2, 2) == BRIGHT_BLACK
                             and s.color(SIDE_PANEL + 2, 3) == GREEN), t.screen().text())
    t.write_config("[explorer]\nhide-git-ignored = true\n")
    report("explorer.hide-git-ignored in config.toml leaves it out at once",
           t.wait_for_screen(lambda s: shows(s, *map(unknown, ("▾ src", "  ▾ deep", "      b.cs", "    a.cs", "  .gitignore", "  README.md")))))
    t.write_config('[workbench]\nicon-style = "nerd-font"\n')
    report("Nerd Font icons go by the files' types",
           t.wait_for_screen(lambda s: row(s, 1) == unknown("\uf47c \uf07c src") and row(s, 4) == unknown("    \ue648 a.cs") and row(s, 6) == unknown("  \ue609 README.md")))
    t.pump(0.5)
    idle = len(t.output)
    t.pump(1.0)
    report("nothing written while idle", len(t.output) == idle, f"{len(t.output) - idle} bytes")
    t.send(b"\x11")
    report("Ctrl+Q exits with 0", t.wait_exit() == 0)

print("=== the Explorer's files ===")
t = Termde(cols=80, rows=24, files={"a.txt": "alpha\n"})
if started(t, "the Explorer's files"):
    def trashed():
        """The names in the trash."""
        folder = os.path.join(t.data_home, "Trash", "files")
        return sorted(os.listdir(folder)) if os.path.isdir(folder) else []

    t.wait_for_screen(lambda s: shows(s, "  a.txt"))
    t.send(b"\x1b[17~\x1b[17~\x1b[2~")  # f6 twice: the side panel; insert
    report("Insert in the Explorer asks for a file's name", t.wait_for_screen(lambda s: "┌─ New File ─" in s.text()))
    t.send(b"src/b.txt\r")
    report("the file is made with its folder, selected, and opened with the focus",
           t.wait_for_screen(lambda s: shows(s, "▾ src", "    b.txt", "  a.txt") and s.part(1, EDITOR) == " a.txt ×  b.txt ×" and s.cursor() is not None)
           and os.path.isfile(inside("src", "b.txt")))
    t.send(b"text\x1b[17~\x1b[17~\x1bOQ")  # typed, f6 twice, f2
    t.wait_for_screen(lambda s: "┌─ Rename ─" in s.text())
    t.send(b"\x7f" * 5 + b"c.txt\r")
    report("F2 renames it, its tab and unsaved text following, with the new row selected",
           t.wait_for_screen(lambda s: shows(s, "▾ src", "    c.txt", "  a.txt") and s.part(1, EDITOR) == " a.txt ×  c.txt ●" and "text" in s.part(2, EDITOR)
                             and s.is_reversed(SIDE_PANEL, 3)) and os.listdir(inside("src")) == ["c.txt"])
    t.send(b"\x1b[3~")  # delete
    report("Delete asks, saying that the tab with unsaved changes stays",
           t.wait_for_screen(lambda s: "┌─ Delete ─" in s.text() and "Move src/c.txt to the trash?" in s.text() and "[ Move to Trash ]" in s.text() and "unsaved" in s.text()))
    t.send(b"\r")
    report("Enter moves it to the trash, and the tab keeps its text",
           t.wait_for_screen(lambda s: shows(s, "▾ src", "  a.txt") and s.part(1, EDITOR) == " a.txt ×  c.txt (deleted) ●") and trashed() == ["c.txt"])
    t.send(mouse(2, SIDE_PANEL + 4, 3) + mouse(2, SIDE_PANEL + 4, 3, release=True))
    report("a right click selects the row and opens the context menu there, with the keys",
           t.wait_for_screen(lambda s: s.is_reversed(SIDE_PANEL, 3) and "│ New File...             insert       │" in s.text()
                             and "│ Delete Permanently...   shift+delete │" in s.text() and s.part(4, SIDE_PANEL + 4).startswith("┌──")))
    t.send(b"\x1b")
    t.wait_for_screen(lambda s: "New File..." not in s.text())
    t.send(b"\x1b[21;2~")  # shift+f10
    t.wait_for_screen(lambda s: "New File..." in s.text())
    t.send(b"\x1b[B" * 4 + b"\r")  # down four times, to Duplicate
    report("Shift+F10 opens it from the keyboard, and Duplicate suggests a free name",
           t.wait_for_screen(lambda s: "┌─ Duplicate ─" in s.text() and "a copy.txt" in s.text()))
    t.send(b"\r")
    report("Enter makes the copy", t.wait_for_screen(lambda s: shows(s, "▾ src", "  a copy.txt", "  a.txt") and s.is_reversed(SIDE_PANEL, 3))
           and open(inside("a copy.txt")).read() == "alpha\n")
    mark = len(t.output)
    t.send(b"\x0bp")  # ctrl+k p
    report("Ctrl+K P copies the selected file's path",
           t.wait_for(b"\x1b]52;c;" + base64.b64encode(inside("a copy.txt").encode()) + b"\x1b\\", start=mark))
    t.send(b"\x1b[3;2~")  # shift+delete
    t.wait_for_screen(lambda s: "┌─ Delete Permanently ─" in s.text())
    t.send(b"\r")
    report("Shift+Delete asks with Cancel selected", t.wait_for_screen(lambda s: "Delete Permanently" not in s.text()) and os.path.exists(inside("a copy.txt")))
    t.send(b"\x1b[3;2~")
    t.wait_for_screen(lambda s: "┌─ Delete Permanently ─" in s.text())
    t.send(b"\x1b[D\r")  # left, enter
    report("and deletes without the trash", t.wait_for_screen(lambda s: shows(s, "▾ src", "  a.txt")) and not os.path.exists(inside("a copy.txt")) and trashed() == ["c.txt"])
    report("Ctrl+Q asks about the unsaved changes, and Don't Save exits with 0", quit_discarding(t))

if os.path.isdir("/dev/shm") and os.stat("/dev/shm").st_dev != os.stat(tempfile.gettempdir()).st_dev:
    # A trash on another file system than the workspace, as for a folder on a tmpfs (findings/0017)
    t = Termde(cols=80, rows=24, files={"a.txt": "alpha\n"}, data_in="/dev/shm")
    if started(t, "a trash out of reach"):
        t.wait_for_screen(lambda s: shows(s, "  a.txt"))
        t.send(b"\x1b[17~\x1b[17~")  # f6 twice
        t.wait_for_screen(lambda s: s.is_reversed(SIDE_PANEL + 2, 2))  # the open file is selected a moment after it is listed
        t.send(b"\x1b[3~")  # delete
        t.wait_for_screen(lambda s: "[ Move to Trash ]" in s.text())
        t.send(b"\r")
        report("a file the trash cannot take is offered to be deleted permanently, saying why",
               t.wait_for_screen(lambda s: "┌─ Delete Permanently ─" in s.text() and "a.txt" in s.text() and "trash" in s.text() and "This cannot be undone." in s.text(), timeout=20)
               and os.path.exists(inside("a.txt")))
        t.send(b"\x1b[D\r")  # left, enter
        report("and Delete Permanently deletes it and closes its tab",
               t.wait_for_screen(lambda s: "The folder is empty." in s.text() and "a.txt ×" not in s.text()) and not os.path.exists(inside("a.txt")))
        t.send(b"\x11")
        report("Ctrl+Q exits with 0", t.wait_exit() == 0)

print("=== an editor ===")
NOTES = "first line\n\tsecond\nthird\n" + "".join(f"line {n}\n" for n in range(4, 60))
t = Termde(cols=80, rows=24, files={"notes.txt": NOTES})
if started(t, "editor"):
    # The editor's tab on row 1, its text from row 2, after a gutter of 6 columns: 2 for signs, 3 digits, a space;
    # the cursor's line of the 60 and its column at the right of the status bar
    TEXT = EDITOR + 6
    report("a file named on the command line opens in an editor, in its tab, with line numbers and the cursor's place in the status bar",
           t.wait_for_screen(lambda s: s.part(1, EDITOR) == " notes.txt ×" and s.line(23).endswith("Ln 1/60 1% │ 1:1 │ Tabs: 4 │ Plain Text │ UTF-8 LF")
                             and s.part(2, EDITOR) == "    1 first line" and s.part(3, EDITOR) == "    2     second"
                             and s.color(EDITOR + 4, 2) is None and s.color(EDITOR + 4, 3) == BRIGHT_BLACK))
    report("the cursor shows as a blinking bar before the first character, moved there before it was shown",
           t.wait_for_screen(lambda s: s.cursor() == (TEXT, 2) and s.cursor_style == 5)
           and b"\x1b[3;%dH\x1b[?25h" % (TEXT + 1) in t.output and b"\x1b[?25h\x1b[3;" not in t.output)
    t.send(b"\x1b[B\x1b[F")  # down, end
    report("Down and End move it to the end of the line, its column counted in cells past the tab",
           t.wait_for_screen(lambda s: s.line(23).endswith("Ln 2/60 3% │ 2:11 │ Tabs: 4 │ Plain Text │ UTF-8 LF") and s.cursor() == (TEXT + 10, 3)))
    t.send(b"\x1b[1;5F")  # ctrl+end
    report("Ctrl+End scrolls to the last line, at the bottom",
           t.wait_for_screen(lambda s: s.line(23).endswith("Ln 60/60 100% │ 60:1 │ Tabs: 4 │ Plain Text │ UTF-8 LF") and s.part(2, EDITOR) == "   40 line 40"
                             and s.part(21, EDITOR) == "   59 line 59" and s.cursor() == (TEXT, 22)))
    t.send(b"\x1b[1;5H")  # ctrl+home
    t.send(mouse(0, TEXT + 2, 4) + mouse(32, TEXT + 4, 5) + mouse(0, TEXT + 4, 5, release=True))
    report("a click places the cursor and a drag selects, in reverse video",
           t.wait_for_screen(lambda s: s.line(23).endswith("Ln 4/60 6% │ 4:5 │ Tabs: 4 │ Plain Text │ UTF-8 LF") and s.cursor() == (TEXT + 4, 5)
                             and s.is_reversed(TEXT + 2, 4) and s.is_reversed(TEXT + 3, 5) and not s.is_reversed(TEXT + 4, 5)
                             and not s.is_reversed(TEXT + 1, 4)))
    t.send(mouse(65, TEXT, 10))
    report("the wheel scrolls the editor without moving the cursor",
           t.wait_for_screen(lambda s: s.part(2, EDITOR) == "    4 line 4" and s.line(23).endswith("Ln 4/60 6% │ 4:5 │ Tabs: 4 │ Plain Text │ UTF-8 LF") and s.cursor() == (TEXT + 4, 2)))
    t.send(b"\x1b[17~")  # f6
    report("the cursor hides while another region has the focus", t.wait_for_screen(lambda s: s.cursor() is None and s.color(ICON_BAR_BORDER, 5) == CYAN))
    t.write_config('[editor]\ncursor-style = "block"\ncursor-blink = false\nline-numbers = "relative"\n')
    t.send(mouse(0, TEXT, 3) + mouse(0, TEXT, 3, release=True))
    report("editor settings apply at once: a steady block and relative numbers",
           t.wait_for_screen(lambda s: s.cursor() == (TEXT, 3) and s.cursor_style == 2 and s.part(3, EDITOR) == "    5 line 5"
                             and s.part(4, EDITOR) == "    1 line 6"))
    t.send(b"\x11")
    report("Ctrl+Q exits with 0, giving the terminal its own cursor shape back", t.wait_exit() == 0 and LEAVE in t.output[-64:])

print("=== editing with the standard keys ===")
t = Termde(cols=80, rows=24, files={"e.txt": "foo bar\n", "f.txt": "x\n"})
if started(t, "editing"):
    TEXT = EDITOR + 6
    t.wait_for_screen(lambda s: s.part(1, EDITOR) == " e.txt ×  f.txt ×")
    t.send(b"\x17")  # ctrl+w
    report("Ctrl+W closes the tab shown", t.wait_for_screen(lambda s: s.part(1, EDITOR) == " e.txt ×" and s.part(2, EDITOR) == "    1 foo bar"))
    t.send(b"Hi\r")
    report("typed keys go in at the cursor in order, Enter breaks the line, and the tab shows unsaved changes",
           t.wait_for_screen(lambda s: s.part(2, EDITOR) == "    1 Hi" and s.part(3, EDITOR) == "    2 foo bar" and s.part(1, EDITOR) == " e.txt ●"
                             and s.line(23).endswith("Ln 2/3 66% │ 2:1 │ Spaces: 4 │ Plain Text │ UTF-8 LF")))
    t.send(b"\x1b[1;5B\x1b[1;2F")  # ctrl+down, shift+end
    report("Ctrl+Down moves by a word and Shift+End selects to the line's end",
           t.wait_for_screen(lambda s: s.is_reversed(TEXT + 3, 3) and s.is_reversed(TEXT + 6, 3) and not s.is_reversed(TEXT + 2, 3)
                             and s.cursor() == (TEXT + 7, 3) and s.line(23).endswith("Ln 2/3 66% │ 2:8 │ Spaces: 4 │ Plain Text │ UTF-8 LF")))
    t.send(b"\x7f")  # backspace
    report("Backspace deletes the selection", t.wait_for_screen(lambda s: s.part(3, EDITOR) == "    2 foo"))
    t.send(b"\x1a\x1a\x1a")  # ctrl+z three times
    report("Ctrl+Z undoes the deletion, the line break, and the typing, back to the text as saved",
           t.wait_for_screen(lambda s: s.part(2, EDITOR) == "    1 foo bar" and s.part(1, EDITOR) == " e.txt ×"))
    t.send(b"\x19")  # ctrl+y
    report("Ctrl+Y redoes the typing", t.wait_for_screen(lambda s: s.part(2, EDITOR) == "    1 Hifoo bar" and s.part(1, EDITOR) == " e.txt ●"))
    t.send(b"\x1e\x1b[1;5B")  # ctrl+6, which most terminals send as ctrl+^; ctrl+down
    report("Ctrl+6 starts selection mode, shown in the status bar, and Ctrl+Down then selects by word",
           t.wait_for_screen(lambda s: s.line(23).startswith(" Selecting │ e.txt ●") and s.is_reversed(TEXT + 2, 2) and s.is_reversed(TEXT + 4, 2)
                             and not s.is_reversed(TEXT + 1, 2) and s.cursor() == (TEXT + 5, 2)))
    t.send(b"\x1b")  # escape
    report("Escape cancels the selection and ends the mode",
           t.wait_for_screen(lambda s: s.line(23).startswith(" e.txt ●") and not s.is_reversed(TEXT + 2, 2) and s.cursor() == (TEXT + 5, 2)))
    t.send(b"\x1b[54;5u")  # ctrl+6 as the kitty keyboard protocol reports it
    report("Ctrl+6 as the kitty keyboard protocol reports it starts the mode too", t.wait_for_screen(lambda s: s.line(23).startswith(" Selecting │ e.txt ●")))
    t.send(b"\x1e")
    t.wait_for_screen(lambda s: s.line(23).startswith(" e.txt ●"))
    t.send(mouse(0, TEXT + 7, 2) + mouse(0, TEXT + 7, 2, release=True) + mouse(0, TEXT + 7, 2) + mouse(0, TEXT + 7, 2, release=True))
    report("a double click selects the word",
           t.wait_for_screen(lambda s: s.is_reversed(TEXT + 6, 2) and s.is_reversed(TEXT + 8, 2) and not s.is_reversed(TEXT + 5, 2)
                             and s.cursor() == (TEXT + 9, 2)))
    t.send(b"\x07")  # ctrl+g
    report("Ctrl+G asks for a line", t.wait_for_screen(lambda s: "┌─ Go to Line ─" in s.text()))
    t.send(b"2\r")
    report("the line typed takes the cursor there",
           t.wait_for_screen(lambda s: "Go to Line" not in s.text() and s.line(23).endswith("Ln 2/2 100% │ 2:1 │ Spaces: 4 │ Plain Text │ UTF-8 LF")))
    t.send(b"\x1b[200~one\r\ntwo\x1b[201~")
    report("a bracketed paste goes in as pasted", t.wait_for_screen(lambda s: s.part(3, EDITOR) == "    2 one" and s.part(4, EDITOR) == "    3 two"))
    report("Ctrl+Q asks about the unsaved changes, and Don't Save exits with 0", quit_discarding(t))

print("=== typing help ===")
t = Termde(cols=80, rows=24, files={"h.c": ""}, config=NO_SERVERS)
if started(t, "typing help"):
    TEXT = EDITOR + 6
    t.wait_for_screen(lambda s: s.part(1, EDITOR) == " h.c ×" and s.part(2, EDITOR) == "    1")
    t.send(b"if (x")
    report("an opening bracket adds its closing one, with the cursor between them",
           t.wait_for_screen(lambda s: s.part(2, EDITOR) == "    1 if (x)" and s.cursor() == (TEXT + 5, 2)))
    t.send(b") {")
    report("a closing bracket the editor added is typed over",
           t.wait_for_screen(lambda s: s.part(2, EDITOR) == "    1 if (x) {}" and s.cursor() == (TEXT + 8, 2)))
    t.send(b"\r")
    report("Enter between brackets indents a level and puts the closing bracket on a line of its own",
           t.wait_for_screen(lambda s: s.part(2, EDITOR) == "    1 if (x) {" and s.part(3, EDITOR) == "    2" and s.part(4, EDITOR) == "    3 }"
                             and s.cursor() == (TEXT + 4, 3)))
    t.send(b'return "a')
    report("a quote adds the one that ends it",
           t.wait_for_screen(lambda s: s.part(3, EDITOR) == '    2     return "a"' and s.cursor() == (TEXT + 13, 3)))
    t.send(b'"[\x7f')
    report("Backspace between an empty pair the editor added deletes both",
           t.wait_for_screen(lambda s: s.part(3, EDITOR) == '    2     return "a"' and s.cursor() == (TEXT + 14, 3)))
    t.send(b";\r}")
    report("a closing bracket typed at the start of a line goes back a level",
           t.wait_for_screen(lambda s: s.part(3, EDITOR) == '    2     return "a";' and s.part(4, EDITOR) == "    3 }" and s.part(5, EDITOR) == "    4 }"
                             and s.cursor() == (TEXT + 1, 4)))
    report("Ctrl+Q asks about the unsaved changes, and Don't Save exits with 0", quit_discarding(t))

print("=== find and replace ===")
# With the File Finder turned off, Ctrl+F opens the find bar, as it does in the standard preset without the finder
t = Termde(cols=80, rows=24, config="[extensions.file-finder]\nenabled = false\n", files={"f.txt": "one two one\nthree one\nfour\n"})
if started(t, "find"):
    TEXT = EDITOR + 6
    FIELD = EDITOR + 9  # after a space and the label's column
    WHOLE_WORD = 69  # the middle of " ab ", the toggles being at the editor area's right


    def bar(s, status, query):
        """Whether the find bar's line says a status, and its field holds a query."""
        return s.part(21, EDITOR).startswith(f"──{status}──") and s.part(22, EDITOR, 64) == f" Find    {query}"


    t.wait_for_screen(lambda s: s.part(2, EDITOR) == "    1 one two one")
    t.send(b"\x06")  # ctrl+f
    report("with the File Finder off, Ctrl+F opens the find bar at the foot of the editor area, with the word at the cursor and the matches counted",
           t.wait_for_screen(lambda s: bar(s, " 1 of 3 ", "one") and s.part(22, 64) == " Aa  ab  .*  ×" and s.cursor() == (FIELD + 3, 22)))
    s = t.screen()
    report("the selected match is in reverse video, and the others are marked",
           s.is_reversed(TEXT, 2) and not s.is_reversed(TEXT + 8, 2) and s.color(TEXT + 8, 2) == 0 and s.color(TEXT + 6, 3) == 0
           and s.color(TEXT + 4, 2) is None)
    t.send(b"on")
    report("what is typed replaces the word, and the matches follow it",
           t.wait_for_screen(lambda s: bar(s, " 1 of 3 ", "on") and s.part(2, EDITOR) == "    1 one two one" and s.cursor() == (FIELD + 2, 22)))
    t.send(b"\x1bw")  # alt+w
    report("Alt+W in the find bar turns on whole words, rather than opening the Workspace menu",
           t.wait_for_screen(lambda s: bar(s, " No results ", "on") and s.is_reversed(WHOLE_WORD, 22) and s.part(1, EDITOR) == " f.txt ×"))
    t.send(b"e")
    report("a whole word is found",
           t.wait_for_screen(lambda s: bar(s, " 1 of 3 ", "one")))
    t.send(mouse(0, WHOLE_WORD, 22) + mouse(0, WHOLE_WORD, 22, release=True))
    report("a click on a toggle turns it off",
           t.wait_for_screen(lambda s: not s.is_reversed(WHOLE_WORD, 22) and bar(s, " 1 of 3 ", "one")))
    t.send(b"\r")
    report("Enter selects the next match",
           t.wait_for_screen(lambda s: bar(s, " 2 of 3 ", "one") and s.is_reversed(TEXT + 8, 2) and not s.is_reversed(TEXT, 2)))
    t.send(b"\x1bOR")  # f3
    report("F3 selects the next",
           t.wait_for_screen(lambda s: bar(s, " 3 of 3 ", "one") and s.is_reversed(TEXT + 6, 3)))
    t.send(b"\x1b[1;2R")  # shift+f3
    report("Shift+F3 selects the one before",
           t.wait_for_screen(lambda s: bar(s, " 2 of 3 ", "one") and s.is_reversed(TEXT + 8, 2)))
    t.send(b"\x08")  # ctrl+h
    report("Ctrl+H shows the replacement's row, with the keyboard in it",
           t.wait_for_screen(lambda s: s.part(20, EDITOR).startswith("── 2 of 3 ──") and s.part(21, EDITOR, 64) == " Find    one"
                             and s.part(22, EDITOR) == " Replace" + " " * 21 + "Replace  All" and s.cursor() == (FIELD, 22)))
    t.send(b"1\r")
    report("Enter in the replacement replaces the selected match and selects the next",
           t.wait_for_screen(lambda s: s.part(2, EDITOR) == "    1 one two 1" and s.part(20, EDITOR).startswith("── 2 of 2 ──") and s.is_reversed(TEXT + 6, 3)))
    t.send(b"\t\t\r")
    report("Tab reaches Replace All, which Enter presses",
           t.wait_for_screen(lambda s: s.part(2, EDITOR) == "    1 1 two 1" and s.part(3, EDITOR) == "    2 three 1" and s.part(20, EDITOR).startswith("── No results ──")))
    t.send(b"\x1b")
    report("Escape closes the bar and gives the editor its rows back",
           t.wait_for_screen(lambda s: "Find" not in s.text() and s.part(22, EDITOR) == "" and s.cursor() is not None and s.cursor()[1] == 3))
    t.send(b"\x1a")  # ctrl+z
    report("one Ctrl+Z undoes Replace All",
           t.wait_for_screen(lambda s: s.part(2, EDITOR) == "    1 one two 1" and s.part(3, EDITOR) == "    2 three one"))
    t.send(b"\x1b[1;5H\x1bOR")  # ctrl+home, f3
    report("F3 with the bar closed opens it and selects the match at the cursor, leaving the keyboard in the editor",
           t.wait_for_screen(lambda s: bar(s, " 1 of 2 ", "one") and s.is_reversed(TEXT, 2) and s.cursor() == (TEXT + 3, 2)))
    t.send(b"\x1b")
    report("Escape in the editor closes the bar before it cancels the selection",
           t.wait_for_screen(lambda s: "Find" not in s.text() and s.is_reversed(TEXT, 2)))
    report("Ctrl+Q asks about the unsaved changes, and Don't Save exits with 0", quit_discarding(t))

print("=== the File Finder ===")
t = Termde(args=("--log-level", "debug"), files={"a.txt": "alpha\n"},
           setup={"src/main.cs": "class Main\n{\n\tint x;\n}\n", "docs/readme.md": "# Read me\n", "bin/out.dll": "x", ".gitignore": "bin/\n"})
if started(t, "file finder"):
    # The finder lists the files each time it opens, so the repository can come after termde starts
    subprocess.run(["git", "init", "-q", t.workspace], check=True)


    def logged_twice(needle, timeout=5.0):
        """Whether the log says something a second time, as when the extension is turned on again."""
        deadline = time.monotonic() + timeout
        while time.monotonic() < deadline:
            if t.log_text().count(needle) >= 2:
                return True
            t.pump(0.05)
        return False


    t.wait_for_screen(lambda s: s.part(2, EDITOR) == "    1 alpha")
    t.send(b"\x06")  # ctrl+f
    # In 100 by 30 the box leaves a tenth free on each side: columns 10 to 89 and rows 3 to 26, the line down it in column 50
    report("Ctrl+F opens Go to File over most of the window, the files listed without those git ignores and the first previewed beside them",
           t.wait_for_screen(lambda s: s.part(3, 10, 90).startswith("┌─ Go to File ─") and s.part(4, 10, 90).startswith("│ > Type to find a file")
                             and [s.part(r, 11, 50).strip() for r in range(6, 11)] == [".gitignore", "a.txt", "docs/readme.md", "src/main.cs", ""]
                             and s.at(50, 5) == "┬" and s.at(50, 17) == "│" and s.at(50, 26) == "┴" and s.part(6, 52, 89).rstrip() == "bin/"
                             and s.is_reversed(12, 6) and not s.is_reversed(52, 6)))
    t.send(b"main")
    report("typing filters the files, and the preview follows with its tabs expanded",
           t.wait_for_screen(lambda s: [s.part(r, 11, 50).strip() for r in (6, 7)] == ["src/main.cs", ""]
                             and [s.part(r, 52, 89).rstrip() for r in range(6, 10)] == ["class Main", "{", "    int x;", "}"]))
    t.send(b"\r")
    report("Enter opens the file in the current tab, in place of the one it showed",
           t.wait_for_screen(lambda s: s.part(1, EDITOR) == " main.cs ×" and s.part(2, EDITOR) == "    1 class Main" and "Go to File" not in s.text()))
    t.send(b"\x06")
    t.wait_for_screen(lambda s: "Go to File" in s.text())
    t.send(b"read\x14")  # ctrl+t
    report("Ctrl+T opens the file chosen in a new tab",
           t.wait_for_screen(lambda s: s.part(1, EDITOR) == " main.cs ×  readme.md ×" and s.part(2, EDITOR) == "    1 # Read me" and "Go to File" not in s.text()))
    t.send(b"\x06")
    t.wait_for_screen(lambda s: "Go to File" in s.text())
    t.send(b"\x1b")
    report("Escape closes it", t.wait_for_screen(lambda s: "Go to File" not in s.text() and s.part(2, EDITOR) == "    1 # Read me"))
    t.send(b"\x1b[102;6u")  # ctrl+shift+f, as the kitty keyboard protocol sends it
    report("Ctrl+Shift+F opens the find bar while the finder has Ctrl+F", t.wait_for_screen(lambda s: s.part(28, EDITOR).startswith(" Find ")))
    t.send(b"\x1b")
    t.wait_for_screen(lambda s: not s.part(28, EDITOR).startswith(" Find "))
    t.write_config("[extensions.file-finder]\nenabled = false\n")
    report("turned off in config.toml, the extension goes at once", t.wait_for_log("Turned off the extension file-finder"))
    t.send(b"\x06")
    report("and Ctrl+F opens the find bar again", t.wait_for_screen(lambda s: s.part(28, EDITOR).startswith(" Find ") and "Go to File" not in s.text()))
    t.send(b"\x1b")
    t.wait_for_screen(lambda s: not s.part(28, EDITOR).startswith(" Find "))
    t.send(b"\x1b[21~")  # f10
    report("and Go to File leaves the File menu", t.wait_for_screen(lambda s: "│ Open File..." in s.text() and "Go to File" not in s.text()))
    t.send(b"\x1b")
    t.wait_for_screen(lambda s: "│ Open File..." not in s.text())
    t.resize(80, 24)
    t.write_config("")
    report("turned on again, it comes back at once", logged_twice("Turned on the extension file-finder"))
    t.send(b"\x06")
    # In 80 by 24 the box is in columns 8 to 71 and rows 2 to 21, too narrow for the preview
    report("in a narrow window the list has the whole box, without a preview",
           t.wait_for_screen(lambda s: s.part(2, 8, 72).startswith("┌─ Go to File ─") and s.part(4, 8, 72) == "├" + "─" * 62 + "┤"
                             and s.part(5, 9, 71).strip() == ".gitignore" and s.part(21, 8, 72) == "└" + "─" * 62 + "┘"))
    t.send(b"\x1b")
    t.wait_for_screen(lambda s: "Go to File" not in s.text())
    t.send(b"\x11")
    report("Ctrl+Q exits with 0", t.wait_exit() == 0)

print("=== the settings editor ===")
t = Termde(config="# Mine\n[editor]\ntab-size = 8\n", files={"a.txt": "word " * 30 + "\n"},
           setup={".termde/workspace.toml": 'name = "Shop"\n', ".termde/settings.toml": '[editor]\nline-numbers = "relative"\n'})
if started(t, "settings editor"):
    workspace_settings = os.path.join(t.workspace, ".termde", "settings.toml")


    def file_becomes(path, text, timeout=5.0):
        """Whether a file comes to hold the text, as termde writes it after the screen shows the change."""
        deadline = time.monotonic() + timeout
        while time.monotonic() < deadline:
            with open(path, encoding="utf-8") as file:
                if file.read() == text:
                    return True
            t.pump(0.05)
        return False


    def menu_item_selected(s, title):
        """Whether an open menu's item is selected (reversed)."""
        for r in range(30):
            if f"│ {title}" in s.line(r):
                return s.is_reversed(s.line(r).index(f"│ {title}") + 2, r)
        return False


    t.wait_for_screen(lambda s: "Trust Workspace?" in s.text())
    t.send(b"\x1b[D\r")  # left, enter: trust it, so its settings apply
    t.wait_for_screen(lambda s: "Trust Workspace?" not in s.text() and s.part(2, EDITOR).startswith("    1 word word"))
    t.send(b"\x1be\x1b[A\x1b[A")  # alt+e, up to the last item but one
    report("Settings... is above Colorscheme... at the end of the Edit menu", t.wait_for_screen(lambda s: menu_item_selected(s, "Settings...")))
    t.send(b"\r")
    # In 100 by 30 the box is in columns 10 to 89 and rows 3 to 26; its rows take 60 percent of it, the line down in column 57
    report("it opens the user's settings over most of the window, each with its value, marked where it is not the default, the first described beside them",
           t.wait_for_screen(lambda s: s.part(3, 10, 90).startswith("┌─ User Settings (") and "/termde/config.toml) ─" in s.part(3, 10, 90)
                             and s.at(57, 5) == "┬" and s.at(57, 26) == "┴"
                             and s.part(6, 12, 56).startswith("editor.auto-close-brackets  ") and s.part(6, 12, 56).endswith("  true")
                             and s.part(25, 12, 56).startswith("editor.tab-size  ") and s.part(25, 12, 56).endswith("  • 8 (user)")
                             and s.part(6, 59, 89).rstrip() == "editor.auto-close-brackets" and "Default: true" in s.part(15, 59, 89)))
    t.send(b"soft-wrap\r")
    # Line 1 wraps onto row 3, past the box's right side
    report("typing finds a setting, and Enter switches it in place, applied at once and written into config.toml's table",
           t.wait_for_screen(lambda s: s.part(6, 12, 56).startswith("editor.soft-wrap  ") and s.part(6, 12, 56).endswith("  • true (user)")
                             and s.part(3, 90, 100).strip() != "")
           and file_becomes(t.config_file(), "# Mine\n[editor]\ntab-size = 8\nsoft-wrap = true\n"))
    t.send(b"\x17")  # ctrl+w
    report("Ctrl+W shows the workspace's settings, the setting kept, its value from the user's",
           t.wait_for_screen(lambda s: s.part(3, 10, 90).startswith("┌─ Workspace Settings (") and "/.termde/settings.toml) ─" in s.part(3, 10, 90)
                             and s.part(4, 12, 89).startswith("> soft-wrap") and s.part(6, 12, 56).endswith("  • true (user)")))
    t.send(b"\r")
    report("and Enter there writes the workspace's file, whose value wins",
           t.wait_for_screen(lambda s: s.part(6, 12, 56).endswith("  false (workspace)") and s.part(3, 90, 100).strip() == "")
           and file_becomes(workspace_settings, '[editor]\nline-numbers = "relative"\nsoft-wrap = false\n'))
    t.send(b"\x1b")
    t.wait_for_screen(lambda s: "Settings (" not in s.text())
    t.write_config("[editor\n")
    t.wait_for_screen(lambda s: "Error: Configuration" in s.text())
    t.send(b"\x1be\x1b[A\x1b[A\r")
    t.wait_for_screen(lambda s: "┌─ User Settings (" in s.text())
    t.send(b"\r")
    report("with config.toml not valid TOML, a change says so, and offers to open it",
           t.wait_for_screen(lambda s: "┌─ Settings File Not Valid ─" in s.text() and "/termde/config.toml is not" in s.text()
                             and "[ Open the File ]  [ Cancel ]" in s.text()))
    t.send(b"\r")
    report("Open the File opens it in a tab, left as it was",
           t.wait_for_screen(lambda s: s.part(1, EDITOR).startswith(" a.txt ×  config.toml ×") and s.part(2, EDITOR) == "    1 [editor")
           and file_becomes(t.config_file(), "[editor\n"))
    t.send(b"\x11")
    report("Ctrl+Q exits with 0", t.wait_exit() == 0)

print("=== the clipboard ===")
t = Termde(cols=80, rows=24, files={"c.txt": "one two\nthree\n"})
if started(t, "clipboard"):
    TEXT = EDITOR + 6


    def osc52(text):
        return b"\x1b]52;c;" + base64.b64encode(text.encode()) + b"\x1b\\"


    t.wait_for_screen(lambda s: s.part(2, EDITOR) == "    1 one two")
    mark = len(t.output)
    t.send(b"\x1b[1;2F\x03")  # shift+end, ctrl+c
    report("Ctrl+C copies the selection, to the terminal's clipboard with OSC 52 when there is no clipboard tool",
           t.wait_for(osc52("one two"), start=mark))
    mark = len(t.output)
    t.send(b"\x1b[B\x18")  # down, ctrl+x
    report("Ctrl+X without a selection cuts the line",
           t.wait_for(osc52("three\n"), start=mark) and t.wait_for_screen(lambda s: s.part(2, EDITOR) == "    1 one two" and s.part(3, EDITOR) == "    2"))
    t.send(b"\x1b[1;5H\x16")  # ctrl+home, ctrl+v
    report("Ctrl+V pastes the cut line above the cursor's line",
           t.wait_for_screen(lambda s: s.part(2, EDITOR) == "    1 three" and s.part(3, EDITOR) == "    2 one two" and s.cursor() == (TEXT, 3)))
    t.send(mouse(0, TEXT + 4, 3) + mouse(32, TEXT + 7, 3) + mouse(0, TEXT + 7, 3, release=True) + mouse(1, TEXT + 5, 2) + mouse(1, TEXT + 5, 2, release=True))
    report("text selected with the mouse pastes where the middle button is pressed",
           t.wait_for_screen(lambda s: s.part(2, EDITOR) == "    1 threetwo" and s.cursor() == (TEXT + 8, 2)))
    report("Ctrl+Q asks about the unsaved changes, and Don't Save exits with 0", quit_discarding(t))

print("=== tabs ===")
t = Termde(cols=80, rows=24, files={"a.txt": "aaa\n", "b.txt": "bbb\n", "c.txt": "ccc\n"})
if started(t, "tabs"):
    # Each tab is " x.txt × ", 9 columns: a's from column 36, b's from 45, c's from 54; the close button is its 8th
    report("files named on the command line open in tabs, in order, the last one shown in reverse video",
           t.wait_for_screen(lambda s: s.part(1, EDITOR) == " a.txt ×  b.txt ×  c.txt ×" and s.is_reversed(55, 1) and not s.is_reversed(46, 1)
                             and s.part(2, EDITOR) == "    1 ccc"))
    t.resize(60, 24)
    report("in a narrow window the strip scrolls, showing the tab shown whole and a scroll button where tabs are hidden",
           t.wait_for_screen(lambda s: s.part(1, EDITOR) == "‹ b.txt ×  c.txt ×"))
    t.resize(80, 24)
    t.wait_for_screen(lambda s: s.part(1, EDITOR) == " a.txt ×  b.txt ×  c.txt ×")
    t.send(b"\x1b[1;5C")  # ctrl+right
    report("Ctrl+Right goes around to the first tab", t.wait_for_screen(lambda s: s.is_reversed(37, 1) and s.part(2, EDITOR) == "    1 aaa"))
    t.send(b"\x1b[1;5D")  # ctrl+left
    report("Ctrl+Left goes back to the last", t.wait_for_screen(lambda s: s.is_reversed(55, 1) and s.part(2, EDITOR) == "    1 ccc"))
    t.send(mouse(0, 47, 1) + mouse(0, 47, 1, release=True))
    report("a click on a tab shows it", t.wait_for_screen(lambda s: s.is_reversed(47, 1) and s.part(2, EDITOR) == "    1 bbb"))
    t.send(mouse(0, 52, 1) + mouse(0, 52, 1, release=True))
    report("a click on its close button closes it, showing the tab shown before it",
           t.wait_for_screen(lambda s: s.part(1, EDITOR) == " a.txt ×  c.txt ×" and s.is_reversed(46, 1) and s.part(2, EDITOR) == "    1 ccc"))
    t.send(mouse(1, 38, 1) + mouse(1, 38, 1, release=True))
    report("a middle click closes a tab", t.wait_for_screen(lambda s: s.part(1, EDITOR) == " c.txt ×"))
    t.send(b"\x11")
    report("Ctrl+Q exits with 0", t.wait_exit() == 0)

print("=== the status bar ===")
t = Termde(cols=80, rows=24, files={"src/notes/plan.txt": "one\r\ntwo\r\nthree\r\n"})
if started(t, "status bar"):
    PLAN = os.path.join(t.workspace, "src", "notes", "plan.txt")
    report("the status bar shows the file from the workspace folder, the cursor's line of the lines, its line and column, the indentation, the file type, and the encoding and line ending",
           t.wait_for_screen(lambda s: s.line(23).startswith(" src/notes/plan.txt ") and s.line(23).endswith(" Ln 1/4 25% │ 1:1 │ Spaces: 4 │ Plain Text │ UTF-8 CRLF")
                             and s.is_reversed(62, 23)))
    t.resize(36, 24)
    report("in a narrow window the path is cut from its start and the encoding left out",
           t.wait_for_screen(lambda s: s.line(23) == " …/notes/plan.txt  Ln 1/4 25% │ 1:1"))
    t.resize(80, 24)
    if os.geteuid() != 0:
        os.chmod(PLAN, 0o444)
        t.send(b"\x1b[O\x1b[I")  # the terminal loses and regains the focus
        # Beside the indentation and the file type, the path gives up a cell at 80 columns
        report("a file made read-only is marked once the terminal regains the focus",
               t.wait_for_screen(lambda s: s.line(23).startswith(" …") and "/notes/plan.txt [RO] " in s.line(23)))
    os.remove(PLAN)
    t.send(b"\x1b[O\x1b[I")
    report("a file deleted on disk is marked modified, as saving would write it again",
           t.wait_for_screen(lambda s: s.line(23).startswith(" src/notes/plan.txt ● ")))
    report("Ctrl+Q asks about the unsaved changes, and Don't Save exits with 0", quit_discarding(t))

print("=== file types ===")
t = Termde(cols=100, rows=24, config=NO_SERVERS + '[files.associations]\n"*.tmpl" = "html"\n\n[file-types.python]\neditor.tab-size = 2\n',
           files={"page.tmpl": "<p>\n", "tool": "#!/usr/bin/env python3\nprint(1)\n", "Makefile": "all:\n\techo hi\n"})
if started(t, "file types"):
    report("a Makefile is known by its name, and the status bar shows its file type and its tabs between the cursor and the encoding",
           t.wait_for_screen(lambda s: s.part(1, EDITOR).rstrip().endswith(" Makefile ×") and s.line(23).endswith(" 1:1 │ Tabs: 4 │ Makefile │ UTF-8 LF")))
    t.send(b"\x10")  # ctrl+p
    t.wait_for_screen(lambda s: "> Type to find a command" in s.text())
    t.send(b"change file type")
    t.wait_for_screen(lambda s: "File: Change File Type..." in s.text())
    t.send(b"\r")
    report("Change File Type lists Auto Detect first, saying what decided the type",
           t.wait_for_screen(lambda s: "┌─ Change File Type ─" in s.text() and "Auto Detect  current: from the file's name" in s.text()))
    t.send(b"python")
    t.wait_for_screen(lambda s: "Python  python" in s.text())
    t.send(b"\r")
    report("the type chosen shows, and the tab size configured for it applies",
           t.wait_for_screen(lambda s: "Change File Type" not in s.text() and s.line(23).endswith(" │ Tabs: 2 │ Python │ UTF-8 LF")))
    t.send(b"\x17")  # ctrl+w
    report("a file with a #! line and no extension is known by its interpreter",
           t.wait_for_screen(lambda s: s.part(1, EDITOR).rstrip().endswith(" tool ×") and s.line(23).endswith(" │ Spaces: 2 │ Python │ UTF-8 LF")))
    t.send(b"\x17")
    report("a file matched by files.associations in config.toml takes the type it names",
           t.wait_for_screen(lambda s: s.part(1, EDITOR).rstrip() == " page.tmpl ×" and s.line(23).endswith(" │ Spaces: 4 │ HTML │ UTF-8 LF")))
    t.send(b"\x11")
    report("Ctrl+Q exits with 0", t.wait_exit() == 0)

print("=== syntax highlighting ===")
t = Termde(cols=100, rows=24,
           files={"a.cs": "// note\nif (a) { b(\"c\"); }\n\n" + "int x = 1;\n" * 3000, "CMakeLists.txt": "set(A \"b\") # c\n"}, config=NO_SERVERS)
if started(t, "syntax highlighting"):
    TEXT = EDITOR + 6
    report("a CMake file is in colors: the string, the comment, and the plain text around them",
           t.wait_for_screen(lambda s: s.part(2, TEXT).rstrip() == 'set(A "b") # c' and s.color(TEXT + 6, 2) == GREEN
                             and s.color(TEXT + 11, 2) == BRIGHT_BLACK and s.color(TEXT + 4, 2) is None))
    t.send(b"\x17")  # ctrl+w
    CODE = TEXT + 1  # line numbers of four digits
    report("a C# file is in colors: a comment, a control keyword, and a string",
           t.wait_for_screen(lambda s: s.part(2, CODE).rstrip() == "// note" and s.color(CODE, 2) == BRIGHT_BLACK
                             and s.color(CODE, 3) == MAGENTA and s.color(CODE + 11, 3) == GREEN and s.color(CODE, 5) == BLUE))
    t.send(b"\x1b[B\x1b[F\x1c")  # down, end, ctrl+\\
    report("Ctrl+\\ goes to the bracket that goes with the one at the cursor", t.wait_for_screen(lambda s: " 2:9 " in s.line(23)))
    t.send(b"\x1b[H/*")  # home
    report("typing the start of a comment colors every line below it",
           t.wait_for_screen(lambda s: s.part(3, CODE).startswith("/*if") and all(s.color(CODE, r) == BRIGHT_BLACK for r in (2, 3, 5, 20))))
    t.send(b"\x1b[1;5F")  # ctrl+end
    report("the end of the file is in the comment too, once the lines between are done",
           t.wait_for_screen(lambda s: " 3004:1 " in s.line(23) and s.part(10, CODE).startswith("int x") and s.color(CODE, 10) == BRIGHT_BLACK))
    t.send(b"\x1a")  # ctrl+z
    t.send(b"\x1a")
    report("undoing it brings the colors back",
           t.wait_for_screen(lambda s: s.part(3, CODE).startswith("if (a)") and s.color(CODE, 3) == MAGENTA and s.color(CODE, 5) == BLUE))
    t.send(b"\x11")
    report("Ctrl+Q exits with 0", t.wait_exit() == 0)

print("=== typing help by language ===")
t = Termde(cols=100, rows=24, files={"a.py": "x = 1\n", "CMakeLists.txt": "\n"}, config=NO_SERVERS)
if started(t, "typing by language"):
    TEXT = EDITOR + 6
    t.send(b"if(A)\rset(B)\rendif")
    report("CMake's if indents the lines after it, and endif goes back as it is typed",
           t.wait_for_screen(lambda s: [s.part(r, TEXT).rstrip() for r in (2, 3, 4)] == ["if(A)", "    set(B)", "endif"]))
    t.send(b"\x1a" * 20)  # ctrl+z, so closing asks nothing
    t.wait_for_screen(lambda s: s.part(1, EDITOR).rstrip().endswith("CMakeLists.txt ×"))
    t.send(b"\x17")  # ctrl+w
    t.wait_for_screen(lambda s: s.part(1, EDITOR).rstrip() == " a.py ×")
    t.send(b"if x:\rf\"a\" # don\"")
    report("Python indents after a colon, pairs f-strings, and leaves a quote in a comment alone",
           t.wait_for_screen(lambda s: [s.part(r, TEXT).rstrip() for r in (2, 3)] == ["if x:", "    f\"a\" # don\"x = 1"]))
    t.send(b"\x1a" * 20 + b"\x11")
    report("Ctrl+Q exits with 0", t.wait_exit() == 0)

print("=== the menu bar ===")
t = Termde(cols=80, rows=24, files={"a.txt": "aaa\n"})
if started(t, "menu bar"):
    report("the menu bar shows every menu's title in reverse video, and the cursor is in the editor",
           t.wait_for_screen(lambda s: s.line(0) == MENU_TITLES and s.is_reversed(2, 0) and s.is_reversed(70, 0) and s.cursor() is not None))
    t.send(b"\x1b[21~")  # f10
    # The File menu is 36 columns wide from column 0, the file commands before Close Tab and Quit, New File selected
    report("F10 opens the File menu below its title, its title in the menu's style, the first item selected, and the cursor hidden",
           t.wait_for_screen(lambda s: [s.part(r, 0, 36) for r in range(1, 21)] == FILE_MENU
                             and not s.is_reversed(2, 0) and s.is_reversed(8, 0) and s.is_reversed(2, 2) and not s.is_reversed(2, 3) and s.cursor() is None))
    t.send(b"\x1b[C")  # right
    # Find has Ctrl+Shift+F while the File Finder has Ctrl+F
    report("Right opens the next menu, Edit, with the editing, clipboard, and find commands and the standard preset's keys, Settings, and Colorscheme",
           t.wait_for_screen(lambda s: [s.part(r, 6, 47) for r in range(1, 24)] == ["┌───────────────────────────────────────┐", "│ Undo                    ctrl+z        │",
                                                                                      "│ Redo                    ctrl+y        │", "├───────────────────────────────────────┤",
                                                                                      "│ Cut                     ctrl+x        │", "│ Copy                    ctrl+c        │",
                                                                                      "│ Paste                   ctrl+v        │", "├───────────────────────────────────────┤",
                                                                                      "│ Select All              ctrl+a        │", "│ Toggle Selection Mode   ctrl+6        │",
                                                                                      "├───────────────────────────────────────┤", "│ Find                    ctrl+shift+f  │",
                                                                                      "│ Replace                 ctrl+h        │", "│ Find Next               f3            │",
                                                                                      "│ Find Previous           shift+f3      │", "├───────────────────────────────────────┤",
                                                                                      "│ Go to Line              ctrl+g        │", "│ Go to Bracket           ctrl+\\        │",
                                                                                      "│ Show Completions        ctrl+space    │", "├───────────────────────────────────────┤",
                                                                                      "│ Settings...                           │", "│ Colorscheme...          ctrl+k ctrl+t │",
                                                                                      "└───────────────────────────────────────┘"]
                             and "Close Tab" not in s.text()))
    t.send(b"\x1b[C\x1b[C")  # right, right
    # The folder opened is not a workspace: it can become one, and there is nothing to trust, so those items are disabled
    report("the Workspace menu opens recent workspaces, makes the folder one, and trusts it, the items that need a workspace disabled",
           t.wait_for_screen(lambda s: [s.part(r, 18, 46) for r in (2, 4, 5, 7, 8)] == ["│ Open Recent Workspace... │", "│ Initialize Workspace     │",
                                                                                     "│ Open Workspace File      │", "│ Trust Workspace          │",
                                                                                     "│ Stop Trusting Workspace  │"]
                             and s.color(20, 2) != BRIGHT_BLACK and s.color(20, 4) != BRIGHT_BLACK
                             and all(s.color(20, r) == BRIGHT_BLACK for r in (5, 7, 8)) and "Undo" not in s.text()))
    t.send(b"\x1b[C\x1b[C")  # right, right
    report("a menu without items yet says so",
           t.wait_for_screen(lambda s: s.part(2, 35, 47) == "│ No items │" and s.color(37, 2) == BRIGHT_BLACK and "Trust" not in s.text()))
    t.send(b"\x1bh")  # alt+h
    report("Alt+H opens the Help menu, moved left to fit in the window",
           t.wait_for_screen(lambda s: s.part(2, 48) == "│ Key Bindings   ctrl+k ctrl+s │"))
    t.send(b"\r")
    report("Enter runs the selected item, with the menu closed: the key bindings open in a tab",
           t.wait_for_screen(lambda s: s.part(1, EDITOR) == " a.txt ×  Key Bindings ×" and "ctrl+k ctrl+s" not in s.line(2)))
    t.send(mouse(0, 14, 0) + mouse(0, 14, 0, release=True))
    # View's items start with Command Palette and a line, so Toggle Side Panel is on row 10
    report("a click on a title opens its menu", t.wait_for_screen(lambda s: "│ Toggle Side Panel       ctrl+b     │" in s.line(10)))
    t.send(mouse(0, 16, 10) + mouse(0, 16, 10, release=True))
    # The key bindings view lists the commands too, so the menu's border tells whether it is open
    report("a click on an item runs it, with the menu closed: Toggle Side Panel hides the side panel",
           t.wait_for_screen(lambda s: s.line(1) == "  ≡  │ a.txt ×  Key Bindings ×" and "│ Toggle Side Panel" not in s.text()))
    t.send(b"\x1b[21~")
    t.wait_for_screen(lambda s: "│ Close Tab" in s.text())
    t.send(b"\x1b")
    report("Escape closes the menu", t.wait_for_screen(lambda s: "│ Close Tab" not in s.text()))
    t.send(b"\x1b[21~")
    t.wait_for_screen(lambda s: "│ Close Tab" in s.text())
    t.send(mouse(0, 50, 12) + mouse(0, 50, 12, release=True))
    report("a click outside the open menu closes it", t.wait_for_screen(lambda s: "│ Close Tab" not in s.text()))
    t.send(b"\x11")
    report("Ctrl+Q exits with 0", t.wait_exit() == 0)

print("=== dialogs ===")
t = Termde(cols=80, rows=24, files={"a.txt": "aaa\n"})
if started(t, "dialogs"):
    A = os.path.join(t.workspace, "a.txt")

    def conflict(text):
        """Writes the file over its buffer's unsaved changes, and has termde check the disk."""
        with open(A, "w") as file:
            file.write(text)
        t.send(b"\x1b[O\x1b[I")  # the terminal loses and regains the focus

    def asked(s):
        """Whether the question is on screen: a 60 by 7 dialog in the middle of the window."""
        return s.part(8, 10, 70).startswith("┌─ File Changed on Disk ─") and s.part(14, 10, 70) == "└" + "─" * 58 + "┘"

    # Deleting the file leaves its buffer modified, as saving would write it again; writing it back is a conflict
    os.remove(A)
    t.send(b"\x1b[O\x1b[I")
    t.wait_for_screen(lambda s: "(deleted)" in s.line(1))
    conflict("bbbb\n")
    report("a file changed on disk while its buffer has unsaved changes is asked about in a dialog in the middle of the window, Keep My Changes selected, and the cursor hidden",
           t.wait_for_screen(lambda s: asked(s) and s.part(9, 12, 68) == "a.txt changed on disk while it had unsaved changes."
                             and s.part(13, 12, 68) == " " * 12 + "[ Reload ]  [ Keep My Changes ]" and s.is_reversed(40, 13) and not s.is_reversed(28, 13)
                             and s.cursor() is None))
    t.send(b"\x11\x1b[21~\x1b[D")  # ctrl+q, f10, left
    report("the dialog is modal: Ctrl+Q and F10 do nothing, and Left selects Reload",
           t.wait_for_screen(lambda s: asked(s) and s.is_reversed(28, 13) and not s.is_reversed(40, 13) and "│ Close Tab" not in s.text())
           and os.waitpid(t.pid, os.WNOHANG) == (0, 0))
    t.send(b"\r")
    report("Enter presses Reload: the dialog closes, and the buffer reads the file again, in sync",
           t.wait_for_screen(lambda s: not asked(s) and s.part(1, EDITOR) == " a.txt ×" and s.part(2, EDITOR) == "    1 bbbb"))
    os.remove(A)
    t.send(b"\x1b[O\x1b[I")
    t.wait_for_screen(lambda s: "(deleted)" in s.line(1))
    conflict("cc\n")
    t.wait_for_screen(asked)
    t.send(mouse(0, 40, 13) + mouse(0, 40, 13, release=True))
    report("a click on Keep My Changes keeps the buffer's text, modified, to save over the file",
           t.wait_for_screen(lambda s: not asked(s) and s.part(1, EDITOR) == " a.txt ●" and s.part(2, EDITOR) == "    1 bbbb"))
    conflict("dddddd\n")
    report("a later change on disk is asked about again", t.wait_for_screen(asked))
    t.send(b"\x1b")
    report("Escape decides later: the dialog closes, and the tab says the file changed on disk",
           t.wait_for_screen(lambda s: not asked(s) and s.part(1, EDITOR) == " a.txt (changed on disk) ●" and s.part(2, EDITOR) == "    1 bbbb"))
    report("Ctrl+Q asks about the unsaved changes, and Don't Save exits with 0", quit_discarding(t))

print("=== file commands ===")
t = Termde(cols=80, rows=24, files={"a.txt": "aaa\n"})
if started(t, "file commands"):
    os.makedirs(os.path.join(t.workspace, "src"))
    with open(os.path.join(t.workspace, "src", "b.txt"), "w") as file:
        file.write("bbb\n")

    def read(name):
        """A file of the workspace's text, or None when it does not exist."""
        path = os.path.join(t.workspace, name)
        if not os.path.exists(path):
            return None
        with open(path, newline="") as file:
            return file.read()

    def tabs(s):
        """The tab strip's text."""
        return s.part(1, EDITOR).rstrip()

    t.send(b"x")
    t.wait_for_screen(lambda s: tabs(s) == " a.txt ●")
    t.send(b"\x13")  # ctrl+s
    report("Ctrl+S saves the file shown", t.wait_for_screen(lambda s: tabs(s) == " a.txt ×") and read("a.txt") == "xaaa\n")
    t.send(b"\x0e")  # ctrl+n
    report("Ctrl+N opens an untitled buffer in a new tab", t.wait_for_screen(lambda s: tabs(s) == " a.txt ×  Untitled-1 ×"))
    t.send(b"new\x13")
    report("Ctrl+S on an untitled buffer asks for its path, the name it would get as a placeholder",
           t.wait_for_screen(lambda s: "┌─ Save As ─" in s.text() and "> Untitled-1.txt" in s.text()))
    t.send(b"src/new.txt\r")
    report("Enter saves it under the path typed, from the workspace folder, and its tab takes the file's name",
           t.wait_for_screen(lambda s: "Save As" not in s.text() and tabs(s) == " a.txt ×  new.txt ×") and read("src/new.txt") == "new")
    t.send(b"\x0f")  # ctrl+o
    report("Ctrl+O lists the folder of the file shown, which the path in the field names",
           t.wait_for_screen(lambda s: "┌─ Open File ─" in s.text() and "> src/" in s.text() and "│ b.txt" in s.text() and "│ new.txt" in s.text()))
    t.send(b"\x7f\x7f\x7f\x7fs")  # backspace 4 times, s
    t.wait_for_screen(lambda s: "> s " in s.text() and "│ src/" in s.text())
    t.send(b"\t")
    report("Tab completes the folder selected into the path, and its entries follow",
           t.wait_for_screen(lambda s: "> src/" in s.text() and "│ b.txt" in s.text()))
    t.send(b"b\r")
    report("Enter opens the file chosen, in a new tab", t.wait_for_screen(lambda s: "Open File" not in s.text() and tabs(s) == " a.txt ×  new.txt ×  b.txt ×"))
    t.send(b"y\x17")  # y, ctrl+w
    report("Ctrl+W on a tab with unsaved changes asks whether to save them",
           t.wait_for_screen(lambda s: "┌─ Unsaved Changes ─" in s.text() and "b.txt has unsaved changes. Save them before closing?" in s.text()
                             and "[ Save ]  [ Don't Save ]  [ Cancel ]" in s.text()))
    t.send(b"\x1b")
    report("Escape cancels: the tab stays, with its changes",
           t.wait_for_screen(lambda s: "Unsaved Changes" not in s.text() and tabs(s) == " a.txt ×  new.txt ×  b.txt ●"))
    t.send(b"\x11")
    report("Ctrl+Q with unsaved changes asks before quitting",
           t.wait_for_screen(lambda s: "b.txt has unsaved changes. Save them before quitting?" in s.text()))
    t.send(b"\r")
    report("Save saves them, and termde exits with 0", t.wait_exit() == 0 and read("src/b.txt") == "ybbb\n")

print("=== workspaces ===")
t = Termde(cols=80, rows=24, files={"a.txt": "aaa\n"},
           setup={".termde/workspace.toml": 'name = "Shop"\n', ".termde/settings.toml": '[editor]\nline-numbers = "off"\n'})
if started(t, "workspace"):

    def button(s, title):
        """Whether a dialog button is selected (reversed), or None when it is not on screen."""
        for r in range(24):
            if f"[ {title} ]" in s.line(r):
                return s.is_reversed(s.line(r).index(f"[ {title} ]") + 2, r)
        return None

    report("a workspace opened the first time asks whether the user trusts its files, Don't Trust selected, and is Restricted meanwhile: its settings do not apply",
           t.wait_for_screen(lambda s: "┌─ Trust Workspace? ─" in s.text() and "Do you trust the files of the" in s.text()
                             and button(s, "Don't Trust") is True and button(s, "Trust") is False
                             and "Restricted" in s.line(23) and s.part(2, EDITOR).startswith("    1 aaa")))
    t.send(b"\x1b[D\r")  # left, enter
    report("Trust lets its settings apply at once, and Restricted goes",
           t.wait_for_screen(lambda s: "Trust Workspace?" not in s.text() and "Restricted" not in s.line(23) and "Trusted Shop: its settings apply" in s.line(23)
                             and "aaa" in s.part(2, EDITOR) and "1 aaa" not in s.part(2, EDITOR)))
    t.send(b"\x11")
    report("Ctrl+Q exits with 0", t.wait_exit() == 0)

other = tempfile.mkdtemp(prefix="termde-other-")
state_dirs.append(other)
os.makedirs(os.path.join(other, ".termde"))
with open(os.path.join(other, ".termde", "workspace.toml"), "w") as file:
    file.write('name = "Other"\n')
t = Termde(cols=80, rows=24, files={"a.txt": "aaa\n"})
if started(t, "switching folders"):
    WORKSPACE_FILE = os.path.join(t.workspace, ".termde", "workspace.toml")

    def palette(typed, item, start=0):
        """Opens the command palette, waits for it, and types into it until it lists an item."""
        t.send(b"\x10")
        t.wait_for_screen(lambda s: "> Type to find a command" in s.text(), start=start)
        t.send(typed)
        t.wait_for_screen(lambda s: item in s.text(), start=start)

    palette(b"initialize workspace", "Workspace: Initialize Workspace")
    t.send(b"\r")
    report("Initialize Workspace makes the folder a workspace and opens its file, trusted: nothing is asked and nothing is Restricted",
           t.wait_for_screen(lambda s: s.part(1, EDITOR).rstrip() == " a.txt ×  workspace.toml ×" and "Restricted" not in s.line(23)
                             and "Trust Workspace?" not in s.text()) and os.path.exists(WORKSPACE_FILE))
    t.send(b"x")
    t.wait_for_screen(lambda s: s.part(1, EDITOR).rstrip() == " a.txt ×  workspace.toml ●")
    palette(b"open folder", "Workspace: Open Folder...")
    t.send(b"\r")
    report("Open Folder lists folders, starting at the parent of the folder open",
           t.wait_for_screen(lambda s: "┌─ Open Folder ─" in s.text() and "> ../" in s.text() and "this folder" in s.text()))
    t.send(b"\x7f\x7f\x7f" + other.encode() + b"/")
    t.wait_for_screen(lambda s: "> " + other + "/" in s.text())
    t.send(b"\r")
    report("Enter on the folder typed asks about the unsaved changes first",
           t.wait_for_screen(lambda s: "┌─ Unsaved Changes ─" in s.text() and "workspace.toml has unsaved changes." in s.text() and "opening" in s.text()))
    mark = len(t.output)
    t.send(b"\x1b[C\r")  # right, enter: Don't Save
    report("Don't Save opens the folder in the same terminal, as termde started anew in it: the workspace there asks about trust",
           t.wait_for_screen(lambda s: "┌─ Trust Workspace? ─" in s.text() and "workspace Other" in s.text(), start=mark, timeout=10)
           and os.waitpid(t.pid, os.WNOHANG)[0] == 0 and LEAVE in t.output[mark:] and ENTER in t.output[mark:])
    with open(WORKSPACE_FILE) if os.path.exists(WORKSPACE_FILE) else open(os.devnull) as file:
        saved = file.read()
    report("the changes not saved were left as they were", saved.startswith("# termde workspace"))
    t.send(b"\x1b")
    report("Escape leaves the workspace Restricted until the user trusts it", t.wait_for_screen(lambda s: "Restricted" in s.line(23), start=mark))
    palette(b"open recent", "Workspace: Open Recent Workspace...", start=mark)
    t.send(b"\r")
    report("Open Recent Workspace lists the workspace left, by its folder's name",
           t.wait_for_screen(lambda s: "┌─ Open Recent Workspace ─" in s.text() and os.path.basename(t.workspace) in s.text(), start=mark))
    t.send(b"\x1b")
    t.wait_for_screen(lambda s: "Open Recent Workspace" not in s.text(), start=mark)
    t.send(b"\x11")
    report("Ctrl+Q then ends termde with 0, and the terminal is as it was", t.wait_exit() == 0 and t.restored())

print("=== session persistence ===")
t = Termde(cols=80, rows=24, files={"b.txt": "bbb\n", "src/a.txt": "".join(f"line {n}\n" for n in range(1, 61))},
           setup={".termde/workspace.toml": 'name = "Keep"\n', "docs/notes.md": "notes\n"})
if started(t, "session"):
    KEEP = t.workspace
    STATE = os.path.join(KEEP, ".termde", "state")
    WIDER = SIDE_PANEL_BORDER + 4
    EDITOR_WIDER = EDITOR + 4

    def side(s, border, *rows):
        """Whether the side panel's rows under its title, to its border, are these, and no more."""
        return all(s.part(2 + line, SIDE_PANEL, border) == text for line, text in enumerate((*rows, "")))

    # A session needs no trust: the workspace stays Restricted
    t.wait_for_screen(lambda s: "┌─ Trust Workspace? ─" in s.text())
    t.send(b"\x1b")
    t.wait_for_screen(lambda s: "Trust Workspace?" not in s.text() and s.part(1, EDITOR).rstrip() == " b.txt ×  a.txt ×")
    t.send(b"\x1b[B" * 40)  # down 40 times
    t.wait_for_screen(lambda s: "│ 41:1 │" in s.line(23))
    t.send(b"\x1b[17~\x1b[17~\x1b[A\x1b[A\x1b[C")  # f6 twice, to the side panel, a.txt selected; up twice, to docs; right
    t.wait_for_screen(lambda s: side(s, SIDE_PANEL_BORDER, "▸ .termde", "▾ docs", "    notes.md", "▾ src", "    a.txt", "  b.txt"))
    t.send(b"\x10")  # ctrl+p
    t.wait_for_screen(lambda s: "> Type to find a command" in s.text())
    t.send(b"side panel wider")
    t.wait_for_screen(lambda s: "View: Make Side Panel Wider" in s.text())
    t.send(b"\r\x1b[17~")  # enter, then f6 to the editor
    report("before quitting: two tabs, the cursor on line 41 of a.txt, docs expanded, the side panel 4 columns wider",
           t.wait_for_screen(lambda s: s.part(1, EDITOR_WIDER).rstrip() == " b.txt ×  a.txt ×" and s.cursor() is not None and "│ 41:1 │" in s.line(23)
                             and side(s, WIDER, "▸ .termde", "▾ docs", "    notes.md", "▾ src", "    a.txt", "  b.txt")))
    top = t.screen().part(2, EDITOR_WIDER)
    t.send(b"\x11")
    report("Ctrl+Q exits with 0", t.wait_exit() == 0)
    with open(os.path.join(STATE, ".gitignore")) if os.path.exists(os.path.join(STATE, ".gitignore")) else open(os.devnull) as file:
        ignore = file.read()
    report("quitting in a workspace saves the session in .termde/state, which its own .gitignore keeps out of git",
           os.path.exists(os.path.join(STATE, "session.toml")) and ignore.splitlines()[-1:] == ["*"])

    t = Termde(cols=80, rows=24, workspace=KEEP)
    if started(t, "session reopened"):
        t.wait_for_screen(lambda s: "┌─ Trust Workspace? ─" in s.text())
        t.send(b"\x1b")
        # The message that the workspace is restricted covers the cursor's position for 5 seconds (findings/0074)
        restored = t.wait_for_screen(lambda s: "Trust Workspace?" not in s.text() and s.part(1, EDITOR_WIDER).rstrip() == " b.txt ×  a.txt ×"
                                     and s.part(2, EDITOR_WIDER) == top and "│ 41:1 │" in s.line(23) and s.cursor() is not None, timeout=15.0)
        report("reopening the workspace restores its tabs, a.txt on top with its cursor and scroll position, the editor with the focus",
               restored, "" if restored else f"top {top!r}, cursor {t.screen().cursor()}, screen {t.screen().text()!r}")
        report("and the side panel's width, with the folders the Explorer had expanded",
               t.wait_for_screen(lambda s: side(s, WIDER, "▸ .termde", "▾ docs", "    notes.md", "▾ src", "    a.txt", "  b.txt")))
        t.send(b"\x10")
        report("and the commands run from the palette, first in it",
               t.wait_for_screen(lambda s: s.part(8, 12, 68).startswith("View: Make Side Panel Wider") and s.is_reversed(12, 8)))
        t.send(b"\x1b")
        t.wait_for_screen(lambda s: "Command Palette" not in s.text())
        t.send(b"\x11")
        report("Ctrl+Q exits with 0", t.wait_exit() == 0)

t = Termde(cols=80, rows=24, files={"a.txt": "aaa\n"})
if started(t, "plain folder"):
    t.wait_for_screen(lambda s: s.part(1, EDITOR).rstrip() == " a.txt ×")
    t.send(b"\x11")
    report("a plain folder keeps no session: quitting writes nothing in it", t.wait_exit() == 0 and not os.path.exists(os.path.join(t.workspace, ".termde")))
    t = Termde(cols=80, rows=24, workspace=t.workspace)
    if started(t, "plain folder reopened"):
        report("and it opens fresh every time: no tab, the editor area's hints",
               t.wait_for_screen(lambda s: TITLE in s.text() and s.part(1, EDITOR).strip() == ""))
        t.send(b"\x11")
        report("Ctrl+Q exits with 0", t.wait_exit() == 0)

print("=== the command palette ===")
t = Termde(cols=80, rows=24, files={"a.txt": "aaa\n"})
if started(t, "command palette"):
    A = os.path.join(t.workspace, "a.txt")

    def row(s, text):
        """Whether a row of the palette's list, inside its 60-column box from column 10, says the text."""
        return any(s.part(r, 12, 68) == text for r in range(24))

    t.send(b"x")
    t.wait_for_screen(lambda s: s.part(1, EDITOR).rstrip() == " a.txt ●")
    t.send(b"\x10")  # ctrl+p
    report("Ctrl+P opens the palette in the middle of the window, listing the commands that apply with their keys at the right",
           t.wait_for_screen(lambda s: "┌─ Command Palette ─" in s.text() and "> Type to find a command" in s.text()
                             and row(s, "Code: Find References" + " " * 26 + "shift+f12")))
    t.send(b"save")
    report("typing filters the commands by their letters, the best match first",
           t.wait_for_screen(lambda s: row(s, "File: Save" + " " * 40 + "ctrl+s") and row(s, "File: Save All")))
    t.send(b"\r")
    report("Enter runs the command chosen once the palette has closed: File: Save saves",
           t.wait_for_screen(lambda s: "Command Palette" not in s.text() and s.part(1, EDITOR).rstrip() == " a.txt ×") and open(A).read() == "xaaa\n")
    t.send(b"\x10")
    t.wait_for_screen(lambda s: "┌─ Command Palette ─" in s.text())
    # The list's first row is row 8, selected
    report("the command run from it comes first next time, selected",
           t.wait_for_screen(lambda s: s.part(8, 12, 68) == "File: Save" + " " * 40 + "ctrl+s" and s.is_reversed(12, 8)))
    t.send(b"quit\r")
    report("File: Quit from the palette exits with 0", t.wait_exit() == 0)

print("=== a notification on screen ===")
t = Termde(cols=80, rows=24, config="[[keys.bindings]\n")
if started(t, "notification"):
    report("a broken config.toml is shown as an error notification",
           t.wait_for_screen(lambda s: any("╭─ Error" in s.part(r, EDITOR) for r in range(23))
                             and "config.toml" in "".join(s.part(r, EDITOR).replace("│", "").strip() for r in range(23))))
    t.send(b"\x11")
    t.wait_exit()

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

print("=== colorschemes ===")
MINE = """
[meta]
name = "Mine"
extends = "default-dark"

[palette]
bg = "#102030"
paper = "#405060"

[ui]
"statusbar" = { fg = "bright", bg = "paper" }

[syntax]
"storage" = { fg = "#abcdef" }
"""
USE_MINE = '[workbench]\ncolorscheme = "mine"\n'
SAMPLE = {"a.cs": "public class A\n{\n}\n"}
TRUE_COLOR = {"COLORTERM": "truecolor", "NO_COLOR": None}
PAPER = (0x40, 0x50, 0x60)
t = Termde(cols=80, rows=24, config=USE_MINE, colorschemes={"mine": MINE}, files=SAMPLE, env=TRUE_COLOR)
if started(t, "colorschemes"):
    # The gutter takes 6 columns, then the text; row 4 is not the cursor's line
    TEXT = EDITOR + 6
    report("a user's colorscheme is drawn from the start, in exact colors, every cell in one of its own",
           t.wait_for_screen(lambda s: s.background_at(70, 10) == (0x10, 0x20, 0x30) and s.background_at(1, 23) == PAPER
                             and s.color(TEXT, 2) == (0xab, 0xcd, 0xef) and None not in s.all_backgrounds()))
    t.write_colorscheme("mine", MINE.replace("#102030", "#203040").replace("#abcdef", "#fedcba"))
    report("a change to its file shows at once, in the interface and in the code",
           t.wait_for_screen(lambda s: s.background_at(70, 10) == (0x20, 0x30, 0x40) and s.color(TEXT, 2) == (0xfe, 0xdc, 0xba)
                             and None not in s.all_backgrounds()))
    t.write_colorscheme("mine", MINE + "[ui\n")
    report("one that is not valid TOML is reported, and the colors stay",
           t.wait_for_screen(lambda s: "mine.toml line" in s.text() and "stays as it was" in s.text() and s.background_at(70, 3) == (0x20, 0x30, 0x40)))
    t.write_colorscheme("mine", MINE)
    report("and once it is mended it shows", t.wait_for_screen(lambda s: s.background_at(70, 3) == (0x10, 0x20, 0x30)))

    def selected(s, title):
        """Whether the picker is open with a scheme selected, whose row is the only one in the selection's color."""
        rows = [row for row in range(24) if f" {title}" in s.line(row) and "┌─" not in s.line(row)]
        return "┌─ Colorscheme " in s.text() and any(s.background_at(line.index(title), row) != s.background_at(line.index(title), row + 1)
                                                     for row in rows for line in [s.line(row)])

    t.send(b"\x0b\x14")  # ctrl+k ctrl+t
    report("Ctrl+K Ctrl+T lists the colorschemes, the one in use selected",
           t.wait_for_screen(lambda s: selected(s, "Mine") and "Default Dark" in s.text() and "High Contrast" in s.text() and s.background_at(1, 23) == PAPER))
    t.send(b"\x1b[A\x1b[A")  # up, up: High Contrast, then Default Light
    report("each shows as the selection moves to it", t.wait_for_screen(lambda s: selected(s, "Default Light") and s.background_at(70, 3) == (0xfb, 0xfb, 0xfc)))
    t.send(b"\x1b")
    report("Escape goes back to the one in use",
           t.wait_for_screen(lambda s: "┌─ Colorscheme " not in s.text() and s.background_at(70, 3) == (0x10, 0x20, 0x30)) and open(t.config_file()).read() == USE_MINE)
    t.send(b"\x0b\x14")
    t.wait_for_screen(lambda s: selected(s, "Mine"))
    t.send(b"light\r")
    report("Enter uses the one chosen, and writes it in config.toml",
           t.wait_for_screen(lambda s: "┌─ Colorscheme " not in s.text() and s.background_at(70, 3) == (0xfb, 0xfb, 0xfc) and None not in s.all_backgrounds())
           and open(t.config_file()).read() == USE_MINE.replace("mine", "default-light"))
    t.send(b"\x11")
    report("Ctrl+Q exits with 0", t.wait_exit() == 0)

for label, variables, fits in (("256 colors", {"COLORTERM": None, "NO_COLOR": None}, lambda color: isinstance(color, int)),
                               ("16 colors", {"TERM": "linux", "COLORTERM": None, "NO_COLOR": None}, lambda color: isinstance(color, int) and color < 16)):
    t = Termde(cols=80, rows=24, config='[workbench]\ncolorscheme = "default-dark"\n', files=SAMPLE, env=variables)
    if started(t, label):
        report(f"exact colors are brought down to {label}, the text and the status bar still told apart",
               t.wait_for_screen(lambda s: all(fits(color) for color in s.all_backgrounds()) and fits(s.color(TEXT, 2)) and "public class A" in s.text()
                                 and s.color(TEXT, 2) != s.background_at(TEXT, 2)))
        t.send(b"\x11")
        report("Ctrl+Q exits with 0", t.wait_exit() == 0)

t = Termde(cols=80, rows=24, config='[workbench]\ncolorscheme = "default-dark"\n', env={"NO_COLOR": "1"})
if started(t, "no color"):
    report("with NO_COLOR the default theme stays, whose status bar is in reverse video",
           t.wait_for_screen(lambda s: s.is_reversed(1, 23) and s.all_backgrounds() == {None}))
    t.send(b"\x11")
    report("Ctrl+Q exits with 0", t.wait_exit() == 0)

print("=== Vim mode ===")
BLOCK, UNDERLINE, BAR = (1, 2), (3, 4), (5, 6)  # DECSCUSR's numbers, blinking and steady
t = Termde(cols=80, rows=24, args=("a.txt",), files={"a.txt": "one two\nthree\n"})
if started(t, "Vim mode"):
    t.wait_for_screen(lambda s: "one two" in s.text() and s.cursor_style in BAR)
    t.send(b"\x1bv")  # alt+v: the View menu
    t.wait_for_screen(lambda s: "Vim Mode" in s.text())
    t.send(b"\x1b[A" * 5 + b"\r")  # up from the first item, around the end: Vim Mode
    report("View > Vim Mode shows NORMAL at the left of the status bar, with a block cursor",
           t.wait_for_screen(lambda s: s.line(22).lstrip().startswith("NORMAL") and s.cursor_style in BLOCK))
    report("and writes the preset in config.toml", 'keys.preset = "vim"' in open(t.config_file()).read())
    t.send(b"d")
    report("an operator waits for its motion, with an underline cursor", t.wait_for_screen(lambda s: s.cursor_style in UNDERLINE))
    t.send(b"dA!")
    report("dd deletes the line, and A types at the end of the next, with a bar cursor",
           t.wait_for_screen(lambda s: s.line(22).lstrip().startswith("INSERT") and "three!" in s.text() and "one two" not in s.text() and s.cursor_style in BAR))
    t.send(b"?\x1b")
    t.wait_for_screen(lambda s: "three!?" in s.text() and s.line(22).lstrip().startswith("NORMAL"))
    t.send(b"u")
    report("Escape goes back, and u undoes all that was typed", t.wait_for_screen(lambda s: "three" in s.text() and "three!" not in s.text()))
    t.send(b"u0vl")
    report("v selects with the cursor's character", t.wait_for_screen(lambda s: s.line(22).lstrip().startswith("VISUAL") and "one two" in s.text()))
    t.send(b"d.")
    report("d deletes it, and . deletes as much again", t.wait_for_screen(lambda s: "two" in s.text() and "one" not in s.text() and "e two" not in s.text()))
    t.send(b"ft")
    t.send(b"iw\x1b")
    report("f finds a character, and typing goes in before it", t.wait_for_screen(lambda s: "wtwo" in s.text() and s.line(22).lstrip().startswith("NORMAL")))
    t.send(b"xj0dfr")
    report("d with f deletes up to the character found", t.wait_for_screen(lambda s: "wtwo" not in s.text() and "ee" in s.text() and "three" not in s.text()))
    t.send(b"u")
    t.wait_for_screen(lambda s: "three" in s.text())
    t.send(b"yyp")
    report("yy and p copy the line below", t.wait_for_screen(lambda s: s.text().count("three") == 2))
    t.send(b"ciwfour\x1b")
    report("ciw changes the word", t.wait_for_screen(lambda s: "four" in s.text() and s.text().count("three") == 1 and s.line(22).lstrip().startswith("NORMAL")))
    t.send(b"gUU>>")
    report("gUU makes the line uppercase, and >> indents it", t.wait_for_screen(lambda s: "    FOUR" in s.text()))
    t.send(b"uuuu")
    t.wait_for_screen(lambda s: "FOUR" not in s.text() and s.text().count("three") == 1)
    t.send(b"ggqa")
    report("q records, which the status bar shows", t.wait_for_screen(lambda s: "recording @a" in s.line(22)))
    t.send(b"A.")
    t.wait_for_screen(lambda s: "INSERT" in s.line(22))
    t.send(b"\x1b")
    t.wait_for_screen(lambda s: "NORMAL" in s.line(22))
    t.send(b"q3@a")
    report("and @ plays what was typed, as often as the count", t.wait_for_screen(lambda s: "...." in s.text() and "recording" not in s.line(22)))
    t.send(b"maG`ax")
    report("a backtick goes to the mark set with m", t.wait_for_screen(lambda s: "..." in s.text() and "...." not in s.text()))
    mark = len(t.output)
    t.send(b'"+yy')
    report('"+yy puts the line on the clipboard', t.wait_for(b"\x1b]52;c;", start=mark))
    t.send(b"qbqqb~@bq@b")
    time.sleep(0.5)
    t.send(b"\x03")
    t.send(b"A#")
    report("Ctrl+C stops a macro that plays itself", t.wait_for_screen(lambda s: "INSERT" in s.line(22) and "#" in s.text()))
    t.send(b"\x1b")
    t.wait_for_screen(lambda s: "NORMAL" in s.line(22))
    t.send(b"uuuuuu")
    t.wait_for_screen(lambda s: "." not in s.line(2))
    t.send(b"gg")
    t.send(b"/th")
    report("/ takes a pattern under the status bar, and the match shows while it is typed",
           t.wait_for_screen(lambda s: s.line(23).startswith("/th") and s.cursor_style in BAR and (s.cursor() or (0, 0))[1] == 23 and s.is_reversed(s.line(3).index("three"), 3)))
    t.send(b"\x1b")
    report("Escape goes back to where the cursor was", t.wait_for_screen(lambda s: "/th" not in s.text() and s.cursor_style in BLOCK and (s.cursor() or (0, 0))[1] == 2))
    t.send(b"/e\r")
    report("Enter goes to the match, and all of them stay marked",
           t.wait_for_screen(lambda s: (s.cursor() or (0, 0))[1] == 3 and s.background_at(s.line(3).index("three") + 4, 3) != s.background_at(s.line(3).index("three"), 3)))
    t.send(b"/zzz\r")
    report("what is not found is said", t.wait_for_screen(lambda s: "Pattern not found: zzz" in s.line(23)))
    t.send(b"\x1b")
    report("Escape in Normal mode takes the marks and the message away",
           t.wait_for_screen(lambda s: "zzz" not in s.text() and s.background_at(s.line(3).index("three") + 4, 3) == s.background_at(s.line(3).index("three"), 3)))
    t.send(b"oth\x10")
    report("Ctrl+P completes a word while typing", t.wait_for_screen(lambda s: s.text().count("three") == 2 and "Word 1 of 1" in s.line(23)))
    t.send(b"\x15two\x0f")
    report("Ctrl+U deletes it, and Ctrl+O waits for one command", t.wait_for_screen(lambda s: s.text().count("three") == 1 and s.line(22).lstrip().startswith("(INSERT)") and s.cursor_style in BLOCK))
    t.send(b"0\x12")
    report("which runs, and Ctrl+R waits for a register", t.wait_for_screen(lambda s: s.line(22).lstrip().startswith("INSERT") and "^R" in s.line(22)))
    t.send(b"/")
    report("whose text it types", t.wait_for_screen(lambda s: "zzztwo" in s.text()))
    t.send(b"\x1b")
    t.wait_for_screen(lambda s: s.line(22).lstrip().startswith("NORMAL"))
    t.send(b"ugg")
    report("and one u takes back all of it", t.wait_for_screen(lambda s: "zzz" not in s.text()))
    t.wait_for_screen(lambda s: (s.cursor() or (0, 0))[1] == 2)
    t.send(b":b\t")
    report(": takes a command under the status bar, and Tab completes it, with the choices in the status bar's row",
           t.wait_for_screen(lambda s: s.line(23) == ":bdelete" and s.line(22).startswith(" bdelete  bnext  bNext  bprevious  buffer  buffers") and (s.cursor() or (0, 0)) == (8, 23)))
    report("where the one chosen stands out", t.wait_for_screen(lambda s: s.is_reversed(1, 22) != s.is_reversed(10, 22)))
    t.send(b"\x15nothing\r")
    report("what is no command is said", t.wait_for_screen(lambda s: "Not an editor command: nothing" in s.line(23) and s.line(22).lstrip().startswith("NORMAL")))
    t.send(b":colo default-d\t\r")
    report(":colorscheme changes the colors, and writes the setting",
           t.wait_for_screen(lambda s: s.line(23).strip() == "" and s.background_at(0, 22) not in (None, "default")) and 'default-dark' in open(t.config_file()).read())
    t.send(b":\x1b[A\x17default\r")
    t.wait_for_screen(lambda s: s.line(23).strip() == "" and s.is_reversed(0, 22))
    t.send(b":e b.txt\r")
    report(":e opens a file", t.wait_for_screen(lambda s: "b.txt" in s.line(22) and "three" not in s.text()))
    t.send(b":b workspace-\t\r")
    report("and :b goes back to the first by a part of its path", t.wait_for_screen(lambda s: "a.txt" in s.line(22) and "three" in s.text()))
    t.send(b":/thr/|zz\r")
    report("a pattern goes to a line, and the command after | runs", t.wait_for_screen(lambda s: "Not an editor command: zz" in s.line(23) and (s.cursor() or (0, 0))[1] == 3))
    t.send(b"V:")
    report(": over a selection starts with its lines", t.wait_for_screen(lambda s: s.line(23) == ":'<,'>"))
    t.send(b"\x151\r")
    report("and a number goes to that line", t.wait_for_screen(lambda s: s.line(23).strip() == "" and (s.cursor() or (0, 0))[1] == 2 and s.line(22).lstrip().startswith("NORMAL")))
    t.send(b":%s/t/T/gc\r")
    report(":s with c asks about the first match", t.wait_for_screen(lambda s: s.line(23) == "replace with T (y/n/a/q/l)?"))
    t.send(b"ya")
    report("and its answers replace", t.wait_for_screen(lambda s: s.line(23) == "3 substitutions on 3 lines" and "Two" in s.text() and "Three" in s.text()))
    copy = os.path.join(t.workspace, "copy.txt")
    t.send(b":w " + copy.encode() + b"|undo|set nonu\r")
    report(":w writes a copy, undo takes all of it back, and :set takes Vim's names",
           t.wait_for_screen(lambda s: "Three" not in s.text() and "three" in s.text() and "1 " not in s.line(2)[:12]) and "Three" in open(copy).read())
    t.send(b":set nu|ls\r")
    report(":ls lists the open files in the bottom panel", t.wait_for_screen(lambda s: '#h' in s.text() and '%a' in s.text() and '"b.txt"' in s.text()))
    t.send(b"\x0a")  # ctrl+j closes it
    t.wait_for_screen(lambda s: "#h" not in s.text())
    t.send(b"\x1bv")
    t.wait_for_screen(lambda s: "Vim Mode" in s.text())
    t.send(b"\x1b[A" * 5 + b"\r")
    report("View > Vim Mode turns it off again, and the command line goes", t.wait_for_screen(lambda s: "NORMAL" not in s.text() and "a.txt" in s.line(23) and s.cursor_style in BAR))
    t.send(b"x")
    report("and keys type", t.wait_for_screen(lambda s: "xtwo" in s.text() or "x two" in s.text()))
    report("Ctrl+Q asks about the unsaved changes, and Don't Save exits with 0", quit_discarding(t))

print("=== Vim mode without a file ===")
t = Termde(cols=80, rows=24, config='keys.preset = "vim"\n', setup={"c.txt": "from the line\n"})
if started(t, "Vim mode without a file"):
    t.send(b":e c\t")
    report("the command line takes keys with no file open", t.wait_for_screen(lambda s: s.line(23) == ":e c.txt" and "from the line" not in s.text() and s.cursor_style in BAR))
    t.send(b"\r")
    report("and opens one", t.wait_for_screen(lambda s: "from the line" in s.text() and s.line(22).lstrip().startswith("NORMAL")))
    t.send(b"\x11")
    report("Ctrl+Q exits with 0", t.wait_exit() == 0)

print("=== Vim mode: termde's commands ===")
t = Termde(cols=80, rows=24, config='keys.preset = "vim"\n', files={"a.txt": "one\ntwo\n"})
if started(t, "Vim mode: termde's commands"):
    t.wait_for_screen(lambda s: "two" in s.text() and "NORMAL" in s.line(22))
    t.send(b":Fi\t")
    report("Tab completes the names of termde's commands", t.wait_for_screen(lambda s: s.line(23) == ":File" and "File" in s.line(22) and "FileFinder" in s.line(22)))
    t.send(b" saveA\t")
    t.wait_for_screen(lambda s: s.line(23) == ":File saveAll")
    t.send(b"\t")
    report("and what follows them", t.wait_for_screen(lambda s: s.line(23) == ":File saveAs"))
    t.send(b"\r")
    report("one that asks opens its dialog", t.wait_for_screen(lambda s: "Save As" in s.text()))
    t.send(b"\x1b")
    t.wait_for_screen(lambda s: "Save As" not in s.text())
    t.send(b":Editor goToLine 2\r")
    report("arguments follow the name", t.wait_for_screen(lambda s: s.line(23).strip() == "" and " 2:1 " in s.line(22)))
    t.send(b":Settings\r")
    report("a name alone opens what it is for", t.wait_for_screen(lambda s: "editor.auto-indent" in s.text()))
    t.send(b"\x1b")
    t.wait_for_screen(lambda s: "editor.auto-indent" not in s.text())
    t.send(b":App quit\r")
    report(":App quit exits with 0", t.wait_exit() == 0)

print("=== Vim mode: quitting ===")
t = Termde(cols=80, rows=24, config='keys.preset = "vim"\n', files={"a.txt": "one\n", "b.txt": "two\n"})
if started(t, "Vim mode: quitting"):
    t.wait_for_screen(lambda s: "two" in s.text() and "NORMAL" in s.line(22))
    t.send(b"x:q\r")
    report(":q refuses to lose changes", t.wait_for_screen(lambda s: s.line(23).startswith("No write since last change")))
    t.send(b":wq\r")
    report(":wq saves the file and closes only it, with another one open",
           t.wait_for_screen(lambda s: "one" in s.text() and "b.txt" not in s.line(0) and "a.txt" in s.line(22)) and open(os.path.join(t.workspace, "b.txt")).read() == "wo\n")
    t.send(b"xZZ")
    report("ZZ saves the last one and exits with 0", t.wait_exit() == 0 and open(os.path.join(t.workspace, "a.txt")).read() == "ne\n")

t = Termde(cols=80, rows=24, config='keys.preset = "vim"\n', files={"a.txt": "one\n", "b.txt": "two\n"})
if started(t, "Vim mode: quitting all"):
    t.wait_for_screen(lambda s: "two" in s.text() and "NORMAL" in s.line(22))
    t.send(b"x:qa!\r")
    report(":qa! exits with 0 with several open, and loses the changes", t.wait_exit() == 0 and open(os.path.join(t.workspace, "b.txt")).read() == "two\n")

print("=== language servers ===")
DEMO_SERVER = """
import json, os, sys

def send(message):
    body = json.dumps(dict(message, jsonrpc="2.0")).encode()
    sys.stdout.buffer.write(b"Content-Length: %d\\r\\n\\r\\n" % len(body) + body)
    sys.stdout.buffer.flush()

while True:
    length = 0
    while (line := sys.stdin.buffer.readline().strip()):
        length = int(line.split(b":")[1]) if line.lower().startswith(b"content-length") else length
    if not length:
        break
    message = json.loads(sys.stdin.buffer.read(length))
    with open("received.log", "a") as log:
        log.write(json.dumps(message) + "\\n")
    if message["method"] == "initialize":
        send({"id": message["id"], "result": {"capabilities": {"textDocumentSync": 2}}})
        send({"method": "window/showMessage", "params": {"type": 2, "message": "demo server says hello"}})
    elif message["method"] == "shutdown":
        send({"id": message["id"], "result": None})
    elif message["method"] == "exit":
        sys.exit(0)
    elif message["method"].endswith("didChange") and "crash" in json.dumps(message):
        sys.exit(3)
"""


def received(t):
    path = os.path.join(t.workspace, "received.log")
    return [json.loads(line) for line in open(path)] if os.path.exists(path) else []


def wait_received(t, condition):
    deadline = time.monotonic() + 10
    while time.monotonic() < deadline:
        t.pump(0.05)
        try:
            if condition([message["method"].split("/")[-1] for message in received(t)]):
                return True
        except ValueError:
            pass  # A line is half written
    return False


t = Termde(cols=110, rows=30, files={"a.py": "one\n"}, setup={"server.py": DEMO_SERVER}, config=NO_SERVERS + """
[language-servers.demo]
name = "Demo"
command = "python3"
arguments = ["server.py"]
languages = ["python"]

[language-servers.absent]
name = "Absent"
command = "termde-no-such-server"
languages = ["python"]
install-hint = "make it yourself"
""")
if started(t, "language servers"):
    report("a server starts for a file of its language, and has it opened", wait_received(t, lambda m: m[:3] == ["initialize", "initialized", "didOpen"]))
    report("its messages are shown", t.wait_for_screen(lambda s: "demo server says hello" in s.text()))
    t.send(b"x")
    report("typing reaches it", wait_received(t, lambda m: "didChange" in m))
    t.send(b"\x10")
    t.wait_for_screen(lambda s: "Type a command" in s.text() or "Command Palette" in s.text())
    t.send(b"show language servers")
    t.wait_for_screen(lambda s: "Show Language Servers" in s.text())
    t.send(b"\r")
    report("the list says how each stands and how to install it", t.wait_for_screen(lambda s: "running in" in s.text() and "to install it: make it yourself" in s.text()))
    t.send(b"\x1b")
    t.wait_for_screen(lambda s: "running in" not in s.text())
    t.send(b"\x1b[200~crash\x1b[201~")
    report("one that crashes is started again with the text as it is", wait_received(t, lambda m: m.count("didOpen") == 2)
           and received(t)[-1]["params"]["textDocument"]["text"] == "xcrashone\n")
    t.write_config(NO_SERVERS + "[language-servers.demo]\nenabled = false\ncommand = \"python3\"\narguments = [\"server.py\"]\nlanguages = [\"python\"]\n")
    t.pump(1.0)
    report("Ctrl+Q asks about the unsaved changes, and Don't Save exits with 0", quit_discarding(t))
    left = subprocess.run(["pgrep", "-f", os.path.join(t.workspace, "server.py")], capture_output=True, text=True).stdout
    report("no server is left", left == "", left)

print("=== language servers: problems ===")
PROBLEM_SERVER = """
import json, sys

def send(message):
    body = json.dumps(dict(message, jsonrpc="2.0")).encode()
    sys.stdout.buffer.write(b"Content-Length: %d\\r\\n\\r\\n" % len(body) + body)
    sys.stdout.buffer.flush()

def check(uri, version, text):
    found = []
    for number, line in enumerate(text.split("\\n")):
        for word, severity in (("bad", 1), ("odd", 2)):
            if (at := line.find(word)) >= 0:
                found.append({"range": {"start": {"line": number, "character": at}, "end": {"line": number, "character": at + 3}},
                              "severity": severity, "message": f"{word} is not a name", "source": "demo"})
    send({"method": "textDocument/publishDiagnostics", "params": {"uri": uri, "version": version, "diagnostics": found}})

while True:
    length = 0
    while (line := sys.stdin.buffer.readline().strip()):
        length = int(line.split(b":")[1]) if line.lower().startswith(b"content-length") else length
    if not length:
        break
    message = json.loads(sys.stdin.buffer.read(length))
    if message["method"] == "initialize":
        send({"id": message["id"], "result": {"capabilities": {"textDocumentSync": 1}}})
    elif message["method"].endswith("didOpen"):
        check(message["params"]["textDocument"]["uri"], 1, message["params"]["textDocument"]["text"])
    elif message["method"].endswith("didChange"):
        check(message["params"]["textDocument"]["uri"], message["params"]["textDocument"]["version"], message["params"]["contentChanges"][-1]["text"])
    elif message["method"] == "shutdown":
        send({"id": message["id"], "result": None})
    elif message["method"] == "exit":
        sys.exit(0)
"""


def place_of(screen, text):
    """The column and row where a text first is on screen; None when it is not."""
    return next(((screen.line(row).index(text), row) for row in range(screen.rows) if text in screen.line(row)), None)


def underline_of(screen, text):
    place = place_of(screen, text)
    return place and screen.underline_at(*place)


PROBLEM_CONFIG = NO_SERVERS + """
[workbench]
colorscheme = "%s"

[language-servers.demo]
name = "Demo"
command = "python3"
arguments = ["server.py"]
languages = ["python"]
"""
PROBLEM_FILES = {"a.py": "fine = 1\n" * 40 + "x = bad\n", "b.py": "good = 1\n  odd = 2\n"}
t = Termde(cols=110, rows=30, files=PROBLEM_FILES, setup={"server.py": PROBLEM_SERVER}, config=PROBLEM_CONFIG % "default", env=TRUE_COLOR)
if started(t, "problems"):
    report("the status bar counts the errors and warnings of every file", t.wait_for_screen(lambda s: "\u25cf 1" in s.line(29) and "\u25b2 1" in s.line(29)))
    s = t.screen()
    report("a warning has a sign in the gutter and a yellow line under its text", s.line(place_of(s, "odd = 2")[1]).count("\u25b2") == 1 and underline_of(s, "odd = 2") == 3 and underline_of(s, "good") is None,
           f"{underline_of(s, 'odd = 2')}")
    t.send(b"\x1b[B")
    report("the status bar says the problem on the cursor's line", t.wait_for_screen(lambda s: "\u25b2 odd is not a name [demo]" in s.line(29)))
    t.send(b"\x1b[19~")
    report("F8 goes on to it", t.wait_for_screen(lambda s: "2:3" in s.line(29)))
    t.send(b"\x1b[19;2~")
    report("Shift+F8 goes back to the error in the other file", t.wait_for_screen(lambda s: "\u25cf bad is not a name [demo]" in s.line(29) and "41:5" in s.line(29) and underline_of(s, "bad") == 1), t.screen().text())
    t.send(b"\x0bm")
    report("Ctrl+K M lists the problems by file", t.wait_for_screen(lambda s: "Problems" in s.text() and "41:5  bad is not a name" in s.text() and "2:3  odd is not a name" in s.text() and "b.py (1)" in s.text()))
    t.send(b"\x1b[F\r")
    report("Enter opens one where it is", t.wait_for_screen(lambda s: "2:3" in s.line(29) and underline_of(s, "odd = 2") == 3))
    t.send(b"bad\r")
    report("typing moves a problem, finds others, and the list follows", t.wait_for_screen(lambda s: "\u25cf 2" in s.line(29) and "b.py (2)" in s.text() and "2:3  bad is" in s.text() and "3:3  odd is" in s.text()), t.screen().text())
    t.send(b"\x1a" * 4)
    report("and they go with the text", t.wait_for_screen(lambda s: "\u25cf 1" in s.line(29) and "b.py (1)" in s.text()), t.screen().text())
    t.send(b"\x0bi")
    report("Ctrl+K I shows the whole message", t.wait_for_screen(lambda s: "Warning (demo)" in s.text() and "[ Close ]" in s.text()))
    t.send(b"\r")
    t.wait_for_screen(lambda s: "[ Close ]" not in s.text())
    t.write_config(PROBLEM_CONFIG % "default-dark")
    report("another colorscheme's color is under the text already on screen", t.wait_for_screen(lambda s: underline_of(s, "odd = 2") == (0xdf, 0xa0, 0x6e)), f"{underline_of(t.screen(), 'odd = 2')}")
    report("no text blinks or hides in place of the colors", re.search(rb"\x1b\[(?:[0-9]+;)*(?:5|6|8)(?:;[0-9]+)*m", re.sub(rb"\x1b\[[34]8;[0-9;]*m", b"", bytes(t.output))) is None)
    t.send(b"\x11")
    report("Ctrl+Q exits with 0, every change undone", t.wait_exit() == 0)

t = Termde(cols=110, rows=30, files=PROBLEM_FILES, setup={"server.py": PROBLEM_SERVER}, config=PROBLEM_CONFIG % "default", env={"COLORTERM": None, "NO_COLOR": None})
if started(t, "problems with 256 colors"):
    report("without exact colors the line is in the text's color", t.wait_for_screen(lambda s: underline_of(s, "odd = 2") == "text") and b"[58" not in bytes(t.output))
    t.send(b"\x11")
    report("Ctrl+Q exits with 0", t.wait_exit() == 0)

print("=== language servers: completion ===")
COMPLETION_SERVER = """
import json, sys

NAMES = ["absolute", "append", "appendline"] + [f"name{number}" for number in range(20)]

def send(message):
    body = json.dumps(dict(message, jsonrpc="2.0")).encode()
    sys.stdout.buffer.write(b"Content-Length: %d\\r\\n\\r\\n" % len(body) + body)
    sys.stdout.buffer.flush()

while True:
    length = 0
    while (line := sys.stdin.buffer.readline().strip()):
        length = int(line.split(b":")[1]) if line.lower().startswith(b"content-length") else length
    if not length:
        break
    message = json.loads(sys.stdin.buffer.read(length))
    if message["method"] == "initialize":
        send({"id": message["id"], "result": {"capabilities": {"textDocumentSync": 1, "completionProvider": {"triggerCharacters": ["."], "resolveProvider": True}}}})
    elif message["method"] == "textDocument/completion":
        send({"id": message["id"], "result": [{"label": name, "kind": 3, "labelDetails": {"detail": "()", "description": "demo"}} for name in NAMES]})
    elif message["method"] == "completionItem/resolve":
        start = {"line": 0, "character": 0}
        send({"id": message["id"], "result": dict(message["params"], detail="def " + message["params"]["label"], documentation={"kind": "markdown", "value": "It is **good**."},
                                                  additionalTextEdits=[{"range": {"start": start, "end": start}, "newText": "import demo\\n"}])})
    elif message["method"] == "shutdown":
        send({"id": message["id"], "result": None})
    elif message["method"] == "exit":
        sys.exit(0)
"""


def completion_ready(t):
    """Whether the server answers: it starts with the file, and nothing on screen says when it is ready."""
    for _ in range(50):
        t.send(b"\x00")
        if t.wait_for_screen(lambda s: "absolute()" in s.text(), timeout=0.3):
            return True
    return False


# Vim's command line is under the status bar
for name, keys, leave, undo, bar in (("the standard keys", "standard", b"\x1b", b"\x1a", 29), ("Vim's keys", "vim", b"\x05", b"u", 28)):
    t = Termde(cols=110, rows=30, files={"a.py": "\n"}, setup={"server.py": COMPLETION_SERVER}, config=PROBLEM_CONFIG % "default" + f"\n[keys]\npreset = \"{keys}\"\n", env=TRUE_COLOR)
    if started(t, f"completion with {name}"):
        if keys == "vim":
            t.send(b"i")
        report(f"Ctrl+Space lists what the server has ({name})", completion_ready(t), t.screen().text())
        report("with which of how many it is", t.wait_for_screen(lambda s: "1/23" in s.text()))
        t.send(leave)
        report("its key closes the list and types nothing", t.wait_for_screen(lambda s: "absolute()" not in s.text() and "1:1" in s.line(bar)), t.screen().text())
        t.send(b"ap")
        report("typing opens it with what matches, under the word", t.wait_for_screen(lambda s: "append()" in s.text() and "appendline()" in s.text() and "absolute()" not in s.text()
                                                                                      and place_of(s, "append()")[0] == place_of(s, "ap")[0]), t.screen().text())
        report("and beside it what there is to read", t.wait_for_screen(lambda s: "def append" in s.text() and "It is good." in s.text()), t.screen().text())
        t.send(b"\x1b[B")
        t.wait_for_screen(lambda s: "def appendline" in s.text())
        t.send(b"\r")
        report("Down and Enter put another in, with its import", t.wait_for_screen(lambda s: "import demo" in s.text() and "appendline" in s.text() and "appendline()" not in s.text() and "2:11" in s.line(bar)), t.screen().text())
        t.send(b"\r")
        report("Enter without the list breaks the line", t.wait_for_screen(lambda s: "3:1" in s.line(bar)))
        t.send(b"name1")
        t.wait_for_screen(lambda s: "name1()" in s.text())
        t.send(b"\t")
        report("Tab accepts at once, and the import follows", t.wait_for_screen(lambda s: s.text().count("import demo") == 2 and "4:6" in s.line(bar)), t.screen().text())
        if keys == "vim":
            t.send(b"\x1b")
            t.wait_for_screen(lambda s: "NORMAL" in s.line(bar))
        t.send(undo)
        report("one undo takes both back", t.wait_for_screen(lambda s: s.text().count("import demo") == (1 if keys == "standard" else 0)), t.screen().text())
        t.send(b":q!\r" if keys == "vim" else b"\x1a" * 6 + b"\x11")
        report("and termde exits with 0", t.wait_exit() == 0, t.screen().text())

print("=== language servers: navigation ===")
NAVIGATION_SERVER = """
import json, sys

def send(message):
    body = json.dumps(dict(message, jsonrpc="2.0")).encode()
    sys.stdout.buffer.write(b"Content-Length: %d\\r\\n\\r\\n" % len(body) + body)
    sys.stdout.buffer.flush()

def span(line, start, end):
    return {"start": {"line": line, "character": start}, "end": {"line": line, "character": end}}

root = ""
while True:
    length = 0
    while (line := sys.stdin.buffer.readline().strip()):
        length = int(line.split(b":")[1]) if line.lower().startswith(b"content-length") else length
    if not length:
        break
    message = json.loads(sys.stdin.buffer.read(length))
    method, given = message.get("method", ""), message.get("params")
    a, b = root + "/a.py", root + "/lib.py"
    places = [{"uri": b, "range": span(1, 4, 10)}, {"uri": a, "range": span(1, 4, 10)}]
    if method == "initialize":
        root = given["rootUri"]
        able = {name + "Provider": True for name in ("hover", "definition", "references", "rename", "documentFormatting", "codeAction", "documentSymbol")}
        send({"id": message["id"], "result": {"capabilities": dict(able, textDocumentSync=1, signatureHelpProvider={"triggerCharacters": ["(", ","]}, executeCommandProvider={"commands": ["top"]})}})
    elif method == "exit":
        sys.exit(0)
    elif "id" in message and method:
        result = None
        if method.endswith("hover"):
            result = {"contents": {"kind": "markdown", "value": "```python\\ndef helper(a, b)\\n```\\nIt **helps**."}}
        elif method.endswith("definition"):
            result = places[0]
        elif method.endswith("references"):
            result = places
        elif method.endswith("rename"):
            result = {"changes": {place["uri"]: [{"range": place["range"], "newText": given["newName"]}] for place in places}}
        elif method.endswith("formatting"):
            result = [{"range": span(0, 1, 3), "newText": " "}]
        elif method.endswith("signatureHelp"):
            result = {"signatures": [{"label": "helper(a, b)", "parameters": [{"label": "a"}, {"label": "b"}]}], "activeParameter": 0}
        elif method.endswith("codeAction"):
            result = [{"title": "Add a line on top", "kind": "quickfix", "command": {"title": "", "command": "top"}}]
        elif method.endswith("documentSymbol"):
            result = [{"name": "one", "kind": 13, "range": span(0, 0, 3), "selectionRange": span(0, 0, 3)}, {"name": "last", "kind": 12, "range": span(2, 0, 4), "selectionRange": span(2, 0, 4)}]
        elif method.endswith("executeCommand"):
            send({"id": "edit", "method": "workspace/applyEdit", "params": {"edit": {"changes": {a: [{"range": span(0, 0, 0), "newText": "# top\\n"}]}}}})
        send({"id": message["id"], "result": result})
"""


def answers(t, keys, condition):
    """Whether keys show something the server knows, sent again until it is ready."""
    for _ in range(50):
        t.send(keys)
        if t.wait_for_screen(condition, timeout=0.3):
            return True
    return False


# Vim's Ctrl+O goes back to where gd left from
for name, keys, bar, hover, define, back, references, outline, undo in (
        ("the standard keys", "standard", 29, b"\x0bh", b"\x1b[24~", b"\x0bb", b"\x1b[24;2~", b"\x0bo", b"\x1a"),
        ("Vim's keys", "vim", 28, b"K", b"gd", b"\x0f", b"gr", b"gO", b"u")):
    t = Termde(cols=110, rows=30, files={"a.py": "x  = 1\ny = helper(1, 2)\nlast = 3\n"}, setup={"server.py": NAVIGATION_SERVER, "lib.py": "# lib\ndef helper(a, b):\n    pass\n"},
               config=PROBLEM_CONFIG % "default" + f"\n[keys]\npreset = \"{keys}\"\n", env=TRUE_COLOR)
    if started(t, f"navigation with {name}"):
        t.send(b"\x1b[B" + b"\x1b[C" * 5)
        t.wait_for_screen(lambda s: "2:6" in s.line(bar))
        report(f"what a name means shows over it, or under it where there is no room ({name})", answers(t, hover, lambda s: "def helper(a, b)" in s.text() and "It helps." in s.text()), t.screen().text())
        t.send(b"\x1b")
        report("Escape closes it", t.wait_for_screen(lambda s: "It helps." not in s.text() and "2:6" in s.line(bar)))
        t.send(define)
        report("the definition opens, in its file", t.wait_for_screen(lambda s: "# lib" in s.text() and "2:5" in s.line(bar)), t.screen().text())
        t.send(back)
        report("and one key goes back", t.wait_for_screen(lambda s: "y = helper(1, 2)" in s.text() and "2:6" in s.line(bar)), t.screen().text())
        t.send(references)
        report("the references are listed, with the code around the one selected", t.wait_for_screen(lambda s: "References (2)" in s.text() and "lib.py:2" in s.text() and "a.py:2" in s.text() and "3     pass" in s.text()), t.screen().text())
        t.send(b"\x1b")
        t.wait_for_screen(lambda s: "References (2)" not in s.text())
        t.send(b"\x1bOQ")  # f2
        report("F2 asks for a new name", t.wait_for_screen(lambda s: "The new name of helper" in s.text()), t.screen().text())
        t.send(b"s\r")
        report("and puts it in both files, unsaved", t.wait_for_screen(lambda s: "y = helpers(1, 2)" in s.text() and "lib.py \u25cf" in s.line(1) and "a.py \u25cf" in s.line(1)), t.screen().text())
        t.send(b"\x0bf")
        report("Ctrl+K F formats the file", t.wait_for_screen(lambda s: "x = 1" in s.text()), t.screen().text())
        t.send(b"\x0ba")
        t.wait_for_screen(lambda s: "Add a line on top" in s.text() and "quick fix" in s.text())
        t.send(b"\r")
        report("Ctrl+K A lists actions, and one the server does itself changes the text", t.wait_for_screen(lambda s: "# top" in s.text() and "Code Actions" not in s.text()), t.screen().text())
        t.send(undo)
        t.wait_for_screen(lambda s: "# top" not in s.text())
        t.send(outline)
        t.wait_for_screen(lambda s: "Outline" in s.text() and "function" in s.text())
        t.send(b"last\r")
        report("the outline goes to what the file declares", t.wait_for_screen(lambda s: "3:1" in s.line(bar) and "function" not in s.text()), t.screen().text())
        t.send(b"i" if keys == "vim" else b"")
        t.send(b"helper(")
        report("typing a call shows its parameters over it, the first marked", t.wait_for_screen(lambda s: "\u2502 helper(a, b) \u2502" in s.text()), t.screen().text())
        t.send(b"\x1b")
        report("Escape closes them", t.wait_for_screen(lambda s: "helper(a, b)" not in s.text()), t.screen().text())
        t.send(b"\x1bc")
        report("the Code menu has all of it, with its keys", t.wait_for_screen(lambda s: "Go to Definition" in s.text() and "Rename..." in s.text() and "Show Parameters" in s.text()), t.screen().text())
        t.send(b"\x1b")
        t.wait_for_screen(lambda s: "Go to Definition" not in s.text())
        if keys == "vim":
            t.send(b":qa!\r")
        report("and termde exits with 0, the files as they were", (t.wait_exit() == 0 if keys == "vim" else quit_discarding(t)) and open(os.path.join(t.workspace, "a.py")).read().startswith("x  = 1"), t.screen().text())

print("=== language servers: the colors of names ===")
COLOR_SERVER = """
import json, sys

def send(message):
    body = json.dumps(dict(message, jsonrpc="2.0")).encode()
    sys.stdout.buffer.write(b"Content-Length: %d\\r\\n\\r\\n" % len(body) + body)
    sys.stdout.buffer.flush()

while True:
    length = 0
    while (line := sys.stdin.buffer.readline().strip()):
        length = int(line.split(b":")[1]) if line.lower().startswith(b"content-length") else length
    if not length:
        break
    message = json.loads(sys.stdin.buffer.read(length))
    if message["method"] == "initialize":
        send({"id": message["id"], "result": {"capabilities": {"textDocumentSync": 1, "semanticTokensProvider": {"legend": {"tokenTypes": ["class"], "tokenModifiers": []}, "full": True}}}})
    elif message["method"] == "textDocument/didOpen":
        text = message["params"]["textDocument"]["text"]
    elif message["method"] == "textDocument/didChange":
        text = message["params"]["contentChanges"][-1]["text"]
    elif message["method"] == "textDocument/semanticTokens/full":
        send({"id": message["id"], "result": {"data": [number for line in range(text.count("\\n")) for number in (1 if line else 0, 0, 5, 0, 0)]}})
    elif message["method"] == "shutdown":
        send({"id": message["id"], "result": None})
    elif message["method"] == "exit":
        sys.exit(0)
"""


def colors_of(screen, text):
    """The colors of a text where it first is on screen, one for each character; None when it is not."""
    place = place_of(screen, text)
    return place and [screen.color(place[0] + index, place[1]) for index in range(len(text))]


t = Termde(cols=110, rows=30, files={"a.py": "thing = 1\n"}, setup={"server.py": COLOR_SERVER}, config=PROBLEM_CONFIG % "default")
if started(t, "colors of names"):
    report("a name has the color of what the server says it is", t.wait_for_screen(lambda s: colors_of(s, "thing") == [CYAN] * 5 and colors_of(s, "1")[0] != CYAN), f"{colors_of(t.screen(), 'thing')}")
    t.send(b"\x1b[B" + b"other = 2\r")
    report("and so has one typed since", t.wait_for_screen(lambda s: colors_of(s, "other") == [CYAN] * 5 and colors_of(s, "thing") == [CYAN] * 5), t.screen().text())
    t.write_config("[editor]\nsemantic-colors = false\n" + PROBLEM_CONFIG % "default")
    report("the setting takes the colors away", t.wait_for_screen(lambda s: colors_of(s, "thing") not in (None, [CYAN] * 5) and colors_of(s, "other") != [CYAN] * 5), t.screen().text())
    t.write_config(PROBLEM_CONFIG % "default")
    report("and brings them back", t.wait_for_screen(lambda s: colors_of(s, "thing") == [CYAN] * 5))
    report("Ctrl+Q asks about the unsaved changes, and Don't Save exits with 0", quit_discarding(t))

if shutil.which("clangd"):
    print("=== language servers: C with clangd ===")
    t = Termde(cols=110, rows=30, files={"lib.c": "int lib(void) { return 1; }\n"}, setup={"lib.h": "int lib(void);\n"})
    if started(t, "C"):
        t.send(b"\x10")
        t.wait_for_screen(lambda s: "Command Palette" in s.text() or "Type a command" in s.text())
        t.send(b"switch between header")
        t.wait_for_screen(lambda s: "Switch Between Header and Source" in s.text())
        t.send(b"\r")
        report("clangd, known without any configuration, opens a source's header", t.wait_for_screen(lambda s: "int lib(void);" in s.text() and "return 1" not in s.text(), timeout=20))
        t.send(b"\x11")
        report("Ctrl+Q exits with 0", t.wait_exit() == 0)

print("=== git: the branch, the changed files, and the changed lines ===")


def git(folder, *arguments):
    """Runs git in a folder as nobody in particular, without the user's configuration."""
    subprocess.run(["git", "-c", "user.name=Test", "-c", "user.email=test@example.com", *arguments], cwd=folder, check=True, capture_output=True,
                   env=dict(os.environ, GIT_CONFIG_GLOBAL="/dev/null", GIT_CONFIG_NOSYSTEM="1"))


def git_repository(files):
    """Makes a folder with a repository that has these files committed on the branch main."""
    folder = tempfile.mkdtemp(prefix="termde-workspace-")
    for name, text in files.items():
        os.makedirs(os.path.dirname(os.path.join(folder, name)), exist_ok=True)
        with open(os.path.join(folder, name), "w") as file:
            file.write(text)
    git(folder, "init", "-q", "-b", "main")
    git(folder, "add", ".")
    git(folder, "commit", "-qm", "one")
    return folder


def explorer_row(screen, name):
    """The text and the color of an Explorer's row, by the name in it; None when it is not shown."""
    for row in range(2, 20):
        text = screen.part(row, SIDE_PANEL, SIDE_PANEL_BORDER)
        if name in text:
            return text.strip(), screen.color(SIDE_PANEL + text.index(name), row)
    return None


REPOSITORY = git_repository({"a.txt": "one\ntwo\nthree\n", "src/b.txt": "b\n", "c.txt": "c\n"})
t = Termde(cols=100, rows=24, workspace=REPOSITORY, files={"new.txt": "new\n", "a.txt": "one\ntwo\nthree\n"})
if started(t, "git"):
    report("the branch is in the status bar, with * for the untracked file", t.wait_for_screen(lambda s: "⎇ main* │ a.txt" in s.line(23)), t.screen().line(23))
    report("the untracked file has its letter in the Explorer, the others none",
           t.wait_for_screen(lambda s: explorer_row(s, "new.txt") == ("new.txt" + " " * 19 + "U", GREEN) and explorer_row(s, "c.txt")[0] == "c.txt"), repr(t.screen().text()))
    t.pump(1)
    idle = len(t.output)
    with open(os.path.join(REPOSITORY, ".git", "touched"), "w"):
        pass
    t.pump(1)
    report("reading the repository again when nothing changed writes nothing", len(t.output) == idle, f"{len(t.output) - idle} bytes")
    t.send(b"x\x1b[B\r")
    report("a changed line is marked as it is typed, and a new one",
           t.wait_for_screen(lambda s: [s.at(EDITOR + 5, row) for row in range(2, 6)] == ["▎", " ", "▎", " "] or [s.at(EDITOR + 5, row) for row in range(2, 6)] == ["▎", "▎", "▎", " "]), repr(t.screen().text()))
    t.send(b"\x13")  # ctrl+s
    report("saved, the file has its letter", t.wait_for_screen(lambda s: (explorer_row(s, "a.txt") or "")[0].endswith("  M")), repr(t.screen().text()))
    git(REPOSITORY, "add", ".")
    git(REPOSITORY, "commit", "-qm", "two")
    report("a commit made outside takes the marks, the letters, and the * away",
           t.wait_for_screen(lambda s: "⎇ main │" in s.line(23) and all(s.at(EDITOR + 5, row) == " " for row in range(2, 6)) and explorer_row(s, "a.txt")[0] == "a.txt"), repr(t.screen().text()))
    git(REPOSITORY, "checkout", "-q", "-b", "feature/x")
    report("and another branch checked out is shown", t.wait_for_screen(lambda s: "⎇ feature/x │" in s.line(23)), t.screen().line(23))
    with open(os.path.join(REPOSITORY, "src", "b.txt"), "a") as file:
        file.write("more\n")
    t.send(b"\x1b[O\x1b[I")  # the terminal loses the focus, and has it again
    report("a file changed in a folder out of sight is found when the terminal has the focus again", t.wait_for_screen(lambda s: "⎇ feature/x* │" in s.line(23)), t.screen().line(23))
    t.write_config("[vcs]\nenabled = false\n")
    report("vcs.enabled = false takes it all away", t.wait_for_screen(lambda s: "⎇" not in s.line(23)))
    t.send(b"\x11")
    report("Ctrl+Q exits with 0", t.wait_exit() == 0)

REPOSITORY = git_repository({"a.txt": "one\n", ".termde/workspace.toml": 'name = "Git"\n'})
t = Termde(cols=100, rows=24, workspace=REPOSITORY, files={"a.txt": "two\n"})
if started(t, "git in a workspace"):
    t.wait_for_screen(lambda s: "┌─ Trust Workspace? ─" in s.text())
    t.pump(1)
    report("a workspace's repository is not read before it is trusted", "⎇" not in t.screen().line(23))
    t.send(b"\x1b")
    t.wait_for_screen(lambda s: "Trust Workspace?" not in s.text())
    t.pump(1)
    report("nor when it is not", "⎇" not in t.screen().line(23))
    t.send(b"\x10")
    t.wait_for_screen(lambda s: "> Type to find a command" in s.text())
    t.send(b"trust workspace")
    t.wait_for_screen(lambda s: "Trust Workspace" in s.text() and "trust workspace" in s.text())
    t.send(b"\r")
    report("trusting it shows the branch", t.wait_for_screen(lambda s: "⎇ main*" in s.line(23)), repr(t.screen().text()))
    t.send(b"\x11")
    report("Ctrl+Q exits with 0", t.wait_exit() == 0)

print("=== git: staging, comparing, and committing ===")


def git_says(folder, *arguments):
    """What a git command prints, without the user's configuration."""
    return subprocess.run(["git", *arguments], cwd=folder, check=True, capture_output=True, text=True,
                          env=dict(os.environ, GIT_CONFIG_GLOBAL="/dev/null", GIT_CONFIG_NOSYSTEM="1")).stdout


def source_control(screen):
    """The rows of the Source Control view, each without the spaces around and within it."""
    rows = [" ".join(screen.part(row, SIDE_PANEL, SIDE_PANEL_BORDER).split()) for row in range(1, 20)]
    return [row for row in rows[1:] if row] if rows[0] == "Source Control" else None


REPOSITORY = git_repository({"a.txt": "".join(f"line {n}\n" for n in range(1, 41)), "src/b.txt": "b\n"})
git(REPOSITORY, "config", "user.name", "Test")
git(REPOSITORY, "config", "user.email", "test@example.com")
with open(os.path.join(REPOSITORY, "a.txt"), "w") as file:
    file.write("".join("line twenty\n" if n == 20 else f"line {n}\n" for n in range(1, 41)))
t = Termde(cols=110, rows=30, workspace=REPOSITORY, files={"new.txt": "new\n"}, config=NO_SERVERS)
if started(t, "source control"):
    t.send(b"\x0bg")  # ctrl+k g
    report("Ctrl+K G lists the changed files, with their letters",
           t.wait_for_screen(lambda s: source_control(s) == ["▾ Changes (2)", "a.txt M", "new.txt U"]), repr(t.screen().text()))
    t.send(b"\x1b[B\x1b[B\r")  # down, down, enter
    report("Enter on a file shows how it changed, old lines above new ones in their colors, the focus there",
           t.wait_for_screen(lambda s: " a.txt (changes) ×" in s.line(1) and s.part(2, EDITOR).startswith("On disk, compared with what is staged: +1 -1")
                             and s.part(4, EDITOR) == "@@ -17,7 +17,7 @@" and s.part(8, EDITOR) == " 20     - line 20" and s.part(9, EDITOR) == "     20 + line twenty"
                             and s.color(EDITOR + 8, 8) == RED and s.color(EDITOR + 8, 9) == GREEN and s.color(SIDE_PANEL_BORDER, 5) == BRIGHT_BLACK), repr(t.screen().text()))
    t.send(b"t")
    report("t puts the versions beside each other",
           t.wait_for_screen(lambda s: re.fullmatch(r" 20 - line 20 +│ 20 \+ line twenty", s.part(8, EDITOR)) is not None), repr(t.screen().text()))
    t.send(b"n")
    report("n goes to the change", t.wait_for_screen(lambda s: "Change 1 of 1" in s.line(29)), t.screen().line(29))
    t.send(b"s")
    report("s stages the file shown", t.wait_for_screen(lambda s: source_control(s) == ["▾ Staged (1)", "a.txt M", "▾ Changes (1)", "new.txt U"]), repr(t.screen().text()))
    t.send(b"c")
    report("c asks for a title and a message",
           t.wait_for_screen(lambda s: "┌─ Commit on main ─" in s.text() and "1 file goes into the commit." in s.text() and "> What the commit does, in a line" in s.text()), repr(t.screen().text()))
    t.send(b"Spell twenty out\rBecause it\rreads better.")
    t.wait_for_screen(lambda s: "reads better." in s.text())
    t.send(b"\x13")  # ctrl+s
    report("Ctrl+S commits what is staged, and leaves the rest",
           t.wait_for_screen(lambda s: source_control(s) == ["▾ Changes (1)", "new.txt U"] and "Committed Spell twenty out" in s.line(29)), repr(t.screen().text()))
    report("the commit has the title, an empty line, and the message",
           git_says(REPOSITORY, "log", "-1", "--format=%B").strip() == "Spell twenty out\n\nBecause it\nreads better." and git_says(REPOSITORY, "show", "--name-only", "--format=") == "a.txt\n")

    # A hook that refuses, in a folder that is not a trusted workspace
    HOOK = os.path.join(REPOSITORY, ".git", "hooks", "pre-commit")
    os.makedirs(os.path.dirname(HOOK), exist_ok=True)
    with open(HOOK, "w") as file:
        file.write("#!/bin/sh\nprintf '\\033[31mnew.txt is not welcome\\033[0m\\n'\necho 'Take it out.' >&2\nexit 1\n")
    os.chmod(HOOK, 0o755)
    t.send(b"\x0bg")
    t.wait_for_screen(lambda s: s.color(SIDE_PANEL_BORDER, 5) == CYAN)
    t.send(b"c")
    report("with nothing staged, all can be", t.wait_for_screen(lambda s: "[ Stage All and Commit ]" in s.text()), repr(t.screen().text()))
    t.send(b"\r")
    t.wait_for_screen(lambda s: "┌─ Commit on main ─" in s.text())
    t.send(b"Add new.txt")
    t.wait_for_screen(lambda s: "> Add new.txt" in s.text())
    t.send(b"\x13")
    report("the repository's own hook is asked about before it runs",
           t.wait_for_screen(lambda s: "Run the Repository's Programs?" in s.text() and "pre-commit" in s.text()), repr(t.screen().text()))
    t.send(b"\x1b[D\r")  # left, enter
    report("what the hook printed is shown when it refuses, without its colors",
           t.wait_for_screen(lambda s: " Git Output ×" in s.line(1) and s.part(2, EDITOR, EDITOR + 25).rstrip() == "new.txt is not welcome" and s.part(3, EDITOR, EDITOR + 25).rstrip() == "Take it out."), repr(t.screen().text()))
    os.remove(HOOK)
    t.send(b"c")
    report("what was typed is there the next time", t.wait_for_screen(lambda s: "┌─ Commit on main ─" in s.text() and "> Add new.txt" in s.text()), repr(t.screen().text()))
    t.send(b"\x13")
    report("and is committed", t.wait_for_screen(lambda s: source_control(s) == ["No changes"]), repr(t.screen().text()))

    t.send(b"\x1bs\x1b[B\r")  # alt+s, down, enter
    report("the VCS menu amends the last commit, beginning with its message",
           t.wait_for_screen(lambda s: "┌─ Amend Last Commit on main ─" in s.text() and "> Add new.txt" in s.text() and "Only the message changes" in s.text()), repr(t.screen().text()))
    t.send(b"\x1b[F, a file\t\t\r")  # end, text, tab, tab, enter
    report("the button commits, in its place",
           t.wait_for_screen(lambda s: "Amended Add new.txt, a file" in s.line(29)) and git_says(REPOSITORY, "log", "--format=%s") == "Add new.txt, a file\nSpell twenty out\none\n", repr(t.screen().text()))

    with open(os.path.join(REPOSITORY, "src", "b.txt"), "w") as file:
        file.write("other\n")
    t.send(b"\x1b[O\x1b[I")  # the terminal loses the focus, and has it again
    t.wait_for_screen(lambda s: source_control(s) == ["▾ Changes (1)", "b.txt src M"])
    t.send(b"\x1b[B\x1b[B\x1b[3~")  # down, down, delete
    report("discarding says that it cannot be undone", t.wait_for_screen(lambda s: "Discard the changes to src/b.txt?" in s.text() and "is lost, and this cannot" in s.text()), repr(t.screen().text()))
    t.send(b"\x1b[D\r")
    report("and puts the file back", t.wait_for_screen(lambda s: source_control(s) == ["No changes"]) and open(os.path.join(REPOSITORY, "src", "b.txt")).read() == "b\n", repr(t.screen().text()))
    t.send(b"\x11")
    report("Ctrl+Q exits with 0", t.wait_exit() == 0)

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

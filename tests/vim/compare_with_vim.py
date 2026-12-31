#!/usr/bin/env python3
"""
compare_with_vim.py
Author: Eric Hooks, 2026
Purpose: Checks the Vim compatibility suite against Vim itself: runs every case of
VimCompatibilityTests (a text with its cursor, the keys typed, and the text and cursor they
leave) in the vim that is installed, and prints those where Vim leaves something else. The
suite's expected results are only right when Vim agrees, so run it after adding cases:

    python3 tests/vim/compare_with_vim.py

Vim runs without the user's configuration, with 'autoindent' on and 'joinspaces' off, and changes no file outside
a temporary folder.
"""

import concurrent.futures
import json
import pathlib
import re
import subprocess
import sys
import tempfile

# Where the cases are, from the repository's root
SUITE = pathlib.Path("tests/Termde.Core.Tests/Vim/VimCompatibilityTests.cs")

# A case: three C# strings
CASE = re.compile(r'\[InlineData\("((?:[^"\\]|\\.)*)", "((?:[^"\\]|\\.)*)", "((?:[^"\\]|\\.)*)"\)\]')

# How many cases one Vim runs
PART = 100

# Runs each case in a buffer of its own, whose text undo cannot take away, and writes what is left
SCRIPT = r"""
set nocompatible encoding=utf-8 autoindent backspace=indent,eol,start whichwrap=b,s tabstop=4 shiftwidth=4 expandtab nojoinspaces noswapfile nomore
" An error ends a loop in a script, but not one in a function
function Run()
let results = []
for case in json_decode(join(readfile('cases.json'), ''))
  enew!
  set undolevels=-1
  call setline(1, case.lines)
  set undolevels=1000
  normal! ggm'
  call setcursorcharpos(case.line, case.column)
  call setcharsearch(#{char: ''})
  " A search without a match, only to forget the last one's offset
  silent! execute "normal! /\\%^\\%$x/\<CR>"
  let @/ = ''
  clearjumps
  for name in split('abcdefghijklmnopqrstuvwxyz0123456789-"', '\zs')
    call setreg(name, [])
  endfor
  call feedkeys(eval(case.keys), 'xt')
  call add(results, #{lines: getline(1, '$'), line: line('.'), column: charcol('.')})
endfor
call writefile([json_encode(results)], 'results.json')
endfunction
call Run()
qall!
"""


def unescape(text: str) -> str:
    """Reads the escapes of a C# string that the suite uses."""
    return re.sub(r"\\(.)", lambda match: {"n": "\n", "t": "\t"}.get(match[1], match[1]), text)


def place(marked: str) -> tuple[list[str], int, int]:
    """Splits a text with its cursor marked by a bar into lines, and the cursor's line and column in characters, from 1."""
    before = marked[: marked.index("|")]
    return marked.replace("|", "", 1).split("\n"), before.count("\n") + 1, len(before) - before.rfind("\n")


def ask(cases: list[tuple[str, ...]]) -> list[dict]:
    """Runs cases in a Vim, one after another, and returns the lines, the line, and the column each leaves."""
    with tempfile.TemporaryDirectory(prefix="termde-vim-") as folder:
        root = pathlib.Path(folder)
        asked = []
        for text, keys, _ in cases:
            lines, line, column = place(text)
            escaped = keys.replace("\\", "\\\\").replace('"', '\\"')
            asked.append({"lines": lines, "line": line, "column": column, "keys": '"' + re.sub(r"<([^>]+)>", r"\\<\1>", escaped) + '"'})

        (root / "cases.json").write_text(json.dumps(asked), encoding="utf-8")
        (root / "run.vim").write_text(SCRIPT, encoding="utf-8")
        subprocess.run(["vim", "-u", "NONE", "-i", "NONE", "-n", "--not-a-term", "-S", "run.vim"], cwd=root, timeout=60, check=False, stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        return json.loads((root / "results.json").read_text(encoding="utf-8"))


def main() -> int:
    """Runs the cases and prints the differences; returns the exit code."""
    cases = [tuple(unescape(part) for part in match) for match in CASE.findall(SUITE.read_text(encoding="utf-8"))]

    # Vim waits a moment after some of its messages, so several run at once
    parts = [cases[start : start + PART] for start in range(0, len(cases), PART)]
    with concurrent.futures.ThreadPoolExecutor(max_workers=8) as pool:
        results = [result for part in pool.map(ask, parts) for result in part]

    different = 0
    for (text, keys, expected), result in zip(cases, results, strict=True):
        lines = result["lines"]
        row, at = result["line"] - 1, result["column"] - 1
        lines[row] = lines[row][:at] + "|" + lines[row][at:]
        if (actual := "\n".join(lines)) != expected:
            different += 1
            print(f"{text!r} {keys}\n  suite: {expected!r}\n  vim:   {actual!r}")

    print(f"{len(cases)} cases, {different} different in Vim")
    return 1 if different or not cases else 0


if __name__ == "__main__":
    sys.exit(main())

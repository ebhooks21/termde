# 0054: Indenting lines again flattened files it knew nothing about

- **Date:** 2026-12-30
- **Status:** Resolved
- **Found in:** Phase 7, `vim-operators-text-objects`

## Context
Vim's `=` indents lines again. The first version asked, for each line, what Enter would indent a new line to after the one above it (`Editor.NewLineIndentation`).

## Symptoms
In a Makefile, `=` took the tab from a target's commands, which breaks the file:

```
Expected: "a: b\n\tcc a"
Actual:   "a: b\ncc a"
```

In C#, run over termde's own source, it moved hundreds of lines in some files: comments whose first line was not lined up as Enter would, `case` labels, `?` and `:` on lines of their own, chained calls, and the one line after an `if` without braces.

## Cause
Enter only suggests where to start typing, so it may guess, and most languages' `language-configuration.json` have no `indentationRules`. No rules meant "as the line above", which is a wrong answer for text that is there already. Nor does Enter need to know about a statement that goes on over lines.

## Resolution
`Editor.ReindentLines` has its own rules, and changes nothing without any: for languages whose configuration has patterns, and for those like C, which get patterns of termde's. `folding.offSide` in the configuration marks the languages where indentation has a meaning, which are left alone. The insides of comments and continued statements move with their first line. Over termde's source it now changes a few lines in 7 files.

## References
- `src/Termde.Core/Editors/Editor.Indenting.cs`, `tests/Termde.Core.Tests/Editors/LanguageTypingTests.cs`
- [docs/editor.md](../docs/editor.md), "Indenting lines again"

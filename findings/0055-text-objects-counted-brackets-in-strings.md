# 0055: Text objects counted brackets in strings just typed

- **Date:** 2026-12-30
- **Status:** Resolved
- **Found in:** Phase 7, `vim-operators-text-objects`

## Context
`di(` and the like use the brackets around the cursor, passing over those in strings and comments (`Editor.FindEnclosingBrackets`).

## Symptoms
In a line not yet highlighted, `f(")", |b)` had no brackets around the cursor, and `f("a (b| c d")` had the wrong ones:

```
Expected: "\")\", b"
Actual:   null
```

## Cause
A line that is not highlighted counts as code (`Editor.IsCode`), so that marking the matching bracket never waits. An edit takes the highlighting of its line away until it is drawn, and keys typed quickly run before that.

## Resolution
`FindEnclosingBrackets` highlights the cursor's line first, as typing a quote does. Other lines are still taken as they are, so a large file does not make the key wait.

## References
- `src/Termde.Core/Editors/Editor.Brackets.cs`, `tests/Termde.Core.Tests/Editors/LanguageTypingTests.cs`
- [docs/syntax-highlighting.md](../docs/syntax-highlighting.md), "Matching brackets"

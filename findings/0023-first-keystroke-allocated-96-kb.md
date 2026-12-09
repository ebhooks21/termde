# 0023: A buffer's first typed character allocated 96 KB

- **Date:** 2026-12-09
- **Status:** Resolved
- **Found in:** Phase 2, `text-buffer`

## Context
Running the first text buffer benchmarks (`benchmarks/Termde.Benchmarks`) on a 100 MB text. Each benchmark edit starts a new buffer from the same snapshot, so it measures a buffer's first edit. The numbers below were measured in process; the benchmarks now run out of process, with about the same results (`docs/text.md`).

## Symptoms
Inserting one character took 12.8 µs and allocated 102,090 bytes, while deleting a whole line took 3.4 µs and allocated 3,904 bytes:

| Method | Mean | Allocated |
|---|---|---|
| InsertCharacter | 12,836 ns | 102,090 B |
| DeleteLine | 3,439 ns | 3,904 B |

## Cause
Typed text is appended to a chunk that never grows, so pieces of older snapshots can be read on other threads while typing goes on. That chunk was always made at its full size: 16K characters (32 KB) and room for as many line break positions (64 KB), because every character could be a line break. Every buffer paid that on its first keystroke, so a hundred files open with one edit each would hold about 10 MB for a few characters.

## Resolution
A buffer's first typing chunk holds 1K characters, and each one after that twice as many as the last, up to 16K (`TextChunk.FirstAppendCapacity`, `MaxAppendCapacity`, and `TextBuffer.AppendTyped`). Chunks still never grow, so readers are unaffected. Inserting a character now takes 3.9 µs and allocates 9,938 bytes, most of it the 6 KB first chunk; later keystrokes in the same buffer allocate only the tree's new nodes and the change.

## References
- `docs/text.md`, "How text is stored" and "Performance"

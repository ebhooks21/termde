# 0048: A language's first lines ran out of time on a busy machine

- **Date:** 2026-12-30
- **Status:** Resolved
- **Found in:** Phase 6, `syntax-highlighting`

## Context
`TextMateHighlighter` gives TextMateSharp half a second for each line, so a line that a grammar takes very long over does not hold the editor up. When the time is up, TextMateSharp returns the tokens it has and the state it was in.

## Symptoms
With every test suite and the pseudo-terminal checks running at once, `TextMateHighlighterTests.LanguagesAreDrawnInTheThemesTokens` failed once for C#: `public class Thing { }` had no span where `Thing` is. Alone, the test always passed.

## Cause
TextMateSharp compiles a grammar's regular expressions when a line first needs them, so the first line of a language also pays for compiling many of them. On a busy machine that took more than half a second. The rest of the line then had no spans. Worse, the state where it stopped was taken for the state the next line starts in, so every line below could have been colored wrongly until an edit above them.

TextMateSharp knows that it stopped (`StoppedEarly`), but its public result does not say so, and the tokens do not always tell: they can cover the whole line.

## Resolution
`TextMateHighlighter` times the call. A line that took the whole limit is tokenized once more, with four times the limit: by then most expressions are compiled. If that runs out too, the rest of the line is plain, and the next line starts in the state this one did. A line that finished just at the limit is only tokenized twice, with the same result.

`TextMateHighlighterTests.ALineThatTakesTooLongIsPlainWhereItStopped` covers it, with a limit that always runs out.

## References
- `docs/syntax-highlighting.md`, "In code"
- `findings/0049`, on the same compiling

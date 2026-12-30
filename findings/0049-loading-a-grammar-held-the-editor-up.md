# 0049: Loading a grammar held the editor up

- **Date:** 2026-12-30
- **Status:** Resolved
- **Found in:** Phase 6, `syntax-highlighting`

## Context
The first version of `SyntaxService` loaded a language's grammar on the editor loop when the first file of the language opened, and the editor's first frame then tokenized the lines in view.

## Symptoms
Measured on the build machine in a release build, the first file of a language kept the loop busy before its text was on screen, and no key was answered meanwhile:

| File | Loading the grammar | First 50 lines |
|---|---|---|
| `Workbench.cs` (C#) | 58 ms | 215 ms |
| `plan.md` (Markdown) | 319 ms | 552 ms |

## Cause
Reading the grammar's JSON is the smaller part. Most of the time goes into compiling the regular expressions the first lines need, which happens inside the first calls that tokenize. Markdown has the most, because its grammar includes those of the languages in its code blocks.

## Resolution
`TextMateGrammars.GetAsync` loads the grammar on another thread and has it tokenize the first 60 lines of the file there. Then it hands the grammar over on the loop, and `SyntaxService` gives the buffer its highlighter. Until then the text is plain, with the language's typing help already working. The first 50 lines then take the loop 25 ms for C# and 56 ms for Markdown.

TextMateSharp's registry is not made for several threads, so each language has one of its own, and a grammar is used by one thread at a time: the one that loads it, then the loop. `SyntaxServiceTests.ColorsArriveOnceTheGrammarIsLoaded` covers the hand-over, with an edit and a change of file type meanwhile.

## References
- `docs/syntax-highlighting.md`, "What is highlighted" and "In code"
- `findings/0048`, on the same compiling

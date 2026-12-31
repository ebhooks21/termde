# 0071: A server asked while it started never completed

- **Date:** 2026-12-31
- **Status:** Resolved
- **Found in:** Phase 9, `lsp-completion`

## Context
termde asks a language server for completions only when its answer to `initialize` says it has them. It is asked at every key, so the answer is read once and kept.

## Symptoms
The test with the real rust-analyzer waited a minute and got no completion, now and then. The same requests sent by a script were answered in a second.

## Cause
The file's servers were looked at while rust-analyzer was still starting. Its capabilities were empty then, which reads the same as a server without completion, and that was kept for as long as it ran. In termde, moving the cursor in a file just opened was enough.

## Resolution
What a server can do is read only once it runs. Anything later that keeps a part of `LspClient.Capabilities` must do the same.

## References
- `src/Termde.Lsp/LanguageServerService.Completion.cs` (`Session.Triggers`)
- `tests/Termde.Lsp.Tests/LanguageServerServiceTests.cs` (`AServerCompletes`)

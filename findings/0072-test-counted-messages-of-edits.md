# 0072: A test counted on two edits going in one message

- **Date:** 2026-12-31
- **Status:** Resolved
- **Found in:** Phase 9, `lsp-completion`

## Context
Edits made while others wait to be sent go to a language server in one message. `ARequestKeepsItsPlace` makes two edits and a request, fifty times, and checks their order.

## Symptoms
It failed once with all suites running at the same time: a second `textDocument/didChange` came where the first request was expected.

## Cause
The sending thread may take the first edit before the second is made. Both then go in messages of their own, in the right order, but the test expected exactly one message for the two.

## Resolution
The test counts the edits received before each request, in however many messages.

## References
- `tests/Termde.Lsp.Tests/LspClientTests.cs` (`ARequestKeepsItsPlace`)

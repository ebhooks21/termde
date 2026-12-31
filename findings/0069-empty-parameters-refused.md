# 0069: rust-analyzer was killed on exit, as it refused to shut down

- **Date:** 2026-12-31
- **Status:** Resolved
- **Found in:** Phase 9, `language-extensions`; the client came with `lsp-client-core`

## Context
The first test of the client with a real rust-analyzer. clangd and typescript-language-server had worked.

## Symptoms
rust-analyzer answered every question, but was killed two seconds after it was asked to shut down. A script that sent the same messages saw it end in 0.1 seconds.

## Cause
Without parameters, StreamJsonRpc's `InvokeWithCancellationAsync` and `NotifyAsync` send `"params":[]`. The protocol says parameters are left out then. Most servers do not look, but rust-analyzer answers `Failed to deserialize shutdown: invalid type: sequence, expected unit`. The client took that as a failure and never sent `exit`. The client's own test had allowed `[]`.

## Resolution
`LspConnection` sends everything with `InvokeWithParameterObjectAsync` and `NotifyWithParameterObjectAsync`, which leave `params` out for null, and the test expects that. A server that refuses `shutdown` is still sent `exit`.

## References
- `src/Termde.Lsp/LspConnection.cs`, `src/Termde.Lsp/LspClient.cs`
- `tests/Termde.Extensions.Languages.Tests/RealServerTests.cs`

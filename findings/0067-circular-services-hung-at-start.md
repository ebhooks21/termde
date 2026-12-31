# 0067: termde hung as it started, with services that needed each other

- **Date:** 2026-12-31
- **Status:** Resolved
- **Found in:** Phase 9, `lsp-client-core`

## Context
`LanguageServerRegistry` got the services that contribute language servers in its constructor, as other registries do.

## Symptoms
Building the services never ended, without an error or any work done. `ValidateOnBuild` found nothing wrong.

## Cause
The registry needed the extension host, which contributes for extensions; the File Finder extension needs the workspace, the workspace the configuration, and the configuration the registry. The container reports such a circle when it can see it, but services registered with a function (`services => services.GetRequiredService<...>()`) hide it, and making a singleton while it is being made waits for itself.

## Resolution
The registry takes a function that finds the contributors, and calls it when the servers are first needed, after everything is made. A service that the configuration needs must not ask for extensions in its constructor.

## References
- `src/Termde.Core/LanguageServers/LanguageServerRegistry.cs`
- `src/Termde.App/Hosting/TermdeHost.cs`, `AddLanguageServers`

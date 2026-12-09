# 0022: Spectre.Tui's `AnsiTerminal` flushes from its constructor

- **Date:** 2026-12-09
- **Status:** Resolved
- **Found in:** Phase 1, `frontend-boundary`

## Context
Writing `SessionTerminal`, the `AnsiTerminal` (Spectre.Tui 0.14.0) that writes frames through `TerminalSession`, and its `ITerminalMode`.

## Symptoms
The constructor of `AnsiTerminal` calls `Mode.OnAttach` and then `Flush()`, which calls the derived class's `Flush(string)` override before the derived constructor has run: the fields it writes through are still null. `Dispose` calls `Mode.OnDetach` and flushes again. Spectre.Tui's own modes write the alternate screen switch there, which `TerminalSession` already does (and undoes on every exit path, including signals and crashes).

## Cause
Calling a virtual member from a base class constructor; the mode's attach output has to go somewhere at once.

## Resolution
`SessionTerminal`'s mode writes nothing when attached or detached, and its `Flush(string)` ignores an empty buffer, so the constructor's flush never reaches the uninitialized fields (`src/Termde.Tui/Rendering/SessionTerminal.cs`). The base class also never sets its `ColorSystem` property from the capabilities (Spectre.Tui does not read it), so `SessionTerminal` sets it.

## References
- Spectre.Tui 0.14.0: `src/Spectre.Tui/Terminal/AnsiTerminal.cs`
- [CA2214: Do not call overridable methods in constructors](https://learn.microsoft.com/dotnet/fundamentals/code-analysis/quality-rules/ca2214)

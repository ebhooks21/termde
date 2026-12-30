# 0052: Replayed keys were resolved before the command ahead of them ran

- **Date:** 2026-12-30
- **Status:** Resolved
- **Found in:** Phase 7, `vim-mode-engine`; the resolver is from Phase 1, `keymap-system`

## Context
When a key sequence cannot continue, its longest bound beginning runs, and the keys after it are handled again (`docs/keymaps.md`, "Sequences"). Vim mode's bindings depend on the mode through context keys, and commands such as `i` change the mode.

## Symptoms
Found by reading the resolver against that. With `i` bound to a command that enters Insert mode, and a mapping of the user's that also starts with `i`, such as `i j`, pressing `i g` ran the command and then ran the binding of `g` for Normal mode, although `g` came after Insert mode had begun and should have been typed.

## Cause
`KeySequenceResolver` collected everything the keys led to in a list, and `KeyInput` ran it afterwards. The conditions of the replayed key's bindings were evaluated while the list was made, before the command ahead of it had run.

## Resolution
The resolver now gives each action as it is asked for, and `KeyInput` performs one before asking for the next, so a replayed key is resolved in the state the command before it left. `KeyInputTests.AReplayedKeyIsResolvedAfterTheCommandBeforeIt` covers it. It applies to commands that do their work at once, as those that change modes do; a command that waits for something does not hold the keys up.

## References
- `Termde.Core/Keymaps/KeySequenceResolver.cs`, `KeyInput.cs`
- [docs/keymaps.md](../docs/keymaps.md), "Sequences"

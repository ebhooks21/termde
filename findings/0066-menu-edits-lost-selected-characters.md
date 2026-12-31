# 0066: Copy and Cut from a menu left out characters selected in Visual mode

- **Date:** 2026-12-31
- **Status:** Resolved
- **Found in:** Phase 8, `ex-ide-commands`

## Context
The editor's own commands, such as Edit > Copy, work on Vim's Visual selections too: `Editor.CoverSelections` first makes an ordinary selection of the text they cover.

## Symptoms
With `one` selected by `ve`, Edit > Copy took only `o`, and lines selected by `V` came without their last two characters. A test of `:2,3Editor copy` showed it; the menu and the palette had it before. Every other edit covers its text in the same way.

## Cause
Covering the text and using it were separate changes. After the first, the editor said that it had changed, and Vim mode, which follows selections made elsewhere, made the new one a Visual selection again. That ends on its last character, so it is one shorter as an ordinary one, which is what the command then read. Copy also ended the selection mode, which took a second character.

## Resolution
Covering the text and the edit are one change: `Editor.Act` returns it, and each edit ends it when it is done. Copy only reads the text covered, and a Visual selection stays.

## References
- `src/Termde.Core/Editors/Editor.Visual.cs`, `src/Termde.Core/Editors/Editor.Clipboard.cs`
- `tests/Termde.Core.Tests/Vim/VimMenuEditsTests.cs`

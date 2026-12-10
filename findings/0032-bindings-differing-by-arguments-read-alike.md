# 0032: Bindings of one command that differ only in their arguments read alike in the key bindings report

- **Date:** 2026-12-10
- **Status:** Resolved
- **Found in:** Phase 3, `menu-bar`

## Context
`menu-bar` binds Alt with each menu's letter to one command, `menu.open`, with the menu as its argument (`alt+f` opens File, `alt+h` Help). `termde --list-keys` and the key bindings view (Ctrl+K Ctrl+S) list every binding in effect, from `KeymapReport`.

## Symptoms
The nine bindings showed as nine rows that differed only in their keys:

```
alt+b          menu.open                   Menu: Open Menu                                      default
alt+e          menu.open                   Menu: Open Menu                                      default
alt+f          menu.open                   Menu: Open Menu                                      default
```

Nothing said which menu each one opens. A user's own bindings with arguments, such as `ctrl+k e` running `iconBar.activate` with `args = { entry = "explorer" }`, read the same way.

## Cause
`KeymapReport.FormatLines` wrote each binding's keys, command id, the command's title, condition, and layer, but not its arguments. Until `menu-bar`, no default binding passed arguments, so the gap did not show.

## Resolution
The report writes a binding's arguments after its command's title, as an inline table in the configuration file's own notation (`Menu: Open Menu { menu = "file" }`; text in quotes, `true` and `false`, and numbers as they are), in `KeymapReport.FormatArguments` (`src/Termde.Core/Keymaps/KeymapReport.cs`). `KeymapTests.TheReportShowsArguments` checks text, numbers, and booleans, and `TermdeHostTests.StartingTheHostSetsTheDefaultKeyBindings` the default bindings as `--list-keys` prints them.

## References
- `docs/keymaps.md` ("Checking bindings") and `docs/workbench.md` ("Menu bar").

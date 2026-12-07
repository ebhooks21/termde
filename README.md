# termde
Terminal Based Generic IDE

termde is a keyboard-first IDE that runs in the terminal, with mouse support. It is planned to have a file and project tree, tabbed editing with syntax highlighting, an optional Vim mode with EX commands, language server support, git integration, build systems and run configurations, NuGet and NPM package managers, and an integrated terminal. Linux comes first, then Windows and macOS.

**Status:** early development, Phase 0 of the [plan](plan.md). The executable only reports its version so far.

## Requirements
- [.NET 10 SDK](https://dotnet.microsoft.com/download) (version 10.0.100 or later)

## Build, test, and run
```sh
dotnet build                                        # build everything (warnings fail the build)
dotnet test                                         # run all tests
dotnet run --project src/Termde.App                 # start termde
dotnet run --project src/Termde.App -- --version    # print the version
```

## Repository layout
| Path | Contents |
|---|---|
| `src/Termde.App` | The `termde` executable: entry point and wiring |
| `src/Termde.Core` | Headless editor engine; never references a user interface library |
| `src/Termde.Sdk` | Public contracts for plugins and frontends |
| `src/Termde.Tui` | Terminal frontend, rendering with Spectre.Tui (see [findings/0003](findings/0003-spectre-tui-spike-results.md)) |
| `tests/Termde.Core.Tests` | Unit tests for the core |
| `tests/Termde.Architecture.Tests` | Dependency rules between the assemblies |
| `spikes/` | Throwaway prototypes that answer design questions; not part of the solution ([spikes/README.md](spikes/README.md)) |
| `docs/` | User and developer guides, added as features are built |
| `findings/` | Errors and issues found during development, and how they were resolved |
| `plan.md` | Design, rules, development phases, and decisions |

## Conventions
- **Code style:** `.editorconfig` and `Directory.Build.props` enforce the style during the build, where every warning is an error. Every public type and member must have a documentation comment.
- **Comments:** every file starts with the header block described in the Rules section of [plan.md](plan.md), and multi-line comments use `/** */`.
- **Packages:** versions are set only in `Directory.Packages.props`.
- **Tests:** xUnit v3 on Microsoft.Testing.Platform (selected in `global.json`).
- **Workflow:** one branch per feature, named with hyphens. CI builds and tests on Linux and Windows for every pull request.

# 0002: `dotnet test` fails with xUnit v3 4.x under the VSTest runner

- **Date:** 2026-12-06
- **Status:** Resolved
- **Found in:** Phase 0, `project-scaffolding`

## Context
The test projects were first set up the traditional way: `xunit.v3` 4.0.4 plus `Microsoft.NET.Test.Sdk` and `xunit.runner.visualstudio`, which run tests through VSTest. The SDK is .NET 10 (10.0.404).

## Symptoms
The build succeeded, but `dotnet test` failed for every test project:

```
Microsoft.Testing.Platform.MSBuild.targets(395,5): error : Testing with VSTest target is no longer supported by Microsoft.Testing.Platform on .NET 10 SDK and later. If you use dotnet test, you should opt-in to the new dotnet test experience. For more information, see https://aka.ms/dotnet-test-mtp-error
```

## Cause
xUnit v3 4.x test projects are built on Microsoft.Testing.Platform. On the .NET 10 SDK, `dotnet test` only runs such projects in its Microsoft.Testing.Platform mode, which must be selected in `global.json`; the default VSTest mode is refused.

## Resolution
- `global.json` selects the runner: `"test": { "runner": "Microsoft.Testing.Platform" }`.
- `Microsoft.NET.Test.Sdk` and `xunit.runner.visualstudio` were removed from `Directory.Packages.props` and `tests/Directory.Build.props`; they are only needed for VSTest. Test projects now reference `xunit.v3` alone.

Note for later: IDE test explorers need Microsoft.Testing.Platform support to run these tests.

## References
- https://aka.ms/dotnet-test-mtp-error
- [Testing with dotnet test](https://learn.microsoft.com/dotnet/core/testing/unit-testing-with-dotnet-test)

# 0014: The .NET Generic Host adds about 90 ms to startup

- **Date:** 2026-12-08
- **Status:** Open (accepted for now; revisit in Phase 19 `performance-pass`)
- **Found in:** Phase 1, `application-host`

## Context
With the Generic Host in place, the pseudo-terminal check measured the time from launch to termde's first output. The Phase 0 spike, which has no host, drew its first output 65 to 80 ms after launch. The startup budget in Phase 19 is 300 ms.

## Symptoms
First output 160 to 200 ms after launch (Release build, Linux, 8 cores, idle machine). Timing each step from the process start time, with a temporary patch:

| Step | Time |
|---|---|
| .NET runtime start to `Main` (`termde --version` takes 33 ms in total) | about 30 ms |
| Parse the command line, open the log file | about 30 ms |
| `HostApplicationBuilder.Build()` | 85 to 105 ms |
| `IHost.Start()` (registering the signal handlers) | 13 to 17 ms |

Turning off the container validation (`ValidateOnBuild`, `ValidateScopes`) made no measurable difference. A ReadyToRun build (`dotnet publish -p:PublishReadyToRun=true`) brought the first output to 116 to 135 ms and the host build to about 55 ms.

## Cause
The Microsoft.Extensions packages (hosting, dependency injection, configuration, logging, options) come from NuGet as IL only, unlike the shared framework, which is precompiled. Building the host runs a lot of their code for the first time, so most of the time is JIT compilation.

## Resolution
Accepted for now: startup stays well inside the 300 ms budget, and the Generic Host is the plan's choice for dependency injection. Options for Phase 19's `performance-pass`, cheapest first:
- Ship ReadyToRun builds (already planned in `packaging-release`): about 55 ms saved.
- Draw a first frame before the host is built, so termde appears at once and the rest of startup happens behind it.
- Replace the Generic Host with the plain `Microsoft.Extensions.DependencyInjection` container and termde's own lifetime, which termde already mostly has (`TermdeHostLifetime`).

## References
- [ReadyToRun compilation](https://learn.microsoft.com/dotnet/core/deploying/ready-to-run)
- [findings/0003](0003-spectre-tui-spike-results.md): the spike's startup time

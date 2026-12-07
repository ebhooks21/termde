# 0010: `LibraryImport` rejects a struct with a `char` field (SYSLIB1051)

- **Date:** 2026-12-06
- **Status:** Resolved
- **Found in:** Phase 0, `spectre-tui-spike`

## Context
The spike declares `ReadConsoleInputW` with `LibraryImport` and an explicit-layout `InputRecord` struct whose `UnicodeChar` field (the UTF-16 character of a key event) was declared as `char`.

## Symptoms
```
Terminal/NativeMethods.cs(273,82): error SYSLIB1051: Runtime marshalling must be disabled in this project by applying the 'System.Runtime.CompilerServices.DisableRuntimeMarshallingAttribute' to the assembly to enable marshalling this type. The generated source will not handle marshalling of parameter 'buffer'.
```

## Cause
The `LibraryImport` source generator only passes structs through unchanged when they are blittable. `char` is not blittable under the default runtime marshalling rules (it could be ANSI or Unicode), so a struct containing one needs marshalling code that the generator does not write.

## Resolution
`UnicodeChar` is declared as `ushort` and cast to `char` where it is read (`spikes/SpectreTuiSpike/Terminal/NativeMethods.cs`, `Input/RawInputReader.cs`). The same applies to termde's Windows console code in Phase 15: use `ushort` (or disable runtime marshalling for the assembly) for character fields in native structs.

## References
- [SYSLIB1051](https://learn.microsoft.com/dotnet/fundamentals/syslib-diagnostics/syslib1051)
- [Blittable types](https://learn.microsoft.com/dotnet/framework/interop/blittable-and-non-blittable-types)

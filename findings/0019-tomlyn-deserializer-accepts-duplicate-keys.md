# 0019: Tomlyn's deserializer accepts keys and tables defined twice

- **Date:** 2026-12-09
- **Status:** Resolved
- **Found in:** Phase 1, `configuration-system`

## Context
The configuration reader needs the values of a TOML file with the line of each key. Tomlyn 2.11.1's `TomlSerializer.Deserialize<TomlTable>` with a `TomlMetadataStore` gives both, so it looked like the only call needed.

## Symptoms
A file the TOML specification forbids was read without an error, and the last value won:

```toml
[keys]
sequence-timeout = 1
sequence-timeout = 2   # read as 2, no error

[keys]                 # a table defined twice: also accepted
```

Setting `DuplicateKeyHandling = Error` in `TomlSerializerOptions` did not change this for `TomlTable`.

## Cause
The deserializer builds the model directly and checks the syntax only; the semantic checks of TOML (a key or table defined twice, a table redefined by a dotted key) run in the syntax parser's validation pass, which the deserializer does not run.

## Resolution
`ConfigurationReader` validates first with `SyntaxParser.Parse(text, location, validate: true)`, whose `Diagnostics` hold every syntax and semantic error with its line and column (0-based in `Span.Start`), such as "The key `sequence-timeout` is already defined at (2,1) ... and cannot be redefined". Only a file without errors is deserialized. `ConfigurationReaderTests.RefusesInvalidToml` covers a key and a table defined twice.

## References
- [TOML 1.0: keys](https://toml.io/en/v1.0.0#keys) ("Defining a key multiple times is invalid")
- [Tomlyn](https://github.com/xoofx/Tomlyn)

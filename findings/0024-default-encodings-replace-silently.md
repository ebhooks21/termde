# 0024: .NET's default encodings replace what they cannot convert, silently

- **Date:** 2026-12-09
- **Status:** Resolved
- **Found in:** Phase 2, `file-io-encoding`

## Context
Choosing how to read and save files in a given encoding, while checking which encodings round-trip every byte of a file that is not UTF-8.

## Symptoms
The encodings .NET hands out by default never throw on text they cannot convert:

```csharp
Encoding.Latin1.GetBytes("€");                     // [0x3F]: "?" instead of the euro sign
Encoding.UTF8.GetString([0x61, 0xFF]);              // "a�": the byte 0xFF is gone
new StreamReader(stream, Encoding.UTF8).ReadToEnd(); // the same replacement character
```

Saving a Latin-1 file containing "€" would have written "?", and opening a Windows-1252 file as UTF-8 would have turned its accented letters into U+FFFD, which saving writes back as three bytes each. Neither reports anything, so the user would lose text without being told.

## Cause
Their fallbacks are `EncoderFallback.ReplacementFallback` and `DecoderFallback.ReplacementFallback`, which substitute "?" or U+FFFD. `StreamReader` also skips any byte order mark it recognizes unless `detectEncodingFromByteOrderMarks` is false, and `Encoding.UTF8` has a preamble, so a `StreamWriter` given it writes a byte order mark the file may never have had.

## Resolution
termde never uses the default instances for files. `FileEncoding.CreateEncoding` (`src/Termde.Core/Files/FileEncoding.cs`) makes every encoding strict, with no preamble: `new UTF8Encoding(false, true)`, `new UnicodeEncoding(bigEndian, false, true)`, `new UTF32Encoding(bigEndian, false, true)`, and code pages through `CodePagesEncodingProvider` with `EncoderFallback.ExceptionFallback` and `DecoderFallback.ExceptionFallback`. Byte order marks are found by `EncodingDetector` and written by `TextFileWriter` itself.
- Reading: a `DecoderFallbackException` sends the file to the fallback encoding (Windows-1252 by default), which gives every byte a character, so it saves back unchanged; the user is told.
- Saving: `TextFileWriter.FindUnencodable` finds the first character the encoding cannot hold before anything is written, and the save fails with `UnencodableTextException`, naming the character and its line and column.

`files.fallback-encoding` accepts only encodings that keep every byte (`FileEncoding.KeepsEveryByte`). Tests: `TextFileRoundTripTests` and `FileEncodingTests`.

## References
- `docs/files.md`, "Encodings"
- [Character encoding in .NET: encoder and decoder fallbacks](https://learn.microsoft.com/dotnet/standard/base-types/character-encoding#choosing-a-fallback-strategy)

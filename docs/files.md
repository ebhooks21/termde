# Files
How termde opens and saves files: `TextFile` and the pieces it uses in `Termde.Core/Files`. A file is read into a `TextBuffer` (see [text.md](text.md)) in its encoding, and saved back exactly as it was stored: the same encoding, byte order mark, line ending, and final line break, so a file you open and save without editing is unchanged byte for byte. `.editorconfig` files can ask for something else, and termde does what they ask.

## Opening a file
`TextFile.Open(path, options)` reads the file and resolves its `.editorconfig`. The encoding is decided in this order:

1. **A byte order mark** decides: UTF-8, UTF-16 LE or BE, or UTF-32 LE or BE (`EncodingDetector`). The mark is kept and written back.
2. **`.editorconfig`'s `charset`**, then the **`files.encoding` setting**, for files without a mark.
3. **Detection**, when neither is set (`files.encoding = "auto"`, the default). termde reads the first 64 KB:
   - UTF-16 without a mark, when every other byte is zero (text in Latin script);
   - binary, when there are other zero bytes;
   - otherwise UTF-8 when those bytes are valid UTF-8 (a character cut by the 64 KB limit does not count against it).
4. **The fallback**, `files.fallback-encoding` (Windows-1252 by default), when the file is not valid in the encoding chosen, including invalid UTF-8 found after the first 64 KB. The file is read again from the start, and the user is warned.

Decoding is strict: a byte sequence that is not valid in the encoding is never replaced with U+FFFD (`findings/0024`). The fallback must give every one of the 256 byte values a character, so a file read in it saves back unchanged, whatever it really was. Windows-1252, ISO-8859-1 (`latin1`), and ISO-8859-15 qualify, and the setting accepts only encodings that do.

What `Open` also finds:

| Member | What it is |
|---|---|
| `Encoding` | The encoding the next save writes (`FileEncoding`: its name and whether it has a byte order mark) |
| `Buffer.LineEnding` | The line ending saves write: `.editorconfig`'s `end_of_line`, or the one most lines use; a file without line breaks takes `files.line-ending` |
| `Warnings` | Messages for the user: the file was not valid in its encoding, or looks binary, so it was opened in the fallback; or its line endings are mixed, so saving makes them all the same |
| `IsReadOnly` | The user may not write the file (its permissions, a read-only file system, or Windows's read-only attribute) |
| `IsLarge` | The file is at least `files.large-file-size` megabytes (20 by default) |
| `EditorConfig` | The file's `.editorconfig` properties (see below) |
| `Indentation` | How the text is indented, as far as its first 10,000 lines tell (`DetectedIndentation`: `Style`, tabs or spaces, and `Size`, the cells of a level of spaces), or null; found again on reload, and used by editors with `editor.detect-indentation` ([editor.md](editor.md#typing-help)) |
| `History` | The buffer's `UndoHistory`; `IsModified` reads it |

**Binary files.** A file with zero bytes that are not UTF-16 text looks binary, and `Open` throws `NotTextFileException`. With `TextFileOptions.AllowBinary`, it opens in the fallback encoding, which keeps every byte, with a warning; Open File and the command line ask before doing that ([editor.md](editor.md#file-commands)).

**Pipes, sockets, and devices** have no text: reading one can wait forever, or never end. `Open` refuses them with an `IOException` before it opens them, and so does a save to one (`SpecialFiles`, `findings/0041`).

**Large files.** `IsLarge` is for features that read the whole text as it changes: syntax highlighting (Phase 6), language servers (Phase 9), and similar features leave large files alone. Editing, undo, and saving work the same at any size; the buffer holds up to 2³¹ − 1 characters, and a longer file throws `TextTooLongException`.

`TextFile.CreateNew(path, options)` makes a file that is not on disk yet, untitled when `path` is null: it uses `.editorconfig`'s charset and line ending for that path, or `files.encoding` (UTF-8 when it is `auto`) and `files.line-ending`.

## Encodings
`FileEncoding.TryParse` reads the names settings and `.editorconfig` use, in any case:

| Name | Encoding |
|---|---|
| `utf-8`, `utf8` | UTF-8 without a byte order mark |
| `utf-8-bom` | UTF-8 with a byte order mark |
| `utf-16le`, `utf-16be` | UTF-16 without a byte order mark (a file that has one keeps it) |
| `utf-32le`, `utf-32be` | UTF-32 |
| `latin1` | ISO-8859-1 |
| Any code page .NET knows, such as `windows-1252`, `iso-8859-15`, `shift_jis`, `gb18030` | That code page |

Names that leave the byte order open (`utf-16`, `unicode`) are refused. `DisplayName` gives what the status bar will show: `UTF-8`, `UTF-8 with BOM`, `UTF-16 LE without BOM`, `Windows-1252`. Setting `TextFile.Encoding` changes what the next save writes; it does not mark the file modified, so Save with Encoding sets it and saves. `Reload(encoding)` reads the file again in an encoding chosen, as Reopen with Encoding does; a byte order mark still decides, as it does on opening, and the encoding chosen is the one saves write afterward. `ChangeLineEnding(lineEnding)` sets the line ending saves write, as Change Line Ending does, and marks the file modified (`UndoHistory.ClearSavePoint`), since the next save changes the file's bytes ([editor.md](editor.md#file-commands)).

## Saving
`await file.SaveAsync()` saves the file. In order:

1. **Changes on disk.** If the file changed on disk since it was opened, reloaded, or saved, the save fails with `FileChangedOnDiskException`, so changes made outside termde are never lost without asking. `SaveAsync(overwrite: true)` saves anyway. A file deleted on disk is written again.
2. **Whitespace edits.** With `.editorconfig`'s `trim_trailing_whitespace = true`, spaces and tabs at the ends of lines are removed; with `insert_final_newline = true`, text that is not empty gets a final line break (`SaveEdits`). Where `.editorconfig` does not say, the options decide (`TextFileOptions.TrimTrailingWhitespace` and `InsertFinalNewline`, from the settings `files.trim-trailing-whitespace` and `files.insert-final-newline`, both off); its `false` wins over them. They are made as edits of the buffer, as one step of the history, so they show and can be undone.
3. **Encoding check.** If the encoding cannot hold a character, such as "€" in Latin-1 or half of a surrogate pair in any encoding, the save fails with `UnencodableTextException` before anything is written; its message names the character, its line and column, and suggests UTF-8, which Save offers to switch to ([editor.md](editor.md#file-commands)).
4. **The write**, on a thread-pool thread, so the editor loop never waits for the disk: the byte order mark, then the text with every line break written as the line ending (`TextFileWriter`).
5. **The save point.** Back on the caller's thread, `History.MarkSaved` records the snapshot that was written. Editing that went on during the write is not in that snapshot, so the file stays modified until it is undone or saved.

A folder that went with the file, as when it was deleted while the file was open, is made again.

One save runs at a time; a second waits for the first. `HoldAsync()` takes the same turn for a move: until the `TextFileHold` it gives is disposed, saves wait and `CheckDisk()` finds nothing, and `MoveTo(path)` gives the file its new path, resolving `.editorconfig` again; a save that waited then goes there. `IsBusy` is true meanwhile, as during a save. The buffer manager holds files this way when termde moves or deletes them ([buffers.md](buffers.md#files-moved-and-deleted-by-termde)). `SaveAsAsync(path)` saves under a new name, which becomes the file's path; that path's `.editorconfig` charset and line ending apply, and an existing file there is replaced (Save As asks first).

**Writing safely** (`SafeFileWriter`). A save never leaves half a file:
- The contents go to a temporary file beside the old one (`.name.termde-1a2b3c4d.tmp`), flushed to the disk, which then replaces the old file in one rename. A crash, a full disk, or a failed write leaves the old file as it was, and the temporary file is deleted.
- The replacement keeps the file's permissions, and on Linux its owner and group.
- A symbolic link is followed: the file it leads to is replaced, and the link stays a link.
- A read-only file is refused with `UnauthorizedAccessException`, even when its folder could be written, because a rename needs only the folder's permission (`findings/0025`). `SaveAsync(evenReadOnly: true)`, as Vim's `:w!` does, replaces it all the same, and it stays read-only.
- `WriteCopyAsync` writes the text, or some of its lines, to another file with the same encoding and line endings; the file and its state stay as they are.
- The file is written in place instead when:
  - it has other hard links, which a replacement would part from it;
  - its owner cannot be kept, as when saving another user's file you may write;
  - its folder cannot be written.

## Changes on disk
Each read and save records the file's length and last write time (`FileStamp`). `CheckDisk()` compares them with the file now and returns `DiskChange.None`, `Changed`, or `Deleted`, and updates `IsReadOnly`; a save under way is not a change.

`Reload()` reads the file again and makes the buffer's text the file's: one edit, one step of the history, so it can be undone, marked saved in the same change of the history (`UndoHistory.RecordSaved`), so the text never counts as modified on the way (`findings/0031`). Only the part between the texts' common start and end is reported as changed (`ChangeRanges.Between`), so cursors elsewhere stay where they are. The buffer stays the same object and shares the new text's tree, so nothing is copied. The encoding, line ending, `.editorconfig`, and warnings are read again too.

`KeepChanges()` keeps the text instead, as when the user chooses their changes over the file's: the next save overwrites the file without `FileChangedOnDiskException`, and the text stays modified until then. The buffer manager watches open files and calls these: a file that changed on disk is reloaded when it has no unsaved changes, and the user is asked otherwise ([buffers.md](buffers.md), "Files changed on disk").

## Moving, copying, and deleting
`FileOperations` does what the Explorer's commands do on disk ([explorer.md](explorer.md#files-and-folders)). Its methods block, so run them off the loop, and none of them ever replaces anything:

| Method | What it does |
|---|---|
| `CreateFile(path)`, `CreateFolder(path)` | Make an empty file or a folder, and the folders on its way |
| `Move(source, target)` | Renames. On Linux through `renameat2` with `RENAME_NOREPLACE`, which fails when the target exists, in one step; where the file system or the C library does not have it, the target is checked first. To another file system it copies, then deletes the source |
| `Copy(source, target)` | Copies a file, a link, or a folder, listed whole before anything is made, under a temporary name that is renamed at the end; returns how many pipes, sockets, and devices were left out |
| `Delete(path)` | Deletes for good; links in a folder, not what they lead to |
| `CopyName(path)` | A free name for a copy: `a copy.txt`, `a copy 2.txt` |

Move files that may be open through the buffer manager, not directly.

## .editorconfig
termde reads [EditorConfig](https://editorconfig.org) files (`EditorConfig.Resolve`), unless `files.editorconfig` is false: every `.editorconfig` from the file's folder up to the first one with `root = true`, applying the sections whose globs match the file, the farthest first, so nearer files and later sections win. A value of `unset` removes a property. Keys and the values of known properties are not case-sensitive; files that cannot be read are skipped.

Section globs follow the specification:

| Glob | Matches |
|---|---|
| `*` | Any characters except `/` |
| `**` | Any characters, including `/`; `a/**/b` also matches `a/b` |
| `?` | One character except `/` |
| `[abc]`, `[a-z]`, `[!abc]` | One character in, or not in, the set |
| `{js,py}` | Any of the comma-separated globs, which may nest |
| `{1..10}` | A whole number in the range |
| `\*` | The character itself |

A glob without a `/` matches files in any folder below the `.editorconfig` (`*.cs`); one with a `/` is relative to the `.editorconfig`'s folder (`src/*.cs`, `/README.md`).

| Property | termde |
|---|---|
| `charset` | The encoding of files without a byte order mark, and of saves (`latin1`, `utf-8`, `utf-8-bom`, `utf-16be`, `utf-16le`, or any name above); a file not valid in it opens in the fallback and keeps it |
| `end_of_line` | The line ending of saves (`lf`, `crlf`, `cr`) |
| `trim_trailing_whitespace` | `true` removes spaces and tabs at the ends of lines on save |
| `insert_final_newline` | `true` ends the text with a line break on save; `false` leaves the text as it is (the specification asks for no final line break, but plugins differ, and termde does not remove one the file has) |
| `indent_style`, `indent_size`, `tab_width` | How editors indent, tabs or spaces and the cells of a level, over the file's own indentation and the settings; `tab_width`, or `indent_size`, sets the tab stops ([editor.md](editor.md#typing-help)) |

As the specification says, `indent_style = tab` makes `indent_size` the tab width, `indent_size = tab` is the tab width, and a numeric `indent_size` is the tab width when `tab_width` is not set. `EditorConfigProperties.Values` holds every property that applies, including those termde does not use (`max_line_length`, or other tools' properties).

## Settings
| Setting | Values | Default | What it does |
|---|---|---|---|
| `files.encoding` | `auto` or an encoding | `auto` | The encoding of files without a byte order mark and of new files; `auto` detects, and saves new files as UTF-8 |
| `files.fallback-encoding` | An encoding that gives every byte a character | `windows-1252` | The encoding of files not valid in the detected or chosen one |
| `files.line-ending` | `auto`, `lf`, `crlf`, `cr` | `auto` | The line ending of new files and files without line breaks; `auto` is CRLF on Windows and LF elsewhere. Files with line breaks keep theirs |
| `files.large-file-size` | 1 to 1024 | `20` | The size from which a file opens in large-file mode, in megabytes |
| `files.editorconfig` | `true` or `false` | `true` | Whether `.editorconfig` files apply |
| `files.trim-trailing-whitespace` | `true` or `false` | `false` | Whether saving removes spaces and tabs at the ends of lines (keep it off for Markdown, where two spaces end a line, or set it in `.editorconfig` for the files that want it) |
| `files.insert-final-newline` | `true` or `false` | `false` | Whether saving ends text that does not end with a line break with one |

`TextFileOptions.FromSettings(settings)` turns them into the options `Open` and `CreateNew` take. `.editorconfig` wins over the settings, being the project's choice. A file keeps the options it was opened with, in `TextFile.Options`, except that `BufferManager` gives it the two save settings in effect each time it saves it, so a change of them applies to files already open.

## Using it from code
```csharp
using TextFile file = TextFile.Open("notes.txt", TextFileOptions.FromSettings(settings));
foreach (string warning in file.Warnings)
{
    notifications.Post(new Notification(Severity.Warning, warning, "files", time.GetUtcNow()));
}

file.Buffer.Insert(0, "Hello\n");
try
{
    await file.SaveAsync();
}
catch (FileChangedOnDiskException)
{
    // Ask: reload (file.Reload()) or overwrite (file.SaveAsync(overwrite: true))
}
```

`TextFileReader.Read(stream, options)` and `TextFileWriter.Write(stream, snapshot, encoding, lineEnding)` read and write streams for code that has no file, such as a diff of a file's earlier version.

## Performance
`FileBenchmarks` in `benchmarks/Termde.Benchmarks` reads and writes a 100 MB file in memory (the sample text of [text.md](text.md), about 2 million lines), on the same 2014 laptop:

| Operation | Time | Allocated |
|---|---|---|
| Read: detect UTF-8 and load | 138 ms | 211 MB |
| Read a file whose last byte is not valid UTF-8 (read again as Windows-1252) | 406 ms | 421 MB |
| Check that the encoding holds every character | 15 ms | 568 B |
| Write in UTF-8 with CRLF line endings | 113 ms | 328 KB |

Loading costs the same as loading text from a string (116 ms), so detection and strict decoding add little. A file that is not valid UTF-8 is read twice only when its invalid bytes come after the 64 KB sample; one whose sample is not valid is read once, in the fallback. A save checks and writes on the thread pool, so even a 100 MB file never holds up typing; only `.editorconfig`'s whitespace edits read the text on the editor loop. Run them with `--filter '*FileBenchmarks*'`.

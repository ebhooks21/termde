# Text buffers
How termde stores and edits text: `TextBuffer` and `TextSnapshot` in `Termde.Core/Text`, and the contracts plugins and frontends see (`ITextSnapshot`, positions, edits, and changes) in `Termde.Sdk/Text`; the cursors and selections of editors; and undo. Files are read and saved as [files.md](files.md) describes.

## Offsets, lines, and columns
- An **offset** counts UTF-16 code units (.NET `char`s) from the start of the text.
- **Lines** and **columns** count from zero. A column counts code units from the start of its line, as language servers do by default. The status bar shows both from one.
- Text has one line more than it has line breaks: empty text is one empty line, and text that ends in a line break ends with an empty line.
- Offsets never split anything for you: code that moves the cursor keeps surrogate pairs and grapheme clusters together (Phase 2 `cursor-selection-model`).

## Line endings
Inside termde every line ends in `"\n"`. When text is loaded, `"\r\n"`, `"\r"`, and `"\n"` all count as line endings (the three that language servers count, so line numbers agree with them), and each becomes `"\n"`. The buffer's `LineEnding` is the one most lines used (a tie goes to LF, then CRLF); text without line breaks takes the fallback the caller gives. `WriteTo` writes the text back with a line ending, so a file with one kind of ending is saved byte for byte as it was read.

A file with more than one kind is loaded with all of them changed to its `LineEnding`, as VS Code does, and `MixedLineEndings` is true, so the user can be told before saving changes the others. Text inserted later may use any ending too; it is stored with `"\n"`.

## Snapshots
`buffer.Current` is a `TextSnapshot`: the text at one version, which never changes. Taking one costs nothing and any thread may read it, so highlighting, language servers, search, and saving keep the snapshot they started with while the user goes on editing.

| Member | What it gives |
|---|---|
| `Version` | 0 when the buffer was created, one more after each edit |
| `Length`, `LineCount` | the size of the text |
| `this[offset]`, `GetText()`, `GetText(offset, length)` | characters and text |
| `CopyTo(offset, span)`, `GetChunks(offset, length)` | text without making a string; `GetChunks` gives the stored runs without copying, for scanners |
| `GetLineStart`, `GetLineLength`, `GetLineText` | a line, without its line break |
| `GetPosition(offset)`, `GetOffset(position)` | offsets to lines and columns and back |
| `WriteTo(writer, lineEnding)` | the text with `"\n"` written as the line ending, as a file is saved |

An offset, line, or column outside the text throws `ArgumentOutOfRangeException`; a column may be the line's length (its end).

## Editing
`TextBuffer` belongs to the editor loop thread, like the rest of the editor's state ([commands.md](commands.md#threads)).

- `TextBuffer.FromText(text)` and `TextBuffer.Load(reader)` create a buffer; `Load` reads in parts, so a `"\r\n"` split between two reads is still one line ending. `TextBuffer.FromSnapshot(snapshot, lineEnding)` starts a new buffer with a snapshot's text, sharing its storage.
- `Insert`, `Delete`, and `Replace` make one change. `Edit(edits)` makes several as one version, such as typing at several cursors or applying a language server's formatting. Every `TextEdit`'s offsets refer to the text before any of them. Edits may touch but not overlap; inserts at the same offset keep their order, and an insert at the start of replaced text goes before the replacement. Edits that change nothing are skipped.
- Each edit returns a `TextChangeSet` and raises `Changed` with it: the snapshots before and after, and the `TextChange`s between them. Handlers of `Changed` cannot edit the buffer (it throws `InvalidOperationException`), so every handler, such as the undo history and the selection trackers, sees every edit in order. A change has the offset, the removed and inserted text (with `"\n"` line breaks), where it starts (`Start`), where the removed text ended (`OldEnd`), and where the inserted text ends (`NewEnd`).
- Several changes are listed from the end of the text to its start. Each change's offsets and positions therefore hold both in the text before the edit and after the changes listed before it. A language server gets them one after another as incremental changes (`range` from `Start` to `OldEnd`, `text` from `InsertedText`), and a tree-sitter style parser gets the offsets and the three positions.

## How text is stored
The buffer is a **piece table**. The characters are stored in chunks that never change once written:
- loaded and pasted text in sealed chunks of up to 64K characters;
- typed text (inserts up to 4K characters) appended to chunks that start at 1K characters and double up to 16K, so a buffer that is hardly edited stays small.

Each chunk records the positions of its line breaks. The text is a sequence of **pieces**, each a run of one chunk that knows which of the chunk's line breaks it holds.

The pieces are kept in a persistent balanced tree (an AVL tree kept balanced by joins). Every node records the characters and line breaks of its subtree, so finding an offset, a line, or a position is O(log n) in the number of pieces, and so is an edit: it splits the tree where the text changes and joins the parts around the new piece. An edit makes new nodes only along that path and shares the rest with the old tree, which is why every older snapshot stays valid. Typing just after the text typed before extends that piece instead of adding one.

The text takes two bytes per character and four per line break, plus about 70 bytes per piece.

## Screen cells
`TextCells` maps a line's columns to terminal cells and back, one grapheme cluster (what the user sees as one character) at a time:

| Cluster | Cells |
|---|---|
| ASCII and most other characters | 1 |
| East Asian wide and fullwidth characters, most emoji, an emoji sequence joined by zero-width joiners | 2 |
| Combining marks (they join the cluster before them), zero-width spaces and joiners on their own | 0 |
| Tab | to the next tab stop |
| Control characters | 2 for C0 and Delete, shown as `^A` to `^_` and `^?` as in Vim; 4 for C1, shown as `<80>` to `<9f>` (`GetControlNotation`) |

`Enumerate(line, tabSize)` lists the clusters with their columns and cells, without allocating. `GetCell` gives a column's cell (a column inside a cluster gives the cluster's first cell), `GetColumn` the column drawn at a cell (a cell inside a wide character or tab gives its column), and `GetLineWidth` the cells of a line.

Clusters follow .NET's grapheme segmentation (Unicode UAX #29), and widths come from the Wcwidth library at the version Spectre.Tui compiles in, so these cells are the cells the renderer draws. `CellWidthAgreementTests` (in `tests/Termde.Tui.Tests`) draws text with Spectre.Tui and checks every cluster's cell, so updating either library is caught if they no longer agree. Terminals themselves still differ on some emoji sequences and on characters whose width Unicode leaves ambiguous; termde follows Wcwidth.

## Cursors and selections
A cursor is an offset between two grapheme clusters. Vim's cursor sits *on* a character: that is the offset before it, and Visual mode also covers the character it is on. Both editing styles share one model, in `Termde.Sdk/Text`:

- **`Selection`**: `Anchor` is where the selection was started and stays; `Active` is the cursor, which moves. A caret is a character selection whose ends are the same. `Kind` is `Character` (the text between the ends), `Line` (every line from one end's to the other's, whole), or `Block` (a rectangle of screen cells, for Vim's Visual block mode). `DesiredCell` is the cell moves up and down aim for, so the cursor returns to its column after a shorter line: null for the cursor's own cell, `Selection.EndOfLine` for the end of every line (Vim's `$`).
- **`SelectionSet`**: an editor's selections, at least one, sorted by where they start, with one of them the `Primary` (the one the view follows). Several cursors need no other model: commands change every selection with `Transform`, `Add` adds a cursor, and `KeepPrimary` leaves one. Sets never change, so undo can keep them.

A set merges selections that overlap whenever it is made, as VS Code does:

| Selections | Merged? |
|---|---|
| Two carets at the same offset | Yes |
| A caret at the edge of a selection, or inside it | Yes |
| Two selections that share text | Yes, into one covering both, facing the way of the primary if either is |
| Two selections that only touch | No |

### Following edits
`TextChange.MapOffset` and `TextChangeSet.MapOffset` find where an offset is after an edit. Offsets before a change, and at the start of removed text, stay. Offsets after it, and at the end of removed text, move with the text after it. An offset inside removed text, or where text was only inserted, goes to the edge of the inserted text that its `OffsetBias` names.

`Selection.Map` uses that so that:

- a caret moves after text inserted where it is, as when typing;
- a selection grows to take in text inserted at either of its edges;
- ends inside removed text go to the edge of what replaced it.

The desired cell is kept while the cursor stays where it was (and always when it is `EndOfLine`), and dropped when an edit moves the cursor.

`SelectionTracker` (in `Termde.Core/Text`) keeps one editor's selections with its buffer. Each editor of a buffer, such as each side of a split, has a tracker of its own. Every edit of the buffer, from any editor, moves every tracker's selections. `Set` replaces them and checks that they are in the text. `Changed` reports each change with the selections before and after and its reason (`Set` or `Edit`). It is reported only when the selections differ. `Dispose` stops following the buffer when the editor closes. Like the buffer, a tracker belongs to the thread that edits it.

### Moves
`TextMotions` has the moves standard and Vim editing share. Words, paragraphs and the rest come with the key maps that define them (Phases 4 and 7).

| Move | Method | Notes |
|---|---|---|
| One character right, left | `NextClusterBoundary`, `PreviousClusterBoundary` | A whole grapheme cluster: an emoji sequence, a flag, a letter with its accents. A line break is one character, so moving right at a line's end reaches the next line. Only the text near the cursor is read, so a very long line costs no more. |
| Line start, end | `LineStart`, `LineEnd` | The end is before the line break. |
| First non-blank character | `FirstNonBlank` | For Home and Vim's `^`. A blank line gives its end. |
| Up, down | `MoveVertically` | Goes toward the desired cell (or the cursor's own), onto the tab or wide character covering it, or to the end of a shorter line; it returns the cell to keep aiming for. Moves past the first or last line stop there. |

### What a selection covers
`SelectionSpans` gives the text a selection covers, for the view to highlight and for commands to copy, delete or change. *Inclusive* is Vim's Visual mode, which covers the character under the cursor too; *exclusive* is standard editing.

| Kind | Covers |
|---|---|
| Character | The text between the ends. When inclusive, also the cluster after the last end: the line break at a line's end, nothing at the text's end. |
| Line | Its lines whole, with their line breaks. |
| Block | On each line, the clusters with a cell between the leftmost end's cell and the rightmost's (`GetBlock`, `GetBlockSpan`). When inclusive, the clusters at both ends are covered whole. A tab or wide character the block's edge cuts through is covered whole. A line too short for the block has an empty span at its end. When the desired cell is `EndOfLine`, every line is covered to its end. |

`GetSpans` gives one span for a character or line selection, and one per line for a block. A block's spans are found only as they are read.

## Undo and redo
`UndoHistory` (in `Termde.Core/Text`) is a buffer's undo history, shared by every editor of the buffer. It records every edit as the buffer reports it, so edits from commands, extensions and language servers can all be undone.

- **Steps.** An edit made outside a transaction is a step of its own. `Begin` opens a transaction, and the edits made until it is completed or disposed of are one step. A transaction opened inside another joins it. Undo and redo wait until no transaction is open.
- **Groups.** `BeginGroup` and `EndGroup` make the steps between them one, as Vim's Insert mode does from entering it to Escape. Unlike in a transaction, the buffer can be undone and saved meanwhile: undoing takes back the group's step so far, and a step that was saved is kept apart from the edits after it, so the buffer can still tell that it matches its file. `BeginGroup` can take the selections undo goes back to. A step with many changed ranges composes the newest ones with the others only now and then, so thousands of edits in one group stay fast (`findings/0064`).
- **Selections.** `Begin` takes the editor's selections before the edits, and `Complete` takes those after. Undo returns the ones from before and redo the ones after (`UndoResult.Selections`), and the editor that asked sets them on its `SelectionTracker`. Other editors of the buffer keep theirs, which follow the changes. A step recorded without selections returns null, and the editor keeps its own. Vim places the cursor at the changed text instead, which it finds from `UndoResult.Changes` and `UndoResult.SelectionsBefore`.
- **Merging.** A transaction with a merge key (such as `"type"`) merges into the last step when that step has the same key and nothing came between them. Nothing means no other step, undo, redo, save or `Break`, and no cursor move: the transaction's selections before are the last step's after. So a run of typed characters is one step, and moving the cursor starts a new one. The standard key map decides where else a run breaks (VS Code breaks at the first space after a word, for instance) by calling `Break`.
- **Steps that change nothing** are dropped: typing a character and deleting it, or replacing text with the same text. So is a merge that cancels the last step.
- **Linear.** An edit after an undo drops the steps that could have been redone; Vim's undo branches (`g-`, `:earlier`) are not kept.
- **Limit.** The oldest steps beyond `Limit` (1,000 by default, as in Vim) are dropped, and undo stops at the text they led to.

Each step keeps the snapshots from before and after it, and the ranges where those differ (`ChangeRanges`). The ranges are composed as the step's edits come, so typing a word at one place is one range however many keystrokes it took. Undo puts back the tree of the snapshot from before, as a new version (`TextBuffer.Restore`). Nothing is copied, and the tree is exactly as it was, so repeated undo and redo do not fragment it. Only the ranges are reported as changes, so highlighting, language servers and selections update as they do for any edit. Snapshots share their trees, so keeping two per step costs only the nodes the step changed, plus the text it removed.

**The modified flag.** `IsModified` is true when the text is not at the step that was saved, or an open transaction changed it.
- `MarkSaved(snapshot)` records the saved step, and undoing or redoing back to it clears the flag.
- The snapshot may be older than the current text, for a save that finishes while editing goes on: its step is found by its version. A snapshot made inside a transaction, or older than the last 128 versions, leaves the text modified until the next save.
- `RecordSaved(edit)` records edits as one step that ends at the saved text, as a reload does: the edits, the step, and the save point are one change, so the text never counts as modified on the way.
- No step merges into the saved one, so undo can always return to the saved text.
- `Changed` is raised when `CanUndo`, `CanRedo` or `IsModified` changes, for the tab's modified marker and the Edit menu. A change made inside another, such as the edits `RecordSaved` makes, is reported with it, once it has ended.

## Performance
`benchmarks/Termde.Benchmarks` measures a text of 100 million characters (100 MB of source-like text, about 2 million lines), freshly loaded and after 100,000 scattered edits (about 200,000 pieces). Each edit starts from the same text in a new buffer, so it includes the buffer's first typing chunk. On a 2014 laptop (Intel Core i7-4810MQ, .NET 10, BenchmarkDotNet's short run):

| Operation | Loaded | After 100,000 edits |
|---|---|---|
| Insert a character | 3.6 µs | 5.1 µs |
| Type a word (4 inserts) | 9.5 µs | 13.4 µs |
| Type a word, recorded for undo as one step | 13.6 µs | 19.0 µs |
| Delete a line | 3.2 µs | 5.1 µs |
| Paste 100 lines | 8.0 µs | 10.1 µs |
| Get a line's text | 0.27 µs | 0.61 µs |
| Offset to position | 0.28 µs | 0.45 µs |
| Position to offset | 0.13 µs | 0.36 µs |
| Load the text (LF, or CRLF) | 116 ms, 122 ms | |
| Undo and redo a word typed in one place | 0.7 µs | |
| Undo and redo a replacement in 1,000 places | 1.0 ms | |

Edits and lookups are thousands of times faster than a frame (16 ms), and loading allocates the text's 200 MB once. Undo costs about a microsecond for each place a step changed, whatever the text's size, because it puts back an earlier tree rather than copying text. To run them (in Release; about four minutes for all of them):

```sh
dotnet run -c Release --project benchmarks/Termde.Benchmarks -- --filter '*'
```

`--filter '*TextBufferBenchmarks.Insert*'` picks one, and BenchmarkDotNet's other options work too. Each benchmark runs in a process of its own.

/**
* EditorBuffer.cs
* Author: Eric Hooks, 2026
* Purpose: A buffer the editor has open: its stable number, its file (text, undo history,
* encoding), its file type and what decided it, the highlighter and configuration of that
* type's language, and whether the file on disk still matches it.
*/

using Termde.Core.Diagnostics;
using Termde.Core.Files;
using Termde.Core.FileTypes;
using Termde.Core.Languages;
using Termde.Core.Syntax;
using Termde.Core.Text;
using Termde.Core.VersionControl;
using Termde.Sdk.FileTypes;
using Termde.Sdk.Syntax;

namespace Termde.Core.Buffers;

/**
* <summary>
* How a buffer's file on disk stands.
* </summary>
*/
public enum DiskState
{
    /** <summary>The file is as the buffer last read or saved it, or the buffer has no file yet.</summary> */
    InSync,

    /** <summary>The file changed on disk while the buffer had unsaved changes: the user chooses between reloading it and keeping theirs.</summary> */
    Changed,

    /** <summary>The file was deleted or moved away on disk; the buffer stays open, modified, and saving writes the file again.</summary> */
    Deleted,
}

/**
* <summary>
* A buffer the editor has open. The <see cref="BufferManager"/> creates and closes them; use
* them on the editor loop.
* </summary>
*/
public sealed class EditorBuffer
{
    /**
    * <summary>
    * Creates a buffer.
    * </summary>
    * <param name="id">Its number.</param>
    * <param name="file">Its file.</param>
    * <param name="untitledNumber">The number in its name while it has no path.</param>
    */
    internal EditorBuffer(int id, TextFile file, int untitledNumber)
    {
        Id = id;
        File = file;
        UntitledNumber = untitledNumber;
    }

    /** <summary>Raised when lines' highlighting, or the problems marked in them, changed without an edit of them.</summary> */
    public event EventHandler<SyntaxLinesChanged>? HighlightingChanged;

    /** <summary>The buffer's number, from 1, never reused while termde runs (Vim's <c>:ls</c> and <c>:b N</c>).</summary> */
    public int Id { get; }

    /** <summary>The file: the text, its undo history, encoding, and line ending, and saving.</summary> */
    public TextFile File { get; }

    /** <summary>The text.</summary> */
    public TextBuffer Text => File.Buffer;

    /** <summary>The text's undo history.</summary> */
    public UndoHistory History => File.History;

    /** <summary>The file's full path, or null for an untitled buffer.</summary> */
    public string? Path => File.Path;

    /** <summary>Whether the buffer has no file yet.</summary> */
    public bool IsUntitled => File.Path is null;

    /** <summary>The buffer's name: its file name, or "Untitled-1", "Untitled-2", and so on.</summary> */
    public string Name => File.Path is null ? $"Untitled-{UntitledNumber}" : System.IO.Path.GetFileName(File.Path);

    /** <summary>Whether the text has changes that are not saved, including a file deleted on disk.</summary> */
    public bool IsModified => File.IsModified;

    /** <summary>How the file on disk stands.</summary> */
    public DiskState DiskState { get; internal set; }

    /** <summary>The file type, which decides the settings its editor and saves follow; plain text until one is detected or chosen.</summary> */
    public FileTypeDefinition FileType { get; internal set; } = FileTypeRegistry.PlainTextType;

    /** <summary>What decided the file type: <see cref="FileTypeSource.Chosen"/> keeps it until the user chooses again.</summary> */
    public FileTypeSource FileTypeSource { get; internal set; }

    /** <summary>What highlights the text; null while its file type has no grammar, or nothing highlights buffers.</summary> */
    public ISyntaxHighlighter? Highlighter { get; internal set; }

    /** <summary>What the names in the text are, as a language server says, drawn over what <see cref="Highlighter"/> gives; null while nothing is known.</summary> */
    public SemanticHighlight? Semantics { get; internal set; }

    /** <summary>The styles <see cref="Semantics"/> are drawn in; null while there never were any.</summary> */
    internal SyntaxStyles? SemanticStyles { get; set; }

    /** <summary>The lines that differ from what version control has; null while nothing is known.</summary> */
    public LineChanges? Changes { get; internal set; }

    /** <summary>The configuration of the file type's language, which typing help follows; null when it has none.</summary> */
    public LanguageConfiguration? Language { get; internal set; }

    /** <summary>The problems found in the text, in the order they are in it.</summary> */
    public IReadOnlyList<BufferDiagnostic> Diagnostics { get; internal set; } = [];

    /** <summary>Whether the buffer was closed; its file is disposed.</summary> */
    public bool IsClosed { get; internal set; }

    /** <summary>The number in its name while it has no path.</summary> */
    internal int UntitledNumber { get; }

    /** <summary>The path it is known by (symbolic links resolved), or null while untitled.</summary> */
    internal string? Key { get; set; }

    /** <summary>The path its file is watched under, or null while untitled.</summary> */
    internal string? WatchedPath { get; set; }

    /** <summary>The modified flag last reported.</summary> */
    internal bool ReportedModified { get; set; }

    /**
    * <summary>
    * Raises <see cref="HighlightingChanged"/>.
    * </summary>
    * <param name="lines">The lines.</param>
    */
    internal void RaiseHighlightingChanged(SyntaxLinesChanged lines)
    {
        HighlightingChanged?.Invoke(this, lines);
    }

    /**
    * <summary>
    * Replaces <see cref="Diagnostics"/> without an edit, and has the text drawn again.
    * </summary>
    * <param name="diagnostics">The problems, in the order they are in the text.</param>
    */
    internal void SetDiagnostics(IReadOnlyList<BufferDiagnostic> diagnostics)
    {
        if (Diagnostics.Count > 0 || diagnostics.Count > 0)
        {
            Diagnostics = diagnostics;
            RaiseHighlightingChanged(new SyntaxLinesChanged(0, int.MaxValue));
        }
    }

    /** <inheritdoc/> */
    public override string ToString()
    {
        return $"{Id} {Name}";
    }
}

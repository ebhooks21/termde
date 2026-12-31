/**
* DiagnosticsService.cs
* Author: Eric Hooks, 2026
* Purpose: Keeps the problems found in files, whoever found them: gives those of the open files
* to their buffers, and moves them with the text as it is edited.
*/

using Termde.Core.Buffers;
using Termde.Core.Files;
using Termde.Core.Text;
using Termde.Sdk.Diagnostics;
using Termde.Sdk.Text;
using Termde.Sdk.Threading;

namespace Termde.Core.Diagnostics;

/**
* <summary>
* The problems found. Used on the editor's loop. Made before any editor, so a buffer's problems
* are moved with an edit before its editor draws it.
* </summary>
*/
public sealed class DiagnosticsService : IDiagnostics, IDisposable
{
    /** <summary>The open files.</summary> */
    private readonly BufferManager _buffers;

    /** <summary>Where <see cref="Changed"/> is raised.</summary> */
    private readonly IEditorLoop _loop;

    /** <summary>The files with problems, by path.</summary> */
    private readonly Dictionary<string, FileProblems> _files = new(FilePaths.Comparer);

    /** <summary>The open buffers that have a file, and what follows the edits of each.</summary> */
    private readonly Dictionary<EditorBuffer, Followed> _followed = [];

    /** <summary>Whether <see cref="Changed"/> is about to be raised.</summary> */
    private bool _raising;

    /** <summary>Whether it was disposed of.</summary> */
    private bool _disposed;

    /**
    * <summary>
    * Creates the service, with no problems.
    * </summary>
    * <param name="buffers">The open files.</param>
    * <param name="loop">Where changes are told.</param>
    */
    public DiagnosticsService(BufferManager buffers, IEditorLoop loop)
    {
        ArgumentNullException.ThrowIfNull(buffers);
        ArgumentNullException.ThrowIfNull(loop);
        _buffers = buffers;
        _loop = loop;
        foreach (EditorBuffer buffer in buffers.Buffers)
        {
            Follow(buffer);
        }

        _buffers.Changed += OnBufferChanged;
    }

    /** <summary>Raised on the loop when problems came, went, or moved, once for changes made together.</summary> */
    public event EventHandler? Changed;

    /** <summary>The files with problems, sorted by path.</summary> */
    public IReadOnlyList<string> Files => [.. _files.Keys.Order(FilePaths.Comparer)];

    /**
    * <summary>
    * Gives the problems of a file.
    * </summary>
    * <param name="path">The file's full path.</param>
    * <returns>The problems, in the order they are in the text; none for a file without.</returns>
    */
    public IReadOnlyList<Diagnostic> Get(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return _files.TryGetValue(path, out FileProblems? file) ? [.. file.Sorted().Select(problem => problem.Diagnostic)] : [];
    }

    /**
    * <summary>
    * Counts the problems of a severity in every file.
    * </summary>
    * <param name="severity">The severity.</param>
    * <returns>How many there are.</returns>
    */
    public int Count(DiagnosticSeverity severity)
    {
        return _files.Values.Sum(file => file.ByOwner.Values.Sum(problems => problems.Count(problem => problem.Diagnostic.Severity == severity)));
    }

    /** <inheritdoc/> */
    public void Replace(string owner, string path, IReadOnlyList<Diagnostic> diagnostics)
    {
        ArgumentException.ThrowIfNullOrEmpty(owner);
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(diagnostics);

        // A finder may know an open file by another path, through a symbolic link
        EditorBuffer? buffer = _buffers.Find(path);
        path = buffer?.Path ?? path;
        if (!_files.TryGetValue(path, out FileProblems? file))
        {
            if (diagnostics.Count == 0)
            {
                return;
            }

            file = new FileProblems();
            _files.Add(path, file);
        }

        if (diagnostics.Count == 0)
        {
            if (!file.ByOwner.Remove(owner))
            {
                return;
            }
        }
        else
        {
            file.ByOwner[owner] = Locate(diagnostics, buffer?.Text.Current);
        }

        Update(path, file, buffer);
    }

    /** <inheritdoc/> */
    public void Clear(string owner)
    {
        ArgumentException.ThrowIfNullOrEmpty(owner);
        foreach ((string path, FileProblems file) in _files.ToArray())
        {
            if (file.ByOwner.Remove(owner))
            {
                Update(path, file, _buffers.Find(path));
            }
        }
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _buffers.Changed -= OnBufferChanged;
        foreach ((EditorBuffer buffer, Followed followed) in _followed)
        {
            buffer.Text.Changed -= followed.Handler;
        }

        _followed.Clear();
    }

    /**
    * <summary>
    * Follows files opened, renamed, and closed.
    * </summary>
    * <param name="sender">The buffers.</param>
    * <param name="change">The change.</param>
    */
    private void OnBufferChanged(object? sender, BufferChange change)
    {
        switch (change.Kind)
        {
            case BufferChangeKind.Opened or BufferChangeKind.PathChanged:
                Unfollow(change.Buffer);
                Follow(change.Buffer);
                break;
            case BufferChangeKind.Closed:
                Unfollow(change.Buffer);
                break;
        }
    }

    /**
    * <summary>
    * Gives a buffer the problems of its file, and moves them with its edits from now on.
    * </summary>
    * <param name="buffer">The buffer.</param>
    */
    private void Follow(EditorBuffer buffer)
    {
        if (buffer.Path is not { } path)
        {
            return;
        }

        EventHandler<TextChangeSet> handler = (_, changes) => Move(buffer, path, changes);
        _followed.Add(buffer, new Followed(path, handler));
        buffer.Text.Changed += handler;
        if (_files.TryGetValue(path, out FileProblems? file))
        {
            foreach (string owner in file.ByOwner.Keys.ToArray())
            {
                file.ByOwner[owner] = Locate(file.ByOwner[owner].Select(problem => problem.Diagnostic), buffer.Text.Current);
            }

            Update(path, file, buffer);
        }
    }

    /**
    * <summary>
    * Leaves a buffer alone from now on. Its file keeps its problems, where they are now.
    * </summary>
    * <param name="buffer">The buffer.</param>
    */
    private void Unfollow(EditorBuffer buffer)
    {
        if (_followed.Remove(buffer, out Followed? followed))
        {
            buffer.Text.Changed -= followed.Handler;
            buffer.SetDiagnostics([]);
        }
    }

    /**
    * <summary>
    * Moves the problems of a buffer with an edit. Text typed at the edge of one is not in it,
    * and one whose text was deleted is gone.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <param name="path">Its file.</param>
    * <param name="changes">The edit.</param>
    */
    private void Move(EditorBuffer buffer, string path, TextChangeSet changes)
    {
        if (!_files.TryGetValue(path, out FileProblems? file))
        {
            return;
        }

        foreach (string owner in file.ByOwner.Keys.ToArray())
        {
            List<BufferDiagnostic> moved = [];
            foreach (BufferDiagnostic problem in file.ByOwner[owner])
            {
                int start = changes.MapOffset(problem.Span.Offset, OffsetBias.After);
                int end = Math.Max(start, changes.MapOffset(problem.Span.End, OffsetBias.Before));
                if (start == end && !problem.Span.IsEmpty)
                {
                    continue;
                }

                TextRange range = new(changes.After.GetPosition(start), changes.After.GetPosition(end));
                moved.Add(new BufferDiagnostic(range == problem.Diagnostic.Range ? problem.Diagnostic : problem.Diagnostic with { Range = range }, TextSpan.FromBounds(start, end)));
            }

            if (moved.Count == 0)
            {
                file.ByOwner.Remove(owner);
            }
            else
            {
                file.ByOwner[owner] = moved;
            }
        }

        // The editor hears of the edit after this, and draws both then
        Drop(path, file);
        buffer.Diagnostics = file.Sorted();
        Raise();
    }

    /**
    * <summary>
    * Gives a file's problems to its buffer after they were replaced, and tells of it.
    * </summary>
    * <param name="path">The file.</param>
    * <param name="file">Its problems.</param>
    * <param name="buffer">Its buffer; null when it is not open.</param>
    */
    private void Update(string path, FileProblems file, EditorBuffer? buffer)
    {
        Drop(path, file);
        buffer?.SetDiagnostics(file.Sorted());
        Raise();
    }

    /**
    * <summary>
    * Forgets a file that has no problems left.
    * </summary>
    * <param name="path">The file.</param>
    * <param name="file">Its problems.</param>
    */
    private void Drop(string path, FileProblems file)
    {
        if (file.ByOwner.Count == 0)
        {
            _files.Remove(path);
        }
    }

    /** <summary>Has <see cref="Changed"/> raised once the loop is done with what it does now, unless it is about to be already.</summary> */
    private void Raise()
    {
        if (_raising)
        {
            return;
        }

        _raising = true;
        _loop.Post(() =>
        {
            _raising = false;
            if (!_disposed)
            {
                Changed?.Invoke(this, EventArgs.Empty);
            }
        });
    }

    /**
    * <summary>
    * Finds where problems are in a text, as near as it has the places they name.
    * </summary>
    * <param name="diagnostics">The problems.</param>
    * <param name="text">The text; null for a file that is not open, whose problems stay as they are.</param>
    * <returns>The problems with their places.</returns>
    */
    private static List<BufferDiagnostic> Locate(IEnumerable<Diagnostic> diagnostics, TextSnapshot? text)
    {
        List<BufferDiagnostic> located = [];
        foreach (Diagnostic diagnostic in diagnostics)
        {
            if (text is null)
            {
                located.Add(new BufferDiagnostic(diagnostic, default));
                continue;
            }

            int start = OffsetOf(text, diagnostic.Range.Start);
            int end = Math.Max(start, OffsetOf(text, diagnostic.Range.End));
            TextRange range = new(text.GetPosition(start), text.GetPosition(end));
            located.Add(new BufferDiagnostic(range == diagnostic.Range ? diagnostic : diagnostic with { Range = range }, TextSpan.FromBounds(start, end)));
        }

        return located;
    }

    /**
    * <summary>
    * The offset of a place in a text, or of the nearest there is.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="position">The place.</param>
    * <returns>The offset.</returns>
    */
    private static int OffsetOf(TextSnapshot text, TextPosition position)
    {
        if (position.Line >= text.LineCount)
        {
            return text.Length;
        }

        int line = Math.Max(0, position.Line);
        return text.GetLineStart(line) + Math.Clamp(position.Column, 0, text.GetLineLength(line));
    }

    /**
    * <summary>
    * What follows a buffer.
    * </summary>
    * <param name="Path">Its file.</param>
    * <param name="Handler">Hears of its edits.</param>
    */
    private sealed record Followed(string Path, EventHandler<TextChangeSet> Handler);

    /** <summary>The problems of a file.</summary> */
    private sealed class FileProblems
    {
        /** <summary>What each finder found.</summary> */
        public Dictionary<string, List<BufferDiagnostic>> ByOwner { get; } = new(StringComparer.Ordinal);

        /**
        * <summary>
        * Puts the problems in the order they are in the text, the worst first where several start.
        * </summary>
        * <returns>The problems.</returns>
        */
        public BufferDiagnostic[] Sorted()
        {
            return [.. ByOwner.Values.SelectMany(problems => problems)
                .OrderBy(problem => problem.Diagnostic.Range.Start)
                .ThenBy(problem => problem.Diagnostic.Severity)
                .ThenBy(problem => problem.Diagnostic.Message, StringComparer.Ordinal)];
        }
    }
}

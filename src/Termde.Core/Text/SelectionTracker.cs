/**
* SelectionTracker.cs
* Author: Eric Hooks, 2026
* Purpose: Keeps an editor's selections with its buffer: commands, the mouse, and extensions
* set them, and every edit of the buffer, by any editor, moves them with the text. Each
* editor of a buffer (a split, for example) has a tracker of its own.
*/

using Termde.Sdk.Text;

namespace Termde.Core.Text;

/**
* <summary>
* The selections of one editor of a buffer, kept in step with the buffer's text. Like the
* buffer, it belongs to the thread that edits the buffer.
* </summary>
*/
public sealed class SelectionTracker : IDisposable
{
    /** <summary>Whether the tracker stopped following the buffer.</summary> */
    private bool _disposed;

    /**
    * <summary>
    * Starts tracking selections in a buffer.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <param name="selections">The selections to start with, in the buffer's current text; a caret at its start when null.</param>
    * <exception cref="ArgumentOutOfRangeException">A selection is outside the text.</exception>
    */
    public SelectionTracker(TextBuffer buffer, SelectionSet? selections = null)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        Buffer = buffer;
        Snapshot = buffer.Current;
        selections ??= SelectionSet.Caret(0);
        Check(selections, Snapshot);
        Selections = selections;
        buffer.Changed += OnBufferChanged;
    }

    /** <summary>Raised when the selections change, after <see cref="Selections"/> holds the new ones.</summary> */
    public event EventHandler<SelectionChange>? Changed;

    /** <summary>The buffer.</summary> */
    public TextBuffer Buffer { get; }

    /** <summary>The text the selections are in: the buffer's text after the last edit the tracker followed.</summary> */
    public ITextSnapshot Snapshot { get; private set; }

    /** <summary>The selections.</summary> */
    public SelectionSet Selections { get; private set; }

    /**
    * <summary>
    * Sets the selections, raising <see cref="Changed"/> when they differ from the current ones.
    * </summary>
    * <param name="selections">The selections, in <see cref="Snapshot"/>.</param>
    * <exception cref="ArgumentOutOfRangeException">A selection is outside the text, or a desired cell is negative.</exception>
    * <exception cref="ObjectDisposedException">The tracker was disposed.</exception>
    */
    public void Set(SelectionSet selections)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(selections);
        Check(selections, Snapshot);
        Update(selections, SelectionChangeReason.Set);
    }

    /**
    * <summary>
    * Stops following the buffer's edits, as when the editor closes.
    * </summary>
    */
    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            Buffer.Changed -= OnBufferChanged;
        }
    }

    /**
    * <summary>
    * Checks that every selection is in a text.
    * </summary>
    * <param name="selections">The selections.</param>
    * <param name="text">The text.</param>
    * <exception cref="ArgumentOutOfRangeException">A selection is outside the text, or a desired cell is negative.</exception>
    */
    private static void Check(SelectionSet selections, ITextSnapshot text)
    {
        foreach (Selection selection in selections.Selections)
        {
            if (selection.Start < 0 || selection.End > text.Length || selection.DesiredCell < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(selections), selection, $"The selection is outside the text (0 to {text.Length}).");
            }
        }
    }

    /**
    * <summary>
    * Moves the selections with an edit of the buffer.
    * </summary>
    * <param name="sender">The buffer.</param>
    * <param name="changes">The edit's changes.</param>
    */
    private void OnBufferChanged(object? sender, TextChangeSet changes)
    {
        Snapshot = changes.After;
        Update(Selections.Map(changes), SelectionChangeReason.Edit);
    }

    /**
    * <summary>
    * Replaces the selections and raises <see cref="Changed"/> when they differ.
    * </summary>
    * <param name="after">The new selections.</param>
    * <param name="reason">Why they changed.</param>
    */
    private void Update(SelectionSet after, SelectionChangeReason reason)
    {
        SelectionSet before = Selections;
        if (before.Equals(after))
        {
            return;
        }

        Selections = after;
        Changed?.Invoke(this, new SelectionChange(before, after, reason));
    }
}

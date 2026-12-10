/**
* EditorService.cs
* Author: Eric Hooks, 2026
* Purpose: Connects the buffers to the workbench's editors: opening a file opens its buffer
* and shows it in an editor, the buffer an editor shows becomes the most recently used, a
* buffer's editor closes with it, and its title follows its name. A file that cannot be opened
* is reported as a notification.
*/

using Termde.Core.Buffers;
using Termde.Core.Text;
using Termde.Core.Views;
using Termde.Sdk.Notifications;

namespace Termde.Core.Editors;

/**
* <summary>
* Opens buffers in editors and keeps the two in step. It belongs to the editor's loop
* thread, like the buffers and the workbench.
* </summary>
*/
public sealed class EditorService : IDisposable
{
    /** <summary>The buffers.</summary> */
    private readonly BufferManager _buffers;

    /** <summary>The workbench that shows the editors.</summary> */
    private readonly Workbench _workbench;

    /** <summary>Reports files that cannot be opened.</summary> */
    private readonly INotificationService _notifications;

    /**
    * <summary>
    * Starts keeping the buffers and the editors in step.
    * </summary>
    * <param name="buffers">The buffers.</param>
    * <param name="workbench">The workbench that shows the editors.</param>
    * <param name="notifications">Reports files that cannot be opened.</param>
    */
    public EditorService(BufferManager buffers, Workbench workbench, INotificationService notifications)
    {
        ArgumentNullException.ThrowIfNull(buffers);
        ArgumentNullException.ThrowIfNull(workbench);
        ArgumentNullException.ThrowIfNull(notifications);
        _buffers = buffers;
        _workbench = workbench;
        _notifications = notifications;
        _buffers.Changed += OnBufferChanged;
        _workbench.ActiveEditorChanged += OnActiveEditorChanged;
    }

    /**
    * <summary>
    * Opens a file, or the buffer already open for it, and shows it in an editor. A file that
    * cannot be opened (a folder, a binary file, one that cannot be read) is reported as an
    * error notification.
    * </summary>
    * <param name="path">The file.</param>
    * <returns>The editor; null when the file could not be opened.</returns>
    */
    public Editor? Open(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        EditorBuffer buffer;
        try
        {
            buffer = _buffers.Open(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or TextTooLongException)
        {
            _notifications.Post(NotificationSeverity.Error, $"Cannot open {path}: {exception.Message}", path);
            return null;
        }

        return Show(buffer);
    }

    /**
    * <summary>
    * Shows a buffer in its editor in the editor area, making the editor the first time.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <returns>The editor.</returns>
    */
    public Editor Show(EditorBuffer buffer)
    {
        return _workbench.ShowBuffer(buffer);
    }

    /**
    * <summary>
    * Stops keeping the buffers and the editors in step.
    * </summary>
    */
    public void Dispose()
    {
        _buffers.Changed -= OnBufferChanged;
        _workbench.ActiveEditorChanged -= OnActiveEditorChanged;
    }

    /**
    * <summary>
    * Closes a closed buffer's editor, and shows a renamed buffer's new name.
    * </summary>
    * <param name="sender">The buffer manager.</param>
    * <param name="change">The change.</param>
    */
    private void OnBufferChanged(object? sender, BufferChange change)
    {
        switch (change.Kind)
        {
            case BufferChangeKind.Closed:
                _workbench.CloseEditor(change.Buffer);
                break;
            case BufferChangeKind.PathChanged:
                _workbench.Editors.FirstOrDefault(editor => editor.Buffer == change.Buffer)?.Refresh();
                break;
        }
    }

    /**
    * <summary>
    * Makes the buffer the editor area now shows the most recently used.
    * </summary>
    * <param name="sender">The workbench.</param>
    * <param name="editor">The editor it shows; null for none.</param>
    */
    private void OnActiveEditorChanged(object? sender, Editor? editor)
    {
        if (editor is not null && !editor.Buffer.IsClosed)
        {
            _buffers.Activate(editor.Buffer);
        }
    }
}

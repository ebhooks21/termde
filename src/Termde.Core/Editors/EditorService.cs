/**
* EditorService.cs
* Author: Eric Hooks, 2026
* Purpose: Connects the buffers to the workbench's editors: opening a file opens its buffer
* and shows it in an editor, the buffer an editor shows becomes the most recently used,
* closing an editor's tab closes its buffer, a buffer's editor closes with it, and its tab
* and the status bar follow its name, its unsaved changes, and its file on disk and that
* file's properties. Closing the tab of a buffer with unsaved changes asks whether to save
* them. A file that cannot be opened, and a tab that cannot be closed, are reported as
* notifications.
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

    /** <summary>Reports files that cannot be opened, and tabs that cannot be closed.</summary> */
    private readonly INotificationService _notifications;

    /** <summary>Asks whether to save a buffer's changes before its tab closes; null to refuse with a warning.</summary> */
    private readonly FileActions? _files;

    /**
    * <summary>
    * Starts keeping the buffers and the editors in step.
    * </summary>
    * <param name="buffers">The buffers.</param>
    * <param name="workbench">The workbench that shows the editors.</param>
    * <param name="notifications">Reports files that cannot be opened, and tabs that cannot be closed.</param>
    * <param name="files">Asks whether to save a buffer's changes before its tab closes; null to refuse to close it, with a warning.</param>
    */
    public EditorService(BufferManager buffers, Workbench workbench, INotificationService notifications, FileActions? files = null)
    {
        ArgumentNullException.ThrowIfNull(buffers);
        ArgumentNullException.ThrowIfNull(workbench);
        ArgumentNullException.ThrowIfNull(notifications);
        _buffers = buffers;
        _workbench = workbench;
        _notifications = notifications;
        _files = files;
        _buffers.Changed += OnBufferChanged;
        _workbench.ActiveEditorChanged += OnActiveEditorChanged;
        _workbench.EditorCloseRequested += OnEditorCloseRequested;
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
        _workbench.EditorCloseRequested -= OnEditorCloseRequested;
    }

    /**
    * <summary>
    * Closes a closed buffer's editor, and refreshes the tab (and so the status bar) of a
    * buffer whose name, unsaved changes, file on disk, or file's properties changed (and the
    * editor of a buffer renamed or given another file type, whose settings can follow its new
    * path and type).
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
            case BufferChangeKind.PathChanged or BufferChangeKind.FileTypeChanged:
                _workbench.Editors.FirstOrDefault(editor => editor.Buffer == change.Buffer)?.Refresh();
                _workbench.RefreshTab(change.Buffer);
                break;
            case BufferChangeKind.ModifiedChanged or BufferChangeKind.DiskStateChanged or BufferChangeKind.PropertiesChanged:
                _workbench.RefreshTab(change.Buffer);
                break;
        }
    }

    /**
    * <summary>
    * Closes the buffer of an editor whose tab was closed, which closes the editor. For a
    * buffer with unsaved changes, the user is asked whether to save them first (Save, Don't
    * Save, or Cancel); without anyone to ask, it stays open, with a warning.
    * </summary>
    * <param name="sender">The workbench.</param>
    * <param name="editor">The editor.</param>
    */
    private void OnEditorCloseRequested(object? sender, Editor editor)
    {
        EditorBuffer buffer = editor.Buffer;
        if (buffer.IsClosed)
        {
            _workbench.CloseEditor(buffer);
            return;
        }

        if (buffer.IsModified && _files is not null)
        {
            _ = _files.CloseAsync(buffer);
            return;
        }

        try
        {
            _buffers.Close(buffer);
        }
        catch (InvalidOperationException exception)
        {
            _notifications.Post(NotificationSeverity.Warning, $"Cannot close the tab: {exception.Message}", buffer.Path);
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

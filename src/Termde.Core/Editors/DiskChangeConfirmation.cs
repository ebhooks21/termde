/**
* DiskChangeConfirmation.cs
* Author: Eric Hooks, 2026
* Purpose: Asks the user what to do with a buffer whose file changed on disk while it had
* unsaved changes: reload the file, or keep the changes to save over it. The question is
* taken back when the buffer closes or its file is no longer in conflict.
*/

using Microsoft.Extensions.Logging;
using Termde.Core.Buffers;
using Termde.Sdk.Notifications;
using Termde.Sdk.Threading;
using Termde.Sdk.Views;

namespace Termde.Core.Editors;

/**
* <summary>
* Asks about each buffer the buffer manager marks <see cref="DiskState.Changed"/> while it
* has unsaved changes, one question per buffer, in a confirmation: Reload
* (<see cref="BufferManager.Reload"/>) or Keep My Changes
* (<see cref="BufferManager.KeepChanges"/>, selected first, since it loses nothing). Escape
* decides later: the buffer stays marked, its tab says so, and saving it refuses to
* overwrite the file without asking. It belongs to the editor's loop thread.
* </summary>
*/
public sealed partial class DiskChangeConfirmation : IDisposable
{
    /** <summary>The id of the button that reloads the file.</summary> */
    public const string ReloadButton = "reload";

    /** <summary>The id of the button that keeps the buffer's changes.</summary> */
    public const string KeepButton = "keep";

    /** <summary>The question's title.</summary> */
    public const string Title = "File Changed on Disk";

    /** <summary>The buffers.</summary> */
    private readonly BufferManager _buffers;

    /** <summary>Asks the question.</summary> */
    private readonly IDialogService _dialogs;

    /** <summary>Where the buffers' changes are handled.</summary> */
    private readonly IEditorLoop _loop;

    /** <summary>Tells the user when a reload fails.</summary> */
    private readonly INotificationService _notifications;

    /** <summary>Records the answers.</summary> */
    private readonly ILogger<DiskChangeConfirmation> _logger;

    /** <summary>The buffers asked about, each with what takes its question back.</summary> */
    private readonly Dictionary<EditorBuffer, CancellationTokenSource> _asking = [];

    /**
    * <summary>
    * Creates the confirmation, which watches the buffers from now on.
    * </summary>
    * <param name="buffers">The buffers.</param>
    * <param name="dialogs">Asks the question.</param>
    * <param name="loop">Where the buffers' changes are handled.</param>
    * <param name="notifications">Tells the user when a reload fails.</param>
    * <param name="logger">Records the answers.</param>
    */
    public DiskChangeConfirmation(BufferManager buffers, IDialogService dialogs, IEditorLoop loop, INotificationService notifications, ILogger<DiskChangeConfirmation> logger)
    {
        ArgumentNullException.ThrowIfNull(buffers);
        _buffers = buffers;
        _dialogs = dialogs;
        _loop = loop;
        _notifications = notifications;
        _logger = logger;
        _buffers.Changed += OnBufferChanged;
    }

    /**
    * <summary>
    * Stops watching the buffers, and takes back the questions asked.
    * </summary>
    */
    public void Dispose()
    {
        _buffers.Changed -= OnBufferChanged;
        foreach (CancellationTokenSource question in _asking.Values)
        {
            question.Cancel();
        }

        _asking.Clear();
    }

    /**
    * <summary>
    * The question about a buffer.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <returns>The confirmation.</returns>
    */
    public static Confirmation Question(EditorBuffer buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        return new Confirmation
        {
            Title = Title,
            Message = $"{buffer.Name} changed on disk while it had unsaved changes. Reload it from the disk, or keep your changes and save over it?",
            Buttons = [new DialogButton(ReloadButton, "Reload"), new DialogButton(KeepButton, "Keep My Changes")],
            DefaultButton = 1,
        };
    }

    /**
    * <summary>
    * Asks about a buffer that came into conflict with its file, and takes the question back
    * from one that left it or closed. Handlers of the buffer manager's changes must not edit
    * buffers, so both happen on the loop, after the change.
    * </summary>
    * <param name="sender">The buffer manager.</param>
    * <param name="change">The change.</param>
    */
    private void OnBufferChanged(object? sender, BufferChange change)
    {
        if (change.Kind is BufferChangeKind.DiskStateChanged or BufferChangeKind.Closed)
        {
            EditorBuffer buffer = change.Buffer;
            _loop.Post(() => Update(buffer));
        }
    }

    /**
    * <summary>
    * Asks about a buffer in conflict with its file, unless it is asked about already, and
    * takes back the question about one that is not.
    * </summary>
    * <param name="buffer">The buffer.</param>
    */
    private void Update(EditorBuffer buffer)
    {
        bool conflict = InConflict(buffer);
        if (_asking.TryGetValue(buffer, out CancellationTokenSource? question))
        {
            if (!conflict)
            {
                _asking.Remove(buffer);
                question.Cancel();
            }

            return;
        }

        if (conflict)
        {
            CancellationTokenSource asked = new();
            _asking[buffer] = asked;
            _ = AskAsync(buffer, asked);
        }
    }

    /**
    * <summary>
    * Asks about a buffer, and does what the user chose on the loop.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <param name="question">Takes the question back.</param>
    * <returns>Done when the user answered, or the question was taken back.</returns>
    */
    private async Task AskAsync(EditorBuffer buffer, CancellationTokenSource question)
    {
        string? answer;
        try
        {
            answer = await _dialogs.ConfirmAsync(Question(buffer), question.Token);
        }
        catch (OperationCanceledException)
        {
            question.Dispose();
            return;
        }

        _loop.Post(() =>
        {
            if (_asking.TryGetValue(buffer, out CancellationTokenSource? asked) && ReferenceEquals(asked, question))
            {
                _asking.Remove(buffer);
            }

            question.Dispose();
            Answer(buffer, answer);
        });
    }

    /**
    * <summary>
    * Does what the user chose for a buffer still in conflict.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <param name="answer">The button pressed; null to decide later.</param>
    */
    private void Answer(EditorBuffer buffer, string? answer)
    {
        LogAnswered(buffer.Path, answer ?? "later");
        if (!InConflict(buffer))
        {
            return;
        }

        switch (answer)
        {
            case ReloadButton:
                try
                {
                    _buffers.Reload(buffer);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
                {
                    _notifications.Post(NotificationSeverity.Error, $"Cannot reload {buffer.Name}: {exception.Message}", buffer.Path);
                }

                break;
            case KeepButton:
                _buffers.KeepChanges(buffer);
                break;
        }
    }

    /**
    * <summary>
    * Whether a buffer is open, has unsaved changes, and its file changed on disk.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <returns>True when the user is to choose.</returns>
    */
    private bool InConflict(EditorBuffer buffer)
    {
        return buffer.DiskState == DiskState.Changed && buffer.IsModified && _buffers.Buffers.Contains(buffer);
    }

    /**
    * <summary>
    * Logs the user's choice.
    * </summary>
    * <param name="path">The buffer's file.</param>
    * <param name="answer">The choice.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "Asked about {Path}, changed on disk: {Answer}")]
    private partial void LogAnswered(string? path, string answer);
}

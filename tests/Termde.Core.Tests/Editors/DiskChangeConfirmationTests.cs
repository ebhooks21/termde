/**
* DiskChangeConfirmationTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the question about a buffer whose file changed on disk while it had
* unsaved changes: when it is asked, each answer (reload, keep the changes, decide later), a
* reload that fails, and the question taken back when the buffer closes or leaves the
* conflict.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Termde.Core.Buffers;
using Termde.Core.Configuration;
using Termde.Core.Editors;
using Termde.Core.Events;
using Termde.Core.Files;
using Termde.Core.Notifications;
using Termde.Sdk.Configuration;
using Termde.Sdk.Notifications;
using Termde.Sdk.Threading;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.Editors;

/**
* <summary>
* Tests for <see cref="DiskChangeConfirmation"/>.
* </summary>
*/
public sealed class DiskChangeConfirmationTests : IDisposable
{
    /** <summary>The test's folder.</summary> */
    private readonly string _folder = Directory.CreateTempSubdirectory("termde-disk-change-").FullName;

    /** <summary>The loop, which keeps posted work until the test runs it.</summary> */
    private readonly ManualLoop _loop = new();

    /** <summary>The notifications posted.</summary> */
    private readonly NotificationService _notifications;

    /** <summary>The buffers.</summary> */
    private readonly BufferManager _manager;

    /** <summary>Records the questions and lets the test answer them.</summary> */
    private readonly FakeDialogs _dialogs = new();

    /** <summary>The confirmation under test.</summary> */
    private readonly DiskChangeConfirmation _confirmation;

    /**
    * <summary>
    * Creates the buffer manager and the confirmation over a folder of its own.
    * </summary>
    */
    public DiskChangeConfirmationTests()
    {
        File.WriteAllText(Path.Combine(_folder, ".editorconfig"), "root = true\n");
        EventBus events = new(NullLogger<EventBus>.Instance);
        Settings settings = new();
        foreach (SettingDefinition setting in new FileSettings().GetSettings().Concat(new BufferSettings().GetSettings()))
        {
            settings.Register(setting);
        }

        _notifications = new NotificationService(events, TimeProvider.System, NullLogger<NotificationService>.Instance);
        _manager = new BufferManager(settings, _notifications, events, _loop, new FakeTimeProvider(), NullLogger<BufferManager>.Instance);
        _confirmation = new DiskChangeConfirmation(_manager, _dialogs, _loop, _notifications, NullLogger<DiskChangeConfirmation>.Instance);
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _confirmation.Dispose();
        _manager.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    /**
    * <summary>
    * A buffer with unsaved changes whose file changed on disk is asked about once, with
    * Keep My Changes selected; Reload reads the file again.
    * </summary>
    */
    [Fact]
    public void ReloadReadsTheFileAgain()
    {
        EditorBuffer buffer = Conflict("a.txt");
        (Confirmation question, TaskCompletionSource<string?> answer, _) = Assert.Single(_dialogs.Asked);
        Assert.Equal(DiskChangeConfirmation.Title, question.Title);
        Assert.Equal("a.txt changed on disk while it had unsaved changes. Reload it from the disk, or keep your changes and save over it?", question.Message);
        Assert.Equal([("reload", "Reload"), ("keep", "Keep My Changes")], question.Buttons.Select(button => (button.Id, button.Title)));
        Assert.Equal(1, question.DefaultButton);

        // Checked again, the buffer is still in conflict, and asked about already
        _manager.CheckAll();
        _loop.RunAll();
        Assert.Single(_dialogs.Asked);

        answer.SetResult(DiskChangeConfirmation.ReloadButton);
        _loop.RunAll();
        Assert.Equal("two", buffer.Text.Current.GetText());
        Assert.Equal(DiskState.InSync, buffer.DiskState);
        Assert.False(buffer.IsModified);
    }

    /**
    * <summary>
    * Keep My Changes keeps the buffer's text, modified, to save over the file; a later change
    * on disk is asked about again.
    * </summary>
    */
    [Fact]
    public void KeepMyChangesKeepsTheText()
    {
        EditorBuffer buffer = Conflict("a.txt");
        _dialogs.Asked[0].Answer.SetResult(DiskChangeConfirmation.KeepButton);
        _loop.RunAll();
        Assert.Equal("one!", buffer.Text.Current.GetText());
        Assert.Equal(DiskState.InSync, buffer.DiskState);
        Assert.True(buffer.IsModified);

        File.WriteAllText(buffer.Path!, "three, longer");
        _manager.CheckAll();
        _loop.RunAll();
        Assert.Equal(2, _dialogs.Asked.Count);
    }

    /**
    * <summary>
    * Escape decides later: the buffer stays in conflict, with its text, and is not asked
    * about again until it leaves the conflict.
    * </summary>
    */
    [Fact]
    public void EscapeDecidesLater()
    {
        EditorBuffer buffer = Conflict("a.txt");
        _dialogs.Asked[0].Answer.SetResult(null);
        _loop.RunAll();
        Assert.Equal("one!", buffer.Text.Current.GetText());
        Assert.Equal(DiskState.Changed, buffer.DiskState);
        _manager.CheckAll();
        _loop.RunAll();
        Assert.Single(_dialogs.Asked);
    }

    /**
    * <summary>
    * The question is taken back when the buffer closes, or leaves the conflict another way,
    * such as its file deleted; an answer that comes after the buffer left it does nothing.
    * </summary>
    */
    [Fact]
    public void TheQuestionIsTakenBack()
    {
        EditorBuffer closed = Conflict("a.txt");
        _manager.Close(closed, discardChanges: true);
        _loop.RunAll();
        Assert.True(_dialogs.Asked[0].Token.IsCancellationRequested);

        EditorBuffer deleted = Conflict("b.txt");
        File.Delete(deleted.Path!);
        _manager.CheckAll();
        _loop.RunAll();
        Assert.Equal(DiskState.Deleted, deleted.DiskState);
        Assert.True(_dialogs.Asked[1].Token.IsCancellationRequested);

        EditorBuffer kept = Conflict("c.txt");
        _manager.KeepChanges(kept);
        _dialogs.Asked[2].Answer.SetResult(DiskChangeConfirmation.ReloadButton);
        _loop.RunAll();
        Assert.Equal("one!", kept.Text.Current.GetText());
    }

    /**
    * <summary>
    * A buffer without unsaved changes is reloaded without a question.
    * </summary>
    */
    [Fact]
    public void UnmodifiedBuffersAreNotAskedAbout()
    {
        string path = Path.Combine(_folder, "a.txt");
        File.WriteAllText(path, "one");
        EditorBuffer buffer = _manager.Open(path);
        File.WriteAllText(path, "two");
        _manager.CheckAll();
        _loop.RunAll();
        Assert.Equal("two", buffer.Text.Current.GetText());
        Assert.Empty(_dialogs.Asked);
    }

    /**
    * <summary>
    * A reload that fails leaves the buffer in conflict, with its text, and says why.
    * </summary>
    */
    [Fact]
    public void AFailedReloadSaysWhy()
    {
        EditorBuffer buffer = Conflict("a.txt");
        File.Delete(buffer.Path!);
        _dialogs.Asked[0].Answer.SetResult(DiskChangeConfirmation.ReloadButton);
        _loop.RunAll();
        Assert.Equal("one!", buffer.Text.Current.GetText());
        Assert.Equal(DiskState.Changed, buffer.DiskState);
        Notification error = Assert.Single(_notifications.Recent, notification => notification.Severity == NotificationSeverity.Error);
        Assert.StartsWith("Cannot reload a.txt: ", error.Message, StringComparison.Ordinal);
    }

    /**
    * <summary>
    * Opens a file reading "one", types "!" at its end, writes "two" to the file, and checks
    * the disk, so the buffer is in conflict and asked about.
    * </summary>
    * <param name="name">The file's name.</param>
    * <returns>The buffer.</returns>
    */
    private EditorBuffer Conflict(string name)
    {
        string path = Path.Combine(_folder, name);
        File.WriteAllText(path, "one");
        EditorBuffer buffer = _manager.Open(path);
        buffer.Text.Insert(3, "!");
        File.WriteAllText(path, "two");
        int asked = _dialogs.Asked.Count;
        _manager.CheckAll();
        _loop.RunAll();
        Assert.Equal(DiskState.Changed, buffer.DiskState);
        Assert.Equal(asked + 1, _dialogs.Asked.Count);
        return buffer;
    }

    /**
    * <summary>
    * A dialog service that records the confirmations asked, for the test to answer; the
    * code waiting for an answer goes on as the test gives it.
    * </summary>
    */
    private sealed class FakeDialogs : IDialogService
    {
        /** <summary>The confirmations asked, in order, with their answers to give and their tokens.</summary> */
        public List<(Confirmation Question, TaskCompletionSource<string?> Answer, CancellationToken Token)> Asked { get; } = [];

        /** <inheritdoc/> */
        public Task<string?> ConfirmAsync(Confirmation confirmation, CancellationToken cancellationToken = default)
        {
            TaskCompletionSource<string?> answer = new();
            cancellationToken.Register(() => answer.TrySetCanceled(cancellationToken));
            Asked.Add((confirmation, answer, cancellationToken));
            return answer.Task;
        }

        /** <inheritdoc/> */
        public Task<string?> PromptAsync(TextPrompt prompt, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        /** <inheritdoc/> */
        public Task<IReadOnlyList<string>?> FillAsync(Form form, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        /** <inheritdoc/> */
        public Task<PickListItem<T>?> PickAsync<T>(PickList<T> list, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }
    }

    /**
    * <summary>
    * An editor loop that keeps posted work until the test runs it.
    * </summary>
    */
    private sealed class ManualLoop : IEditorLoop
    {
        /** <summary>The work posted, in order.</summary> */
        private readonly List<Action> _posted = [];

        /** <inheritdoc/> */
        public void Post(Action work)
        {
            lock (_posted)
            {
                _posted.Add(work);
            }
        }

        /**
        * <summary>
        * Runs the work posted, in order, and the work it posts, until none is left.
        * </summary>
        */
        public void RunAll()
        {
            while (true)
            {
                Action[] work;
                lock (_posted)
                {
                    work = [.. _posted];
                    _posted.Clear();
                }

                if (work.Length == 0)
                {
                    return;
                }

                foreach (Action item in work)
                {
                    item();
                }
            }
        }
    }
}

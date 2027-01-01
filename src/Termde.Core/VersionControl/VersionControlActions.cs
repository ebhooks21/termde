/**
* VersionControlActions.cs
* Author: Eric Hooks, 2026
* Purpose: What changes a repository: staging files and taking them back, discarding changes,
* and committing, with the questions each asks first and what it says when it fails.
*/

using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Termde.Core.Buffers;
using Termde.Core.Files;
using Termde.Core.Platform.Trash;
using Termde.Core.Views;
using Termde.Sdk.Notifications;
using Termde.Sdk.VersionControl;
using Termde.Sdk.Views;

namespace Termde.Core.VersionControl;

/**
* <summary>
* Changes repositories, one thing at a time. It belongs to the editor loop.
* </summary>
* <param name="repositories">The repositories, which are read again after each change.</param>
* <param name="buffers">The open files.</param>
* <param name="dialogs">Asks.</param>
* <param name="workbench">Says what was done.</param>
* <param name="notifications">Says what failed.</param>
* <param name="trash">Where discarded files that version control does not know go.</param>
* <param name="logger">The log.</param>
*/
public sealed partial class VersionControlActions(
    VersionControlService repositories,
    BufferManager buffers,
    IDialogService dialogs,
    Workbench workbench,
    INotificationService notifications,
    ITrash trash,
    ILogger<VersionControlActions> logger) : IDisposable
{
    /** <summary>The id of the view with what a command that failed printed.</summary> */
    public const string OutputViewId = "vcs.output";

    /** <summary>The button that goes on.</summary> */
    public const string AcceptButton = "accept";

    /** <summary>The button that does nothing.</summary> */
    public const string CancelButton = "cancel";

    /** <summary>Who the notifications are from.</summary> */
    private const string Source = "Git";

    /** <summary>The biggest file searched for what is left of a conflict, in bytes.</summary> */
    private const int MaxSearched = 5 * 1024 * 1024;

    /** <summary>How many things a question names before it counts the rest.</summary> */
    private const int MaxNamed = 5;

    /** <summary>How long the status bar says what was done.</summary> */
    private static readonly TimeSpan MessageDuration = TimeSpan.FromSeconds(5);

    /** <summary>How long the status bar says what is being done, at most; what was done replaces it.</summary> */
    private static readonly TimeSpan WorkingDuration = TimeSpan.FromHours(1);

    /** <summary>The repositories whose programs the user lets run, until termde ends.</summary> */
    private readonly HashSet<string> _allowed = new(FilePaths.Comparer);

    /** <summary>What was typed for commits that were not made, by what they were for.</summary> */
    private readonly Dictionary<(string Root, string For), (string Title, string Body)> _drafts = [];

    /** <summary>Stops what is under way; null while nothing is.</summary> */
    private CancellationTokenSource? _running;

    /** <summary>Whether a question is open, or something is under way.</summary> */
    private bool _busy;

    /**
    * <summary>
    * Stages changes. Of a file with a conflict, this says that it is resolved, so what is left of
    * one in it is asked about.
    * </summary>
    * <param name="selection">The files.</param>
    * <param name="cancellationToken">Takes questions back.</param>
    * <returns>A task that completes when it is done, or failed.</returns>
    */
    public Task StageAsync(ChangeSelection selection, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(selection);
        return AloneAsync(async () =>
        {
            if (selection.Group == ChangeGroup.Staged || selection.Files.Count == 0)
            {
                Say(selection.Group == ChangeGroup.Staged ? "This is staged already" : "There is nothing to stage");
                return;
            }

            if (selection.Group == ChangeGroup.Conflicts)
            {
                string[] marked = await Task.Run(() => selection.Files.Select(file => file.Path).Where(HasConflictMarks).ToArray(), cancellationToken);
                string question = $"{Name(selection.Repository, marked)} still {(marked.Length == 1 ? "has" : "have")} the marks of a conflict. Stage anyway, as resolved?";
                if (marked.Length > 0 && !await ConfirmAsync("Stage Conflicts", question, "Stage Anyway", isSafe: false, cancellationToken))
                {
                    return;
                }
            }

            string[] paths = PathsOf(selection.Files, staged: false);
            if (await ChangeAsync(selection.Repository, "stage", token => selection.Repository.Provider.StageAsync(selection.Repository.Repository, paths, token), cancellationToken))
            {
                int unsaved = CountUnsaved(path => paths.Any(staged => FilePaths.IsAtOrBelow(path, staged)));
                Say($"Staged {Name(selection.Repository, paths)}{(unsaved == 0 ? string.Empty : " as on disk, without unsaved changes")}");
            }
        });
    }

    /**
    * <summary>Takes what is staged back, leaving the files as they are.</summary>
    * <param name="selection">The files.</param>
    * <param name="cancellationToken">Takes questions back.</param>
    * <returns>A task that completes when it is done, or failed.</returns>
    */
    public Task UnstageAsync(ChangeSelection selection, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(selection);
        return AloneAsync(async () =>
        {
            if (selection.Group != ChangeGroup.Staged || selection.Files.Count == 0)
            {
                Say("There is nothing staged here");
                return;
            }

            string[] paths = PathsOf(selection.Files, staged: true);
            if (await ChangeAsync(selection.Repository, "unstage", token => selection.Repository.Provider.UnstageAsync(selection.Repository.Repository, paths, token), cancellationToken))
            {
                Say($"Unstaged {Name(selection.Repository, [.. selection.Files.Select(file => file.Path)])}");
            }
        });
    }

    /**
    * <summary>
    * Asks, and puts files back as they are staged; those version control does not know go to the
    * trash.
    * </summary>
    * <param name="selection">The files.</param>
    * <param name="cancellationToken">Takes the question back.</param>
    * <returns>A task that completes when it is done, or failed.</returns>
    */
    public Task DiscardAsync(ChangeSelection selection, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(selection);
        return AloneAsync(async () =>
        {
            if (selection.Group != ChangeGroup.Changes || selection.Files.Count == 0)
            {
                Say(selection.Group == ChangeGroup.Staged ? "Unstage it first, and then discard it" : selection.Group == ChangeGroup.Conflicts ? "Resolve the conflict in the file, and then stage it" : "There is nothing to discard");
                return;
            }

            // What is new has nothing to go back to
            string[] added = [.. selection.Files.Where(file => file.Unstaged is FileChangeKind.Untracked or FileChangeKind.Added or FileChangeKind.Renamed).Select(file => Path.TrimEndingDirectorySeparator(file.Path))];
            string[] changed = [.. selection.Files.Where(file => file.Unstaged is not (FileChangeKind.Untracked or FileChangeKind.Added)).Select(file => file.Unstaged == FileChangeKind.Renamed ? file.OriginalPath ?? file.Path : file.Path)];
            List<string> parts = [];
            if (changed.Length > 0)
            {
                parts.Add($"Discard the changes to {Name(selection.Repository, changed)}? What was changed since it was last staged or committed is lost, and this cannot be undone.");
            }

            if (added.Length > 0)
            {
                string folders = added.Any(Directory.Exists) ? ", with all that is in a folder" : string.Empty;
                parts.Add($"{(parts.Count == 0 ? "Move" : "This also moves")} {Name(selection.Repository, added)} to the trash{folders}{(parts.Count == 0 ? "?" : ".")}");
            }

            if (!await ConfirmAsync("Discard Changes", string.Join("\n\n", parts), changed.Length > 0 ? "Discard" : "Move to Trash", isSafe: false, cancellationToken))
            {
                return;
            }

            if (changed.Length > 0 && !await ChangeAsync(selection.Repository, "discard", token => selection.Repository.Provider.RestoreAsync(selection.Repository.Repository, changed, token), cancellationToken))
            {
                return;
            }

            foreach (string path in added)
            {
                try
                {
                    await buffers.DeleteAsync(path, () => Task.Run(() => trash.MoveToTrashAsync(path, CancellationToken.None), CancellationToken.None));
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    notifications.Post(NotificationSeverity.Error, $"Cannot move {Relative(selection.Repository, path)} to the trash: {exception.Message}", Source);
                    return;
                }
            }

            Say($"Discarded {Name(selection.Repository, [.. changed, .. added])}");
        });
    }

    /**
    * <summary>
    * Asks for a title and a message, and commits what is staged; all that changed, if the user
    * agrees, when nothing is.
    * </summary>
    * <param name="repository">The repository.</param>
    * <param name="amend">Whether the commit takes the place of the last one.</param>
    * <param name="cancellationToken">Takes the questions back.</param>
    * <returns>A task that completes when it is committed, or was not to be.</returns>
    */
    public Task CommitAsync(FollowedRepository repository, bool amend, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(repository);
        return AloneAsync(async () =>
        {
            int conflicts = SourceControlView.FilesOf(repository, ChangeGroup.Conflicts).Count();
            if (conflicts > 0)
            {
                Say($"{Count(conflicts, "file has a conflict", "files have conflicts")}: resolve and stage first");
                return;
            }

            if (await repository.Provider.GetCommitDraftAsync(repository.Repository, amend, cancellationToken) is not { } draft)
            {
                Say("There is no commit to amend");
                return;
            }

            int staged = SourceControlView.FilesOf(repository, ChangeGroup.Staged).Count();
            int rest = SourceControlView.FilesOf(repository, ChangeGroup.Changes).Count();
            bool stageAll = staged == 0 && !amend && !draft.EndsMerge;
            if (stageAll)
            {
                if (rest == 0)
                {
                    Say("There is nothing to commit");
                    return;
                }

                if (!await ConfirmAsync("Commit", $"Nothing is staged. Stage all changes ({Count(rest, "file", "files")}) and commit them?", "Stage All and Commit", isSafe: true, cancellationToken))
                {
                    return;
                }
            }

            (string Root, string For) key = (repository.Repository.Root, amend ? "amend " + repository.Status.Branch.Commit : draft.EndsMerge ? "merge" : string.Empty);
            (string Title, string Body) proposed = Split(draft.Message);
            if (await AskMessageAsync(repository, amend, stageAll ? rest : staged, key, _drafts.GetValueOrDefault(key, proposed), cancellationToken) is not var (title, body))
            {
                return;
            }

            // A message not touched stays as it was, whatever its shape
            string message = (title, body) == proposed ? draft.Message : body.Trim().Length == 0 ? title.Trim() : $"{title.Trim()}\n\n{body.Trim('\n')}";
            workbench.ShowStatusMessage("Committing…", WorkingDuration);
            bool isDone = await ChangeAsync(
                repository,
                amend ? "amend" : "commit",
                async token =>
                {
                    if (stageAll)
                    {
                        // As the files are now, and not as before the message was typed
                        FollowedRepository now = repositories.Find(repository.Repository.Root) ?? repository;
                        string[] paths = PathsOf(SourceControlView.FilesOf(now, ChangeGroup.Changes), staged: false);
                        OperationResult added = paths.Length == 0 ? new OperationResult(true, string.Empty) : await repository.Provider.StageAsync(repository.Repository, paths, token);
                        if (!added.Succeeded)
                        {
                            return added;
                        }
                    }

                    return await repository.Provider.CommitAsync(repository.Repository, message, amend, token);
                },
                cancellationToken);
            if (isDone)
            {
                _drafts.Remove(key);
                Say($"{(amend ? "Amended" : "Committed")} {title.Trim()}");
            }
        });
    }

    /** <summary>Stops what is under way, such as a hook that does not end.</summary> */
    public void Cancel()
    {
        if (_running is null)
        {
            Say("Git is not working on anything");
            return;
        }

        _running.Cancel();
    }

    /** <summary>Stops what is under way, as termde ends.</summary> */
    public void Dispose()
    {
        _running?.Cancel();
        _running?.Dispose();
    }

    /**
    * <summary>Asks for a commit's title and message, and keeps what was typed until it is committed.</summary>
    * <param name="repository">The repository.</param>
    * <param name="amend">Whether the commit takes the place of the last one.</param>
    * <param name="files">How many files it has.</param>
    * <param name="key">What the text is kept for.</param>
    * <param name="text">The text to begin with.</param>
    * <param name="cancellationToken">Takes the question back.</param>
    * <returns>The title and the message; null when the user gave none.</returns>
    */
    private async Task<(string Title, string Body)?> AskMessageAsync(FollowedRepository repository, bool amend, int files, (string Root, string For) key, (string Title, string Body) text, CancellationToken cancellationToken)
    {
        BranchStatus branch = repository.Status.Branch;
        List<string> about = [amend && files == 0 ? "Only the message changes: nothing is staged." : $"{Count(files, "file", "files")} {(files == 1 ? "goes" : "go")} into the commit."];
        if (amend && branch is { Upstream: { } upstream, Ahead: 0 })
        {
            about.Add($"The last commit is in {upstream} already, which will keep the one it has now.");
        }

        int unsaved = CountUnsaved(path => FilePaths.IsAtOrBelow(path, repository.Repository.Root));
        if (unsaved > 0)
        {
            about.Add($"{Count(unsaved, "open file has", "open files have")} unsaved changes, which do not.");
        }

        Form form = new()
        {
            Title = (amend ? "Amend Last Commit" : "Commit") + (branch.Name is { } name ? $" on {name}" : " without a branch"),
            Message = string.Join(' ', about),
            AcceptTitle = amend ? "Amend" : "Commit",
            Fields =
            [
                new FormField("Title") { Text = text.Title, Placeholder = "What the commit does, in a line" },
                new FormField("Message") { Text = text.Body, Placeholder = "Why, and anything else to know (optional)", IsMultiline = true },
            ],
            Validate = values => string.IsNullOrWhiteSpace(values[0]) ? "A commit needs a title" : null,
            TextChanged = values => _drafts[key] = (values[0], values[1]),
        };
        return await dialogs.FillAsync(form, cancellationToken) is [var title, var body] ? (title, body) : null;
    }

    /**
    * <summary>
    * Changes a repository, once the user lets its own programs run where its folder is not
    * trusted, and says why when it fails.
    * </summary>
    * <param name="repository">The repository.</param>
    * <param name="what">What is done, as in "cannot stage".</param>
    * <param name="change">Does it.</param>
    * <param name="cancellationToken">Takes the question back.</param>
    * <returns>Whether it was done.</returns>
    */
    private async Task<bool> ChangeAsync(FollowedRepository repository, string what, Func<CancellationToken, Task<OperationResult>> change, CancellationToken cancellationToken)
    {
        if (!await MayRunAsync(repository, cancellationToken))
        {
            workbench.ShowStatusMessage("Nothing was done", MessageDuration);
            return false;
        }

        OperationResult result;
        using (_running = new CancellationTokenSource())
        {
            try
            {
                result = await change(_running.Token);
            }
            catch (OperationCanceledException) when (_running.IsCancellationRequested)
            {
                Say("Stopped");
                return false;
            }
            finally
            {
                _running = null;
                repositories.Refresh();
            }
        }

        if (result.Succeeded)
        {
            return true;
        }

        LogFailed(what, repository.Repository.Root);
        workbench.ShowStatusMessage($"Cannot {what}", MessageDuration);
        string[] lines = [.. result.Output.Split('\n').Select(Clean)];
        string[] said = [.. lines.Where(line => line.Length > 0)];
        if (said.Length <= 1)
        {
            notifications.Post(NotificationSeverity.Error, $"Cannot {what}: {said.FirstOrDefault() ?? "git did not say why"}", Source);
            return false;
        }

        // As a hook's, which may say a lot
        workbench.OpenTextView(WorkbenchRegion.Editor, OutputViewId, "Git Output", [.. lines.Select(line => StyledLine.Plain(line))]);
        notifications.Post(NotificationSeverity.Error, $"Cannot {what}: {said[0]} (all of it is in the tab Git Output)", Source);
        return false;
    }

    /**
    * <summary>
    * Asks whether the programs that a repository names may run, where its folder is not trusted:
    * once until termde ends, and not when it names none.
    * </summary>
    * <param name="repository">The repository.</param>
    * <param name="cancellationToken">Takes the question back.</param>
    * <returns>Whether they may.</returns>
    */
    private async Task<bool> MayRunAsync(FollowedRepository repository, CancellationToken cancellationToken)
    {
        string root = repository.Repository.Root;
        if (repository.Repository.IsTrusted || _allowed.Contains(root))
        {
            return true;
        }

        IReadOnlyList<string>? programs = await repository.Provider.GetProgramsAsync(repository.Repository, cancellationToken);
        if (programs is { Count: 0 })
        {
            return true;
        }

        string which = programs is null ? "Git may run programs that this repository names, and which ones cannot be told." : $"Git will run what this repository names: {string.Join(", ", programs)}.";
        if (!await ConfirmAsync("Run the Repository's Programs?", $"{which} Allow it only if you trust who made {root}.", "Allow", isSafe: false, cancellationToken))
        {
            return false;
        }

        _allowed.Add(root);
        return true;
    }

    /**
    * <summary>Does something unless something else is under way.</summary>
    * <param name="work">What to do.</param>
    * <returns>A task that completes when it is done.</returns>
    */
    private async Task AloneAsync(Func<Task> work)
    {
        if (_busy)
        {
            Say("Git is still working on the last change");
            return;
        }

        _busy = true;
        try
        {
            await work();
        }
        finally
        {
            _busy = false;
        }
    }

    /**
    * <summary>Asks whether to go on.</summary>
    * <param name="title">The title.</param>
    * <param name="message">The question.</param>
    * <param name="accept">What the button that goes on says.</param>
    * <param name="isSafe">Whether that button is the one selected.</param>
    * <param name="cancellationToken">Takes the question back.</param>
    * <returns>Whether to.</returns>
    */
    private async Task<bool> ConfirmAsync(string title, string message, string accept, bool isSafe, CancellationToken cancellationToken)
    {
        Confirmation question = new()
        {
            Title = title,
            Message = message,
            Buttons = [new DialogButton(AcceptButton, accept), new DialogButton(CancelButton, "Cancel")],
            DefaultButton = isSafe ? 0 : 1,
        };
        return await dialogs.ConfirmAsync(question, cancellationToken) == AcceptButton;
    }

    /**
    * <summary>Lists the paths that files' changes concern: of a renamed one, the old one too.</summary>
    * <param name="files">The files.</param>
    * <param name="staged">Whether what is staged of them is meant, or the rest.</param>
    * <returns>The paths.</returns>
    */
    private static string[] PathsOf(IEnumerable<FileChange> files, bool staged)
    {
        return [.. files.SelectMany<FileChange, string>(file => (staged ? file.Staged : file.Unstaged) == FileChangeKind.Renamed && file.OriginalPath is { } original ? [original, file.Path] : [file.Path])];
    }

    /**
    * <summary>Splits a message into its title and the rest.</summary>
    * <param name="message">The message.</param>
    * <returns>The first line, and what is after it and the empty lines that follow.</returns>
    */
    private static (string Title, string Body) Split(string message)
    {
        int end = message.IndexOf('\n', StringComparison.Ordinal);
        return end < 0 ? (message, string.Empty) : (message[..end], message[end..].Trim('\n'));
    }

    /**
    * <summary>Tells whether a file has what a merge leaves where two changes met.</summary>
    * <param name="path">The file.</param>
    * <returns>Whether it does; false too when it cannot be read, or is gone.</returns>
    */
    private static bool HasConflictMarks(string path)
    {
        try
        {
            return new FileInfo(path) is { Exists: true, Length: <= MaxSearched } && File.ReadLines(path).Any(line => line.StartsWith("<<<<<<< ", StringComparison.Ordinal) || line.StartsWith(">>>>>>> ", StringComparison.Ordinal));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /**
    * <summary>Counts the open files with unsaved changes.</summary>
    * <param name="isMeant">Tells by a file's path whether to count it.</param>
    * <returns>How many.</returns>
    */
    private int CountUnsaved(Func<string, bool> isMeant)
    {
        return buffers.Buffers.Count(buffer => buffer is { IsModified: true, Path: { } path } && isMeant(path));
    }

    /**
    * <summary>Names files in a sentence.</summary>
    * <param name="repository">Their repository.</param>
    * <param name="paths">Their paths.</param>
    * <returns>The one's path, or how many they are, such as "3 files".</returns>
    */
    private static string Name(FollowedRepository repository, string[] paths)
    {
        return paths.Length switch
        {
            1 => Relative(repository, paths[0]),
            <= MaxNamed => string.Join(", ", paths.Select(path => Relative(repository, path))),
            _ => Count(paths.Length, "file", "files"),
        };
    }

    /**
    * <summary>Names a file by its path from the repository.</summary>
    * <param name="repository">The repository.</param>
    * <param name="path">Its path.</param>
    * <returns>The name.</returns>
    */
    private static string Relative(FollowedRepository repository, string path)
    {
        return Path.GetRelativePath(repository.Repository.Root, path);
    }

    /**
    * <summary>Writes a count.</summary>
    * <param name="count">It.</param>
    * <param name="one">What one is called.</param>
    * <param name="many">What others are.</param>
    * <returns>The text.</returns>
    */
    private static string Count(int count, string one, string many)
    {
        return $"{count.ToString(CultureInfo.InvariantCulture)} {(count == 1 ? one : many)}";
    }

    /**
    * <summary>Says something in the status bar.</summary>
    * <param name="text">What.</param>
    */
    private void Say(string text)
    {
        workbench.ShowStatusMessage(text, MessageDuration);
    }

    /**
    * <summary>Takes what is meant for a terminal out of a line: colors, and what a progress line said before.</summary>
    * <param name="line">The line.</param>
    * <returns>Its text.</returns>
    */
    private static string Clean(string line)
    {
        line = EscapeSequences().Replace(line, string.Empty).TrimEnd('\r');
        line = line[(line.LastIndexOf('\r') + 1)..].Replace("\t", "    ", StringComparison.Ordinal);
        return string.Concat(line.Where(character => !char.IsControl(character)));
    }

    /**
    * <summary>Matches what programs send a terminal to color text or move the cursor, or to name the window.</summary>
    * <returns>The expression.</returns>
    */
    [GeneratedRegex(@"\x1b(?:\[[0-?]*[ -/]*[@-~]|\][^\x07\x1b]*(?:\x07|\x1b\\)|[@-Z\\^_])", RegexOptions.CultureInvariant)]
    private static partial Regex EscapeSequences();

    /**
    * <summary>Logs a change that failed; what it printed may be private, and is shown instead.</summary>
    * <param name="what">What was done.</param>
    * <param name="root">The repository.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "Git could not {What} in {Root}")]
    private partial void LogFailed(string what, string root);
}

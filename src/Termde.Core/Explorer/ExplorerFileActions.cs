/**
* ExplorerFileActions.cs
* Author: Eric Hooks, 2026
* Purpose: What the Explorer's file commands do with the file or folder selected in it:
* creating a file or folder, renaming, moving, duplicating, and deleting to the trash or for
* good. Each asks what it needs, checking names as they are typed, works on the disk off the
* loop, has the open buffers follow, and selects the result in the tree. What cannot go to
* the trash is offered to be deleted permanently, with the reason (findings/0017). Failures
* are reported as notifications, never thrown.
*/

using Microsoft.Extensions.Logging;
using Termde.Core.Buffers;
using Termde.Core.Editors;
using Termde.Core.Files;
using Termde.Core.Platform.Trash;
using Termde.Sdk.Notifications;
using Termde.Sdk.Views;

namespace Termde.Core.Explorer;

/**
* <summary>
* Creates, renames, moves, duplicates, and deletes the Explorer's files and folders. It
* belongs to the editor's loop thread, as its questions and the buffers do; only the work on
* the disk runs off it. While one of its questions is open, another is not asked.
* </summary>
* <param name="explorer">The Explorer, whose selected item the actions are for.</param>
* <param name="files">Opens a file created, and turns paths typed into full ones and back.</param>
* <param name="buffers">The open buffers, which follow.</param>
* <param name="dialogs">Asks the questions.</param>
* <param name="workbench">Shows what was done in the status bar.</param>
* <param name="notifications">Reports what fails.</param>
* <param name="trash">Where deleted items go.</param>
* <param name="logger">The log.</param>
*/
public sealed partial class ExplorerFileActions(
    FileExplorer explorer,
    FileActions files,
    BufferManager buffers,
    IDialogService dialogs,
    IWorkbench workbench,
    INotificationService notifications,
    ITrash trash,
    ILogger<ExplorerFileActions> logger)
{
    /** <summary>The button that moves an item to the trash.</summary> */
    public const string TrashButton = "trash";

    /** <summary>The button that deletes an item for good.</summary> */
    public const string DeleteButton = "delete";

    /** <summary>The button that cancels.</summary> */
    public const string CancelButton = "cancel";

    /** <summary>How long the status bar says what was done.</summary> */
    private static readonly TimeSpan MessageDuration = TimeSpan.FromSeconds(5);

    /** <summary>How long the status bar says what is being done, at most; what was done replaces it.</summary> */
    private static readonly TimeSpan WorkingDuration = TimeSpan.FromHours(1);

    /** <summary>Whether one of the questions is open, or about to open.</summary> */
    private bool _asking;

    /**
    * <summary>
    * Asks for a name and creates a file in the folder selected, or in the folder of the file
    * selected, and opens it. The name may have folders before it, which are made, and a name
    * that ends with a slash makes a folder.
    * </summary>
    * <param name="cancellationToken">Takes the question back.</param>
    * <returns>A task that completes when the file is open, or nothing is to be done.</returns>
    */
    public Task CreateFileAsync(CancellationToken cancellationToken = default)
    {
        return CreateAsync(isFolder: false, cancellationToken);
    }

    /**
    * <summary>
    * Asks for a name and creates a folder in the folder selected, or in the folder of the
    * file selected. The name may have folders before it, which are made.
    * </summary>
    * <param name="cancellationToken">Takes the question back.</param>
    * <returns>A task that completes when the folder exists, or nothing is to be done.</returns>
    */
    public Task CreateFolderAsync(CancellationToken cancellationToken = default)
    {
        return CreateAsync(isFolder: true, cancellationToken);
    }

    /**
    * <summary>
    * Asks for a new name for the item selected, and renames it in its folder.
    * </summary>
    * <param name="cancellationToken">Takes the question back.</param>
    * <returns>A task that completes when it is renamed, or nothing is to be done.</returns>
    */
    public async Task RenameAsync(CancellationToken cancellationToken = default)
    {
        if (Selected("rename") is not { } path)
        {
            return;
        }

        string name = Path.GetFileName(path);
        string folder = Path.GetDirectoryName(path)!;
        TextPrompt prompt = new()
        {
            Title = "Rename",
            Message = $"The new name of {Display(path)}:",
            Text = name,
            Validate = typed => typed == name ? null : CheckName(typed) ?? CheckFree(Path.Combine(folder, typed), path),
        };
        if (await AskAsync(() => dialogs.PromptAsync(prompt, cancellationToken)) is { } typed && typed != name)
        {
            await MoveAsync("rename", path, Path.Combine(folder, typed));
        }
    }

    /**
    * <summary>
    * Asks for a new path for the item selected, from the workspace folder or "~", and moves
    * it there; a path that is a folder moves it into that folder.
    * </summary>
    * <param name="cancellationToken">Takes the question back.</param>
    * <returns>A task that completes when it moved, or nothing is to be done.</returns>
    */
    public async Task MoveAsync(CancellationToken cancellationToken = default)
    {
        if (Selected("move") is not { } path)
        {
            return;
        }

        TextPrompt prompt = new()
        {
            Title = "Move",
            Message = $"Where to move {Display(path)}: a folder, or a new path, from the workspace folder or from ~:",
            Text = Display(path),
            Validate = typed => CheckMove(typed, path, out _),
        };
        if (await AskAsync(() => dialogs.PromptAsync(prompt, cancellationToken)) is { } typed
            && CheckMove(typed, path, out string target) is null && target != path)
        {
            await MoveAsync("move", path, target);
        }
    }

    /**
    * <summary>
    * Asks for a name for a copy of the item selected, suggesting a free one, and copies it
    * beside the original, as it is on disk.
    * </summary>
    * <param name="cancellationToken">Takes the question back.</param>
    * <returns>A task that completes when it is copied, or nothing is to be done.</returns>
    */
    public async Task DuplicateAsync(CancellationToken cancellationToken = default)
    {
        if (Selected("duplicate") is not { } path)
        {
            return;
        }

        string folder = Path.GetDirectoryName(path)!;
        TextPrompt prompt = new()
        {
            Title = "Duplicate",
            Message = $"The name of the copy of {Display(path)}:",
            Text = FileOperations.CopyName(path),
            Validate = typed => CheckName(typed) ?? CheckFree(Path.Combine(folder, typed)),
        };
        if (await AskAsync(() => dialogs.PromptAsync(prompt, cancellationToken)) is not { } typed)
        {
            return;
        }

        string copy = Path.Combine(folder, typed);
        workbench.ShowStatusMessage($"Copying {Display(path)}...", WorkingDuration);
        try
        {
            int leftOut = await Task.Run(() => FileOperations.Copy(path, copy), CancellationToken.None);
            LogCopied(path, copy);
            Say($"Copied {Display(path)} as {typed}");
            if (leftOut > 0)
            {
                notifications.Post(NotificationSeverity.Warning, $"{typed} does not have {leftOut} of what {Display(path)} has: pipes, sockets, and devices cannot be copied.", typed);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ReportCannot("copy", path, exception);
            return;
        }

        explorer.RefreshFolder(folder);
        await explorer.RevealAsync(copy);
    }

    /**
    * <summary>
    * Asks, and deletes the item selected: to the trash, or, when that is not possible and the
    * user agrees, for good. The buffers open for it close, except those with unsaved changes.
    * </summary>
    * <param name="permanently">Whether to delete it for good without trying the trash.</param>
    * <param name="cancellationToken">Takes the question back.</param>
    * <returns>A task that completes when it is deleted, or nothing is to be done.</returns>
    */
    public async Task DeleteAsync(bool permanently, CancellationToken cancellationToken = default)
    {
        if (Selected("delete") is not { } path)
        {
            return;
        }

        if (permanently)
        {
            if (await ConfirmAsync(DeleteQuestion(path, reason: null), cancellationToken) == DeleteButton)
            {
                await DeletePermanentlyAsync(path);
            }

            return;
        }

        if (await ConfirmAsync(TrashQuestion(path), cancellationToken) != TrashButton)
        {
            return;
        }

        try
        {
            await buffers.DeleteAsync(path, () => Task.Run(() => trash.MoveToTrashAsync(path, CancellationToken.None)));
            Deleted(path, $"Moved {Display(path)} to the trash");
        }
        catch (FileNotFoundException exception)
        {
            ReportCannot("delete", path, exception);
            explorer.RefreshFolder(Path.GetDirectoryName(path)!);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogNotTrashed(path, exception.Message);
            if (await ConfirmAsync(DeleteQuestion(path, exception.Message), cancellationToken) == DeleteButton)
            {
                await DeletePermanentlyAsync(path);
            }
        }
    }

    /**
    * <summary>
    * Asks for a name and creates a file or folder in the folder selected, or in the folder of
    * the file selected; the workspace folder when nothing is.
    * </summary>
    * <param name="isFolder">Whether to create a folder, also when the name does not end with a slash.</param>
    * <param name="cancellationToken">Takes the question back.</param>
    * <returns>A task that completes when it exists, or nothing is to be done.</returns>
    */
    private async Task CreateAsync(bool isFolder, CancellationToken cancellationToken)
    {
        string selected = explorer.SelectedPath ?? explorer.Root;
        string folder = Directory.Exists(selected) ? selected : Path.GetDirectoryName(selected)!;
        string place = folder == explorer.Root ? "the workspace folder" : Display(folder);
        TextPrompt prompt = new()
        {
            Title = isFolder ? "New Folder" : "New File",
            Message = isFolder
                ? $"The folder's name in {place}; a name such as a/b makes both:"
                : $"The file's name in {place}; a name such as a/b.txt makes the folder too, and one such as a/ only a folder:",
            Validate = typed => CheckNew(typed, folder),
        };
        if (await AskAsync(() => dialogs.PromptAsync(prompt, cancellationToken)) is not { } typed)
        {
            return;
        }

        isFolder |= typed.EndsWith('/');
        string path = Path.Combine([folder, .. typed.Split('/', StringSplitOptions.RemoveEmptyEntries)]);
        try
        {
            await Task.Run(() => Create(path, isFolder), CancellationToken.None);
            LogCreated(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ReportCannot("create", path, exception);
            return;
        }

        explorer.RefreshFolder(folder);
        await explorer.RevealAsync(path);
        if (!isFolder)
        {
            files.Open(path);
        }
    }

    /**
    * <summary>
    * Creates a file or folder on disk.
    * </summary>
    * <param name="path">Its full path.</param>
    * <param name="isFolder">Whether it is a folder.</param>
    */
    private static void Create(string path, bool isFolder)
    {
        if (isFolder)
        {
            FileOperations.CreateFolder(path);
        }
        else
        {
            FileOperations.CreateFile(path);
        }
    }

    /**
    * <summary>
    * Moves an item on disk with the buffers open for it, and selects it at its new place,
    * a folder expanded as it was, with the folders below it.
    * </summary>
    * <param name="doing">What is being done: "rename" or "move".</param>
    * <param name="path">Its full path.</param>
    * <param name="target">Its new full path.</param>
    * <returns>A task that completes when it moved, or the failure is reported.</returns>
    */
    private async Task MoveAsync(string doing, string path, string target)
    {
        string was = Display(path);
        string[] expanded = [.. explorer.ExpandedFolders.Where(folder => FilePaths.IsAtOrBelow(folder, path))];
        workbench.ShowStatusMessage($"Moving {was}...", WorkingDuration);
        try
        {
            await buffers.MoveAsync(path, target, () => Task.Run(() => FileOperations.Move(path, target)));
            LogMoved(path, target);
            Say($"Moved {was} to {Display(target)}");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            ReportCannot(doing, path, exception);
            return;
        }

        explorer.ExpandFolders(expanded.Select(folder => FilePaths.Comparer.Equals(folder, path) ? target : Path.Combine(target, Path.GetRelativePath(path, folder))));
        explorer.RefreshFolder(Path.GetDirectoryName(path)!);
        await explorer.RevealAsync(target);
    }

    /**
    * <summary>
    * Deletes an item for good, with the buffers open for it.
    * </summary>
    * <param name="path">Its full path.</param>
    * <returns>A task that completes when it is deleted, or the failure is reported.</returns>
    */
    private async Task DeletePermanentlyAsync(string path)
    {
        workbench.ShowStatusMessage($"Deleting {Display(path)}...", WorkingDuration);
        try
        {
            await buffers.DeleteAsync(path, () => Task.Run(() => FileOperations.Delete(path)));
            Deleted(path, $"Deleted {Display(path)}");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Part of a folder may be gone
            ReportCannot("delete", path, exception);
            explorer.RefreshFolder(Path.GetDirectoryName(path)!);
        }
    }

    /**
    * <summary>
    * Says that an item was deleted, and takes it out of the tree.
    * </summary>
    * <param name="path">Its full path.</param>
    * <param name="message">What was done.</param>
    */
    private void Deleted(string path, string message)
    {
        LogDeleted(path);
        Say(message);
        explorer.RefreshFolder(Path.GetDirectoryName(path)!);
    }

    /**
    * <summary>
    * Checks a name typed for a new file or folder, which may have folders before it.
    * </summary>
    * <param name="typed">The name, with / between folders.</param>
    * <param name="folder">The full path of the folder it goes in.</param>
    * <returns>What is wrong with it; null when it will do.</returns>
    */
    private string? CheckNew(string typed, string folder)
    {
        string[] names = typed.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (names.Length == 0)
        {
            return "Enter a name.";
        }

        if (typed.StartsWith('/'))
        {
            return "Leave out the / before the name.";
        }

        string path = folder;
        for (int index = 0; index < names.Length; index++)
        {
            if (CheckName(names[index]) is { } problem)
            {
                return problem;
            }

            path = Path.Combine(path, names[index]);
            if (index < names.Length - 1 && Path.Exists(path) && !Directory.Exists(path))
            {
                return $"{Display(path)} is a file, not a folder.";
            }
        }

        return CheckFree(path);
    }

    /**
    * <summary>
    * Checks a path typed to move an item to.
    * </summary>
    * <param name="typed">The path typed.</param>
    * <param name="path">The item's full path.</param>
    * <param name="target">The new full path: in the folder typed, when it is one; the item's own when something is wrong.</param>
    * <returns>What is wrong with it; null when it will do, also when it is the item's own.</returns>
    */
    private string? CheckMove(string typed, string path, out string target)
    {
        target = path;
        if (string.IsNullOrWhiteSpace(typed))
        {
            return "Enter the new path.";
        }

        // As it was suggested, which a name that ends with a space would not resolve to
        if (typed == Display(path))
        {
            return null;
        }

        string full;
        try
        {
            full = Path.TrimEndingDirectorySeparator(files.Resolve(typed));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return "That is not a path.";
        }

        if (FilePaths.Comparer.Equals(full, path))
        {
            return null;
        }

        if (Directory.Exists(full))
        {
            full = Path.Combine(full, Path.GetFileName(path));
        }
        else if (typed.TrimEnd().EndsWith('/'))
        {
            return $"The folder {Display(full)} does not exist.";
        }

        // A folder typed may be the one it is in
        if (FilePaths.Comparer.Equals(full, path))
        {
            return null;
        }

        if (FilePaths.IsAtOrBelow(full, path))
        {
            return Directory.Exists(path) ? "A folder cannot be moved into itself." : $"{Display(path)} is a file, not a folder.";
        }

        if (Path.GetDirectoryName(full) is { } folder && !Directory.Exists(folder))
        {
            return $"The folder {Display(folder)} does not exist.";
        }

        string? problem = CheckFree(full);
        if (problem is null)
        {
            target = full;
        }

        return problem;
    }

    /**
    * <summary>
    * Checks a name typed, without folders.
    * </summary>
    * <param name="name">The name.</param>
    * <returns>What is wrong with it; null when it will do.</returns>
    */
    private static string? CheckName(string name)
    {
        return string.IsNullOrWhiteSpace(name) ? "Enter a name."
            : name.Contains('/') ? "A name cannot have a / in it."
            : name is "." or ".." ? $"{name} is not a name."
            : name.IndexOfAny(Path.GetInvalidFileNameChars()) is >= 0 and int index ? $"A name cannot have the character U+{(int)name[index]:X4} in it."
            : char.IsWhiteSpace(name[0]) || char.IsWhiteSpace(name[^1]) ? "The name starts or ends with a space."
            : null;
    }

    /**
    * <summary>
    * Checks that a path is free: nothing exists there, and no tab has a file open there that
    * is not on disk yet.
    * </summary>
    * <param name="path">The full path.</param>
    * <param name="item">The item that takes it, whose name may differ only in case where the file system ignores case; null for a new one.</param>
    * <returns>What is wrong with it; null when it is free.</returns>
    */
    private string? CheckFree(string path, string? item = null)
    {
        return item is not null && FilePaths.Comparer.Equals(path, item) ? null
            : Path.Exists(path) ? $"{Display(path)} already exists."
            : buffers.FindAtOrBelow(path) is [EditorBuffer open, ..] ? $"{open.Name} is open in another tab; close it first."
            : null;
    }

    /**
    * <summary>
    * Asks a question, unless one is open already, as when a key is pressed twice before the
    * first one opens.
    * </summary>
    * <param name="ask">Asks it.</param>
    * <returns>The answer; null for none.</returns>
    */
    private async Task<string?> AskAsync(Func<Task<string?>> ask)
    {
        if (_asking)
        {
            return null;
        }

        _asking = true;
        try
        {
            return await ask();
        }
        finally
        {
            _asking = false;
        }
    }

    /**
    * <summary>
    * Asks a question answered with a button, unless one is open already.
    * </summary>
    * <param name="question">The question.</param>
    * <param name="cancellationToken">Takes it back.</param>
    * <returns>The button pressed; null for none.</returns>
    */
    private Task<string?> ConfirmAsync(Confirmation question, CancellationToken cancellationToken)
    {
        return AskAsync(() => dialogs.ConfirmAsync(question, cancellationToken));
    }

    /**
    * <summary>
    * The question before an item goes to the trash.
    * </summary>
    * <param name="path">Its full path.</param>
    * <returns>The question.</returns>
    */
    private Confirmation TrashQuestion(string path)
    {
        return new Confirmation
        {
            Title = "Delete",
            Message = $"Move {Describe(path)} to the trash?{Unsaved(path)}",
            Buttons = [new DialogButton(TrashButton, "Move to Trash"), new DialogButton(CancelButton, "Cancel")],
        };
    }

    /**
    * <summary>
    * The question before an item is deleted for good, with Cancel selected.
    * </summary>
    * <param name="path">Its full path.</param>
    * <param name="reason">Why it cannot go to the trash; null when the user asked for this.</param>
    * <returns>The question.</returns>
    */
    private Confirmation DeleteQuestion(string path, string? reason)
    {
        string why = string.Empty;
        if (reason is not null)
        {
            // The trash's reasons mostly start with the full path, shown as the rest of the question shows it
            string sentence = string.Join(' ', reason.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).TrimEnd('.');
            why = sentence.StartsWith(path, StringComparison.Ordinal) ? $"{Display(path)}{sentence[path.Length..]}. " : $"{Display(path)} cannot go to the trash: {sentence}. ";
        }

        return new Confirmation
        {
            Title = "Delete Permanently",
            Message = $"{why}Delete {Describe(path)} permanently? This cannot be undone.{Unsaved(path)}",
            Buttons = [new DialogButton(DeleteButton, "Delete Permanently"), new DialogButton(CancelButton, "Cancel")],
            DefaultButton = 1,
        };
    }

    /**
    * <summary>
    * Names an item for a question: a folder with everything in it, and a link as itself.
    * </summary>
    * <param name="path">Its full path.</param>
    * <returns>What it is and its path.</returns>
    */
    private string Describe(string path)
    {
        bool isFolder = Directory.Exists(path);
        FileSystemInfo entry = isFolder ? new DirectoryInfo(path) : new FileInfo(path);
        return entry.LinkTarget is not null ? $"the link {Display(path)}, not what it leads to,"
            : isFolder ? $"the folder {Display(path)} and everything in it"
            : Display(path);
    }

    /**
    * <summary>
    * Says which open files below an item have unsaved changes, which their tabs keep.
    * </summary>
    * <param name="path">The item's full path.</param>
    * <returns>A sentence after a space; empty when there are none.</returns>
    */
    private string Unsaved(string path)
    {
        List<EditorBuffer> unsaved = [.. buffers.FindAtOrBelow(path).Where(buffer => buffer.IsModified)];
        return unsaved.Count switch
        {
            0 => string.Empty,
            1 => $" {unsaved[0].Name} has unsaved changes: its tab stays open with them.",
            _ => $" {unsaved.Count} open files have unsaved changes: their tabs stay open with them.",
        };
    }

    /**
    * <summary>
    * Shows a path as the user types it.
    * </summary>
    * <param name="path">The full path.</param>
    * <returns>The path from the workspace folder, or from "~".</returns>
    */
    private string Display(string path)
    {
        return files.Display(path);
    }

    /**
    * <summary>
    * Says what was done in the status bar, in place of what was being done.
    * </summary>
    * <param name="message">What was done.</param>
    */
    private void Say(string message)
    {
        workbench.ShowStatusMessage(message, MessageDuration);
    }

    /**
    * <summary>
    * Gives the item the commands on an item act on: the one selected, unless it is one of
    * the workspace's folders the tree shows at its top, which only the workspace file adds
    * and takes away, so the user is told and nothing is done.
    * </summary>
    * <param name="doing">What would be done, for the message, such as "rename".</param>
    * <returns>The item's full path, or null when nothing is to be done.</returns>
    */
    private string? Selected(string doing)
    {
        if (explorer.SelectedPath is not { } path)
        {
            return null;
        }

        if (explorer.IsWorkspaceFolder(path))
        {
            string name = Display(path);
            notifications.Post(NotificationSeverity.Information, $"Cannot {doing} {name} here: it is a folder of the workspace, which .termde/workspace.toml lists.", name);
            return null;
        }

        return path;
    }

    /**
    * <summary>
    * Reports that something could not be done to an item, and stops saying it is being done.
    * </summary>
    * <param name="doing">What, such as "rename".</param>
    * <param name="path">The item's full path.</param>
    * <param name="exception">Why.</param>
    */
    private void ReportCannot(string doing, string path, Exception exception)
    {
        string name = Display(path);
        LogFailed(doing, path, exception.Message);
        Say($"Could not {doing} {name}");
        notifications.Post(NotificationSeverity.Error, $"Cannot {doing} {name}: {exception.Message}", name);
    }

    /**
    * <summary>Logs a file or folder created.</summary>
    * <param name="path">Its full path.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "Created {Path}")]
    private partial void LogCreated(string path);

    /**
    * <summary>Logs a file or folder moved.</summary>
    * <param name="path">Where it was.</param>
    * <param name="target">Where it is.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "Moved {Path} to {Target}")]
    private partial void LogMoved(string path, string target);

    /**
    * <summary>Logs a file or folder copied.</summary>
    * <param name="path">The original.</param>
    * <param name="copy">The copy.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "Copied {Path} to {Copy}")]
    private partial void LogCopied(string path, string copy);

    /**
    * <summary>Logs a file or folder deleted, to the trash or for good.</summary>
    * <param name="path">Where it was.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted {Path}")]
    private partial void LogDeleted(string path);

    /**
    * <summary>Logs an item that cannot go to the trash.</summary>
    * <param name="path">The item.</param>
    * <param name="reason">Why.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "Cannot move {Path} to the trash: {Reason}")]
    private partial void LogNotTrashed(string path, string reason);

    /**
    * <summary>Logs something that could not be done.</summary>
    * <param name="doing">What.</param>
    * <param name="path">To which item.</param>
    * <param name="reason">Why.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "Cannot {Doing} {Path}: {Reason}")]
    private partial void LogFailed(string doing, string path, string reason);
}

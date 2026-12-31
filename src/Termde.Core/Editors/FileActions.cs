/**
* FileActions.cs
* Author: Eric Hooks, 2026
* Purpose: What the file commands do that may need the user's answer: opening a file (asking
* before a binary one), saving (answering a file changed on disk, text the encoding cannot
* hold, and a read-only file with questions), Save As (asking for the path, and before
* replacing a file), saving every buffer, closing a buffer and quitting with unsaved changes
* (Save, Don't Save, or Cancel), reverting, reopening in an encoding, saving in an encoding,
* changing the line ending, and choosing the file type. Failures are reported as notifications, never thrown. A
* question already open is not asked again, as when a key is pressed twice before it opens.
*/

using Termde.Core.Buffers;
using Termde.Core.Configuration;
using Termde.Core.Files;
using Termde.Core.FileTypes;
using Termde.Core.Text;
using Termde.Core.Views;
using Termde.Sdk.FileTypes;
using Termde.Sdk.Notifications;
using Termde.Sdk.Text;
using Termde.Sdk.Threading;
using Termde.Sdk.Views;

namespace Termde.Core.Editors;

/**
* <summary>
* Opens, saves, and closes buffers, asking the user where the answer is theirs. It belongs to
* the editor's loop thread: its methods start there, and their awaits come back there through
* the loop's synchronization context. Every method reports what fails as a notification and
* returns, so a command that runs one never fails because of a file. It opens files for
* features through <see cref="IFileOpener"/> too.
* </summary>
*/
public sealed class FileActions : IFileOpener
{
    /** <summary>The button that saves.</summary> */
    public const string SaveButton = "save";

    /** <summary>The button that closes or quits without saving.</summary> */
    public const string DontSaveButton = "dontSave";

    /** <summary>The button that cancels.</summary> */
    public const string CancelButton = "cancel";

    /** <summary>The button that saves over a file changed on disk.</summary> */
    public const string OverwriteButton = "overwrite";

    /** <summary>The button that reloads a file changed on disk.</summary> */
    public const string ReloadButton = "reload";

    /** <summary>The button that saves in UTF-8 instead.</summary> */
    public const string Utf8Button = "utf8";

    /** <summary>The button that saves under another path.</summary> */
    public const string SaveAsButton = "saveAs";

    /** <summary>The button that replaces an existing file, or opens a binary one.</summary> */
    public const string ConfirmButton = "confirm";

    /** <summary>How many file names a question about several buffers lists before "and N more".</summary> */
    private const int NamesListed = 5;

    /** <summary>The buffers.</summary> */
    private readonly BufferManager _buffers;

    /** <summary>Shows buffers in editors.</summary> */
    private readonly Workbench _workbench;

    /** <summary>Asks the questions.</summary> */
    private readonly IDialogService _dialogs;

    /** <summary>Reports what fails.</summary> */
    private readonly INotificationService _notifications;

    /** <summary>Where paths typed by the user start from, and how paths are shown.</summary> */
    private readonly ConfigurationFiles _files;

    /** <summary>Where a question about a file named on the command line is asked from.</summary> */
    private readonly IEditorLoop _loop;

    /** <summary>The buffers being asked about before they close.</summary> */
    private readonly HashSet<EditorBuffer> _closing = [];

    /** <summary>The buffers whose Save As prompt is open.</summary> */
    private readonly HashSet<EditorBuffer> _savingAs = [];

    /** <summary>Whether the question before quitting is open.</summary> */
    private bool _quitting;

    /** <summary>The title of the item of Change File Type that has the file type detected again.</summary> */
    public const string AutoDetectTitle = "Auto Detect";

    /**
    * <summary>
    * Creates the actions.
    * </summary>
    * <param name="buffers">The buffers.</param>
    * <param name="workbench">Shows buffers in editors.</param>
    * <param name="dialogs">Asks the questions.</param>
    * <param name="notifications">Reports what fails.</param>
    * <param name="files">Where paths typed by the user start from: the workspace folder.</param>
    * <param name="loop">The editor's loop.</param>
    */
    public FileActions(BufferManager buffers, Workbench workbench, IDialogService dialogs, INotificationService notifications, ConfigurationFiles files, IEditorLoop loop)
    {
        ArgumentNullException.ThrowIfNull(buffers);
        ArgumentNullException.ThrowIfNull(workbench);
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(notifications);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(loop);
        _buffers = buffers;
        _workbench = workbench;
        _dialogs = dialogs;
        _notifications = notifications;
        _files = files;
        _loop = loop;
    }

    /** <summary>The folder paths typed by the user start from.</summary> */
    public string WorkspaceFolder => _files.WorkspaceFolder;

    /**
    * <summary>
    * Opens a file, or the buffer already open for it, in an editor on top. A file that looks
    * binary is asked about on the loop, after this returns, and opens if the user agrees; a
    * file that cannot be opened is reported.
    * </summary>
    * <param name="path">The file.</param>
    * <returns>The editor; null when the file did not open now.</returns>
    */
    public Editor? Open(string path)
    {
        return Open(path, EditorPlacement.OwnTab);
    }

    /**
    * <summary>
    * Opens a file, or the buffer already open for it, in an editor on top, a new editor
    * going where the placement says. A file that looks binary is asked about on the loop,
    * after this returns, and opens there if the user agrees; a file that cannot be opened is
    * reported.
    * </summary>
    * <param name="path">The file.</param>
    * <param name="placement">Where a new editor goes: a tab of its own, or the tab on top.</param>
    * <returns>The editor; null when the file did not open now.</returns>
    */
    public Editor? Open(string path, EditorPlacement placement)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        try
        {
            return _workbench.ShowBuffer(_buffers.Open(path), placement);
        }
        catch (NotTextFileException)
        {
            _loop.Post(() => _ = OpenBinaryAsync(path, placement));
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or TextTooLongException)
        {
            ReportCannot("open", path, exception);
            return null;
        }
    }

    /** <inheritdoc/> */
    public bool OpenFile(string path, EditorPlacement placement = EditorPlacement.OwnTab)
    {
        return Open(path, placement) is not null;
    }

    /**
    * <summary>
    * Creates an untitled buffer, and shows it in an editor on top.
    * </summary>
    * <returns>The editor.</returns>
    */
    public Editor New()
    {
        return _workbench.ShowBuffer(_buffers.CreateUntitled());
    }

    /**
    * <summary>
    * Saves a buffer: to its file, or, for an untitled buffer, under a path the user enters.
    * A file changed on disk since asks whether to overwrite or reload it; text its encoding
    * cannot hold offers UTF-8; a read-only file offers Save As.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <param name="cancellationToken">Takes the questions back.</param>
    * <returns>True when the buffer was saved.</returns>
    */
    public async Task<bool> SaveAsync(EditorBuffer buffer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        if (buffer.Path is null)
        {
            return await SaveAsAsync(buffer, cancellationToken);
        }

        bool overwrite = false;
        while (true)
        {
            try
            {
                await _buffers.SaveAsync(buffer, overwrite, cancellationToken: cancellationToken);
                return true;
            }
            catch (FileChangedOnDiskException)
            {
                switch (await _dialogs.ConfirmAsync(ChangedOnDiskQuestion(buffer), cancellationToken))
                {
                    case OverwriteButton:
                        overwrite = true;
                        continue;
                    case ReloadButton:
                        Revert(buffer);
                        return false;
                    default:
                        return false;
                }
            }
            catch (UnencodableTextException exception)
            {
                if (!await SwitchToUtf8Async(buffer, exception, cancellationToken))
                {
                    return false;
                }
            }
            catch (UnauthorizedAccessException)
            {
                string? answer = await _dialogs.ConfirmAsync(ReadOnlyQuestion(buffer), cancellationToken);
                return answer == SaveAsButton && await SaveAsAsync(buffer, cancellationToken);
            }
            catch (Exception exception) when (exception is IOException or InvalidOperationException)
            {
                ReportCannot("save", buffer.Name, exception);
                return false;
            }
        }
    }

    /**
    * <summary>
    * Saves a buffer under a path the user enters, from the workspace folder; a file that
    * exists there is replaced only if the user agrees. While the buffer's prompt is open,
    * another Save As of it does nothing.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <param name="cancellationToken">Takes the questions back.</param>
    * <returns>True when the buffer was saved.</returns>
    */
    public async Task<bool> SaveAsAsync(EditorBuffer buffer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        if (!_savingAs.Add(buffer))
        {
            return false;
        }

        try
        {
            return await AskAndSaveAsAsync(buffer, cancellationToken);
        }
        finally
        {
            _savingAs.Remove(buffer);
        }
    }

    /**
    * <summary>
    * Saves every buffer with unsaved changes, in order of their numbers, asking for the paths
    * of untitled ones. A buffer that is not saved does not stop the others.
    * </summary>
    * <param name="cancellationToken">Takes the questions back.</param>
    * <returns>True when every one was saved.</returns>
    */
    public async Task<bool> SaveAllAsync(CancellationToken cancellationToken = default)
    {
        bool all = true;
        foreach (EditorBuffer buffer in _buffers.GetUnsaved())
        {
            if (!buffer.IsClosed)
            {
                all &= await SaveAsync(buffer, cancellationToken);
            }
        }

        return all;
    }

    /**
    * <summary>
    * Closes a buffer, which closes its editor. One with unsaved changes asks first: Save
    * (closing only when the save succeeds), Don't Save, or Cancel. While that question is
    * open, closing the buffer again does nothing.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <param name="cancellationToken">Takes the question back.</param>
    * <returns>True when the buffer closed.</returns>
    */
    public async Task<bool> CloseAsync(EditorBuffer buffer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        if (buffer.IsModified)
        {
            if (!_closing.Add(buffer))
            {
                return false;
            }

            try
            {
                string? answer = await _dialogs.ConfirmAsync(UnsavedQuestion([buffer], "closing"), cancellationToken);
                if (answer == SaveButton ? !await SaveAsync(buffer, cancellationToken) : answer != DontSaveButton)
                {
                    return false;
                }
            }
            finally
            {
                _closing.Remove(buffer);
            }
        }

        if (buffer.IsClosed)
        {
            return true;
        }

        try
        {
            _buffers.Close(buffer, discardChanges: true);
            return true;
        }
        catch (InvalidOperationException exception)
        {
            _notifications.Post(NotificationSeverity.Warning, $"Cannot close the tab: {exception.Message}", buffer.Path);
            return false;
        }
    }

    /**
    * <summary>
    * Asks whether to save the buffers with unsaved changes before quitting: Save (all of
    * them; quitting only when every save succeeds), Don't Save, or Cancel. Without unsaved
    * changes nothing is asked. While the question, or a save it started, is open, quitting
    * again answers false.
    * </summary>
    * <param name="cancellationToken">Takes the question back.</param>
    * <returns>True when termde may quit.</returns>
    */
    public Task<bool> ConfirmQuitAsync(CancellationToken cancellationToken = default)
    {
        return ConfirmCloseAllAsync("quitting", cancellationToken);
    }

    /**
    * <summary>
    * Asks whether to save the buffers with unsaved changes before every buffer closes, as
    * when termde quits or opens another folder: Save (all of them; true only when every save
    * succeeds), Don't Save, or Cancel. Without unsaved changes nothing is asked. While the
    * question, or a save it started, is open, asking again answers false.
    * </summary>
    * <param name="doing">What closes them, for the question, such as "quitting" or "opening ~/shop".</param>
    * <param name="cancellationToken">Takes the question back.</param>
    * <returns>True when every buffer may close.</returns>
    */
    public async Task<bool> ConfirmCloseAllAsync(string doing, CancellationToken cancellationToken = default)
    {
        if (_quitting)
        {
            return false;
        }

        IReadOnlyList<EditorBuffer> unsaved = _buffers.GetUnsaved();
        if (unsaved.Count == 0)
        {
            return true;
        }

        _quitting = true;
        try
        {
            return await _dialogs.ConfirmAsync(UnsavedQuestion(unsaved, doing), cancellationToken) switch
            {
                SaveButton => await SaveAllAsync(cancellationToken),
                DontSaveButton => true,
                _ => false,
            };
        }
        finally
        {
            _quitting = false;
        }
    }

    /**
    * <summary>
    * Reads a buffer's file again, as Revert does, which can be undone; and the way to settle
    * a buffer left marked as changed on disk in favor of the file.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <param name="encoding">The encoding to read it in, as Reopen with Encoding does; null to find it as when it was opened.</param>
    * <returns>True when the file was read.</returns>
    */
    public bool Revert(EditorBuffer buffer, FileEncoding? encoding = null)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        if (buffer.Path is null)
        {
            _notifications.Post(NotificationSeverity.Warning, $"{buffer.Name} has no file to read again: it was never saved.");
            return false;
        }

        try
        {
            _buffers.Reload(buffer, encoding);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            ReportCannot("read", buffer.Name, exception);
            return false;
        }
    }

    /**
    * <summary>
    * Asks for an encoding, and reads a buffer's file again in it.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <param name="cancellationToken">Takes the question back.</param>
    * <returns>True when the file was read in the encoding chosen.</returns>
    */
    public async Task<bool> ReopenWithEncodingAsync(EditorBuffer buffer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        if (buffer.Path is null)
        {
            return Revert(buffer);
        }

        PickListItem<FileEncoding>? chosen = await _dialogs.PickAsync(EncodingList("Reopen with Encoding", buffer.File.Encoding), cancellationToken);
        return chosen is not null && Revert(buffer, chosen.Value);
    }

    /**
    * <summary>
    * Asks for an encoding, and saves a buffer in it. When the save does not happen, the
    * buffer keeps the encoding it had.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <param name="cancellationToken">Takes the questions back.</param>
    * <returns>True when the buffer was saved.</returns>
    */
    public async Task<bool> SaveWithEncodingAsync(EditorBuffer buffer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        PickListItem<FileEncoding>? chosen = await _dialogs.PickAsync(EncodingList("Save with Encoding", buffer.File.Encoding), cancellationToken);
        if (chosen is null || buffer.IsClosed)
        {
            return false;
        }

        FileEncoding before = buffer.File.Encoding;
        _buffers.ChangeEncoding(buffer, chosen.Value);
        bool saved = await SaveAsync(buffer, cancellationToken);
        if (!saved && !buffer.IsClosed && buffer.File.Encoding == chosen.Value)
        {
            _buffers.ChangeEncoding(buffer, before);
        }

        return saved;
    }

    /**
    * <summary>
    * Asks for a line ending, and makes it the one a buffer's next save writes.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <param name="cancellationToken">Takes the question back.</param>
    * <returns>True when the line ending changed.</returns>
    */
    public async Task<bool> ChangeLineEndingAsync(EditorBuffer buffer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        LineEnding current = buffer.Text.LineEnding;
        PickList<LineEnding> list = new()
        {
            Title = "Change Line Ending",
            Items =
            [
                .. new[] { LineEnding.Lf, LineEnding.CrLf, LineEnding.Cr }
                    .OrderBy(ending => ending != current)
                    .Select(ending => new PickListItem<LineEnding>(ending, ending.ToDisplayName()) { Description = ending == current ? "current" : Usage(ending) }),
            ],
        };
        PickListItem<LineEnding>? chosen = await _dialogs.PickAsync(list, cancellationToken);
        return chosen is not null && !buffer.IsClosed && _buffers.ChangeLineEnding(buffer, chosen.Value);
    }

    /**
    * <summary>
    * Asks for a buffer's file type: Auto Detect first, to have it detected from the file
    * again, then every file type by name, found by name or id. The type chosen stays the
    * buffer's whatever happens to its path or text.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <param name="cancellationToken">Takes the question back.</param>
    * <returns>True when a choice was made.</returns>
    */
    public async Task<bool> ChangeFileTypeAsync(EditorBuffer buffer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        bool chosen = buffer.FileTypeSource == FileTypeSource.Chosen;
        string current = buffer.FileType.Id;
        PickList<FileTypeDefinition?> list = new()
        {
            Title = "Change File Type",
            Placeholder = "Type to search file types",
            SearchesDescriptions = true,
            Items =
            [
                new PickListItem<FileTypeDefinition?>(null, AutoDetectTitle) { Description = chosen ? "detect from the file's name and text" : $"current: {DescribeSource(buffer.FileTypeSource)}" },
                .. _buffers.FileTypes.All.Select(type => new PickListItem<FileTypeDefinition?>(type, type.Name) { Description = type.Id == current && chosen ? $"{type.Id}, current" : type.Id }),
            ],
        };
        PickListItem<FileTypeDefinition?>? answer = await _dialogs.PickAsync(list, cancellationToken);
        if (answer is null || buffer.IsClosed)
        {
            return false;
        }

        _buffers.SetFileType(buffer, answer.Value);
        return true;
    }

    /**
    * <summary>
    * Says what decided a file type detected, for the Auto Detect item.
    * </summary>
    * <param name="source">What decided it.</param>
    * <returns>The words.</returns>
    */
    private static string DescribeSource(FileTypeSource source)
    {
        return source switch
        {
            FileTypeSource.Association => "from files.associations",
            FileTypeSource.FileName => "from the file's name",
            FileTypeSource.Extension => "from the file's extension",
            FileTypeSource.Shebang => "from its #! line",
            FileTypeSource.Modeline => "from its modeline",
            FileTypeSource.Content => "from its first line",
            _ => "nothing tells, so plain text",
        };
    }

    /**
    * <summary>
    * Turns a path the user typed into a full path: from the workspace folder, or from the
    * home folder after "~".
    * </summary>
    * <param name="typed">The path typed.</param>
    * <returns>The full path.</returns>
    */
    public string Resolve(string typed)
    {
        ArgumentNullException.ThrowIfNull(typed);
        string path = typed.Trim();
        if (path == "~" || path.StartsWith("~/", StringComparison.Ordinal) || path.StartsWith("~" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            path = _files.Home + path[1..];
        }

        return Path.GetFullPath(path, _files.WorkspaceFolder);
    }

    /**
    * <summary>
    * Shows a path as the user types it: from the workspace folder, or from "~".
    * </summary>
    * <param name="path">The full path.</param>
    * <returns>The path shown.</returns>
    */
    public string Display(string path)
    {
        return _files.DisplayInWorkspace(path);
    }

    /**
    * <summary>
    * The question before closing or quitting with unsaved changes.
    * </summary>
    * <param name="buffers">The buffers with unsaved changes.</param>
    * <param name="doing">What is being done, such as "closing", "quitting", or "opening ~/shop".</param>
    * <returns>The question.</returns>
    */
    public static Confirmation UnsavedQuestion(IReadOnlyList<EditorBuffer> buffers, string doing)
    {
        ArgumentNullException.ThrowIfNull(buffers);
        string message = buffers.Count == 1
            ? $"{buffers[0].Name} has unsaved changes. Save them before {doing}?"
            : $"{buffers.Count} files have unsaved changes: {Names(buffers)}. Save them before {doing}?";
        return new Confirmation
        {
            Title = "Unsaved Changes",
            Message = message,
            Buttons = [new DialogButton(SaveButton, buffers.Count == 1 ? "Save" : "Save All"), new DialogButton(DontSaveButton, "Don't Save"), new DialogButton(CancelButton, "Cancel")],
        };
    }

    /**
    * <summary>
    * Asks for the path to save a buffer under, and saves it there.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <param name="cancellationToken">Takes the questions back.</param>
    * <returns>True when the buffer was saved.</returns>
    */
    private async Task<bool> AskAndSaveAsAsync(EditorBuffer buffer, CancellationToken cancellationToken)
    {
        string? typed = await _dialogs.PromptAsync(SaveAsPrompt(buffer), cancellationToken);
        if (typed is null || buffer.IsClosed)
        {
            return false;
        }

        string path = Resolve(typed);
        if (!SamePath(path, buffer.Path) && File.Exists(path)
            && await _dialogs.ConfirmAsync(ReplaceQuestion(path), cancellationToken) != ConfirmButton)
        {
            return false;
        }

        while (true)
        {
            try
            {
                await _buffers.SaveAsAsync(buffer, path, cancellationToken);
                return true;
            }
            catch (UnencodableTextException exception)
            {
                if (!await SwitchToUtf8Async(buffer, exception, cancellationToken))
                {
                    return false;
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                ReportCannot("save", Display(path), exception);
                return false;
            }
        }
    }

    /**
    * <summary>
    * Asks before opening a file that looks binary, and opens it as text if the user agrees.
    * </summary>
    * <param name="path">The file.</param>
    * <param name="placement">Where its editor goes.</param>
    * <returns>A task that completes when the user answered and the file opened, or not.</returns>
    */
    private async Task OpenBinaryAsync(string path, EditorPlacement placement)
    {
        Confirmation question = new()
        {
            Title = "Binary File",
            Message = $"{Display(Path.GetFullPath(path))} looks like a binary file. Open it as text anyway? Its bytes are read in the fallback encoding (files.fallback-encoding), and saving writes them back unchanged unless you edit them.",
            Buttons = [new DialogButton(ConfirmButton, "Open Anyway"), new DialogButton(CancelButton, "Cancel")],
            DefaultButton = 1,
        };
        string? answer;
        try
        {
            answer = await _dialogs.ConfirmAsync(question);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (answer != ConfirmButton)
        {
            return;
        }

        try
        {
            _workbench.ShowBuffer(_buffers.Open(path, allowBinary: true), placement);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or TextTooLongException)
        {
            ReportCannot("open", path, exception);
        }
    }

    /**
    * <summary>
    * Offers to save in UTF-8 when the encoding cannot hold a character, and switches the
    * buffer to it if the user agrees.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <param name="exception">What the save found.</param>
    * <param name="cancellationToken">Takes the question back.</param>
    * <returns>True when the buffer is now UTF-8, to save again.</returns>
    */
    private async Task<bool> SwitchToUtf8Async(EditorBuffer buffer, UnencodableTextException exception, CancellationToken cancellationToken)
    {
        string encoding = exception.Encoding?.DisplayName ?? buffer.File.Encoding.DisplayName;
        Confirmation question = new()
        {
            Title = "Cannot Save in " + encoding,
            Message = $"{buffer.Name} has a character {encoding} cannot hold, '{exception.Character}', at line {exception.Position.Line + 1}, column {exception.Position.Column + 1}. Save it in UTF-8 instead?",
            Buttons = [new DialogButton(Utf8Button, "Save in UTF-8"), new DialogButton(CancelButton, "Cancel")],
        };
        if (await _dialogs.ConfirmAsync(question, cancellationToken) != Utf8Button || buffer.IsClosed)
        {
            return false;
        }

        _buffers.ChangeEncoding(buffer, FileEncoding.Utf8);
        return true;
    }

    /**
    * <summary>
    * The prompt for the path to save under: the buffer's own path from the workspace
    * folder, or nothing for an untitled buffer; it must name a file in a folder that exists,
    * not one another buffer has open.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <returns>The prompt.</returns>
    */
    private TextPrompt SaveAsPrompt(EditorBuffer buffer)
    {
        return new TextPrompt
        {
            Title = "Save As",
            Message = "The file's path, from the workspace folder or from ~:",
            Text = buffer.Path is null ? string.Empty : Display(buffer.Path),
            Placeholder = buffer.Name + ".txt",
            Validate = typed => CheckSavePath(typed, buffer),
        };
    }

    /**
    * <summary>
    * Checks a path typed to save under.
    * </summary>
    * <param name="typed">The path typed.</param>
    * <param name="buffer">The buffer to save.</param>
    * <returns>What is wrong with it; null when it will do.</returns>
    */
    private string? CheckSavePath(string typed, EditorBuffer buffer)
    {
        if (string.IsNullOrWhiteSpace(typed))
        {
            return "Enter the file's path.";
        }

        string path;
        try
        {
            path = Resolve(typed);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return "That is not a path.";
        }

        if (typed.EndsWith('/') || Directory.Exists(path))
        {
            return $"{Display(path)} is a folder; add the file's name.";
        }

        string? folder = Path.GetDirectoryName(path);
        if (folder is not null && !Directory.Exists(folder))
        {
            return $"The folder {Display(folder)} does not exist.";
        }

        return _buffers.Find(path) is { } other && other != buffer ? $"{other.Name} is open in another tab; close it first." : null;
    }

    /**
    * <summary>
    * Lists the encodings to choose from, the current one first.
    * </summary>
    * <param name="title">The list's title.</param>
    * <param name="current">The buffer's encoding.</param>
    * <returns>The list.</returns>
    */
    private static PickList<FileEncoding> EncodingList(string title, FileEncoding current)
    {
        string[] names = ["utf-8", "utf-8-bom", "utf-16le", "utf-16be", "utf-32le", "utf-32be", "windows-1252", "iso-8859-1", "iso-8859-15", "windows-1250", "windows-1251", "koi8-r", "shift_jis", "euc-jp", "gb18030", "big5", "euc-kr"];
        List<FileEncoding> encodings = [current];
        foreach (string name in names)
        {
            if (FileEncoding.TryParse(name, out FileEncoding? encoding) && !encodings.Contains(encoding))
            {
                encodings.Add(encoding);
            }
        }

        return new PickList<FileEncoding>
        {
            Title = title,
            Placeholder = "Type to filter the encodings",
            Items = [.. encodings.Select(encoding => new PickListItem<FileEncoding>(encoding, encoding.DisplayName) { Description = encoding == current ? "current" : null })],
        };
    }

    /**
    * <summary>
    * The question when a file changed on disk since it was read or saved.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <returns>The question.</returns>
    */
    private static Confirmation ChangedOnDiskQuestion(EditorBuffer buffer)
    {
        return new Confirmation
        {
            Title = "File Changed on Disk",
            Message = $"{buffer.Name} changed on disk since it was opened or saved. Save over it with your text, or reload it from the disk (which Undo takes back)?",
            Buttons = [new DialogButton(OverwriteButton, "Overwrite"), new DialogButton(ReloadButton, "Reload"), new DialogButton(CancelButton, "Cancel")],
            DefaultButton = 2,
        };
    }

    /**
    * <summary>
    * The question when a file is read-only.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <returns>The question.</returns>
    */
    private static Confirmation ReadOnlyQuestion(EditorBuffer buffer)
    {
        return new Confirmation
        {
            Title = "Read-Only File",
            Message = $"{buffer.Name} is read-only, so it cannot be saved. Save it under another path?",
            Buttons = [new DialogButton(SaveAsButton, "Save As"), new DialogButton(CancelButton, "Cancel")],
        };
    }

    /**
    * <summary>
    * The question before replacing a file with Save As.
    * </summary>
    * <param name="path">The file.</param>
    * <returns>The question.</returns>
    */
    private Confirmation ReplaceQuestion(string path)
    {
        return new Confirmation
        {
            Title = "Replace File",
            Message = $"{Display(path)} already exists. Replace it?",
            Buttons = [new DialogButton(ConfirmButton, "Replace"), new DialogButton(CancelButton, "Cancel")],
            DefaultButton = 1,
        };
    }

    /**
    * <summary>
    * Lists buffers' names for a question, the first few and how many more.
    * </summary>
    * <param name="buffers">The buffers.</param>
    * <returns>The names, such as "a.txt, b.txt, and Untitled-1".</returns>
    */
    private static string Names(IReadOnlyList<EditorBuffer> buffers)
    {
        List<string> names = [.. buffers.Take(NamesListed).Select(buffer => buffer.Name)];
        if (buffers.Count > NamesListed)
        {
            names.Add($"{buffers.Count - NamesListed} more");
        }

        return names.Count == 2 ? $"{names[0]} and {names[1]}" : string.Join(", ", names[..^1]) + ", and " + names[^1];
    }

    /**
    * <summary>
    * Where a line ending is usual, for the list.
    * </summary>
    * <param name="ending">The line ending.</param>
    * <returns>A few words.</returns>
    */
    private static string Usage(LineEnding ending)
    {
        return ending switch
        {
            LineEnding.CrLf => "Windows",
            LineEnding.Cr => "old Mac OS",
            _ => "Linux and macOS",
        };
    }

    /**
    * <summary>
    * Whether two paths name the same file.
    * </summary>
    * <param name="path">A full path.</param>
    * <param name="other">Another, or null.</param>
    * <returns>True when they are the same.</returns>
    */
    private static bool SamePath(string path, string? other)
    {
        return other is not null && FilePaths.Comparer.Equals(path, other);
    }

    /**
    * <summary>
    * Reports that something could not be done to a file.
    * </summary>
    * <param name="doing">What, such as "save".</param>
    * <param name="name">The file's name or path.</param>
    * <param name="exception">Why.</param>
    */
    private void ReportCannot(string doing, string name, Exception exception)
    {
        _notifications.Post(NotificationSeverity.Error, $"Cannot {doing} {name}: {exception.Message}", name);
    }
}

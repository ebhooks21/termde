/**
* DiffView.cs
* Author: Eric Hooks, 2026
* Purpose: The tab that shows how a file changed: staged, compared with the last commit, or on
* disk, compared with what is staged; with the commands that go through its changes, open the
* file there, and put the versions beside each other.
*/

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Microsoft.Extensions.Logging;
using Termde.Core.Editors;
using Termde.Core.Files;
using Termde.Core.Navigation;
using Termde.Core.Views;
using Termde.Sdk.Commands;
using Termde.Sdk.Configuration;
using Termde.Sdk.Events;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Text;
using Termde.Sdk.VersionControl;
using Termde.Sdk.Views;

namespace Termde.Core.VersionControl;

/**
* <summary>
* Shows the changes of one file at a time, in a tab of the editor area, and follows them. It
* belongs to the editor loop.
* </summary>
*/
public sealed partial class DiffView : ICommandContributor, IKeyBindingContributor, IPresetKeyBindingContributor, IDisposable
{
    /** <summary>The view's id, as in the context key <see cref="Workbench.FocusedTextViewKey"/>.</summary> */
    public const string ViewId = "diff";

    /** <summary>The id of the command that goes to the next change.</summary> */
    public const string NextId = "diff.nextChange";

    /** <summary>The id of the command that goes to the previous change.</summary> */
    public const string PreviousId = "diff.previousChange";

    /** <summary>The id of the command that opens the file at the change shown.</summary> */
    public const string OpenFileId = "diff.openFile";

    /** <summary>The id of the command that puts the versions beside each other, or in one column again.</summary> */
    public const string ToggleLayoutId = "diff.toggleSideBySide";

    /** <summary>The commands' category.</summary> */
    private const string Category = "Diff";

    /** <summary>When the commands apply: while a diff has the focus.</summary> */
    private const string DiffFocus = $"{Workbench.FocusedTextViewKey} == '{ViewId}'";

    /** <summary>The biggest file compared, in bytes: laying out a bigger one would be felt.</summary> */
    private const int MaxSize = 5 * 1024 * 1024;

    /** <summary>How long a message in the status bar stays.</summary> */
    private static readonly TimeSpan MessageDuration = TimeSpan.FromSeconds(3);

    /** <summary>Shows the tab.</summary> */
    private readonly Workbench _workbench;

    /** <summary>The repositories.</summary> */
    private readonly VersionControlService _repositories;

    /** <summary>Opens files.</summary> */
    private readonly PlaceHistory _places;

    /** <summary>The settings.</summary> */
    private readonly ISettings _settings;

    /** <summary>Writes what failed to the log file.</summary> */
    private readonly ILogger _logger;

    /** <summary>What stops following the settings.</summary> */
    private readonly IDisposable _subscription;

    /** <summary>The user's choice of layout since termde started; null for the setting's.</summary> */
    private bool? _sideBySide;

    /** <summary>What is shown; null before anything was.</summary> */
    private (string Path, bool IsStaged)? _shown;

    /** <summary>The differences, or null when there is only a note.</summary> */
    private FileDiff? _diff;

    /** <summary>What the view says above the differences.</summary> */
    private string _note = string.Empty;

    /** <summary>The rows as last laid out.</summary> */
    private DiffRows _rows = new([], [], []);

    /** <summary>The change gone to last, and the top row that was then: while it is, the next is counted from that change.</summary> */
    private (int Change, int Top) _at = (-1, -1);

    /** <summary>Counts the readings, to drop an answer that came too late.</summary> */
    private int _loads;

    /**
    * <summary>
    * Creates it, with no tab open.
    * </summary>
    * <param name="workbench">Shows the tab.</param>
    * <param name="repositories">The repositories.</param>
    * <param name="places">Opens files.</param>
    * <param name="settings">The settings.</param>
    * <param name="events">Tells of changed settings.</param>
    * <param name="logger">The log.</param>
    */
    public DiffView(Workbench workbench, VersionControlService repositories, PlaceHistory places, ISettings settings, IEventBus events, ILogger<DiffView> logger)
    {
        ArgumentNullException.ThrowIfNull(repositories);
        ArgumentNullException.ThrowIfNull(events);
        _workbench = workbench;
        _repositories = repositories;
        _places = places;
        _settings = settings;
        _logger = logger;
        _repositories.Changed += OnRepositoriesChanged;
        _subscription = events.Subscribe<ConfigurationChanged>(changed =>
        {
            if (changed.Keys.Contains(VersionControlSettings.DiffLayout.Key))
            {
                _sideBySide = null;
                Show();
            }
        });
    }

    /** <summary>The file whose changes have the focus, and whether those staged are shown; null while none has.</summary> */
    public (string Path, bool IsStaged)? Focused => _workbench.Current.Focus == WorkbenchRegion.Editor && _workbench.ActiveTextView == ViewId ? _shown : null;

    /** <summary>Whether the versions are shown beside each other.</summary> */
    private bool IsSideBySide => _sideBySide ?? _settings.GetValue(VersionControlSettings.DiffLayout) == VersionControlSettings.SideBySide;

    /** <inheritdoc/> */
    public IEnumerable<CommandDefinition> GetCommands()
    {
        yield return Command(NextId, "Go to Next Change", () => Step(1));
        yield return Command(PreviousId, "Go to Previous Change", () => Step(-1));
        yield return Command(OpenFileId, "Open File", OpenFile);
        yield return Command(ToggleLayoutId, "Toggle Side by Side", () =>
        {
            _sideBySide = !IsSideBySide;
            Show();
        });
    }

    /** <inheritdoc/> */
    public IEnumerable<KeyBindingDefinition> GetKeyBindings()
    {
        yield return Binding("n", NextId);
        yield return Binding("p", PreviousId);
        yield return Binding("enter", OpenFileId);
        yield return Binding("t", ToggleLayoutId);
    }

    /** <inheritdoc/> */
    public IEnumerable<KeyBindingDefinition> GetKeyBindings(string preset)
    {
        if (preset == KeymapPresets.Vim)
        {
            yield return Binding("] c", NextId);
            yield return Binding("[ c", PreviousId);
        }
    }

    /**
    * <summary>
    * Shows how a file changed, in the diff's tab.
    * </summary>
    * <param name="path">The file's full path, in a repository.</param>
    * <param name="isStaged">Whether to show what is staged, rather than what was changed since.</param>
    * <param name="keepFocus">Whether the focus stays where it is, rather than going to the diff.</param>
    * <returns>A task that completes when it shows.</returns>
    */
    public async Task OpenAsync(string path, bool isStaged, bool keepFocus)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (_shown != (path, isStaged))
        {
            _shown = (path, isStaged);
            _diff = null;
            _note = "Comparing…";
            _at = (-1, -1);
            _workbench.ResetTextView(ViewId);
        }

        Show(open: true);
        if (!keepFocus)
        {
            _workbench.Focus(WorkbenchRegion.Editor);
        }

        await LoadAsync();
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _repositories.Changed -= OnRepositoriesChanged;
        _subscription.Dispose();
        _loads++;
    }

    /**
    * <summary>Compares again once the repositories were read.</summary>
    * <param name="sender">The repositories.</param>
    * <param name="e">Nothing.</param>
    */
    private void OnRepositoriesChanged(object? sender, EventArgs e)
    {
        if (_shown is not null && _workbench.HasTextView(ViewId))
        {
            _ = LoadAsync();
        }
    }

    /**
    * <summary>Reads the two versions and shows how they differ.</summary>
    * <returns>A task that completes when it shows.</returns>
    */
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A file that cannot be compared says so, and termde goes on.")]
    private async Task LoadAsync()
    {
        int load = ++_loads;
        if (_shown is not var (path, isStaged))
        {
            return;
        }

        FileDiff? diff = null;
        string note;
        try
        {
            if (_repositories.Find(path) is not { } repository)
            {
                note = "The file is in no repository that is followed";
            }
            else
            {
                (byte[]? before, byte[]? after) = await ReadAsync(repository, path, isStaged);
                string what = isStaged ? "Staged, compared with the last commit" : "On disk, compared with what is staged";
                (diff, string? problem) = await Task.Run(() => Compare(before, after));
                note = problem ?? string.Create(CultureInfo.InvariantCulture, $"{what}: +{diff!.Added} -{diff.Deleted}");
            }
        }
        catch (Exception exception)
        {
            LogCannotCompare(path, exception.Message);
            note = $"The file cannot be compared: {exception.Message}";
        }

        if (load == _loads)
        {
            _diff = diff;
            _note = note;
            Show();
        }
    }

    /**
    * <summary>Reads the two versions of a file.</summary>
    * <param name="repository">Its repository.</param>
    * <param name="path">The file.</param>
    * <param name="isStaged">Whether what is staged is the new one, rather than what is on disk.</param>
    * <returns>The old one's bytes and the new one's; null for one that is not there.</returns>
    */
    private static async Task<(byte[]? Before, byte[]? After)> ReadAsync(FollowedRepository repository, string path, bool isStaged)
    {
        FileChange? change = repository.Status.Changes.FirstOrDefault(change => FilePaths.Comparer.Equals(change.Path, path));
        if (isStaged)
        {
            return (
                await repository.Provider.GetFileAsync(repository.Repository, change?.OriginalPath ?? path, FileVersion.Committed, CancellationToken.None),
                await repository.Provider.GetFileAsync(repository.Repository, path, FileVersion.Staged, CancellationToken.None));
        }

        // A file with a conflict has nothing staged until it is resolved
        byte[]? before = await repository.Provider.GetFileAsync(repository.Repository, path, change?.Kind == FileChangeKind.Conflicted ? FileVersion.Committed : FileVersion.Staged, CancellationToken.None);
        byte[]? after = await Task.Run(() =>
        {
            FileInfo file = new(path);

            // git keeps a link as the path it goes to
            return file.LinkTarget is { } target ? System.Text.Encoding.UTF8.GetBytes(target)
                : !file.Exists ? null
                : file.Length > MaxSize ? new byte[MaxSize + 1]
                : File.ReadAllBytes(path);
        });
        return (before, after);
    }

    /**
    * <summary>Compares two versions.</summary>
    * <param name="before">The old one; null for none.</param>
    * <param name="after">The new one; null for none.</param>
    * <returns>How they differ, or why that cannot be shown.</returns>
    */
    private static (FileDiff? Diff, string? Problem) Compare(byte[]? before, byte[]? after)
    {
        if (before?.Length > MaxSize || after?.Length > MaxSize)
        {
            return (null, "The file is too big to compare here");
        }

        try
        {
            FileEncoding? encoding = null;
            IReadOnlyList<string> now = Lines(after, ref encoding);
            IReadOnlyList<string> old = Lines(before, ref encoding);
            FileDiff diff = new(old, now);
            return diff.Count > 0 ? (diff, null)
                : (before ?? []).AsSpan().SequenceEqual(after ?? []) ? (null, "The file's text has not changed")
                : (null, "Only line endings, or how the text is encoded, changed");
        }
        catch (NotTextFileException)
        {
            return (null, "The file is binary");
        }
    }

    /**
    * <summary>Reads a version's lines.</summary>
    * <param name="bytes">It; null for none.</param>
    * <param name="encoding">Its encoding; null to find it, which is then the other version's too.</param>
    * <returns>The lines; none for no file, or an empty one. A last line feed makes no line of its own, as in git.</returns>
    */
    private static string[] Lines(byte[]? bytes, ref FileEncoding? encoding)
    {
        if (bytes is not { Length: > 0 })
        {
            return [];
        }

        using MemoryStream stream = new(bytes);
        TextFileReadResult read = TextFileReader.Read(stream, new TextFileReadOptions { Encoding = encoding });
        encoding ??= read.Encoding;
        string[] lines = read.Buffer.Current.GetText().Split('\n');
        return lines[^1].Length == 0 ? lines[..^1] : lines;
    }

    /**
    * <summary>Shows what was last compared, in the tab.</summary>
    * <param name="open">Whether to open the tab, or bring it to the top, rather than only change one that is open.</param>
    */
    private void Show(bool open = false)
    {
        if (_shown is not var (path, isStaged) || (!open && !_workbench.HasTextView(ViewId)))
        {
            return;
        }

        string title = $"{Path.GetFileName(path)} ({(isStaged ? "staged" : "changes")})";
        _workbench.ShowTextView(ViewId, title, Lay, open);
    }

    /**
    * <summary>Lays the view out.</summary>
    * <param name="width">The cells each row has.</param>
    * <returns>The rows.</returns>
    */
    private IReadOnlyList<StyledLine> Lay(int width)
    {
        StyledLine[] head = [StyledLine.Plain(_note, StyleTokens.Muted), StyledLine.Empty];
        DiffRows rows = _diff?.Lay(IsSideBySide, width, (int)_settings.GetValue(EditorSettings.TabSize)) ?? new DiffRows([], [], []);
        _rows = new DiffRows([.. head, .. rows.Rows], [.. rows.Changes.Select(row => row + head.Length)], [.. head.Select(_ => 0), .. rows.Lines]);
        return _rows.Rows;
    }

    /**
    * <summary>Scrolls to another change, with a line above it in sight, and says which it is.</summary>
    * <param name="delta">1 for the next, -1 for the previous.</param>
    */
    private void Step(int delta)
    {
        if (_rows.Changes.Count == 0)
        {
            return;
        }

        int top = _workbench.GetTextViewTop(ViewId);
        int next;
        if (_at.Top == top && _at.Change >= 0)
        {
            next = _at.Change + delta;
        }
        else
        {
            int first = top + 1;
            List<int> changes = [.. _rows.Changes];
            next = delta > 0 ? changes.FindIndex(row => row > first || (top == 0 && row >= first)) : changes.FindLastIndex(row => row < first);
            next = next < 0 && delta > 0 ? changes.Count : next;
        }

        if (next < 0 || next >= _rows.Changes.Count)
        {
            _workbench.ShowStatusMessage(delta > 0 ? "This is the last change" : "This is the first change", MessageDuration);
            return;
        }

        _workbench.ScrollTextViewTo(ViewId, Math.Max(0, _rows.Changes[next] - 1));
        _at = (next, _workbench.GetTextViewTop(ViewId));
        _workbench.ShowStatusMessage(string.Create(CultureInfo.InvariantCulture, $"Change {next + 1} of {_rows.Changes.Count}"), MessageDuration);
    }

    /** <summary>Opens the file at the change gone to last, or else at the first one in sight.</summary> */
    private void OpenFile()
    {
        if (_shown is not var (path, _))
        {
            return;
        }

        if (!File.Exists(path))
        {
            _workbench.ShowStatusMessage("The file is not on disk", MessageDuration);
            return;
        }

        int top = _workbench.GetTextViewTop(ViewId);
        int row = _at.Top == top && _at.Change >= 0 && _at.Change < _rows.Changes.Count
            ? _rows.Changes[_at.Change]
            : _rows.Changes.Where(change => change >= top).DefaultIfEmpty(top).First();
        _places.GoTo(path, new TextPosition(_rows.Lines.ElementAtOrDefault(row), 0));
        _workbench.Focus(WorkbenchRegion.Editor);
    }

    /**
    * <summary>Defines a command.</summary>
    * <param name="id">Its id.</param>
    * <param name="title">Its title.</param>
    * <param name="run">What it does.</param>
    * <returns>The command.</returns>
    */
    private static CommandDefinition Command(string id, string title, Action run)
    {
        return new CommandDefinition { Id = id, Title = title, Category = Category, Enablement = DiffFocus, Handler = CommandDefinition.Run(_ => run()) };
    }

    /**
    * <summary>Binds a key while a diff has the focus.</summary>
    * <param name="keys">The key.</param>
    * <param name="command">The command.</param>
    * <returns>The binding.</returns>
    */
    private static KeyBindingDefinition Binding(string keys, string command)
    {
        return new KeyBindingDefinition { Keys = keys, Command = command, When = DiffFocus };
    }

    /**
    * <summary>Logs a file that cannot be compared.</summary>
    * <param name="path">The file.</param>
    * <param name="problem">Why.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "Cannot show the changes of {Path}: {Problem}")]
    private partial void LogCannotCompare(string path, string problem);
}

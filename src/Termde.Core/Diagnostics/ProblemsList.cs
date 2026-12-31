/**
* ProblemsList.cs
* Author: Eric Hooks, 2026
* Purpose: The Problems list in the bottom panel: every file with errors, warnings, and other
* things to know, and each of them, opened where it is; the commands that go from one to the
* next; and how many there are, in the status bar.
*/

using System.Globalization;
using Termde.Core.Configuration;
using Termde.Core.Files;
using Termde.Core.Navigation;
using Termde.Core.Views;
using Termde.Core.Vim;
using Termde.Sdk.Commands;
using Termde.Sdk.Configuration;
using Termde.Sdk.Diagnostics;
using Termde.Sdk.Events;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Text;
using Termde.Sdk.Threading;
using Termde.Sdk.Views;

namespace Termde.Core.Diagnostics;

/**
* <summary>
* Lists the problems found, hints aside, by file. Used on the editor's loop.
* </summary>
*/
public sealed class ProblemsList : ITreeDataProvider, ICommandContributor, IKeyBindingContributor, IPresetKeyBindingContributor, IMenuContributor, IDisposable
{
    /** <summary>The view's id.</summary> */
    public const string ViewId = "problems";

    /** <summary>The view's title.</summary> */
    public const string Title = "Problems";

    /** <summary>The id of the command that shows the list.</summary> */
    public const string ShowId = "problems.show";

    /** <summary>The id of the command that goes to the next problem.</summary> */
    public const string NextId = "problems.next";

    /** <summary>The id of the command that goes to the previous problem.</summary> */
    public const string PreviousId = "problems.previous";

    /** <summary>The id of the command that shows a problem's whole message.</summary> */
    public const string ShowMessageId = "problems.showMessage";

    /** <summary>The status segment that counts the errors.</summary> */
    public const string ErrorsSegmentId = "problems.errors";

    /** <summary>The status segment that counts the warnings.</summary> */
    public const string WarningsSegmentId = "problems.warnings";

    /** <summary>What the list says when it is empty.</summary> */
    private const string EmptyText = "No problems were found";

    /** <summary>The order and priority of the counts: first at the right, and kept over all but the cursor's place there.</summary> */
    private const int CountOrder = 50, CountPriority = 120;

    /** <summary>How long a message in the status bar stays.</summary> */
    private static readonly TimeSpan MessageDuration = TimeSpan.FromSeconds(3);

    /** <summary>The problems.</summary> */
    private readonly DiagnosticsService _diagnostics;

    /** <summary>Shows the list.</summary> */
    private readonly Workbench _workbench;

    /** <summary>Opens files.</summary> */
    private readonly PlaceHistory _places;

    /** <summary>Names files.</summary> */
    private readonly ConfigurationFiles _names;

    /** <summary>Shows a whole message.</summary> */
    private readonly IDialogService _dialogs;

    /** <summary>The files that were expanded as they came, so one the user collapsed stays so while it has problems.</summary> */
    private readonly HashSet<string> _expanded = new(FilePaths.Comparer);

    /** <summary>The problems listed, by their files and their items' ids.</summary> */
    private readonly Dictionary<string, Dictionary<string, Problem>> _items = new(FilePaths.Comparer);

    /** <summary>Ends the subscription to the settings.</summary> */
    private readonly IDisposable _subscription;

    /**
    * <summary>
    * Creates the list, which counts the problems from now on.
    * </summary>
    * <param name="diagnostics">The problems.</param>
    * <param name="workbench">Shows the list.</param>
    * <param name="places">Goes to problems.</param>
    * <param name="names">Names files.</param>
    * <param name="dialogs">Shows a whole message.</param>
    * <param name="events">Tells of changed settings, such as the icon style.</param>
    * <param name="loop">Where the list is used.</param>
    */
    public ProblemsList(DiagnosticsService diagnostics, Workbench workbench, PlaceHistory places, ConfigurationFiles names, IDialogService dialogs, IEventBus events, IEditorLoop loop)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        ArgumentNullException.ThrowIfNull(events);
        _diagnostics = diagnostics;
        _workbench = workbench;
        _places = places;
        _names = names;
        _dialogs = dialogs;
        _diagnostics.Changed += OnChanged;
        _subscription = events.Subscribe<ConfigurationChanged>(changed =>
        {
            if (changed.Keys.Contains(WorkbenchSettings.IconStyleSetting.Key))
            {
                loop.Post(ShowCounts);
            }
        });
    }

    /** <inheritdoc/> */
    public IEnumerable<CommandDefinition> GetCommands()
    {
        yield return Command(ShowId, "Show Problems", Show);
        yield return Command(NextId, "Go to Next Problem", () => Step(backward: false));
        yield return Command(PreviousId, "Go to Previous Problem", () => Step(backward: true));
        yield return new CommandDefinition
        {
            Id = ShowMessageId,
            Title = "Show Whole Message",
            Category = Title,
            Handler = async (_, cancellationToken) => await ShowMessageAsync(cancellationToken),
        };
    }

    /** <inheritdoc/> */
    public IEnumerable<KeyBindingDefinition> GetKeyBindings()
    {
        // F8 as in VS Code, whose Ctrl+Shift+M few terminals can send
        yield return new KeyBindingDefinition { Keys = "ctrl+k m", Command = ShowId };
        yield return new KeyBindingDefinition { Keys = "f8", Command = NextId };
        yield return new KeyBindingDefinition { Keys = "shift+f8", Command = PreviousId };
        yield return new KeyBindingDefinition { Keys = "ctrl+k i", Command = ShowMessageId };
    }

    /** <inheritdoc/> */
    public IEnumerable<KeyBindingDefinition> GetKeyBindings(string preset)
    {
        if (preset == KeymapPresets.Vim)
        {
            const string InNormal = $"{Workbench.EditorTextFocusKey} && {VimContextKeys.State} == normal";
            yield return new KeyBindingDefinition { Keys = "] d", Command = NextId, When = InNormal };
            yield return new KeyBindingDefinition { Keys = "[ d", Command = PreviousId, When = InNormal };
        }
    }

    /** <inheritdoc/> */
    public IEnumerable<MenuItemDefinition> GetMenuItems()
    {
        yield return new MenuItemDefinition { Menu = Menus.View, Command = ShowId, Title = Title, Group = 10, Order = 300 };
    }

    /**
    * <summary>
    * Shows the list, with the keyboard in it.
    * </summary>
    */
    public void Show()
    {
        _workbench.OpenTreeView(WorkbenchRegion.BottomPanel, ViewId, Title, this, EmptyText);
        _workbench.SetRegionVisible(WorkbenchRegion.BottomPanel, true);
        _workbench.Focus(WorkbenchRegion.BottomPanel);
    }

    /** <inheritdoc/> */
    public Task<IReadOnlyList<TreeItem>> GetChildrenAsync(string? parentId, CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<TreeItem>>(parentId is null ? GetFiles() : GetProblems(parentId));
    }

    /** <inheritdoc/> */
    public void Open(TreeItem item, bool keepFocus)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (Find(item.Id) is { } problem && GoTo(problem) && keepFocus)
        {
            _workbench.Focus(WorkbenchRegion.BottomPanel);
        }
    }

    /** <inheritdoc/> */
    public void Collapsed(string id)
    {
        // Nothing is watched for a file's problems
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _diagnostics.Changed -= OnChanged;
        _subscription.Dispose();
    }

    /**
    * <summary>
    * Lists and counts the problems again.
    * </summary>
    * <param name="sender">The problems.</param>
    * <param name="e">Nothing.</param>
    */
    private void OnChanged(object? sender, EventArgs e)
    {
        ShowCounts();

        // The files, and then the problems of each that is expanded: the tree asks for no more than it is told to
        if (_workbench.RefreshTree(WorkbenchRegion.BottomPanel, ViewId, itemId: null))
        {
            foreach (string file in _workbench.GetExpandedTreeItems(WorkbenchRegion.BottomPanel, ViewId))
            {
                _workbench.RefreshTree(WorkbenchRegion.BottomPanel, ViewId, file);
            }
        }
    }

    /** <summary>Shows how many errors and warnings there are.</summary> */
    private void ShowCounts()
    {
        SetCount(ErrorsSegmentId, DiagnosticSeverity.Error, CountOrder);
        SetCount(WarningsSegmentId, DiagnosticSeverity.Warning, CountOrder + 1);
    }

    /**
    * <summary>
    * Shows how many problems of a severity there are, or nothing for none.
    * </summary>
    * <param name="id">The status segment.</param>
    * <param name="severity">The severity.</param>
    * <param name="order">The segment's order.</param>
    */
    private void SetCount(string id, DiagnosticSeverity severity, int order)
    {
        int count = _diagnostics.Count(severity);
        if (count == 0)
        {
            _workbench.RemoveStatus(id);
            return;
        }

        string text = $"{DiagnosticStyles.IconOf(severity).Get(_workbench.CurrentIconStyle())} {count.ToString(CultureInfo.InvariantCulture)}";
        _workbench.SetStatus(new StatusSegment(id, text, DiagnosticStyles.TokenOf(severity), StatusAlignment.Right) { Order = order, Priority = CountPriority });
    }

    /**
    * <summary>
    * Lists the files with problems. Each is expanded as it comes.
    * </summary>
    * <returns>Their items.</returns>
    */
    private List<TreeItem> GetFiles()
    {
        List<TreeItem> items = [];
        List<string> added = [];
        HashSet<string> listed = new(FilePaths.Comparer);
        foreach (string path in _diagnostics.Files)
        {
            int count = Listed(path).Count();
            if (count == 0)
            {
                continue;
            }

            listed.Add(path);
            items.Add(new TreeItem(path, $"{_names.DisplayInWorkspace(path)} ({count.ToString(CultureInfo.InvariantCulture)})") { IsExpandable = true });
            if (_expanded.Add(path))
            {
                added.Add(path);
            }
        }

        _expanded.IntersectWith(listed);
        foreach (string gone in _items.Keys.Where(path => !listed.Contains(path)).ToArray())
        {
            _items.Remove(gone);
        }

        if (added.Count > 0)
        {
            _workbench.ExpandTreeItems(WorkbenchRegion.BottomPanel, ViewId, added);
        }

        return items;
    }

    /**
    * <summary>
    * Lists the problems of a file. A problem's id is what it says, not where, so it stays
    * selected as the text around it is edited.
    * </summary>
    * <param name="path">The file.</param>
    * <returns>Their items.</returns>
    */
    private List<TreeItem> GetProblems(string path)
    {
        Dictionary<string, Problem> problems = new(StringComparer.Ordinal);
        _items[path] = problems;
        List<TreeItem> items = [];
        foreach (Diagnostic diagnostic in Listed(path))
        {
            string what = $"{path}\n{diagnostic.Severity}\n{diagnostic.Source}\n{diagnostic.Code}\n{diagnostic.Message}";
            string id = what;
            for (int copy = 2; !problems.TryAdd(id, new Problem(path, diagnostic)); copy++)
            {
                id = $"{what}\n{copy.ToString(CultureInfo.InvariantCulture)}";
            }

            string place = string.Create(CultureInfo.InvariantCulture, $"{diagnostic.Range.Start.Line + 1}:{diagnostic.Range.Start.Column + 1}");
            items.Add(new TreeItem(id, $"{place}  {DiagnosticText.Line(diagnostic)}")
            {
                Icon = DiagnosticStyles.IconOf(diagnostic.Severity),
                IconToken = DiagnosticStyles.TokenOf(diagnostic.Severity),
            });
        }

        return items;
    }

    /**
    * <summary>
    * Finds the problem of an item.
    * </summary>
    * <param name="id">The item's id.</param>
    * <returns>The problem; null for a file's item, or a problem that is gone.</returns>
    */
    private Problem? Find(string id)
    {
        int end = id.IndexOf('\n', StringComparison.Ordinal);
        return end < 0 ? null : _items.GetValueOrDefault(id[..end])?.GetValueOrDefault(id);
    }

    /**
    * <summary>
    * The problems of a file that are listed: all but hints.
    * </summary>
    * <param name="path">The file.</param>
    * <returns>The problems, in the order they are in the text.</returns>
    */
    private IEnumerable<Diagnostic> Listed(string path)
    {
        return _diagnostics.Get(path).Where(diagnostic => diagnostic.Severity != DiagnosticSeverity.Hint);
    }

    /**
    * <summary>
    * Goes to the first problem after the cursor, or the last before it, then on through the
    * other files, and around at the end.
    * </summary>
    * <param name="backward">Whether to go back.</param>
    */
    private void Step(bool backward)
    {
        List<Problem> problems = [.. _diagnostics.Files.SelectMany(path => Listed(path).Select(diagnostic => new Problem(path, diagnostic)))];
        if (problems.Count == 0)
        {
            _workbench.ShowStatusMessage(EmptyText, MessageDuration);
            return;
        }

        int found = -1;
        if (_workbench.ActiveEditor is { Buffer.Path: { } shown } editor)
        {
            TextPosition cursor = editor.Text.GetPosition(editor.Selections.Primary.Active);
            int Compare(Problem problem)
            {
                int files = FilePaths.Comparer.Compare(problem.Path, shown);
                return files != 0 ? files : problem.Diagnostic.Range.Start.CompareTo(cursor);
            }

            found = backward ? problems.FindLastIndex(problem => Compare(problem) < 0) : problems.FindIndex(problem => Compare(problem) > 0);
        }

        GoTo(problems[found >= 0 ? found : backward ? ^1 : 0]);
    }

    /**
    * <summary>
    * Opens a problem's file with the cursor where the problem is.
    * </summary>
    * <param name="problem">The problem.</param>
    * <returns>False when the file cannot be opened, which the user is told.</returns>
    */
    private bool GoTo(Problem problem)
    {
        return _places.GoTo(problem.Path, problem.Diagnostic.Range.Start);
    }

    /**
    * <summary>
    * Shows the whole message of the problem selected in the list while it has the focus, or
    * else of the one at the cursor.
    * </summary>
    * <param name="cancellationToken">Closes it.</param>
    * <returns>A task that completes when the user closed it.</returns>
    */
    private async Task ShowMessageAsync(CancellationToken cancellationToken)
    {
        Diagnostic? diagnostic = _workbench.Current.Focus == WorkbenchRegion.BottomPanel
            && _workbench.GetPanelViewId(WorkbenchRegion.BottomPanel) == ViewId
            && _workbench.GetTreeSelection(WorkbenchRegion.BottomPanel, ViewId) is { } selected
            ? Find(selected)?.Diagnostic
            : _workbench.ActiveEditor?.CurrentDiagnostic;
        if (diagnostic is null)
        {
            _workbench.ShowStatusMessage("There is no problem here", MessageDuration);
            return;
        }

        await _dialogs.ConfirmAsync(
            new Confirmation { Title = DiagnosticText.Title(diagnostic), Message = diagnostic.Message, Buttons = [new DialogButton("close", "Close")] },
            cancellationToken);
    }

    /**
    * <summary>
    * Makes a command.
    * </summary>
    * <param name="id">Its id.</param>
    * <param name="title">Its title.</param>
    * <param name="run">What it does.</param>
    * <returns>The command.</returns>
    */
    private static CommandDefinition Command(string id, string title, Action run)
    {
        return new CommandDefinition { Id = id, Title = title, Category = Title, Handler = CommandDefinition.Run(_ => run()) };
    }

    /**
    * <summary>
    * A problem and its file.
    * </summary>
    * <param name="Path">The file.</param>
    * <param name="Diagnostic">The problem.</param>
    */
    private sealed record Problem(string Path, Diagnostic Diagnostic);
}

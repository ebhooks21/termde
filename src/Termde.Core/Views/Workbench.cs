/**
* Workbench.cs
* Author: Eric Hooks, 2026
* Purpose: The core's model of the whole window: the views open in the editor area and the
* panels (text views, trees in the panels, and in the editor area editors of buffers), the
* hints shown when none is, and the notifications on screen until they expire. Every change
* makes a new immutable snapshot for the frontend to draw. Workbench.Layout.cs has the
* regions' layout, the focus, and the mouse, Workbench.IconBar.cs the icon bar,
* Workbench.Editors.cs the editors and the cursor, Workbench.Tabs.cs the editor area's tabs,
* Workbench.Status.cs the status bar, Workbench.Menus.cs the menu bar and its menus,
* Workbench.Dialogs.cs the dialogs, Workbench.Find.cs the editor area's find bar, and
* Workbench.Trees.cs the tree views.
*/

using Termde.Core.Commands;
using Termde.Core.Configuration;
using Termde.Core.Editors;
using Termde.Core.Keymaps;
using Termde.Sdk.Commands;
using Termde.Sdk.Configuration;
using Termde.Sdk.Context;
using Termde.Sdk.Events;
using Termde.Sdk.Input;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Notifications;
using Termde.Sdk.Themes;
using Termde.Sdk.Threading;
using Termde.Sdk.Views;

namespace Termde.Core.Views;

/**
* <summary>
* The <see cref="IWorkbench"/>. Its state belongs to the editor's loop thread: events that
* arrive on other threads (notifications, key events) are handed to the loop first.
* </summary>
*/
public sealed partial class Workbench : IWorkbench, IDisposable
{
    /** <summary>Context key: true while the editor area has the focus.</summary> */
    public const string EditorFocusKey = "editorFocus";

    /** <summary>Context key: true while the side panel has the focus.</summary> */
    public const string SidePanelFocusKey = "sidePanelFocus";

    /** <summary>Context key: true while the bottom panel has the focus.</summary> */
    public const string BottomPanelFocusKey = "bottomPanelFocus";

    /** <summary>Context key: true while the region with the focus shows a text view.</summary> */
    public const string TextViewFocusKey = "textViewFocus";

    /** <summary>Context key: the id of the text view with the focus in the editor area, such as "diff"; empty while none has it.</summary> */
    public const string FocusedTextViewKey = "focusedTextView";

    /** <summary>Context key: true while the region with the focus shows a tree view, such as the Explorer.</summary> */
    public const string TreeFocusKey = "treeFocus";

    /** <summary>Context key: the id of the tree view with the focus, such as "explorer"; empty when no tree has it.</summary> */
    public const string FocusedTreeKey = "focusedTree";

    /** <summary>Context key: true while the tree view with the focus has an item selected.</summary> */
    public const string TreeHasSelectionKey = "treeHasSelection";

    /** <summary>Context key: true while the editor area has the focus and shows an editor.</summary> */
    public const string EditorTextFocusKey = "editorTextFocus";

    /** <summary>Context key: true while the side panel is wanted on screen.</summary> */
    public const string SidePanelVisibleKey = "sidePanelVisible";

    /** <summary>Context key: true while the bottom panel is wanted on screen.</summary> */
    public const string BottomPanelVisibleKey = "bottomPanelVisible";

    /** <summary>Context key: true while the editor area has a tab open.</summary> */
    public const string EditorHasTabsKey = "editorHasTabs";

    /** <summary>Context key: true while the editor area shows an editor on top, wherever the focus is, so the file commands apply to it.</summary> */
    public const string ActiveEditorKey = "activeEditor";

    /** <summary>Context key: the id of the file type of the editor the editor area shows, such as python; empty while it shows none.</summary> */
    public const string EditorFileTypeKey = "editorFileType";

    /** <summary>How many notifications are on screen at most; a newer one pushes out the oldest.</summary> */
    public const int MaxNotifications = 3;

    /** <summary>The commands whose keys the empty editor area shows, in order.</summary> */
    private static readonly string[] HintCommands = [CommandPalette.ShowId, KeyBindingsView.ShowCommandId, ApplicationCommands.QuitId];

    /** <summary>The commands whose keys an empty side panel shows, in order.</summary> */
    private static readonly string[] SidePanelHintCommands = [LayoutCommands.ToggleSidePanelId, LayoutCommands.FocusNextRegionId];

    /** <summary>The commands whose keys an empty bottom panel shows, in order.</summary> */
    private static readonly string[] BottomPanelHintCommands = [LayoutCommands.ToggleBottomPanelId, LayoutCommands.FocusNextRegionId];

    /** <summary>Hands events from other threads to the loop.</summary> */
    private readonly IEditorLoop _loop;

    /** <summary>Publishes <see cref="WorkbenchChanged"/>.</summary> */
    private readonly IEventBus _events;

    /** <summary>Receives the focus context keys.</summary> */
    private readonly IContextKeys _context;

    /** <summary>The key bindings, for the hints.</summary> */
    private readonly IKeymap _keymap;

    /** <summary>The commands, for the hints' and menu items' titles.</summary> */
    private readonly ICommandRegistry _commands;

    /** <summary>Runs the menu items' commands, and says which apply.</summary> */
    private readonly ICommandDispatcher _dispatcher;

    /** <summary>The theme the snapshots are drawn in.</summary> */
    private readonly IThemeService _themes;

    /** <summary>The settings, for the icon style and the editors.</summary> */
    private readonly ISettings _settings;

    /** <summary>The workspace folder, from which the status bar names files.</summary> */
    private readonly ConfigurationFiles _files;

    /** <summary>Times the notifications and the status message.</summary> */
    private readonly TimeProvider _time;

    /** <summary>The views open in each region that shows views, the active one last.</summary> */
    private readonly Dictionary<WorkbenchRegion, List<OpenView>> _views = new()
    {
        [WorkbenchRegion.Editor] = [],
        [WorkbenchRegion.SidePanel] = [],
        [WorkbenchRegion.BottomPanel] = [],
    };

    /** <summary>The notifications on screen and when each one goes, oldest first.</summary> */
    private readonly List<(Notification Notification, DateTimeOffset Expires)> _notifications = [];

    /** <summary>The event subscriptions, ended by <see cref="Dispose"/>.</summary> */
    private readonly IDisposable[] _subscriptions;

    /** <summary>When the status message goes; null when none is shown.</summary> */
    private DateTimeOffset? _messageExpires;

    /** <summary>Fires when the next notification or message goes; null when none is shown.</summary> */
    private ITimer? _expiryTimer;

    /** <summary>Backs <see cref="Current"/>.</summary> */
    private volatile WorkbenchView _current;

    /**
    * <summary>
    * Creates the workbench with the focus in the editor area and nothing open, laid out for
    * a window of no size until the frontend reports its size, and takes in the notifications
    * posted before it existed that are still on screen.
    * </summary>
    * <param name="loop">Hands events from other threads to the loop.</param>
    * <param name="events">The event bus.</param>
    * <param name="context">Receives the focus context keys.</param>
    * <param name="notifications">The notifications posted so far.</param>
    * <param name="keymap">The key bindings, for the hints.</param>
    * <param name="commands">The commands, for the hints' and menu items' titles.</param>
    * <param name="dispatcher">Runs the menu items' commands, and says which apply.</param>
    * <param name="themes">The theme the snapshots are drawn in.</param>
    * <param name="settings">The settings, for the icon style and the editors.</param>
    * <param name="files">The workspace folder, from which the status bar names files.</param>
    * <param name="time">Times the notifications and the status message.</param>
    */
    public Workbench(IEditorLoop loop, IEventBus events, IContextKeys context, INotificationService notifications, IKeymap keymap, ICommandRegistry commands, ICommandDispatcher dispatcher, IThemeService themes, ISettings settings, ConfigurationFiles files, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(notifications);
        _files = files;
        _loop = loop;
        _events = events;
        _context = context;
        _keymap = keymap;
        _commands = commands;
        _dispatcher = dispatcher;
        _themes = themes;
        _settings = settings;
        _time = time;
        _current = Build(0);
        UpdateContextKeys();

        // Seeded on the loop, so a notification also published meanwhile is added once
        _loop.Post(() =>
        {
            foreach (Notification notification in notifications.Recent)
            {
                AddNotification(notification);
            }
        });
        _subscriptions =
        [
            _events.Subscribe<NotificationPosted>(posted => _loop.Post(() => AddNotification(posted.Notification))),
            _events.Subscribe<PendingKeysChanged>(changed => _loop.Post(() => ShowPendingKeys(changed.Pending))),
            _events.Subscribe<KeysNotBound>(notBound =>
            {
                // Published on the loop as the key is pressed: typed text goes in at once, in order with the other keys
                TypeKeys(notBound);
                _loop.Post(() => ReportNotBound(notBound));
            }),

            // Published on the loop, like typed keys
            _events.Subscribe<TextPasted>(Paste),
            _events.Subscribe<KeymapChanged>(_ => _loop.Post(Publish)),
            _events.Subscribe<ThemeChanged>(_ => _loop.Post(Publish)),
            _events.Subscribe<ConfigurationChanged>(changed =>
            {
                if (changed.Keys.Any(key => key == WorkbenchSettings.IconStyleSetting.Key || EditorSettings.Keys.Contains(key)))
                {
                    _loop.Post(Publish);
                }
            }),

            // Icon bar entries show while their conditions hold
            _events.Subscribe<ContextKeyChanged>(_ => _loop.Post(RefreshIconBar)),

            // A key that runs another command while a menu is open closes the menu
            _events.Subscribe<CommandExecuted>(executed => _loop.Post(() => CloseMenuAfter(executed))),
        ];
    }

    /** <inheritdoc/> */
    public WorkbenchView Current => _current;

    /**
    * <summary>
    * How long a notification stays on screen: longer the more it matters.
    * </summary>
    * <param name="severity">The notification's severity.</param>
    * <returns>The time from when it was posted.</returns>
    */
    public static TimeSpan NotificationDuration(NotificationSeverity severity)
    {
        return severity switch
        {
            NotificationSeverity.Error => TimeSpan.FromSeconds(15),
            NotificationSeverity.Warning => TimeSpan.FromSeconds(10),
            _ => TimeSpan.FromSeconds(5),
        };
    }

    /** <inheritdoc/> */
    public void OpenTextView(string id, string title, IReadOnlyList<StyledLine> lines)
    {
        OpenTextView(WorkbenchRegion.Editor, id, title, lines);
    }

    /** <inheritdoc/> */
    public void OpenTextView(WorkbenchRegion region, string id, string title, IReadOnlyList<StyledLine> lines)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(lines);
        if (!_views.TryGetValue(region, out List<OpenView>? views))
        {
            throw new ArgumentException($"The {region} does not show views.", nameof(region));
        }

        // A view open already keeps its tab's place and its scroll position
        int index = views.FindIndex(view => view.Id == id);
        if (index >= 0 && views[index] is TextOpenView opened)
        {
            views.RemoveAt(index);
            opened.Title = title;
            opened.Lines = [.. lines];
        }
        else
        {
            if (index >= 0)
            {
                Remove(views, index);
            }

            opened = new TextOpenView(id, title, [.. lines]);
            if (region == WorkbenchRegion.Editor)
            {
                _tabs.Add(opened);
            }
        }

        opened.TopLine = ClampTop(opened, opened.TopLine, VisibleRows(region));
        views.Add(opened);
        Publish();
    }

    /** <inheritdoc/> */
    public bool UpdateTextView(WorkbenchRegion region, string id, IReadOnlyList<StyledLine> lines)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentNullException.ThrowIfNull(lines);
        if (!_views.TryGetValue(region, out List<OpenView>? views))
        {
            throw new ArgumentException($"The {region} does not show views.", nameof(region));
        }

        if (views.Find(view => view.Id == id) is not TextOpenView open)
        {
            return false;
        }

        open.Lines = [.. lines];
        open.TopLine = ClampTop(open, open.TopLine, VisibleRows(region));
        Publish();
        return true;
    }

    /** <summary>The id of the text view on top of the editor area; null while that shows an editor, or nothing.</summary> */
    public string? ActiveTextView => (_views[WorkbenchRegion.Editor] is [.., TextOpenView view] ? view : null)?.Id;

    /**
    * <summary>
    * Shows a text view in the editor area whose lines depend on its width, such as versions of a
    * file beside each other: they are asked for again when the width changes.
    * </summary>
    * <param name="id">Its id, which <see cref="FocusedTextViewKey"/> has while it has the focus.</param>
    * <param name="title">Its title.</param>
    * <param name="lay">Gives its lines for a width in cells.</param>
    * <param name="bringToTop">Whether it comes to the top, and opens when it is not open.</param>
    */
    public void ShowTextView(string id, string title, Func<int, IReadOnlyList<StyledLine>> lay, bool bringToTop)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentNullException.ThrowIfNull(lay);
        List<OpenView> views = _views[WorkbenchRegion.Editor];
        TextOpenView? view = FindTextView(id);
        if (view is null)
        {
            if (!bringToTop)
            {
                return;
            }

            view = new TextOpenView(id, title, []);
            _tabs.Add(view);
        }
        else if (bringToTop)
        {
            views.Remove(view);
        }

        view.Title = title;
        view.Lay = lay;
        view.LaidWidth = -1;
        LayText(view);
        if (bringToTop)
        {
            views.Add(view);
        }

        Publish();
    }

    /**
    * <summary>Tells whether a text view is open in the editor area.</summary>
    * <param name="id">Its id.</param>
    * <returns>Whether it is.</returns>
    */
    public bool HasTextView(string id)
    {
        return FindTextView(id) is not null;
    }

    /**
    * <summary>Scrolls a text view of the editor area to its start, for other contents.</summary>
    * <param name="id">Its id.</param>
    */
    public void ResetTextView(string id)
    {
        if (FindTextView(id) is { } view)
        {
            view.TopLine = 0;
        }
    }

    /**
    * <summary>Gives the line at the top of a text view of the editor area.</summary>
    * <param name="id">Its id.</param>
    * <returns>The line, from zero; zero when it is not open.</returns>
    */
    public int GetTextViewTop(string id)
    {
        return FindTextView(id)?.TopLine ?? 0;
    }

    /**
    * <summary>Scrolls a text view of the editor area so a line is at its top, or as near as its end lets it.</summary>
    * <param name="id">Its id.</param>
    * <param name="line">The line, from zero.</param>
    */
    public void ScrollTextViewTo(string id, int line)
    {
        if (FindTextView(id) is { } view)
        {
            view.TopLine = ClampTop(view, line, VisibleRows(WorkbenchRegion.Editor));
            Publish();
        }
    }

    /**
    * <summary>Finds a text view of the editor area.</summary>
    * <param name="id">Its id.</param>
    * <returns>It; null when it is not open.</returns>
    */
    private TextOpenView? FindTextView(string id)
    {
        return _views[WorkbenchRegion.Editor].Find(view => view.Id == id) as TextOpenView;
    }

    /**
    * <summary>Asks a text view for its lines again when its width changed, keeping about the same ones in sight.</summary>
    * <param name="view">The view.</param>
    */
    private void LayText(TextOpenView view)
    {
        int width = _layout.Get(WorkbenchRegion.Editor).Content.Width;
        if (view.Lay is not { } lay || view.LaidWidth == width)
        {
            return;
        }

        int before = view.Lines.Count;
        bool isSame = view.LaidWidth < 0;
        view.LaidWidth = width;
        view.Lines = lay(width);
        int top = isSame || before == 0 ? view.TopLine : (int)((long)view.TopLine * view.Lines.Count / before);
        view.TopLine = ClampTop(view, top, VisibleRows(WorkbenchRegion.Editor));
    }

    /** <inheritdoc/> */
    public bool CloseActiveView()
    {
        // The side panel's views are switched with the icon bar, not closed
        if (_focus == WorkbenchRegion.SidePanel || !_views.TryGetValue(_focus, out List<OpenView>? views) || views.Count == 0)
        {
            return false;
        }

        // An editor's buffer is closed by whoever owns it
        if (_focus == WorkbenchRegion.Editor)
        {
            return CloseActiveTab();
        }

        Remove(views, views.Count - 1);
        Publish();
        return true;
    }

    /** <inheritdoc/> */
    public bool Scroll(ScrollUnit unit, int count)
    {
        return Scroll(_focus, unit, count);
    }

    /** <inheritdoc/> */
    public bool Scroll(WorkbenchRegion region, ScrollUnit unit, int count)
    {
        if (!_views.TryGetValue(region, out List<OpenView>? views) || views.Count == 0)
        {
            return false;
        }

        int rows = VisibleRows(region);
        long delta = unit switch
        {
            ScrollUnit.Line => count,
            ScrollUnit.Page => (long)count * Math.Max(1, rows - 1),
            _ => count < 0 ? int.MinValue : count > 0 ? int.MaxValue : 0,
        };

        // An editor scrolls by rows, which its Changed event publishes
        if (views[^1] is EditorOpenView editor)
        {
            editor.Editor.ScrollRows((int)Math.Clamp(delta, int.MinValue, int.MaxValue));
            return true;
        }

        // A tree scrolls without moving its selection
        if (views[^1] is TreeOpenView tree)
        {
            int treeTop = ClampTop((int)Math.Clamp(tree.TopLine + delta, int.MinValue, int.MaxValue), tree.Rows.Count, rows);
            if (treeTop != tree.TopLine)
            {
                tree.TopLine = treeTop;
                Publish();
            }

            return true;
        }

        TextOpenView view = (TextOpenView)views[^1];
        int top = ClampTop(view, (int)Math.Clamp(view.TopLine + delta, int.MinValue, int.MaxValue), rows);
        if (top != view.TopLine)
        {
            view.TopLine = top;
            Publish();
        }

        return true;
    }

    /**
    * <summary>
    * Ends the event subscriptions and the expiry timer, disposes the editors, cancels the
    * dialogs, so nobody waits for their answers, and closes the trees, canceling their
    * providers' requests.
    * </summary>
    */
    public void Dispose()
    {
        CancelDialogs();
        foreach (IDisposable subscription in _subscriptions)
        {
            subscription.Dispose();
        }

        foreach (EditorOpenView editor in _views.Values.SelectMany(views => views).OfType<EditorOpenView>())
        {
            Detach(editor.Editor);
        }

        foreach (TreeOpenView tree in _views.Values.SelectMany(views => views).OfType<TreeOpenView>())
        {
            tree.Dispose();
        }

        _expiryTimer?.Dispose();
        _expiryTimer = null;
    }

    /**
    * <summary>
    * Puts a notification on screen until it expires, unless it already has or is already
    * shown.
    * </summary>
    * <param name="notification">The notification.</param>
    */
    private void AddNotification(Notification notification)
    {
        DateTimeOffset expires = notification.Time + NotificationDuration(notification.Severity);
        if (expires <= _time.GetUtcNow() || _notifications.Exists(shown => ReferenceEquals(shown.Notification, notification)))
        {
            return;
        }

        _notifications.Add((notification, expires));
        if (_notifications.Count > MaxNotifications)
        {
            _notifications.RemoveRange(0, _notifications.Count - MaxNotifications);
        }

        ScheduleExpiry();
        Publish();
    }

    /**
    * <summary>
    * Removes the notifications and the message whose time is up, and starts the timer for
    * the next one.
    * </summary>
    */
    private void Expire()
    {
        DateTimeOffset now = _time.GetUtcNow();
        bool changed = _notifications.RemoveAll(shown => shown.Expires <= now) > 0;
        if (_messageExpires <= now)
        {
            _messageExpires = null;
            changed |= _status.RemoveAll(segment => segment.Id == MessageSegmentId) > 0;
        }

        ScheduleExpiry();
        if (changed)
        {
            Publish();
        }
    }

    /**
    * <summary>
    * Starts the timer for the next notification or message to go, replacing the last one.
    * </summary>
    */
    private void ScheduleExpiry()
    {
        _expiryTimer?.Dispose();
        _expiryTimer = null;
        DateTimeOffset? next = _messageExpires;
        foreach ((Notification _, DateTimeOffset expires) in _notifications)
        {
            next = next is null || expires < next ? expires : next;
        }

        if (next is { } due)
        {
            TimeSpan wait = due - _time.GetUtcNow();
            _expiryTimer = _time.CreateTimer(_ => _loop.Post(Expire), null, wait > TimeSpan.Zero ? wait : TimeSpan.Zero, Timeout.InfiniteTimeSpan);
        }
    }

    /**
    * <summary>
    * Keeps a view's top line between the start and the line that puts its end at the
    * bottom of the region.
    * </summary>
    * <param name="view">The view.</param>
    * <param name="top">The top line wanted.</param>
    * <param name="rows">The lines of it the region shows.</param>
    * <returns>The top line allowed.</returns>
    */
    private static int ClampTop(TextOpenView view, int top, int rows)
    {
        int last = Math.Max(0, view.Lines.Count - Math.Max(1, rows));
        return Math.Clamp(top, 0, last);
    }

    /**
    * <summary>
    * Makes and publishes a new snapshot, updates the context keys, and says when the editor
    * the editor area shows has changed.
    * </summary>
    */
    private void Publish()
    {
        WorkbenchView view = Build(_current.Version + 1);
        _current = view;
        UpdateContextKeys();
        _events.Publish(new WorkbenchChanged(view.Version));
        RaiseActiveEditorChanged();
        TellCompletionClosed();
        TellNoteClosed();
    }

    /**
    * <summary>
    * Sets the context keys of the focus, of the open menu and dialog, and of the panels
    * wanted on screen.
    * </summary>
    */
    private void UpdateContextKeys()
    {
        // While a menu or a dialog is open it has the keyboard, so the bindings of the region with the focus do not apply
        WorkbenchRegion? focus = IsMenuOpen || IsDialogOpen ? null : _focus;
        _context.SetValue(MenuOpenKey, IsMenuOpen);
        _context.SetValue(DialogOpenKey, IsDialogOpen);
        _context.SetValue(DialogHasInputKey, FieldOf(_dialog) is not null);
        _context.SetValue(DialogHasListKey, _dialog is PickDialog);
        _context.SetValue(DialogCanCompleteKey, _dialog is PickDialog { Selected: >= 0, SelectedEntry.Completion: not null });
        _context.SetValue(DialogHasButtonsKey, _dialog is ConfirmationDialog or FormDialog { Focused: null });
        _context.SetValue(DialogHasFormKey, _dialog is FormDialog);
        _context.SetValue(DialogHasTextKey, FieldOf(_dialog) is { Text.Length: > 0 });
        _context.SetValue(PickListContextKeys.Id, (_dialog as PickDialog)?.Id ?? string.Empty);
        _context.SetValue(IconBarFocusKey, focus == WorkbenchRegion.IconBar);
        _context.SetValue(EditorFocusKey, focus == WorkbenchRegion.Editor);
        _context.SetValue(SidePanelFocusKey, focus == WorkbenchRegion.SidePanel);
        _context.SetValue(BottomPanelFocusKey, focus == WorkbenchRegion.BottomPanel);
        _context.SetValue(TextViewFocusKey, focus is { } region && _views.TryGetValue(region, out List<OpenView>? views) && views.Count > 0 && views[^1] is TextOpenView);
        _context.SetValue(FocusedTextViewKey, focus == WorkbenchRegion.Editor ? ActiveTextView ?? string.Empty : string.Empty);
        TreeOpenView? focusedTree = FocusedTree();
        _context.SetValue(TreeFocusKey, focusedTree is not null);
        _context.SetValue(FocusedTreeKey, focusedTree?.Id ?? string.Empty);
        _context.SetValue(TreeHasSelectionKey, focusedTree?.Selected is not null);

        // While the keyboard is in the find bar, the editor's text does not have it
        bool findFocus = IsFindFocused;
        _context.SetValue(EditorTextFocusKey, focus == WorkbenchRegion.Editor && ActiveEditor is not null && !findFocus);
        _context.SetValue(FindOpenKey, IsFindShown);
        _context.SetValue(FindFocusKey, findFocus);
        _context.SetValue(FindPartKey, findFocus ? FindBar.PartIds[_find.Part] : string.Empty);
        _context.SetValue(FindFieldFocusKey, findFocus && _find.FocusedField is not null);
        _context.SetValue(EditorHasTabsKey, _views[WorkbenchRegion.Editor].Count > 0);
        _context.SetValue(ActiveEditorKey, ActiveEditor is not null);
        _context.SetValue(EditorFileTypeKey, ActiveEditor?.Buffer.FileType.Id ?? string.Empty);
        _context.SetValue(SidePanelVisibleKey, _preferences.SidePanel);
        _context.SetValue(BottomPanelVisibleKey, _preferences.BottomPanel);
    }

    /**
    * <summary>
    * Makes a snapshot of the state.
    * </summary>
    * <param name="version">Its version.</param>
    * <returns>The snapshot.</returns>
    */
    private WorkbenchView Build(long version)
    {
        IconBarView iconBar = BuildIconBar();
        AreaView editor = BuildArea(WorkbenchRegion.Editor);
        (DialogView? dialog, CursorView? dialogCursor) = BuildDialog();
        StyledLine? commandLine = BuildCommandLine();
        CompletionView? completion = BuildCompletion();
        return new WorkbenchView(
            version,
            _focus,
            _layout,
            BuildMenuBar(),
            iconBar,
            editor,
            BuildArea(WorkbenchRegion.SidePanel),
            BuildArea(WorkbenchRegion.BottomPanel),
            BuildStatus(iconBar, editor.ActiveView),
            [.. _notifications.Select(shown => shown.Notification)],
            _themes.Current,
            dialog is null ? BuildCursor() : dialogCursor,
            dialog,
            commandLine,
            completion,
            BuildNote(completion));
    }

    /**
    * <summary>
    * Makes what a region shows: its view on top (the lines of a text view or the rows of a
    * tree that fit, or an editor's rows), with the tab strip in the editor area, or, with no
    * view open, its hints when it is on screen.
    * </summary>
    * <param name="region">The editor area, the side panel, or the bottom panel.</param>
    * <returns>What it shows.</returns>
    */
    private AreaView BuildArea(WorkbenchRegion region)
    {
        List<OpenView> views = _views[region];
        TabStripView? tabs = region == WorkbenchRegion.Editor && views.Count > 0 ? BuildTabStrip() : null;
        switch (views.Count > 0 ? views[^1] : null)
        {
            case EditorOpenView editor:
                EditorInputView? input = _editorInput?.View;
                return new AreaView(
                    _find.IsOpen && input?.Line is null ? editor.Editor.Build(_find.Search) : editor.Editor.Build(highlight: input?.Highlight),
                    [],
                    tabs,
                    _find.IsOpen ? BuildFindBar(editor.Editor) : null);
            case TextOpenView view:
                LayText(view);
                StyledLine[] visible = [.. view.Lines.Skip(view.TopLine).Take(VisibleRows(region))];
                return new AreaView(new TextView(view.Id, view.Title, view.Lines.Count, view.TopLine, visible), [], tabs);
            case TreeOpenView tree:
                return new AreaView(BuildTree(tree, region), [], tabs);
        }

        if (region == WorkbenchRegion.Editor)
        {
            return new AreaView(null, BuildHints(StyledLine.Plain($"{ProductInfo.Name} {ProductInfo.Version}", StyleTokens.Heading), HintCommands));
        }

        if (!_layout.Get(region).IsShown)
        {
            return AreaView.Empty;
        }

        string[] commands = region == WorkbenchRegion.SidePanel ? SidePanelHintCommands : BottomPanelHintCommands;
        return new AreaView(null, BuildHints(StyledLine.Plain("No view to show", StyleTokens.Muted), commands));
    }

    /**
    * <summary>
    * Makes the hints for a region with no view: a heading, then each hint command's title
    * and keys in two aligned columns, so the lines line up when each is centered. Commands
    * that are not registered or not bound are left out.
    * </summary>
    * <param name="heading">The first line.</param>
    * <param name="commands">The ids of the commands to show, in order.</param>
    * <returns>The lines.</returns>
    */
    private List<StyledLine> BuildHints(StyledLine heading, string[] commands)
    {
        List<StyledLine> lines = [heading];
        List<(string Title, string Keys)> hints = [];
        foreach (string id in commands)
        {
            IReadOnlyList<KeyBinding> bindings = _keymap.GetBindingsFor(id);
            KeyBinding? binding = bindings.FirstOrDefault(candidate => candidate.When.Length == 0) ?? (bindings.Count > 0 ? bindings[0] : null);
            if (binding is not null && _commands.TryGetCommand(id, out CommandDefinition? command))
            {
                hints.Add((command.Title, binding.Keys.ToString()));
            }
        }

        if (hints.Count > 0)
        {
            int titleWidth = hints.Max(hint => hint.Title.Length);
            int keysWidth = hints.Max(hint => hint.Keys.Length);
            lines.Add(StyledLine.Empty);
            foreach ((string title, string keys) in hints)
            {
                lines.Add(new StyledLine(
                [
                    new StyledSpan(title.PadLeft(titleWidth), StyleTokens.Muted),
                    new StyledSpan("  "),
                    new StyledSpan(keys.PadRight(keysWidth), StyleTokens.Keys),
                ]));
            }
        }

        return lines;
    }

    /**
    * <summary>
    * Removes a view from a region's views, and its tab, stops an editor from following its
    * buffer, and closes a tree.
    * </summary>
    * <param name="views">The region's views.</param>
    * <param name="index">The view's index.</param>
    */
    private void Remove(List<OpenView> views, int index)
    {
        if (views[index] is EditorOpenView editor)
        {
            Detach(editor.Editor);
        }

        if (views[index] is TreeOpenView tree)
        {
            tree.Dispose();
        }

        _tabs.Remove(views[index]);
        views.RemoveAt(index);

        // The find bar closes with the last editor, rather than coming back with the next file
        if (_find.IsOpen && Editors.Count == 0)
        {
            _find.Close();
        }
    }

    /**
    * <summary>
    * A view open in a region: a text view, a tree, or an editor.
    * </summary>
    */
    private abstract class OpenView
    {
        /** <summary>Identifies the view.</summary> */
        public abstract string Id { get; }
    }

    /**
    * <summary>
    * A read-only text view open in a region.
    * </summary>
    * <param name="id">Identifies the view.</param>
    * <param name="title">Its title.</param>
    * <param name="lines">All of its text.</param>
    */
    private sealed class TextOpenView(string id, string title, IReadOnlyList<StyledLine> lines) : OpenView
    {
        /** <inheritdoc/> */
        public override string Id { get; } = id;

        /** <summary>Its title.</summary> */
        public string Title { get; set; } = title;

        /** <summary>All of its text.</summary> */
        public IReadOnlyList<StyledLine> Lines { get; set; } = lines;

        /** <summary>Gives the lines for a width; null when they do not depend on it.</summary> */
        public Func<int, IReadOnlyList<StyledLine>>? Lay { get; set; }

        /** <summary>The width the lines are for; -1 before they were asked for, or to ask again.</summary> */
        public int LaidWidth { get; set; } = -1;

        /** <summary>The zero-based line shown at the top.</summary> */
        public int TopLine { get; set; }
    }

    /**
    * <summary>
    * An editor open in the editor area.
    * </summary>
    * <param name="editor">The editor.</param>
    */
    private sealed class EditorOpenView(Editor editor) : OpenView
    {
        /** <inheritdoc/> */
        public override string Id => Editor.Id;

        /** <summary>The editor.</summary> */
        public Editor Editor { get; } = editor;
    }
}

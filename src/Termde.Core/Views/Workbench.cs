/**
* Workbench.cs
* Author: Eric Hooks, 2026
* Purpose: The core's model of the whole window: the views open in the editor area and the
* panels (text views, and in the editor area editors of buffers), the hints shown when none
* is, the status bar (with the key sequence in progress, short messages, and where the editor
* area's view is), and the notifications on screen until they expire. Every change makes a
* new immutable snapshot for the frontend to draw. Workbench.Layout.cs has the regions'
* layout, the focus, and the mouse, Workbench.IconBar.cs the icon bar, Workbench.Editors.cs
* the editors and the cursor, and Workbench.Tabs.cs the editor area's tabs.
*/

using System.Globalization;
using Termde.Core.Commands;
using Termde.Core.Editors;
using Termde.Core.Keymaps;
using Termde.Sdk.Commands;
using Termde.Sdk.Configuration;
using Termde.Sdk.Context;
using Termde.Sdk.Events;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Keys;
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

    /** <summary>Context key: true while the editor area has the focus and shows an editor.</summary> */
    public const string EditorTextFocusKey = "editorTextFocus";

    /** <summary>Context key: true while the side panel is wanted on screen.</summary> */
    public const string SidePanelVisibleKey = "sidePanelVisible";

    /** <summary>Context key: true while the bottom panel is wanted on screen.</summary> */
    public const string BottomPanelVisibleKey = "bottomPanelVisible";

    /** <summary>The status segment that shows the key sequence in progress.</summary> */
    public const string PendingKeysSegmentId = "keys.pending";

    /** <summary>The status segment that shows <see cref="ShowStatusMessage"/>'s message.</summary> */
    public const string MessageSegmentId = "workbench.message";

    /** <summary>The status segment that shows where the editor area's view is: the cursor's line and column, or the lines shown.</summary> */
    public const string PositionSegmentId = "workbench.position";

    /** <summary>How many notifications are on screen at most; a newer one pushes out the oldest.</summary> */
    public const int MaxNotifications = 3;

    /** <summary>How long the message about a key sequence that is not bound stays.</summary> */
    public static readonly TimeSpan NotBoundMessageDuration = TimeSpan.FromSeconds(5);

    /** <summary>The commands whose keys the empty editor area shows, in order.</summary> */
    private static readonly string[] HintCommands = [KeyBindingsView.ShowCommandId, ApplicationCommands.QuitId];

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

    /** <summary>The commands, for the hints' titles.</summary> */
    private readonly ICommandRegistry _commands;

    /** <summary>The theme the snapshots are drawn in.</summary> */
    private readonly IThemeService _themes;

    /** <summary>The settings, for the icon style and the editors.</summary> */
    private readonly ISettings _settings;

    /** <summary>Times the notifications and the status message.</summary> */
    private readonly TimeProvider _time;

    /** <summary>The views open in each region that shows views, the active one last.</summary> */
    private readonly Dictionary<WorkbenchRegion, List<OpenView>> _views = new()
    {
        [WorkbenchRegion.Editor] = [],
        [WorkbenchRegion.SidePanel] = [],
        [WorkbenchRegion.BottomPanel] = [],
    };

    /** <summary>The status bar segments, in the order they were added.</summary> */
    private readonly List<StatusSegment> _status = [];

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
    * <param name="commands">The commands, for the hints' titles.</param>
    * <param name="themes">The theme the snapshots are drawn in.</param>
    * <param name="settings">The settings, for the icon style and the editors.</param>
    * <param name="time">Times the notifications and the status message.</param>
    */
    public Workbench(IEditorLoop loop, IEventBus events, IContextKeys context, INotificationService notifications, IKeymap keymap, ICommandRegistry commands, IThemeService themes, ISettings settings, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(notifications);
        _loop = loop;
        _events = events;
        _context = context;
        _keymap = keymap;
        _commands = commands;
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
            _events.Subscribe<KeysNotBound>(notBound => _loop.Post(() => ReportNotBound(notBound))),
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

        TextOpenView view = (TextOpenView)views[^1];
        int top = ClampTop(view, (int)Math.Clamp(view.TopLine + delta, int.MinValue, int.MaxValue), rows);
        if (top != view.TopLine)
        {
            view.TopLine = top;
            Publish();
        }

        return true;
    }

    /** <inheritdoc/> */
    public void SetStatus(StatusSegment segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        int index = _status.FindIndex(existing => existing.Id == segment.Id);
        if (index >= 0)
        {
            if (_status[index] == segment)
            {
                return;
            }

            _status[index] = segment;
        }
        else
        {
            _status.Add(segment);
        }

        Publish();
    }

    /** <inheritdoc/> */
    public void RemoveStatus(string id)
    {
        if (_status.RemoveAll(segment => segment.Id == id) > 0)
        {
            if (id == MessageSegmentId)
            {
                _messageExpires = null;
                ScheduleExpiry();
            }

            Publish();
        }
    }

    /** <inheritdoc/> */
    public void ShowStatusMessage(string text, TimeSpan duration)
    {
        ArgumentNullException.ThrowIfNull(text);
        _messageExpires = _time.GetUtcNow() + duration;
        SetStatus(new StatusSegment(MessageSegmentId, text, StyleTokens.StatusBarMessage, StatusAlignment.Left));
        ScheduleExpiry();
    }

    /**
    * <summary>
    * Ends the event subscriptions and the expiry timer, and disposes the editors.
    * </summary>
    */
    public void Dispose()
    {
        foreach (IDisposable subscription in _subscriptions)
        {
            subscription.Dispose();
        }

        foreach (EditorOpenView editor in _views.Values.SelectMany(views => views).OfType<EditorOpenView>())
        {
            Detach(editor.Editor);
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
    * Shows the key sequence in progress at the right of the status bar. A new sequence
    * replaces the message about the last one.
    * </summary>
    * <param name="pending">The keys pressed so far; empty when no sequence is in progress.</param>
    */
    private void ShowPendingKeys(KeySequence pending)
    {
        if (pending.Count == 0)
        {
            RemoveStatus(PendingKeysSegmentId);
            return;
        }

        RemoveStatus(MessageSegmentId);
        SetStatus(new StatusSegment(PendingKeysSegmentId, pending.ToString(), StyleTokens.StatusBarPendingKeys, StatusAlignment.Right));
    }

    /**
    * <summary>
    * Says that a key sequence was dropped. A single key that is not bound is left to the
    * editor, which types it, so it gets no message.
    * </summary>
    * <param name="notBound">The keys.</param>
    */
    private void ReportNotBound(KeysNotBound notBound)
    {
        if (notBound.Keys.Count > 1)
        {
            ShowStatusMessage($"{notBound.Keys} is not bound to a command", NotBoundMessageDuration);
        }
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
    }

    /**
    * <summary>
    * Sets the context keys of the focus and of the panels wanted on screen.
    * </summary>
    */
    private void UpdateContextKeys()
    {
        _context.SetValue(IconBarFocusKey, _focus == WorkbenchRegion.IconBar);
        _context.SetValue(EditorFocusKey, _focus == WorkbenchRegion.Editor);
        _context.SetValue(SidePanelFocusKey, _focus == WorkbenchRegion.SidePanel);
        _context.SetValue(BottomPanelFocusKey, _focus == WorkbenchRegion.BottomPanel);
        _context.SetValue(TextViewFocusKey, _views.TryGetValue(_focus, out List<OpenView>? views) && views.Count > 0 && views[^1] is TextOpenView);
        _context.SetValue(EditorTextFocusKey, _focus == WorkbenchRegion.Editor && ActiveEditor is not null);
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
        return new WorkbenchView(
            version,
            _focus,
            _layout,
            iconBar,
            editor,
            BuildArea(WorkbenchRegion.SidePanel),
            BuildArea(WorkbenchRegion.BottomPanel),
            BuildStatus(iconBar, editor.ActiveView),
            [.. _notifications.Select(shown => shown.Notification)],
            _themes.Current,
            BuildCursor());
    }

    /**
    * <summary>
    * Makes the status bar's segments: the selected icon bar entry's title while the icon
    * bar has the focus, the segments set, and last where the editor area's view is.
    * </summary>
    * <param name="iconBar">What the icon bar shows.</param>
    * <param name="editorView">The view the editor area shows; null for none.</param>
    * <returns>The segments.</returns>
    */
    private StatusSegment[] BuildStatus(IconBarView iconBar, ContentView? editorView)
    {
        StatusSegment[] selection = BuildIconBarSelection(iconBar) is { } segment ? [segment] : [];
        string position = editorView switch
        {
            EditorView editor => string.Create(CultureInfo.InvariantCulture, $"Ln {editor.Cursor.Line + 1}, Col {editor.CursorCell + 1}"),
            TextView { LineCount: 0 } => "empty",
            TextView text => string.Create(CultureInfo.InvariantCulture, $"{text.TopLine + 1}-{text.TopLine + text.Lines.Count} of {text.LineCount}"),
            _ => string.Empty,
        };
        StatusSegment[] where = position.Length > 0 ? [new StatusSegment(PositionSegmentId, position, StyleTokens.Default, StatusAlignment.Right)] : [];
        return [.. selection, .. _status, .. where];
    }

    /**
    * <summary>
    * Makes what a region shows: its view on top (the lines of a text view that fit, or an
    * editor's rows), with the tab strip in the editor area, or, with no view open, its
    * hints when it is on screen.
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
                return new AreaView(editor.Editor.Build(), [], tabs);
            case TextOpenView view:
                StyledLine[] visible = [.. view.Lines.Skip(view.TopLine).Take(VisibleRows(region))];
                return new AreaView(new TextView(view.Id, view.Title, view.Lines.Count, view.TopLine, visible), [], tabs);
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
    * Removes a view from a region's views, and its tab, and stops an editor from following
    * its buffer.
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

        _tabs.Remove(views[index]);
        views.RemoveAt(index);
    }

    /**
    * <summary>
    * A view open in a region: a text view or an editor.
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

/**
* Workbench.cs
* Author: Eric Hooks, 2026
* Purpose: The core's model of the whole window: the views open in the editor area, the hints
* shown when none is, the status bar (with the key sequence in progress and short messages),
* the notifications on screen until they expire, and the focus and its context keys. Every
* change makes a new immutable snapshot for the frontend to draw.
*/

using Termde.Core.Commands;
using Termde.Core.Keymaps;
using Termde.Sdk.Commands;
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
public sealed class Workbench : IWorkbench, IDisposable
{
    /** <summary>Context key: true while the editor area has the focus.</summary> */
    public const string EditorFocusKey = "editorFocus";

    /** <summary>Context key: true while a text view in the focused region has the focus.</summary> */
    public const string TextViewFocusKey = "textViewFocus";

    /** <summary>The status segment that shows the key sequence in progress.</summary> */
    public const string PendingKeysSegmentId = "keys.pending";

    /** <summary>The status segment that shows <see cref="ShowStatusMessage"/>'s message.</summary> */
    public const string MessageSegmentId = "workbench.message";

    /** <summary>How many notifications are on screen at most; a newer one pushes out the oldest.</summary> */
    public const int MaxNotifications = 3;

    /** <summary>How long the message about a key sequence that is not bound stays.</summary> */
    public static readonly TimeSpan NotBoundMessageDuration = TimeSpan.FromSeconds(5);

    /** <summary>The commands whose keys the empty editor area shows, in order.</summary> */
    private static readonly string[] HintCommands = [KeyBindingsView.ShowCommandId, ApplicationCommands.QuitId];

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

    /** <summary>Times the notifications and the status message.</summary> */
    private readonly TimeProvider _time;

    /** <summary>The views open in the editor area, the active one last.</summary> */
    private readonly List<OpenView> _views = [];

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

    /** <summary>The columns of the editor area, as the frontend reported them.</summary> */
    private int _editorColumns;

    /** <summary>The visible lines of the editor area, as the frontend reported them.</summary> */
    private int _editorRows;

    /** <summary>Backs <see cref="Current"/>.</summary> */
    private volatile WorkbenchView _current;

    /**
    * <summary>
    * Creates the workbench with the focus in the editor area and nothing open, and takes in
    * the notifications posted before it existed that are still on screen.
    * </summary>
    * <param name="loop">Hands events from other threads to the loop.</param>
    * <param name="events">The event bus.</param>
    * <param name="context">Receives the focus context keys.</param>
    * <param name="notifications">The notifications posted so far.</param>
    * <param name="keymap">The key bindings, for the hints.</param>
    * <param name="commands">The commands, for the hints' titles.</param>
    * <param name="themes">The theme the snapshots are drawn in.</param>
    * <param name="time">Times the notifications and the status message.</param>
    */
    public Workbench(IEditorLoop loop, IEventBus events, IContextKeys context, INotificationService notifications, IKeymap keymap, ICommandRegistry commands, IThemeService themes, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(notifications);
        _loop = loop;
        _events = events;
        _context = context;
        _keymap = keymap;
        _commands = commands;
        _themes = themes;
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
    public void SetViewportSize(WorkbenchRegion region, int columns, int rows)
    {
        columns = Math.Max(0, columns);
        rows = Math.Max(0, rows);
        if (columns == _editorColumns && rows == _editorRows)
        {
            return;
        }

        _editorColumns = columns;
        _editorRows = rows;
        foreach (OpenView view in _views)
        {
            view.TopLine = ClampTop(view, view.TopLine);
        }

        Publish();
    }

    /** <inheritdoc/> */
    public void OpenTextView(string id, string title, IReadOnlyList<StyledLine> lines)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(lines);
        int index = _views.FindIndex(view => view.Id == id);
        int top = 0;
        if (index >= 0)
        {
            top = _views[index].TopLine;
            _views.RemoveAt(index);
        }

        OpenView opened = new(id, title, [.. lines]);
        opened.TopLine = ClampTop(opened, top);
        _views.Add(opened);
        Publish();
    }

    /** <inheritdoc/> */
    public bool CloseActiveView()
    {
        if (_views.Count == 0)
        {
            return false;
        }

        _views.RemoveAt(_views.Count - 1);
        Publish();
        return true;
    }

    /** <inheritdoc/> */
    public bool Scroll(ScrollUnit unit, int count)
    {
        if (_views.Count == 0)
        {
            return false;
        }

        OpenView view = _views[^1];
        long delta = unit switch
        {
            ScrollUnit.Line => count,
            ScrollUnit.Page => (long)count * Math.Max(1, _editorRows - 1),
            _ => count < 0 ? int.MinValue : count > 0 ? int.MaxValue : 0,
        };
        int top = ClampTop(view, (int)Math.Clamp(view.TopLine + delta, int.MinValue, int.MaxValue));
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
    * Ends the event subscriptions and the expiry timer.
    * </summary>
    */
    public void Dispose()
    {
        foreach (IDisposable subscription in _subscriptions)
        {
            subscription.Dispose();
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
    * <returns>The top line allowed.</returns>
    */
    private int ClampTop(OpenView view, int top)
    {
        int last = Math.Max(0, view.Lines.Count - Math.Max(1, _editorRows));
        return Math.Clamp(top, 0, last);
    }

    /**
    * <summary>
    * Makes and publishes a new snapshot, and updates the context keys.
    * </summary>
    */
    private void Publish()
    {
        WorkbenchView view = Build(_current.Version + 1);
        _current = view;
        UpdateContextKeys();
        _events.Publish(new WorkbenchChanged(view.Version));
    }

    /**
    * <summary>
    * Sets the focus context keys for the region with the focus.
    * </summary>
    */
    private void UpdateContextKeys()
    {
        bool editorFocus = _current.Focus == WorkbenchRegion.Editor;
        _context.SetValue(EditorFocusKey, editorFocus);
        _context.SetValue(TextViewFocusKey, editorFocus && _views.Count > 0);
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
        TextView? active = null;
        if (_views.Count > 0)
        {
            OpenView view = _views[^1];
            StyledLine[] visible = [.. view.Lines.Skip(view.TopLine).Take(_editorRows)];
            active = new TextView(view.Id, view.Title, view.Lines.Count, view.TopLine, visible);
        }

        EditorAreaView editor = new(active, active is null ? BuildHints() : []);
        return new WorkbenchView(version, WorkbenchRegion.Editor, editor, [.. _status], [.. _notifications.Select(shown => shown.Notification)], _themes.Current);
    }

    /**
    * <summary>
    * Makes the hints for the empty editor area: the product name, then each hint command's
    * title and keys in two aligned columns, so the lines line up when each is centered.
    * Commands that are not registered or not bound are left out.
    * </summary>
    * <returns>The lines.</returns>
    */
    private List<StyledLine> BuildHints()
    {
        List<StyledLine> lines = [StyledLine.Plain($"{ProductInfo.Name} {ProductInfo.Version}", StyleTokens.Heading)];
        List<(string Title, string Keys)> hints = [];
        foreach (string id in HintCommands)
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
    * A view open in the editor area.
    * </summary>
    * <param name="id">Identifies the view.</param>
    * <param name="title">Its title.</param>
    * <param name="lines">All of its text.</param>
    */
    private sealed class OpenView(string id, string title, IReadOnlyList<StyledLine> lines)
    {
        /** <summary>Identifies the view.</summary> */
        public string Id { get; } = id;

        /** <summary>Its title.</summary> */
        public string Title { get; } = title;

        /** <summary>All of its text.</summary> */
        public IReadOnlyList<StyledLine> Lines { get; } = lines;

        /** <summary>The zero-based line shown at the top.</summary> */
        public int TopLine { get; set; }
    }
}

/**
* Workbench.Tabs.cs
* Author: Eric Hooks, 2026
* Purpose: The editor area's tabs: one for each view open there, in the order they were
* opened, while the views themselves are kept in the order they were last shown, so closing
* a tab shows the view shown before it. Cycling through the tabs, showing one, closing one
* (an editor's tab asks whoever owns the buffer to close it), scrolling the strip when the
* tabs do not fit on the editor area's first row, what a click on the strip does, and the
* strip's snapshot, laid out in cells.
*/

using Termde.Core.Buffers;
using Termde.Core.Editors;
using Termde.Core.Text;
using Termde.Sdk.Views;

namespace Termde.Core.Views;

/**
* <summary>
* The tabs part of the <see cref="Workbench"/>.
* </summary>
*/
public sealed partial class Workbench
{
    /** <summary>The mark of a buffer whose file was deleted on disk.</summary> */
    public const string DeletedMark = "(deleted)";

    /** <summary>The mark of a buffer whose file changed on disk while it had unsaved changes.</summary> */
    public const string ChangedOnDiskMark = "(changed on disk)";

    /** <summary>The glyph of a tab's close button.</summary> */
    public static readonly Icon CloseTabIcon = new("", "×", "x");

    /** <summary>The glyph that takes the close button's place while a buffer has unsaved changes.</summary> */
    public static readonly Icon ModifiedTabIcon = new("", "●", "*");

    /** <summary>The glyph of the button that scrolls the strip toward the first tab.</summary> */
    public static readonly Icon ScrollTabsBackIcon = new("", "‹", "<");

    /** <summary>The glyph of the button that scrolls the strip toward the last tab.</summary> */
    public static readonly Icon ScrollTabsForwardIcon = new("", "›", ">");

    /** <summary>The views open in the editor area, in the order of their tabs.</summary> */
    private readonly List<OpenView> _tabs = [];

    /** <summary>The first tab the strip shows while they do not all fit.</summary> */
    private int _firstTab;

    /**
    * <summary>
    * The view shown when the strip was last scrolled by hand: until another view is shown,
    * the strip stays where it was put. Null while the strip follows the view shown.
    * </summary>
    */
    private OpenView? _tabsScrolledAt;

    /**
    * <summary>
    * Raised when an editor's tab is closed: whoever owns the buffer closes it, which closes
    * the editor (<see cref="CloseEditor"/>), or says why it stays open.
    * </summary>
    */
    public event EventHandler<Editor>? EditorCloseRequested;

    /** <summary>The ids of the views open in the editor area, in the order of their tabs.</summary> */
    public IReadOnlyList<string> TabIds => [.. _tabs.Select(view => view.Id)];

    /**
    * <summary>
    * Shows the next tab's view, or the previous one's, going around at either end, and gives
    * the editor area the focus.
    * </summary>
    * <param name="backward">Whether to go to the previous tab.</param>
    * <returns>False when no view is open in the editor area.</returns>
    */
    public bool NextTab(bool backward)
    {
        if (_tabs.Count == 0)
        {
            return false;
        }

        int index = _tabs.IndexOf(_views[WorkbenchRegion.Editor][^1]);
        ShowTab(_tabs[(index + (backward ? _tabs.Count - 1 : 1)) % _tabs.Count]);
        return true;
    }

    /**
    * <summary>
    * Shows a tab's view, and gives the editor area the focus.
    * </summary>
    * <param name="id">The view's id.</param>
    * <returns>False when no view with that id is open in the editor area.</returns>
    */
    public bool ShowTab(string id)
    {
        OpenView? view = _tabs.Find(tab => tab.Id == id);
        if (view is null)
        {
            return false;
        }

        ShowTab(view);
        return true;
    }

    /**
    * <summary>
    * Closes the tab of the view the editor area shows.
    * </summary>
    * <returns>False when no view is open in the editor area.</returns>
    */
    public bool CloseActiveTab()
    {
        List<OpenView> views = _views[WorkbenchRegion.Editor];
        if (views.Count == 0)
        {
            return false;
        }

        CloseTab(views[^1]);
        return true;
    }

    /**
    * <summary>
    * Closes a tab: a text view's at once, and an editor's through
    * <see cref="EditorCloseRequested"/>.
    * </summary>
    * <param name="id">The view's id.</param>
    * <returns>False when no view with that id is open in the editor area.</returns>
    */
    public bool CloseTab(string id)
    {
        OpenView? view = _tabs.Find(tab => tab.Id == id);
        if (view is null)
        {
            return false;
        }

        CloseTab(view);
        return true;
    }

    /**
    * <summary>
    * Scrolls the strip by whole tabs while they do not all fit, stopping when the first or
    * the last tab is shown. It stays where it is put until another view is shown.
    * </summary>
    * <param name="count">How many tabs; negative scrolls toward the first.</param>
    * <returns>True when the strip moved.</returns>
    */
    public bool ScrollTabs(int count)
    {
        CellRectangle row = _layout.Editor.Title;
        List<TabLabel> labels = LabelTabs();
        if (!Overflows(labels, row.Width))
        {
            return false;
        }

        int first = (int)Math.Clamp((long)_firstTab + count, 0, LastFirstTab(labels, TabRoom(row.Width)));
        if (first == _firstTab)
        {
            return false;
        }

        _firstTab = first;
        _tabsScrolledAt = _views[WorkbenchRegion.Editor][^1];
        Publish();
        return true;
    }

    /**
    * <summary>
    * Publishes a snapshot on the loop when a buffer has a tab, so its tab and the status bar
    * show its name, modified marker, disk state, and file's properties, once the change that
    * raised this has finished.
    * </summary>
    * <param name="buffer">The buffer whose state changed.</param>
    */
    public void RefreshTab(EditorBuffer buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        _loop.Post(() =>
        {
            if (_tabs.Exists(view => view is EditorOpenView open && open.Editor.Buffer == buffer))
            {
                Publish();
            }
        });
    }

    /**
    * <summary>
    * Handles a click on the tab strip: the scroll buttons scroll it, a tab's button closes
    * the tab (the button's cell and the one after it), and the rest of a tab shows it.
    * </summary>
    * <param name="strip">The strip, as last drawn.</param>
    * <param name="column">The column clicked.</param>
    */
    private void PressTabStrip(TabStripView strip, int column)
    {
        CellRectangle row = _layout.Editor.Title;
        if (strip.Overflows && (column == row.X || column == row.Right - 1))
        {
            ScrollTabs(column == row.X ? -1 : 1);
            return;
        }

        if (TabAt(strip, column) is not { } tab)
        {
            return;
        }

        if (column >= tab.ButtonColumn)
        {
            CloseTab(tab.Id);
        }
        else
        {
            ShowTab(tab.Id);
        }
    }

    /**
    * <summary>
    * Finds the tab drawn at a column of the strip.
    * </summary>
    * <param name="strip">The strip, as last drawn.</param>
    * <param name="column">The column.</param>
    * <returns>The tab; null when none is there.</returns>
    */
    private static TabView? TabAt(TabStripView strip, int column)
    {
        return strip.Tabs.FirstOrDefault(tab => column >= tab.Column && column < tab.Right);
    }

    /**
    * <summary>
    * Brings a view to the top of the editor area and gives the editor area the focus.
    * </summary>
    * <param name="view">The view, open in the editor area.</param>
    */
    private void ShowTab(OpenView view)
    {
        List<OpenView> views = _views[WorkbenchRegion.Editor];
        views.Remove(view);
        views.Add(view);
        _focus = WorkbenchRegion.Editor;
        Publish();
    }

    /**
    * <summary>
    * Closes a tab: removes a text view, or asks for an editor's buffer to be closed.
    * </summary>
    * <param name="view">The view, open in the editor area.</param>
    */
    private void CloseTab(OpenView view)
    {
        if (view is EditorOpenView editor)
        {
            EditorCloseRequested?.Invoke(this, editor.Editor);
            return;
        }

        List<OpenView> views = _views[WorkbenchRegion.Editor];
        Remove(views, views.IndexOf(view));
        Publish();
    }

    /**
    * <summary>
    * Makes the strip's snapshot: lays the tabs out on the editor area's first row and, when
    * they do not all fit, keeps the first shown in range and, unless the strip was scrolled
    * by hand, scrolls it so the shown view's tab is whole.
    * </summary>
    * <returns>The strip.</returns>
    */
    private TabStripView BuildTabStrip()
    {
        CellRectangle row = _layout.Editor.Title;
        List<OpenView> views = _views[WorkbenchRegion.Editor];
        if (_tabs.Count == 0 || row.IsEmpty)
        {
            _firstTab = 0;
            return TabStripView.Empty;
        }

        List<TabLabel> labels = LabelTabs();
        OpenView active = views[^1];
        bool overflows = Overflows(labels, row.Width);
        int room = overflows ? TabRoom(row.Width) : row.Width;
        if (!overflows)
        {
            _firstTab = 0;
            _tabsScrolledAt = null;
        }
        else
        {
            if (active != _tabsScrolledAt)
            {
                _tabsScrolledAt = null;
                int index = _tabs.IndexOf(active);
                _firstTab = Math.Min(_firstTab, index);
                while (_firstTab < index && SumWidths(labels, _firstTab, index) > room)
                {
                    _firstTab++;
                }
            }

            _firstTab = Math.Clamp(_firstTab, 0, LastFirstTab(labels, room));
        }

        // Whole tabs while they fit; a first tab wider than the room is cut where the room ends
        List<TabView> shown = [];
        int left = overflows ? row.X + 1 : row.X;
        int column = left;
        for (int index = _firstTab; index < labels.Count; index++)
        {
            TabLabel label = labels[index];
            if (shown.Count > 0 && column + label.Width > left + room)
            {
                break;
            }

            shown.Add(new TabView(label.View.Id, label.Title, label.Mark, label.Button, label.IsModified, label.View == active, column, label.Width));
            column += label.Width;
        }

        IconStyle style = CurrentIconStyle();
        return new TabStripView(shown, _firstTab, labels.Count - _firstTab - shown.Count, ScrollTabsBackIcon.Get(style), ScrollTabsForwardIcon.Get(style));
    }

    /**
    * <summary>
    * Makes each tab's text and measures it: an editor's buffer name, its disk mark, and its
    * modified marker or close button; a text view's title and close button. Control
    * characters in names are shown as the editor shows them, such as "^J".
    * </summary>
    * <returns>The labels, in the order of the tabs.</returns>
    */
    private List<TabLabel> LabelTabs()
    {
        IconStyle style = CurrentIconStyle();
        List<TabLabel> labels = new(_tabs.Count);
        foreach (OpenView view in _tabs)
        {
            string title;
            string mark = string.Empty;
            bool modified = false;
            if (view is EditorOpenView { Editor.Buffer: var buffer })
            {
                title = buffer.Name;
                modified = buffer.IsModified;
                mark = buffer.DiskState switch
                {
                    DiskState.Deleted => DeletedMark,
                    DiskState.Changed => ChangedOnDiskMark,
                    _ => string.Empty,
                };
            }
            else
            {
                title = ((TextOpenView)view).Title;
            }

            title = Printable(title);
            string button = (modified ? ModifiedTabIcon : CloseTabIcon).Get(style);
            int width = 1 + Measure(title) + (mark.Length > 0 ? 1 + Measure(mark) : 0) + 1 + Measure(button) + 1;
            labels.Add(new TabLabel(view, title, mark, button, modified, width));
        }

        return labels;
    }

    /**
    * <summary>
    * Whether the tabs need more cells than the row has. One tab never does: it is cut.
    * </summary>
    * <param name="labels">The tabs' labels.</param>
    * <param name="width">The row's width.</param>
    * <returns>True when the strip scrolls.</returns>
    */
    private static bool Overflows(List<TabLabel> labels, int width)
    {
        return labels.Count > 1 && labels.Sum(label => label.Width) > width;
    }

    /**
    * <summary>
    * The cells for tabs on a row of a scrolling strip: all but the scroll buttons'.
    * </summary>
    * <param name="width">The row's width.</param>
    * <returns>The cells.</returns>
    */
    private static int TabRoom(int width)
    {
        return Math.Max(1, width - 2);
    }

    /**
    * <summary>
    * The highest first tab: the one from which the tabs to the last fill the room.
    * </summary>
    * <param name="labels">The tabs' labels.</param>
    * <param name="room">The cells for tabs.</param>
    * <returns>Its index.</returns>
    */
    private static int LastFirstTab(List<TabLabel> labels, int room)
    {
        int first = labels.Count - 1;
        int width = labels[first].Width;
        while (first > 0 && width + labels[first - 1].Width <= room)
        {
            first--;
            width += labels[first].Width;
        }

        return first;
    }

    /**
    * <summary>
    * The cells a run of tabs takes.
    * </summary>
    * <param name="labels">The tabs' labels.</param>
    * <param name="first">The run's first tab.</param>
    * <param name="last">The run's last tab, included.</param>
    * <returns>The cells.</returns>
    */
    private static int SumWidths(List<TabLabel> labels, int first, int last)
    {
        int width = 0;
        for (int index = first; index <= last; index++)
        {
            width += labels[index].Width;
        }

        return width;
    }

    /**
    * <summary>
    * Writes control characters in a name as the editor shows them, so a name stays on one row.
    * </summary>
    * <param name="text">The name.</param>
    * <returns>The name without control characters.</returns>
    */
    private static string Printable(string text)
    {
        if (!text.Any(char.IsControl))
        {
            return text;
        }

        return string.Concat(text.Select(character => char.IsControl(character) ? TextCells.GetControlNotation(character) : character.ToString()));
    }

    /**
    * <summary>
    * Measures text in cells, as the renderer draws it.
    * </summary>
    * <param name="text">Text without control characters.</param>
    * <returns>The cells.</returns>
    */
    private static int Measure(string text)
    {
        return TextCells.GetLineWidth(text, 1);
    }

    /**
    * <summary>
    * A tab's text, measured.
    * </summary>
    * <param name="View">The view.</param>
    * <param name="Title">The title, without control characters.</param>
    * <param name="Mark">The disk mark; empty when none.</param>
    * <param name="Button">The button's glyph.</param>
    * <param name="IsModified">Whether the buffer has unsaved changes.</param>
    * <param name="Width">The cells the tab takes.</param>
    */
    private sealed record TabLabel(OpenView View, string Title, string Mark, string Button, bool IsModified, int Width);
}

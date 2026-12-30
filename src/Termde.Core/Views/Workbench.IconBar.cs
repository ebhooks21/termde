/**
* Workbench.IconBar.cs
* Author: Eric Hooks, 2026
* Purpose: The workbench's icon bar: the entries features add, those whose conditions hold,
* the keyboard selection, and activating an entry, which switches the side panel's view or
* hides the side panel when it already shows it.
*/

using System.Text.RegularExpressions;
using Termde.Core.Conditions;
using Termde.Core.Text;
using Termde.Sdk.Views;

namespace Termde.Core.Views;

/**
* <summary>
* The icon bar part of the <see cref="Workbench"/>.
* </summary>
*/
public sealed partial class Workbench
{
    /** <summary>Context key: true while the icon bar has the focus.</summary> */
    public const string IconBarFocusKey = "iconBarFocus";

    /** <summary>The status segment that shows the selected entry's title while the icon bar has the focus.</summary> */
    public const string IconBarSelectionSegmentId = "iconBar.selection";

    /** <summary>Every entry added, in the order they go in the icon bar.</summary> */
    private readonly List<RegisteredEntry> _iconBarEntries = [];

    /** <summary>The entries whose conditions hold, in order: those the icon bar shows.</summary> */
    private RegisteredEntry[] _shownEntries = [];

    /** <summary>The id of the entry the keyboard selection is on; null before there is one.</summary> */
    private string? _iconBarSelection;

    /** <inheritdoc/> */
    public void AddIconBarEntry(IconBarEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.Id is null || !EntryIdPattern().IsMatch(entry.Id))
        {
            throw new ArgumentException($"'{entry.Id}' is not an icon bar entry id: use camelCase words, dot-separated, such as 'explorer' or 'nuget.packages'.", nameof(entry));
        }

        if (string.IsNullOrWhiteSpace(entry.Title))
        {
            throw new ArgumentException($"The icon bar entry '{entry.Id}' has no title.", nameof(entry));
        }

        ArgumentNullException.ThrowIfNull(entry.Icon);
        ArgumentNullException.ThrowIfNull(entry.Open);
        CheckGlyph(entry.Id, "Nerd Font", entry.Icon.NerdFont);
        CheckGlyph(entry.Id, "Unicode", entry.Icon.Unicode);
        if (entry.Icon.Ascii is not [>= '!' and <= '~'])
        {
            throw new ArgumentException($"The ASCII icon of the icon bar entry '{entry.Id}' must be one printable ASCII character.", nameof(entry));
        }

        Condition when;
        try
        {
            when = Condition.Parse(entry.When);
        }
        catch (ConditionSyntaxException exception)
        {
            throw new ArgumentException($"The condition of the icon bar entry '{entry.Id}' is not valid: {exception.Message}", nameof(entry), exception);
        }

        if (_iconBarEntries.Exists(added => added.Entry.Id == entry.Id))
        {
            throw new InvalidOperationException($"An icon bar entry with the id '{entry.Id}' was already added.");
        }

        // Insert after every entry with the same order or less, so equal orders keep the order they were added in
        int index = _iconBarEntries.FindIndex(added => added.Entry.Order > entry.Order);
        _iconBarEntries.Insert(index < 0 ? _iconBarEntries.Count : index, new RegisteredEntry(entry, when));
        RefreshIconBar();
    }

    /** <inheritdoc/> */
    public bool ActivateIconBarEntry(string id)
    {
        if (FindShownEntry(id) is null)
        {
            return false;
        }

        if (ActiveIconBarEntryId() == id)
        {
            _iconBarSelection = id;
            SetRegionVisible(WorkbenchRegion.SidePanel, false);
            return true;
        }

        OpenIconBarEntry(id);
        Focus(WorkbenchRegion.SidePanel);
        return true;
    }

    /** <inheritdoc/> */
    public bool OpenIconBarEntry(string id)
    {
        if (FindShownEntry(id) is not { } entry)
        {
            return false;
        }

        _iconBarSelection = id;
        SetRegionVisible(WorkbenchRegion.SidePanel, true);
        List<OpenView> views = _views[WorkbenchRegion.SidePanel];
        int index = views.FindIndex(view => view.Id == id);
        if (index < 0)
        {
            entry.Entry.Open();
            return true;
        }

        OpenView view = views[index];
        views.RemoveAt(index);
        views.Add(view);
        Publish();
        return true;
    }

    /** <inheritdoc/> */
    public bool MoveIconBarSelection(int delta)
    {
        if (_shownEntries.Length == 0)
        {
            return false;
        }

        int current = SelectedEntryIndex();
        int next = Math.Clamp(current + delta, 0, _shownEntries.Length - 1);
        string id = _shownEntries[next].Entry.Id;
        if (id != _iconBarSelection)
        {
            _iconBarSelection = id;
            Publish();
        }

        return true;
    }

    /**
    * <summary>
    * Checks that a glyph of an icon is one character one cell wide.
    * </summary>
    * <param name="id">The entry's id, for the message.</param>
    * <param name="style">The icon style, for the message.</param>
    * <param name="glyph">The glyph.</param>
    * <exception cref="ArgumentException">It is not.</exception>
    */
    private static void CheckGlyph(string id, string style, string? glyph)
    {
        int clusters = 0;
        foreach (CellCluster _ in TextCells.Enumerate(glyph, 1))
        {
            clusters++;
        }

        if (clusters != 1 || TextCells.GetLineWidth(glyph, 1) != 1)
        {
            throw new ArgumentException($"The {style} icon of the icon bar entry '{id}' must be one character one cell wide.", nameof(glyph));
        }
    }

    /**
    * <summary>
    * Works out again which entries' conditions hold. When that changed, it publishes a
    * snapshot, giving the editor area the focus if the icon bar had it and has no entries
    * left.
    * </summary>
    */
    private void RefreshIconBar()
    {
        RegisteredEntry[] shown = [.. _iconBarEntries.Where(entry => entry.When.Evaluate(_context))];
        if (shown.SequenceEqual(_shownEntries))
        {
            return;
        }

        _shownEntries = shown;
        if (_focus == WorkbenchRegion.IconBar && !CanFocus(WorkbenchRegion.IconBar))
        {
            _focus = WorkbenchRegion.Editor;
        }

        Publish();
    }

    /**
    * <summary>
    * Finds an entry the icon bar shows.
    * </summary>
    * <param name="id">The entry's id.</param>
    * <returns>The entry, or null when the icon bar does not show one with the id.</returns>
    */
    private RegisteredEntry? FindShownEntry(string id)
    {
        return Array.Find(_shownEntries, entry => entry.Entry.Id == id);
    }

    /**
    * <summary>
    * The entry whose view the side panel shows, while the side panel is on screen.
    * </summary>
    * <returns>The entry's id, or null when there is none.</returns>
    */
    private string? ActiveIconBarEntryId()
    {
        List<OpenView> views = _views[WorkbenchRegion.SidePanel];
        if (!_layout.SidePanel.IsShown || views.Count == 0)
        {
            return null;
        }

        string top = views[^1].Id;
        return FindShownEntry(top) is null ? null : top;
    }

    /**
    * <summary>
    * Where the keyboard selection is among the entries shown: on the entry selected last,
    * or else on the active entry, or else on the first.
    * </summary>
    * <returns>The index; 0 when there are no entries.</returns>
    */
    private int SelectedEntryIndex()
    {
        int index = Array.FindIndex(_shownEntries, entry => entry.Entry.Id == _iconBarSelection);
        if (index < 0)
        {
            string? active = ActiveIconBarEntryId();
            index = Array.FindIndex(_shownEntries, entry => entry.Entry.Id == active);
        }

        return Math.Max(0, index);
    }

    /**
    * <summary>
    * Puts the keyboard selection on the active entry as the icon bar takes the focus, as a
    * click on the icon bar leaves it.
    * </summary>
    */
    private void SelectActiveEntry()
    {
        _iconBarSelection = ActiveIconBarEntryId() ?? (_shownEntries.Length > 0 ? _shownEntries[SelectedEntryIndex()].Entry.Id : null);
    }

    /**
    * <summary>
    * Makes what the icon bar shows: the entries whose conditions hold, in the icon style
    * the settings ask for, and the selection while it has the focus. The entries are there
    * also while the window has no room for the icon bar, so they can be activated.
    * </summary>
    * <returns>What it shows.</returns>
    */
    private IconBarView BuildIconBar()
    {
        if (_shownEntries.Length == 0)
        {
            return IconBarView.Empty;
        }

        IconStyle style = CurrentIconStyle();
        string? active = ActiveIconBarEntryId();
        IconBarItem[] items = [.. _shownEntries.Select(entry => new IconBarItem(entry.Entry.Id, entry.Entry.Title, entry.Entry.Icon.Get(style), entry.Entry.Id == active))];
        return new IconBarView(items, _focus == WorkbenchRegion.IconBar ? SelectedEntryIndex() : -1);
    }

    /**
    * <summary>
    * The icon style the settings ask for, for the icon bar, the tabs, and the status bar.
    * </summary>
    * <returns>The style.</returns>
    */
    private IconStyle CurrentIconStyle()
    {
        return WorkbenchSettings.ParseIconStyle(_settings.GetValue(WorkbenchSettings.IconStyleSetting));
    }

    /**
    * <summary>
    * The status segment that shows the selected entry's title while the icon bar has the
    * focus.
    * </summary>
    * <param name="iconBar">What the icon bar shows.</param>
    * <returns>The segment; null when no entry is selected.</returns>
    */
    private static StatusSegment? BuildIconBarSelection(IconBarView iconBar)
    {
        if (iconBar.Selected < 0)
        {
            return null;
        }

        return new StatusSegment(IconBarSelectionSegmentId, iconBar.Items[iconBar.Selected].Title, StyleTokens.StatusBarMessage, StatusAlignment.Left)
        {
            Priority = MessagePriority,
            Truncation = StatusTruncation.End,
            KeepWhole = true,
        };
    }

    /**
    * <summary>
    * The ids allowed for icon bar entries: camelCase words, dot-separated.
    * </summary>
    * <returns>The pattern.</returns>
    */
    [GeneratedRegex(@"^[a-z][A-Za-z0-9]*(\.[a-z][A-Za-z0-9]*)*$", RegexOptions.CultureInvariant)]
    private static partial Regex EntryIdPattern();

    /**
    * <summary>
    * An entry added to the icon bar, with its condition parsed.
    * </summary>
    * <param name="Entry">The entry.</param>
    * <param name="When">When it is shown.</param>
    */
    private sealed record RegisteredEntry(IconBarEntry Entry, Condition When);
}

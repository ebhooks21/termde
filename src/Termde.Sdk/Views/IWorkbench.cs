/**
* IWorkbench.cs
* Author: Eric Hooks, 2026
* Purpose: Declares the workbench: the core's model of the whole window (where each region
* is and what it shows, the editor area's tabs and find bar, the icon bar's entries, the
* menus, the status bar, the notifications on screen, the open dialog, which region has the
* focus, and where the text cursor is). A frontend reports its window's size and its mouse
* events, and draws the snapshots; Phase 18 carries both across a transport. The dialog
* commands work the open dialog through it, completing a pick list's text and filling it
* again included, and the tree commands the tree view with the focus.
*/

using Termde.Sdk.Input;
using Termde.Sdk.Notifications;
using Termde.Sdk.Themes;

namespace Termde.Sdk.Views;

/**
* <summary>
* A region of the workbench (<see cref="WorkbenchLayout"/>). The editor area and the side and
* bottom panels show views and can have the focus, and so can the icon bar while it has
* entries; the menu bar and command line will have it once their features use them.
* </summary>
*/
public enum WorkbenchRegion
{
    /** <summary>The editor area, in the middle of the window.</summary> */
    Editor,

    /** <summary>The side panel, left of the editor area, for the views the icon bar switches between.</summary> */
    SidePanel,

    /** <summary>The bottom panel, below the editor area, for views such as Output and Problems; hidden at first.</summary> */
    BottomPanel,

    /** <summary>The menu bar, across the top of the window.</summary> */
    MenuBar,

    /** <summary>The icon bar, at the far left, whose buttons switch the side panel's view.</summary> */
    IconBar,

    /** <summary>The status bar, at the bottom, or above the command line when it is shown.</summary> */
    StatusBar,

    /** <summary>The command line, below the status bar, shown only in Vim mode.</summary> */
    CommandLine,
}

/**
* <summary>
* How far <see cref="IWorkbench.Scroll(ScrollUnit, int)"/> moves the view.
* </summary>
*/
public enum ScrollUnit
{
    /** <summary>One line per count.</summary> */
    Line,

    /** <summary>One screen of lines per count (the visible lines, less one kept for context).</summary> */
    Page,

    /** <summary>To the start (a negative count) or the end (a positive count).</summary> */
    Document,
}

/**
* <summary>
* A view open in a region, as the frontend sees it: a <see cref="TextView"/>, a
* <see cref="TreeView"/>, or an <see cref="EditorView"/>, each giving only what fits in its
* region.
* </summary>
* <param name="Id">Identifies the view, such as "keys.bindings".</param>
* <param name="Title">Its title: on its tab in the editor area, above it in a panel.</param>
* <param name="LineCount">The number of lines in its whole text.</param>
* <param name="TopLine">The zero-based line shown at the top.</param>
*/
public abstract record ContentView(string Id, string Title, int LineCount, int TopLine);

/**
* <summary>
* A read-only text view as the frontend sees it: only the lines that fit in its region.
* </summary>
* <param name="Id">Identifies the view, such as "keys.bindings".</param>
* <param name="Title">Its title: on its tab in the editor area, above it in a panel.</param>
* <param name="LineCount">The number of lines in the whole text.</param>
* <param name="TopLine">The zero-based line shown at the top.</param>
* <param name="Lines">The visible lines, from <paramref name="TopLine"/> on.</param>
*/
public sealed record TextView(string Id, string Title, int LineCount, int TopLine, IReadOnlyList<StyledLine> Lines)
    : ContentView(Id, Title, LineCount, TopLine);

/**
* <summary>
* What a region that shows views (the editor area, the side panel, or the bottom panel)
* shows.
* </summary>
* <param name="ActiveView">The view on top, or null when no view is open.</param>
* <param name="Hints">Shown when no view is open, such as the keys of a few useful commands; each line is meant to be centered.</param>
* <param name="Tabs">The editor area's tab strip, on its first row, while a view is open there; null for the panels.</param>
* <param name="Find">The find bar, across the editor area's last rows while it is open and the area shows an editor; null otherwise.</param>
*/
public sealed record AreaView(ContentView? ActiveView, IReadOnlyList<StyledLine> Hints, TabStripView? Tabs = null, FindBarView? Find = null)
{
    /** <summary>A region with no view and no hints.</summary> */
    public static AreaView Empty { get; } = new(null, []);
}

/**
* <summary>
* A snapshot of the workbench. It never changes; the workbench makes a new one, with a
* higher <see cref="Version"/>, after every change.
* </summary>
* <param name="Version">Counts the snapshots: a frontend redraws when it differs from the one it drew.</param>
* <param name="Focus">The region that has the focus.</param>
* <param name="Layout">Where each region is in the window, for the size the frontend last reported.</param>
* <param name="MenuBar">The menu bar: the menus' titles that fit, and the open menu, drawn over the regions below the menu bar.</param>
* <param name="IconBar">The icon bar's entries whose conditions hold, drawn while the icon bar is on screen.</param>
* <param name="Editor">What the editor area shows.</param>
* <param name="SidePanel">What the side panel shows.</param>
* <param name="BottomPanel">What the bottom panel shows.</param>
* <param name="StatusBar">The status bar: the segments that fit, laid out in its row.</param>
* <param name="Notifications">The notifications on screen, oldest first.</param>
* <param name="Theme">The theme to draw it in: a new theme makes a new snapshot.</param>
* <param name="Cursor">Where the text cursor shows, and how; null to hide it.</param>
* <param name="Dialog">The open dialog, laid out, drawn over everything; null when none is open.</param>
* <param name="CommandLine">What the command line says or has typed in it, from its first cell; null for nothing.</param>
* <param name="Completion">The open list of completions, laid out, drawn over the regions; null when none is open.</param>
* <param name="Note">The open box of text by the cursor, laid out, drawn over the regions; null when none is open.</param>
*/
public sealed record WorkbenchView(
    long Version,
    WorkbenchRegion Focus,
    WorkbenchLayout Layout,
    MenuBarView MenuBar,
    IconBarView IconBar,
    AreaView Editor,
    AreaView SidePanel,
    AreaView BottomPanel,
    StatusBarView StatusBar,
    IReadOnlyList<Notification> Notifications,
    Theme Theme,
    CursorView? Cursor = null,
    DialogView? Dialog = null,
    StyledLine? CommandLine = null,
    CompletionView? Completion = null,
    NoteView? Note = null)
{
    /**
    * <summary>
    * What a region that shows views shows.
    * </summary>
    * <param name="region">The editor area, the side panel, or the bottom panel.</param>
    * <returns>What it shows; nothing for the other regions.</returns>
    */
    public AreaView GetArea(WorkbenchRegion region)
    {
        return region switch
        {
            WorkbenchRegion.Editor => Editor,
            WorkbenchRegion.SidePanel => SidePanel,
            WorkbenchRegion.BottomPanel => BottomPanel,
            _ => AreaView.Empty,
        };
    }
}

/**
* <summary>
* Published on the editor's loop thread when the workbench has a new snapshot.
* </summary>
* <param name="Version">The snapshot's version.</param>
*/
public sealed record WorkbenchChanged(long Version);

/**
* <summary>
* The workbench. <see cref="Current"/> may be read from any thread; everything else must be
* called on the editor's loop thread (from another thread, through
* <see cref="Threading.IEditorLoop.Post"/>).
* </summary>
*/
public interface IWorkbench
{
    /** <summary>The latest snapshot.</summary> */
    WorkbenchView Current { get; }

    /**
    * <summary>
    * Tells the workbench the size of the frontend's window, which it lays out
    * (<see cref="WorkbenchView.Layout"/>): the view in each region gives the frontend only
    * the lines that fit, and pages by that many lines.
    * </summary>
    * <param name="columns">The window's width, in cells.</param>
    * <param name="rows">The window's height, in cells.</param>
    */
    void SetWindowSize(int columns, int rows);

    /**
    * <summary>
    * Shows read-only text in the editor area, in a new tab after the others. When a view
    * with the same id is open there, its text is replaced and its tab is shown, keeping its
    * place and its scroll position.
    * </summary>
    * <param name="id">Identifies the view, such as "keys.bindings".</param>
    * <param name="title">The title on its tab.</param>
    * <param name="lines">The text.</param>
    */
    void OpenTextView(string id, string title, IReadOnlyList<StyledLine> lines);

    /**
    * <summary>
    * Shows read-only text in a region that shows views, on top of the views already open
    * there (in the editor area, in a new tab after the others). When a view with the same id
    * is open there, its text is replaced and it comes to the top, keeping its scroll position
    * and its tab's place.
    * </summary>
    * <param name="region">The editor area, the side panel, or the bottom panel.</param>
    * <param name="id">Identifies the view.</param>
    * <param name="title">The title on its tab in the editor area, above it in a panel.</param>
    * <param name="lines">The text.</param>
    * <exception cref="ArgumentException">The region does not show views.</exception>
    */
    void OpenTextView(WorkbenchRegion region, string id, string title, IReadOnlyList<StyledLine> lines);

    /**
    * <summary>
    * Replaces the text of a view open in a region, whether it is shown or not, without
    * showing it: it keeps its place and its scroll position, as far as the new text allows.
    * </summary>
    * <param name="region">The editor area, the side panel, or the bottom panel.</param>
    * <param name="id">Identifies the view.</param>
    * <param name="lines">The text.</param>
    * <returns>False when no view with that id is open there.</returns>
    */
    bool UpdateTextView(WorkbenchRegion region, string id, IReadOnlyList<StyledLine> lines);

    /**
    * <summary>
    * Closes the view on top of the region with the focus, showing the one shown before it.
    * The side panel's views are not closed but switched, with the icon bar.
    * </summary>
    * <returns>False when no view was open there, or the side panel has the focus.</returns>
    */
    bool CloseActiveView();

    /**
    * <summary>
    * Scrolls the view on top of the region with the focus, stopping at either end.
    * </summary>
    * <param name="unit">How far each count moves.</param>
    * <param name="count">How many units; negative scrolls toward the start.</param>
    * <returns>False when no view was open there.</returns>
    */
    bool Scroll(ScrollUnit unit, int count);

    /**
    * <summary>
    * Scrolls the view on top of a region, stopping at either end.
    * </summary>
    * <param name="region">The region.</param>
    * <param name="unit">How far each count moves.</param>
    * <param name="count">How many units; negative scrolls toward the start.</param>
    * <returns>False when no view was open there.</returns>
    */
    bool Scroll(WorkbenchRegion region, ScrollUnit unit, int count);

    /**
    * <summary>
    * Gives a region the focus, showing it first when it is a hidden panel or icon bar.
    * </summary>
    * <param name="region">The icon bar (while it has entries), the side panel, the editor area, or the bottom panel.</param>
    * <returns>False when the region cannot have the focus, or the window has no room for it.</returns>
    */
    bool Focus(WorkbenchRegion region);

    /**
    * <summary>
    * Moves the focus to the next region on screen that can have it, in the order icon bar
    * (while it has entries), side panel, editor area, bottom panel, and around.
    * </summary>
    * <param name="backward">True to move to the previous one instead.</param>
    */
    void FocusNextRegion(bool backward);

    /**
    * <summary>
    * Whether a region is shown when the window has room for it. The editor area and the
    * status bar always are.
    * </summary>
    * <param name="region">The region.</param>
    * <returns>True when it is.</returns>
    */
    bool IsRegionVisible(WorkbenchRegion region);

    /**
    * <summary>
    * Shows or hides the menu bar, the icon bar, a panel, or the command line. Hiding the
    * region with the focus gives the editor area the focus.
    * </summary>
    * <param name="region">The region.</param>
    * <param name="visible">Whether to show it.</param>
    * <exception cref="ArgumentException">The region is the editor area or the status bar, which are always shown.</exception>
    */
    void SetRegionVisible(WorkbenchRegion region, bool visible);

    /**
    * <summary>
    * The size wanted for a panel: the side panel's width or the bottom panel's height, in
    * cells, with its border. A window without room for it shows it smaller.
    * </summary>
    * <param name="region">The side panel or the bottom panel.</param>
    * <returns>The size.</returns>
    * <exception cref="ArgumentException">The region is not a panel.</exception>
    */
    int GetPanelSize(WorkbenchRegion region);

    /**
    * <summary>
    * Sets the size wanted for a panel; it is never less than the panel's least size.
    * </summary>
    * <param name="region">The side panel or the bottom panel.</param>
    * <param name="size">The side panel's width or the bottom panel's height, in cells, with its border.</param>
    * <exception cref="ArgumentException">The region is not a panel.</exception>
    */
    void SetPanelSize(WorkbenchRegion region, int size);

    /**
    * <summary>
    * Handles a mouse event in the window: a click on a menu's title opens the menu, or closes
    * it when it is open, a click on an icon bar entry activates it
    * (<see cref="ActivateIconBarEntry"/>), a click elsewhere gives the region under it the
    * focus, and a click on a tree's item selects it and expands or collapses it, or opens it
    * keeping the focus; dragging a panel's border resizes the panel, and the wheel scrolls the
    * view under the pointer. A right click on a tree gives it the focus, selects the item under
    * it, and opens the tree's context menu there. While a menu is open, a click on an enabled
    * item runs it, and any other press closes the menu and does nothing else, except a right
    * click away from a context menu, which opens the one there.
    * </summary>
    * <param name="mouse">The event.</param>
    */
    void HandleMouse(MouseEvent mouse);

    /**
    * <summary>
    * Adds an entry to the icon bar, where it shows while its condition holds.
    * </summary>
    * <param name="entry">The entry.</param>
    * <exception cref="ArgumentException">The entry's id, title, condition, or icon is not valid: each glyph must be one character one cell wide, and the ASCII one a printable ASCII character.</exception>
    * <exception cref="InvalidOperationException">An entry with the same id was added before.</exception>
    */
    void AddIconBarEntry(IconBarEntry entry);

    /**
    * <summary>
    * Does what a click on an icon bar entry does. When the side panel shows the entry's view,
    * it hides the side panel; otherwise it shows the entry's view in the side panel
    * (<see cref="OpenIconBarEntry"/>) and gives the side panel the focus.
    * </summary>
    * <param name="id">The entry's id.</param>
    * <returns>False when no entry with the id is in the icon bar.</returns>
    */
    bool ActivateIconBarEntry(string id);

    /**
    * <summary>
    * Shows an icon bar entry's view in the side panel, showing the side panel first: the
    * view comes to the top when it is open there, and is opened by the entry otherwise. The
    * focus stays where it is.
    * </summary>
    * <param name="id">The entry's id.</param>
    * <returns>False when no entry with the id is in the icon bar.</returns>
    */
    bool OpenIconBarEntry(string id);

    /**
    * <summary>
    * Moves the icon bar's keyboard selection up or down, stopping at the first and last
    * entries.
    * </summary>
    * <param name="delta">How many entries down; negative to move up.</param>
    * <returns>False when the icon bar has no entries.</returns>
    */
    bool MoveIconBarSelection(int delta);

    /**
    * <summary>
    * Adds an item to a menu of the menu bar. The item shows only while its command is
    * registered.
    * </summary>
    * <param name="item">The item.</param>
    * <exception cref="ArgumentException">The item names no menu of <see cref="Menus"/>, or no command.</exception>
    */
    void AddMenuItem(MenuItemDefinition item);

    /**
    * <summary>
    * Opens a menu of the menu bar, with the selection on its first item, or moves to it from
    * the open menu. While a menu is open it has the keyboard: the region with the focus keeps
    * it, but the context keys of the focus are false, so its key bindings do not apply, and
    * the text cursor is hidden. Its items are enabled or disabled for where the focus was
    * when the first menu opened, which is where their commands run. A menu bar the user hid
    * shows while a menu is open.
    * </summary>
    * <param name="id">The menu's id, one of <see cref="Menus.All"/>.</param>
    * <returns>False when no menu has the id, a dialog is open, or the window is too short for the menu bar.</returns>
    */
    bool OpenMenu(string id);

    /**
    * <summary>
    * Opens a context menu by a cell of the window, closing the open menu: a box below the
    * cell, above it when there is no room below, so the row it is about stays in sight. It
    * has the keyboard and the mouse as a menu of the menu bar does, and its items are
    * enabled for where the focus is now.
    * </summary>
    * <param name="id">The menu's id, one of <see cref="Menus.Context"/>.</param>
    * <param name="column">The cell's column.</param>
    * <param name="row">The cell's row.</param>
    * <returns>False when the menu has no items, or a dialog is open.</returns>
    */
    bool OpenContextMenu(string id, int column, int row);

    /**
    * <summary>
    * Opens the context menu of the tree with the focus, by its selected item.
    * </summary>
    * <returns>False when the region with the focus does not show a tree, or the tree has no context menu.</returns>
    */
    bool OpenContextMenu();

    /**
    * <summary>
    * Closes the open menu; nothing happens when none is open.
    * </summary>
    */
    void CloseMenu();

    /**
    * <summary>
    * Opens the menu to the right or left of the open one, wrapping around at the ends.
    * </summary>
    * <param name="delta">How many menus right; negative to move left.</param>
    * <returns>False when no menu is open, or a context menu is, which has none beside it.</returns>
    */
    bool MoveMenu(int delta);

    /**
    * <summary>
    * Moves the selection of the open menu down or up its items, wrapping around at the ends
    * and passing over the lines between groups. Disabled items can be selected, but not run.
    * </summary>
    * <param name="delta">How many items down; negative to move up.</param>
    * <returns>False when no menu is open, or it has no items.</returns>
    */
    bool MoveMenuSelection(int delta);

    /**
    * <summary>
    * Runs the selected item of the open menu: closes the menu, then runs the item's command
    * as invoked from a menu (<see cref="Termde.Sdk.Commands.CommandSource.Menu"/>). The command reports
    * its own failures.
    * </summary>
    * <returns>False when no menu is open, nothing is selected, or the item is disabled; the menu stays open.</returns>
    */
    bool ActivateMenuItem();

    /**
    * <summary>
    * Adds a status bar segment, or replaces the one with the same id in place.
    * </summary>
    * <param name="segment">The segment.</param>
    */
    void SetStatus(StatusSegment segment);

    /**
    * <summary>
    * Removes a status bar segment; nothing happens when there is none with the id.
    * </summary>
    * <param name="id">The segment's id.</param>
    */
    void RemoveStatus(string id);

    /**
    * <summary>
    * Shows a short message at the left of the status bar for a while, replacing the
    * message shown before. For anything the user must not miss, post a notification.
    * </summary>
    * <param name="text">The message.</param>
    * <param name="duration">How long it stays.</param>
    */
    void ShowStatusMessage(string text, TimeSpan duration);

    /**
    * <summary>
    * Answers the open dialog as Enter does: presses a confirmation's selected button,
    * enters a prompt's text, or chooses a pick list's selected item. The dialog closes, and
    * the next one waiting opens.
    * </summary>
    * <returns>False when no dialog is open, a prompt's text is not accepted, or nothing in a pick list matches; the dialog stays open.</returns>
    */
    bool AcceptDialog();

    /**
    * <summary>
    * Closes the open dialog without an answer, as Escape does: the one who asked gets null.
    * </summary>
    * <returns>False when no dialog is open.</returns>
    */
    bool CancelDialog();

    /**
    * <summary>
    * Moves the selection of the open dialog: between a confirmation's buttons, or through a
    * pick list's items. A step past either end wraps around; a page stops at the end.
    * </summary>
    * <param name="delta">How many buttons right or items down; negative for left or up.</param>
    * <param name="byPage">True to move by the items the pick list shows at once, times the delta.</param>
    * <returns>False when no dialog is open, or it has nothing to select.</returns>
    */
    bool MoveDialogSelection(int delta, bool byPage = false);

    /**
    * <summary>
    * Moves the cursor in, or deletes from, the open dialog's text field: a prompt's text or
    * a pick list's filter, which filters the items again.
    * </summary>
    * <param name="edit">What to do.</param>
    * <returns>False when no dialog with a text field is open, or nothing changed.</returns>
    */
    bool EditDialogText(TextFieldEdit edit);

    /**
    * <summary>
    * Puts the open pick list's selected item's completion in its filter, such as a folder's
    * path, which lists the folder's items (<see cref="PickListItem{T}.Completion"/>).
    * </summary>
    * <returns>False when no pick list is open, or its selected item has no completion.</returns>
    */
    bool CompleteDialogText();

    /**
    * <summary>
    * Moves the cursor of the open form up or down by rows; past the first or last row of its
    * field, the field or button beside it gets the keyboard.
    * </summary>
    * <param name="rows">The rows: down when positive.</param>
    * <returns>False when no form is open.</returns>
    */
    bool MoveDialogCursor(int rows);

    /**
    * <summary>
    * Answers with the open form's texts, unless something is wrong with them, which it then says.
    * </summary>
    * <returns>False when no form is open.</returns>
    */
    bool SubmitDialog();

    /**
    * <summary>
    * Fills the open pick list again, as after a change to what its items show, such as a
    * setting's value changed while the list of settings is open: a list whose items follow
    * the text asks for them again (<see cref="PickList{T}.ItemsFor"/>), its items are
    * filtered again, the same item stays selected where it is, and its preview is asked for
    * again.
    * </summary>
    * <param name="id">The list's <see cref="PickList{T}.Id"/>, so only that list is filled again.</param>
    * <returns>False when no pick list with that id is open.</returns>
    */
    bool RefreshPickList(string id);

    /**
    * <summary>
    * Shows a tree in a panel, on top of the views already open there, and asks its provider
    * for its top-level items. When a tree with the same id and provider is open there, it
    * comes to the top as it was, expanded, scrolled, and selected; one with another provider
    * is replaced.
    * </summary>
    * <param name="region">The side panel or the bottom panel.</param>
    * <param name="id">Identifies the view, such as "explorer".</param>
    * <param name="title">The title above it.</param>
    * <param name="provider">Gives its items.</param>
    * <param name="emptyText">Shown when it has no items, such as "The folder is empty."; nothing when empty.</param>
    * <exception cref="ArgumentException">The region is not a panel.</exception>
    */
    void OpenTreeView(WorkbenchRegion region, string id, string title, ITreeDataProvider provider, string emptyText);

    /**
    * <summary>
    * Asks a tree's provider again for the children of an item that is expanded and in sight,
    * or for its top-level items, as when the folder an item stands for changed. An item out
    * of sight is asked when it is next expanded.
    * </summary>
    * <param name="region">The panel.</param>
    * <param name="id">The view's id.</param>
    * <param name="itemId">The item's id; null for the top-level items.</param>
    * <returns>False when no such tree is open there, or it has no such item.</returns>
    */
    bool RefreshTree(WorkbenchRegion region, string id, string? itemId);

    /**
    * <summary>
    * Expands a tree down to an item, asking for the children it does not have, then selects
    * the item and scrolls it into view, in the middle when it was out of view. The focus does
    * not move.
    * </summary>
    * <param name="region">The panel.</param>
    * <param name="id">The view's id.</param>
    * <param name="path">The ids of the item's ancestors from a top-level item, then the item's.</param>
    * <param name="cancellationToken">Stops the search, which then gives false.</param>
    * <returns>A task that gives false when the tree is not open there, an id on the path is not among its parent's children, or the search was stopped.</returns>
    */
    Task<bool> RevealTreeItemAsync(WorkbenchRegion region, string id, IReadOnlyList<string> path, CancellationToken cancellationToken = default);

    /**
    * <summary>
    * The selected item of a tree.
    * </summary>
    * <param name="region">The panel.</param>
    * <param name="id">The view's id.</param>
    * <returns>The item's id; null when no item is selected, or no such tree is open there.</returns>
    */
    string? GetTreeSelection(WorkbenchRegion region, string id);

    /**
    * <summary>
    * The items of a tree that are expanded and in sight, from the top, then those still
    * waiting to be expanded (see <see cref="ExpandTreeItems"/>): what to expand again to show
    * the tree as it is, as when termde starts again.
    * </summary>
    * <param name="region">The panel.</param>
    * <param name="id">The view's id.</param>
    * <returns>The items' ids; none when no such tree is open there.</returns>
    */
    IReadOnlyList<string> GetExpandedTreeItems(WorkbenchRegion region, string id);

    /**
    * <summary>
    * Expands items of a tree by their ids, asking for their children, without selecting
    * them or moving the focus. An item the tree has is expanded at once (out of sight, it is
    * shown expanded when it comes into sight); one it does not have yet waits, and is
    * expanded when the provider gives it, so expanding a folder and folders below it builds
    * the tree back level by level. A waiting id is forgotten when it comes as an item that
    * cannot expand, when the whole tree is collapsed, or when the view closes.
    * </summary>
    * <param name="region">The panel.</param>
    * <param name="id">The view's id.</param>
    * <param name="itemIds">The items' ids.</param>
    * <returns>False when no such tree is open there.</returns>
    */
    bool ExpandTreeItems(WorkbenchRegion region, string id, IEnumerable<string> itemIds);

    /**
    * <summary>
    * Moves the selection of the tree on top of the region with the focus, keeping it in
    * view. With no item selected, the first is.
    * </summary>
    * <param name="unit">How far each count moves: an item, a page of the rows shown, or to the first or last item.</param>
    * <param name="count">How many units; negative moves up.</param>
    * <returns>False when the region with the focus does not show a tree.</returns>
    */
    bool MoveTreeSelection(ScrollUnit unit, int count);

    /**
    * <summary>
    * Expands the selected item of the tree with the focus, or, when it is expanded, selects
    * its first child.
    * </summary>
    * <returns>False when the region with the focus does not show a tree.</returns>
    */
    bool ExpandTreeItem();

    /**
    * <summary>
    * Collapses the selected item of the tree with the focus, or, when it is not expanded,
    * selects its parent.
    * </summary>
    * <returns>False when the region with the focus does not show a tree.</returns>
    */
    bool CollapseTreeItem();

    /**
    * <summary>
    * Opens the selected item of the tree with the focus through its provider, or expands or
    * collapses it when it can be expanded.
    * </summary>
    * <param name="keepFocus">True to keep the focus in the tree, as Space and a click do; false to let what opens take it, as Enter does.</param>
    * <returns>False when the region with the focus does not show a tree.</returns>
    */
    bool OpenTreeItem(bool keepFocus);

    /**
    * <summary>
    * Collapses every item of the tree with the focus, selecting the top-level item the
    * selection was under.
    * </summary>
    * <returns>False when the region with the focus does not show a tree.</returns>
    */
    bool CollapseTree();
}

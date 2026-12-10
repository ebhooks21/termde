/**
* IWorkbench.cs
* Author: Eric Hooks, 2026
* Purpose: Declares the workbench: the core's model of the whole window (what each region
* shows, the status bar, the notifications on screen, and which region has the focus). A
* frontend draws its snapshot and reports the size of each region back; Phase 18 carries
* both across a transport.
*/

using Termde.Sdk.Notifications;
using Termde.Sdk.Themes;

namespace Termde.Sdk.Views;

/**
* <summary>
* A region of the workbench (<see cref="WorkbenchLayout"/>). The editor area and the side and
* bottom panels show views and can have the focus; the menu bar, icon bar, and command line
* will have it once their features use them.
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
* Which end of the status bar a segment sits at.
* </summary>
*/
public enum StatusAlignment
{
    /** <summary>The left end; segments follow each other from the left.</summary> */
    Left,

    /** <summary>The right end; segments follow each other toward the right edge.</summary> */
    Right,
}

/**
* <summary>
* How far <see cref="IWorkbench.Scroll"/> moves the view.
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
* A piece of the status bar.
* </summary>
* <param name="Id">Identifies the segment, so it can be replaced or removed, such as "keys.pending".</param>
* <param name="Text">The text.</param>
* <param name="Style">The style token (<see cref="StyleTokens"/>).</param>
* <param name="Alignment">Which end it sits at.</param>
*/
public sealed record StatusSegment(string Id, string Text, string Style, StatusAlignment Alignment);

/**
* <summary>
* A read-only text view as the frontend sees it: only the lines that fit in its region.
* </summary>
* <param name="Id">Identifies the view, such as "keys.bindings".</param>
* <param name="Title">The title shown above it.</param>
* <param name="LineCount">The number of lines in the whole text.</param>
* <param name="TopLine">The zero-based line shown at the top.</param>
* <param name="Lines">The visible lines, from <paramref name="TopLine"/> on.</param>
*/
public sealed record TextView(string Id, string Title, int LineCount, int TopLine, IReadOnlyList<StyledLine> Lines);

/**
* <summary>
* What the editor area shows.
* </summary>
* <param name="ActiveView">The view on top, or null when no view is open.</param>
* <param name="Hints">Shown when no view is open: the product name and the keys of a few useful commands, each line meant to be centered.</param>
*/
public sealed record EditorAreaView(TextView? ActiveView, IReadOnlyList<StyledLine> Hints);

/**
* <summary>
* A snapshot of the workbench. It never changes; the workbench makes a new one, with a
* higher <see cref="Version"/>, after every change.
* </summary>
* <param name="Version">Counts the snapshots: a frontend redraws when it differs from the one it drew.</param>
* <param name="Focus">The region that has the focus.</param>
* <param name="Editor">What the editor area shows.</param>
* <param name="Status">The status bar segments, in order within each end.</param>
* <param name="Notifications">The notifications on screen, oldest first.</param>
* <param name="Theme">The theme to draw it in: a new theme makes a new snapshot.</param>
*/
public sealed record WorkbenchView(long Version, WorkbenchRegion Focus, EditorAreaView Editor, IReadOnlyList<StatusSegment> Status, IReadOnlyList<Notification> Notifications, Theme Theme);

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
    * Tells the workbench how much of a region the frontend shows: the views in it give the
    * frontend only the lines that fit, and page by that many lines.
    * </summary>
    * <param name="region">The region.</param>
    * <param name="columns">Its width, in the frontend's columns (cells in a terminal).</param>
    * <param name="rows">How many lines of its view are visible.</param>
    */
    void SetViewportSize(WorkbenchRegion region, int columns, int rows);

    /**
    * <summary>
    * Shows read-only text in the editor area, on top of the views already open. When a view
    * with the same id is open, its text is replaced and it comes to the top, keeping its
    * scroll position.
    * </summary>
    * <param name="id">Identifies the view, such as "keys.bindings".</param>
    * <param name="title">The title shown above it.</param>
    * <param name="lines">The text.</param>
    */
    void OpenTextView(string id, string title, IReadOnlyList<StyledLine> lines);

    /**
    * <summary>
    * Closes the view on top of the editor area, showing the one below it.
    * </summary>
    * <returns>False when no view was open.</returns>
    */
    bool CloseActiveView();

    /**
    * <summary>
    * Scrolls the view on top of the editor area, stopping at either end.
    * </summary>
    * <param name="unit">How far each count moves.</param>
    * <param name="count">How many units; negative scrolls toward the start.</param>
    * <returns>False when no view was open.</returns>
    */
    bool Scroll(ScrollUnit unit, int count);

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
}

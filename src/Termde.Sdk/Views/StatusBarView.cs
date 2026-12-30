/**
* StatusBarView.cs
* Author: Eric Hooks, 2026
* Purpose: The status bar's segments, as features set them (with which end each sits at, its
* place within that end, how much it matters when the bar is too narrow, and whether it may
* be shortened), and the status bar as the frontend sees it: the segments that fit, laid out
* in the window's cells by the core, with separators between neighbors.
*/

namespace Termde.Sdk.Views;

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
* How a segment is shortened when the status bar is too narrow for every segment whole.
* </summary>
*/
public enum StatusTruncation
{
    /** <summary>It is never shortened: it shows whole, or not at all.</summary> */
    None,

    /** <summary>Its start is cut and replaced by "…", keeping its end, as for a path.</summary> */
    Start,

    /** <summary>Its end is cut and replaced by "…", keeping its start, as for a message.</summary> */
    End,
}

/**
* <summary>
* A piece of the status bar. Within its end, segments sit by <see cref="Order"/>, lowest
* first reading left to right, and in the order they were set when their orders are the same.
* When the bar is too narrow, segments that may be shortened are, down to a few cells, and
* then segments are left out, lowest <see cref="Priority"/> first; a segment that is to be
* kept whole (<see cref="KeepWhole"/>) is shortened only once every segment of lower priority
* is left out.
* </summary>
* <param name="Id">Identifies the segment, so it can be replaced or removed, such as "keys.pending".</param>
* <param name="Text">The text.</param>
* <param name="Style">The style token (<see cref="StyleTokens"/>), drawn over the status bar's.</param>
* <param name="Alignment">Which end it sits at.</param>
*/
public sealed record StatusSegment(string Id, string Text, string Style, StatusAlignment Alignment)
{
    /** <summary>Its place within its end: lower sits further left. The workbench's own segments document theirs.</summary> */
    public int Order { get; init; }

    /** <summary>How much it matters when the bar is too narrow: lower is left out first.</summary> */
    public int Priority { get; init; }

    /** <summary>Whether, and from which side, it may be shortened when the bar is too narrow.</summary> */
    public StatusTruncation Truncation { get; init; }

    /**
    * <summary>
    * Whether segments of lower priority are left out before this one is shortened, for text
    * that should be read whole, such as a message; otherwise it is shortened first, as the
    * file's path is, so the segments after it stay.
    * </summary>
    */
    public bool KeepWhole { get; init; }
}

/**
* <summary>
* A segment on the status bar. It is drawn from <see cref="Column"/> as a space, the text,
* and a space, which together take <see cref="Width"/> cells.
* </summary>
* <param name="Id">The segment's id.</param>
* <param name="Text">The text, already shortened when the segment had to be.</param>
* <param name="Style">The style token, drawn over the status bar's.</param>
* <param name="Column">The window column of the segment's first cell.</param>
* <param name="Width">The cells it takes.</param>
*/
public sealed record StatusItemView(string Id, string Text, string Style, int Column, int Width)
{
    /** <summary>The column just after the segment.</summary> */
    public int Right => Column + Width;
}

/**
* <summary>
* The status bar as the frontend sees it: the segments that fit, left to right, and the
* separators between neighbors at the same end, drawn in the status bar's style.
* </summary>
* <param name="Items">The segments shown, left to right.</param>
* <param name="SeparatorColumns">The window columns of the separators, left to right.</param>
* <param name="Separator">The separator's glyph, one cell wide.</param>
*/
public sealed record StatusBarView(IReadOnlyList<StatusItemView> Items, IReadOnlyList<int> SeparatorColumns, string Separator)
{
    /** <summary>A status bar with nothing on it.</summary> */
    public static StatusBarView Empty { get; } = new([], [], string.Empty);
}

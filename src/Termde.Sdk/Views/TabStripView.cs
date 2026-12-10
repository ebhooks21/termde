/**
* TabStripView.cs
* Author: Eric Hooks, 2026
* Purpose: The tab strip across the top of the editor area, as the frontend sees it: one tab
* for each view open there, laid out in the window's cells by the core (which also decides
* which tabs fit when there are more than the row holds), with each tab's title, its mark for
* a file changed or deleted on disk, and its button (close, or the modified marker).
*/

namespace Termde.Sdk.Views;

/**
* <summary>
* A tab in the tab strip. It is drawn from <see cref="Column"/> as a space, the title, a space
* and the mark when there is one, a space, the button, and a space, which together take
* <see cref="Width"/> cells.
* </summary>
* <param name="Id">The id of the view the tab shows, such as "editor.3".</param>
* <param name="Title">The view's title: a buffer's file name, or a text view's title.</param>
* <param name="Mark">Said after the title when a buffer's file changed or was deleted on disk, such as "(deleted)"; empty otherwise.</param>
* <param name="Button">The glyph of the tab's button: the modified marker when the buffer has unsaved changes, the close glyph otherwise.</param>
* <param name="IsModified">Whether the buffer has unsaved changes, so the button shows the modified marker.</param>
* <param name="IsActive">Whether the editor area shows this tab's view.</param>
* <param name="Column">The window column of the tab's first cell.</param>
* <param name="Width">The cells the tab takes.</param>
*/
public sealed record TabView(string Id, string Title, string Mark, string Button, bool IsModified, bool IsActive, int Column, int Width)
{
    /** <summary>The window column of the tab's button: the second cell from its right end.</summary> */
    public int ButtonColumn => Column + Width - 2;

    /** <summary>The column just after the tab.</summary> */
    public int Right => Column + Width;
}

/**
* <summary>
* The tab strip on the editor area's first row. When the tabs need more cells than the row
* has, the row's first and last cells are kept for the scroll buttons, and the tabs that fit
* between them are shown; a scroll button shows its glyph while tabs are hidden on its side.
* </summary>
* <param name="Tabs">The tabs shown, left to right; a tab wider than the room left is cut at the right.</param>
* <param name="HiddenBefore">How many tabs are hidden before the first shown.</param>
* <param name="HiddenAfter">How many tabs are hidden after the last shown.</param>
* <param name="BackGlyph">The glyph of the button that scrolls toward the first tab.</param>
* <param name="ForwardGlyph">The glyph of the button that scrolls toward the last tab.</param>
*/
public sealed record TabStripView(IReadOnlyList<TabView> Tabs, int HiddenBefore, int HiddenAfter, string BackGlyph, string ForwardGlyph)
{
    /** <summary>No tabs.</summary> */
    public static TabStripView Empty { get; } = new([], 0, 0, string.Empty, string.Empty);

    /** <summary>Whether some tabs are hidden, so the row's first and last cells are the scroll buttons.</summary> */
    public bool Overflows => HiddenBefore + HiddenAfter > 0;
}

/**
* FindBarView.cs
* Author: Eric Hooks, 2026
* Purpose: The find bar as the frontend sees it, laid out by the core across the bottom of the
* editor area: a line that says how many matches there are, the field for what to find with
* its toggles (match case, whole word, regular expression) and close button, and, for
* replacing, the field for the replacement with its buttons; each part where it goes.
*/

namespace Termde.Sdk.Views;

/**
* <summary>
* The find bar, laid out in cells of the window. The frontend fills it with
* <see cref="StyleTokens.Find"/> over the editor, draws a line across its first row in
* <see cref="StyleTokens.Border"/> with <paramref name="Status"/> on it, then its fields and
* buttons.
* </summary>
* <param name="Bounds">The bar, its line included: the editor area's last rows.</param>
* <param name="Status">What the line says, from its third cell: the match selected and how many there are ("3 of 12"), "No results" in <see cref="StyleTokens.Warning"/>, or what is wrong with a regular expression in <see cref="StyleTokens.Error"/>; empty while nothing is looked for.</param>
* <param name="Fields">The fields: what to find, then, while replacing, the replacement.</param>
* <param name="Buttons">The toggles and buttons.</param>
*/
public sealed record FindBarView(CellRectangle Bounds, StyledLine Status, IReadOnlyList<FindFieldView> Fields, IReadOnlyList<FindButtonView> Buttons);

/**
* <summary>
* A field of the find bar, with its label before it. The window's text cursor shows in the
* field the keyboard is in (<see cref="WorkbenchView.Cursor"/>).
* </summary>
* <param name="Id">Which field it is: <c>query</c> or <c>replacement</c>.</param>
* <param name="Label">The label, such as "Find"; empty in a narrow bar.</param>
* <param name="LabelColumn">The column of the label's first cell.</param>
* <param name="Column">The column of the field's first cell.</param>
* <param name="Row">Its row.</param>
* <param name="Width">Its width in cells, drawn in <see cref="StyleTokens.FindField"/>.</param>
* <param name="Text">The part of the text that fits, around the cursor.</param>
* <param name="IsSelected">True when the whole text is selected, so typing replaces it; drawn in <see cref="StyleTokens.EditorSelection"/>.</param>
*/
public sealed record FindFieldView(string Id, string Label, int LabelColumn, int Column, int Row, int Width, string Text, bool IsSelected);

/**
* <summary>
* A toggle or a button of the find bar.
* </summary>
* <param name="Id">Which it is: <c>matchCase</c>, <c>wholeWord</c>, <c>regex</c>, <c>close</c>, <c>replace</c>, or <c>replaceAll</c>.</param>
* <param name="Text">What it shows, such as " Aa ", with the spaces around it.</param>
* <param name="Column">The column of its first cell.</param>
* <param name="Row">Its row.</param>
* <param name="IsOn">For a toggle, whether it is on (drawn in <see cref="StyleTokens.FindToggle"/>, and in <see cref="StyleTokens.Muted"/> when off); null for a button.</param>
* <param name="IsSelected">True when the keyboard is on it: Enter or Space presses it; drawn in <see cref="StyleTokens.FindSelected"/> over its own style.</param>
*/
public sealed record FindButtonView(string Id, string Text, int Column, int Row, bool? IsOn, bool IsSelected)
{
    /** <summary>Its width in cells.</summary> */
    public int Width => Text.Length;

    /** <summary>The column after its last cell.</summary> */
    public int Right => Column + Width;
}

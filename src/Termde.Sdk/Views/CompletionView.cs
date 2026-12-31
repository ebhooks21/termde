/**
* CompletionView.cs
* Author: Eric Hooks, 2026
* Purpose: The list of what can complete the text at the cursor, laid out in the window's
* cells: its box and the rows in view, and beside it what there is to read about the selected
* one.
*/

namespace Termde.Sdk.Views;

/**
* <summary>
* A row of the list of completions.
* </summary>
* <param name="Text">What it shows, as wide as the inside of the box.</param>
* <param name="IsSelected">Whether it is the one selected.</param>
*/
public sealed record CompletionRowView(StyledLine Text, bool IsSelected);

/**
* <summary>
* What there is to read about the selected completion.
* </summary>
* <param name="Bounds">Its box, border included.</param>
* <param name="Lines">The lines, cut to fit inside the box.</param>
*/
public sealed record CompletionDetailsView(CellRectangle Bounds, IReadOnlyList<StyledLine> Lines);

/**
* <summary>
* The open list of completions, drawn over the regions.
* </summary>
* <param name="Bounds">Its box, border included.</param>
* <param name="Rows">The rows in view, from the box's first inner one.</param>
* <param name="First">Which completion the first row is, from 0.</param>
* <param name="Count">How many there are.</param>
* <param name="Details">What there is to read about the selected one; null for nothing, or without room for it.</param>
*/
public sealed record CompletionView(CellRectangle Bounds, IReadOnlyList<CompletionRowView> Rows, int First, int Count, CompletionDetailsView? Details);

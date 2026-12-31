/**
* NoteView.cs
* Author: Eric Hooks, 2026
* Purpose: What a frontend draws of the box of text by the cursor, such as what the name there
* means, or how the call being typed is written.
*/

namespace Termde.Sdk.Views;

/**
* <summary>
* A box of text by the cursor, drawn over the regions.
* </summary>
* <param name="Bounds">The box, border included.</param>
* <param name="Lines">The lines in view, cut to fit inside the box with a space on each side.</param>
* <param name="First">Which line the first in view is, from 0.</param>
* <param name="Count">How many lines there are.</param>
*/
public sealed record NoteView(CellRectangle Bounds, IReadOnlyList<StyledLine> Lines, int First, int Count);

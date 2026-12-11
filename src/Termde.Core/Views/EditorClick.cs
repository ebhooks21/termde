/**
* EditorClick.cs
* Author: Eric Hooks, 2026
* Purpose: A click in an editor's text, in cells from the editor's top left, as the workbench
* reports a middle click for the primary selection to paste at.
*/

using Termde.Core.Editors;

namespace Termde.Core.Views;

/**
* <summary>
* A click in an editor, in the cells <see cref="Editor.Click"/> takes.
* </summary>
* <param name="Editor">The editor clicked.</param>
* <param name="Column">The column, from the editor's left edge, gutter included.</param>
* <param name="Row">The row, from the editor's top.</param>
*/
public sealed record EditorClick(Editor Editor, int Column, int Row);

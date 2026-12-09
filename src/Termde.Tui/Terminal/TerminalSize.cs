/**
* TerminalSize.cs
* Author: Eric Hooks, 2026
* Purpose: The size of the terminal window, in character cells.
*/

namespace Termde.Tui.Terminal;

/**
* <summary>
* The size of the terminal window in character cells.
* </summary>
* <param name="Width">The number of columns.</param>
* <param name="Height">The number of rows.</param>
*/
public readonly record struct TerminalSize(int Width, int Height);

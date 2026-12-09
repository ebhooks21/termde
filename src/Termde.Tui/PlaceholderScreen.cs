/**
* PlaceholderScreen.cs
* Author: Eric Hooks, 2026
* Purpose: The screen termde shows until the real layout exists: the product name and
* version and how to quit, centered. Phase 1's frontend-boundary replaces it with frames
* drawn by Spectre.Tui.
*/

using System.Text;
using Termde.Core;
using Termde.Tui.Terminal;

namespace Termde.Tui;

/**
* <summary>
* Draws the placeholder screen as one string of text and escape sequences.
* </summary>
*/
internal static class PlaceholderScreen
{
    /**
    * <summary>
    * The lines shown, top to bottom. They are plain ASCII, so each character takes one cell.
    * </summary>
    */
    public static IReadOnlyList<string> Lines { get; } =
    [
        $"{ProductInfo.Name} {ProductInfo.Version}",
        "The editor is under construction.",
        "Press Ctrl+Q to quit.",
    ];

    /**
    * <summary>
    * Builds the whole screen: cleared, with <see cref="Lines"/> centered. Lines that do not
    * fit are cut at the right edge or left out at the bottom.
    * </summary>
    * <param name="size">The terminal size.</param>
    * <returns>The text to write to the terminal.</returns>
    */
    public static string Render(TerminalSize size)
    {
        StringBuilder screen = new(TerminalSequences.ClearScreen);
        if (size.Width <= 0 || size.Height <= 0)
        {
            return screen.ToString();
        }

        int visibleLines = Math.Min(Lines.Count, size.Height);
        int top = (size.Height - visibleLines) / 2;
        for (int index = 0; index < visibleLines; index++)
        {
            string line = Lines[index].Length > size.Width ? Lines[index][..size.Width] : Lines[index];
            int left = (size.Width - line.Length) / 2;
            screen.Append(TerminalSequences.MoveTo(top + index, left)).Append(line);
        }

        return screen.ToString();
    }
}

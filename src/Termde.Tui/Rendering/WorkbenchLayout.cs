/**
* WorkbenchLayout.cs
* Author: Eric Hooks, 2026
* Purpose: Where the terminal frontend puts each part of the workbench: the editor area above
* a one-row status bar, and within the editor area a view's title row above its text. The
* frontend reports the text's size to the workbench before each frame.
*/

using Spectre.Tui;

namespace Termde.Tui.Rendering;

/**
* <summary>
* The areas of the screen, in cells. A part that does not fit is empty: a one-row screen
* has only the status bar.
* </summary>
* <param name="Editor">The editor area.</param>
* <param name="Status">The status bar.</param>
* <param name="ViewTitle">The title row of the view on top of the editor area.</param>
* <param name="ViewText">The text of that view, below its title.</param>
*/
internal readonly record struct WorkbenchLayout(Rectangle Editor, Rectangle Status, Rectangle ViewTitle, Rectangle ViewText)
{
    /**
    * <summary>
    * Lays out a screen.
    * </summary>
    * <param name="screen">The screen size.</param>
    * <returns>The areas.</returns>
    */
    public static WorkbenchLayout For(Size screen)
    {
        int width = Math.Max(0, screen.Width);
        int height = Math.Max(0, screen.Height);
        int statusHeight = Math.Min(1, height);
        Rectangle editor = new(0, 0, width, height - statusHeight);
        Rectangle status = new(0, editor.Height, width, statusHeight);
        int titleHeight = Math.Min(1, editor.Height);
        Rectangle title = new(0, 0, width, titleHeight);
        Rectangle text = new(0, titleHeight, width, editor.Height - titleHeight);
        return new WorkbenchLayout(editor, status, title, text);
    }
}

/**
* ChoiceBarLayout.cs
* Author: Eric Hooks, 2026
* Purpose: Lays out what can complete the command line in the status bar's row, as Vim's
* wildmenu does: as many as fit, the chosen one among them, and marks where there are more.
*/
using Termde.Sdk.Views;

namespace Termde.Core.Views;

/**
* <summary>
* Lays out the completions of the command line.
* </summary>
*/
internal static class ChoiceBarLayout
{
    /** <summary>The id of every item.</summary> */
    public const string ItemId = "workbench.choice";

    /** <summary>Marks that there are more before those shown.</summary> */
    public const string MoreBefore = "<";

    /** <summary>Marks that there are more after them.</summary> */
    public const string MoreAfter = ">";

    /** <summary>The cells such a mark takes.</summary> */
    private const int MarkWidth = 3;

    /**
    * <summary>
    * Lays the choices out in pages of as many as fit, and shows the page of the chosen one,
    * or the first.
    * </summary>
    * <param name="choices">The choices; one at least.</param>
    * <param name="selected">Which is chosen; -1 for none.</param>
    * <param name="column">The window column of the row's first cell.</param>
    * <param name="width">The row's width in cells.</param>
    * <returns>The row.</returns>
    */
    public static StatusBarView LayOut(IReadOnlyList<string> choices, int selected, int column, int width)
    {
        int start = 0;
        int end;
        while (true)
        {
            int room = width - (start > 0 ? MarkWidth : 0);
            end = FirstPast(choices, start, room);
            if (end < choices.Count)
            {
                end = FirstPast(choices, start, room - MarkWidth);
            }

            if (selected < end)
            {
                break;
            }

            start = end;
        }

        List<StatusItemView> items = [];
        int right = column + width;
        void Add(string text, string style)
        {
            int cells = Math.Min(StatusBarLayout.Measure(text) + 2, right - column);
            if (cells > 0)
            {
                items.Add(new StatusItemView(ItemId, text, style, column, cells));
                column += cells;
            }
        }

        if (start > 0)
        {
            Add(MoreBefore, StyleTokens.StatusBar);
        }

        for (int index = start; index < end; index++)
        {
            Add(StatusBarLayout.Printable(choices[index]), index == selected ? StyleTokens.StatusBarChoice : StyleTokens.StatusBar);
        }

        if (end < choices.Count)
        {
            Add(MoreAfter, StyleTokens.StatusBar);
        }

        return new StatusBarView(items, [], string.Empty);
    }

    /**
    * <summary>
    * Finds the first choice that does not fit after a page's first one, which is always on it.
    * </summary>
    * <param name="choices">The choices.</param>
    * <param name="start">The page's first.</param>
    * <param name="room">The cells for them.</param>
    * <returns>Its index, or the count when all fit.</returns>
    */
    private static int FirstPast(IReadOnlyList<string> choices, int start, int room)
    {
        int end = start;
        while (end < choices.Count)
        {
            room -= StatusBarLayout.Measure(StatusBarLayout.Printable(choices[end])) + 2;
            if (room < 0 && end > start)
            {
                break;
            }

            end++;
        }

        return end;
    }
}

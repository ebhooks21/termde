/**
* StatusBarLayout.cs
* Author: Eric Hooks, 2026
* Purpose: Lays the status bar's segments out in its row: each end's segments in order, with
* a separator between neighbors; when they do not all fit, the segments that may be shortened
* are cut down to a few cells (one to be kept whole only once nothing less important is
* left) and the least important segments are left out, then the cells left over go back to
* the shortened segments, the most important first.
*/

using Termde.Core.Text;
using Termde.Sdk.Views;

namespace Termde.Core.Views;

/**
* <summary>
* Lays out the status bar.
* </summary>
*/
internal static class StatusBarLayout
{
    /** <summary>The fewest cells of text, "…" included, a segment that may be shortened keeps.</summary> */
    public const int MinimumShortenedCells = 10;

    /**
    * <summary>
    * Lays out segments in a row. Segments sit by end, then by order, then as given; the text
    * of each has its control characters written as ^X.
    * </summary>
    * <param name="segments">The segments, in the order they were set.</param>
    * <param name="column">The window column of the row's first cell.</param>
    * <param name="width">The row's width in cells.</param>
    * <param name="separator">The separator's glyph, one cell wide.</param>
    * <param name="ellipsis">Replaces what is cut from a shortened segment.</param>
    * <returns>The status bar.</returns>
    */
    public static StatusBarView LayOut(IEnumerable<StatusSegment> segments, int column, int width, string separator, string ellipsis)
    {
        List<Item> items =
        [
            .. segments
                .Select(segment => new Item(segment, Printable(segment.Text)))
                .OrderBy(item => item.Segment.Alignment)
                .ThenBy(item => item.Segment.Order),
        ];

        // Leave out the least important until the rest fit at their shortest
        while (items.Count > 0 && Needed(items, item => Shortest(item, items)) > width)
        {
            int lowest = items.Min(item => item.Segment.Priority);
            items.RemoveAt(items.FindLastIndex(item => item.Segment.Priority == lowest));
        }

        // The cells left go back to the shortened segments, the most important first
        Dictionary<Item, int> shortest = items.ToDictionary(item => item, item => Shortest(item, items));
        int spare = width - Needed(items, item => shortest[item]);
        foreach (Item item in items.Where(item => item.Width > shortest[item]).OrderByDescending(item => item.Segment.Priority).ToList())
        {
            int given = Math.Min(spare, item.Width - shortest[item]);
            spare -= given;
            item.Shown = Shorten(item, shortest[item] + given - 2, ellipsis);
        }

        List<StatusItemView> shown = [];
        List<int> separators = [];
        Place(items.Where(item => item.Segment.Alignment == StatusAlignment.Left).ToList(), column, shown, separators);
        List<Item> right = [.. items.Where(item => item.Segment.Alignment == StatusAlignment.Right)];
        Place(right, column + width - Needed(right, item => Measure(item.Shown) + 2), shown, separators);
        return new StatusBarView(shown, separators, separator);
    }

    /**
    * <summary>
    * The fewest cells a segment takes among others: one to be kept whole takes them all
    * while a segment of lower priority is still there to be left out instead.
    * </summary>
    * <param name="item">The segment.</param>
    * <param name="items">The segments still in the bar.</param>
    * <returns>The cells, its padding included.</returns>
    */
    private static int Shortest(Item item, List<Item> items)
    {
        return item.Segment.KeepWhole && items.Exists(other => other.Segment.Priority < item.Segment.Priority) ? item.Width : item.Minimum;
    }

    /**
    * <summary>
    * Places one end's segments from a column, with a separator between neighbors.
    * </summary>
    * <param name="items">The segments, in order.</param>
    * <param name="column">The column of the first segment's first cell.</param>
    * <param name="shown">Receives the segments placed.</param>
    * <param name="separators">Receives the separators' columns.</param>
    */
    private static void Place(List<Item> items, int column, List<StatusItemView> shown, List<int> separators)
    {
        for (int index = 0; index < items.Count; index++)
        {
            if (index > 0)
            {
                separators.Add(column);
                column++;
            }

            Item item = items[index];
            int width = Measure(item.Shown) + 2;
            shown.Add(new StatusItemView(item.Segment.Id, item.Shown, item.Segment.Style, column, width));
            column += width;
        }
    }

    /**
    * <summary>
    * The cells segments take, with a separator between neighbors at the same end.
    * </summary>
    * <param name="items">The segments.</param>
    * <param name="width">Each segment's width, its padding included.</param>
    * <returns>The cells.</returns>
    */
    private static int Needed(List<Item> items, Func<Item, int> width)
    {
        int left = items.Count(item => item.Segment.Alignment == StatusAlignment.Left);
        int right = items.Count - left;
        return items.Sum(width) + Math.Max(0, left - 1) + Math.Max(0, right - 1);
    }

    /**
    * <summary>
    * Shortens a segment's text to fit in some cells, cutting the side its truncation names
    * and putting the ellipsis there.
    * </summary>
    * <param name="item">The segment.</param>
    * <param name="cells">The cells its text may take.</param>
    * <param name="ellipsis">Replaces what is cut.</param>
    * <returns>The text, whole when it fits.</returns>
    */
    private static string Shorten(Item item, int cells, string ellipsis)
    {
        string text = item.Text;
        int width = Measure(text);
        if (width <= cells)
        {
            return text;
        }

        int kept = Math.Max(0, cells - Measure(ellipsis));
        if (item.Segment.Truncation == StatusTruncation.Start)
        {
            // The first whole cluster from the cell where the kept end begins
            foreach (CellCluster cluster in TextCells.Enumerate(text, 1))
            {
                if (cluster.Cell >= width - kept)
                {
                    return ellipsis + text[cluster.Column..];
                }
            }

            return ellipsis;
        }

        int end = 0;
        foreach (CellCluster cluster in TextCells.Enumerate(text, 1))
        {
            if (cluster.Cell + cluster.Width > kept)
            {
                break;
            }

            end = cluster.Column + cluster.Length;
        }

        return text[..end] + ellipsis;
    }

    /**
    * <summary>
    * Writes control characters as ^X, so a segment cannot move the terminal's cursor.
    * </summary>
    * <param name="text">The text.</param>
    * <returns>The text to show.</returns>
    */
    private static string Printable(string text)
    {
        return text.Any(char.IsControl)
            ? string.Concat(text.Select(character => char.IsControl(character) ? TextCells.GetControlNotation(character) : character.ToString()))
            : text;
    }

    /**
    * <summary>
    * Measures text in cells, as the renderer draws it.
    * </summary>
    * <param name="text">The text.</param>
    * <returns>The cells.</returns>
    */
    private static int Measure(string text)
    {
        return TextCells.GetLineWidth(text, 1);
    }

    /**
    * <summary>
    * A segment being laid out.
    * </summary>
    * <param name="segment">The segment.</param>
    * <param name="text">Its text, with control characters written as ^X.</param>
    */
    private sealed class Item(StatusSegment segment, string text)
    {
        /** <summary>The segment.</summary> */
        public StatusSegment Segment { get; } = segment;

        /** <summary>Its whole text.</summary> */
        public string Text { get; } = text;

        /** <summary>The cells it takes whole, its padding included.</summary> */
        public int Width { get; } = Measure(text) + 2;

        /** <summary>The fewest cells it takes, its padding included: its whole width unless it may be shortened.</summary> */
        public int Minimum => Segment.Truncation == StatusTruncation.None ? Width : Math.Min(Width, MinimumShortenedCells + 2);

        /** <summary>The text it shows: whole, or shortened to the cells it is given.</summary> */
        public string Shown { get; set; } = text;
    }
}

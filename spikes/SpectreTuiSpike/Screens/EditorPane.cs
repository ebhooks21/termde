/**
* EditorPane.cs
* Author: Eric Hooks, 2026
* Purpose: Renders a document the way the real editor view will: line numbers, highlighted
* text, a current-line highlight, a scrollbar, and the terminal cursor.
*/

using System.Globalization;
using Spectre.Console;
using Spectre.Tui;

namespace SpectreTuiSpike.Screens;

/**
* <summary>
* A Spectre.Tui widget that draws the visible part of a <see cref="SampleDocument"/>.
* </summary>
*/
internal sealed class EditorPane : IWidget
{
    /**
    * <summary>
    * The document to draw.
    * </summary>
    */
    public SampleDocument? Document { get; set; }

    /**
    * <summary>
    * Width of the line number gutter for the current document, including padding.
    * </summary>
    */
    public int GutterWidth => Document == null ? 0 : Document.Lines.Count.ToString(CultureInfo.InvariantCulture).Length + 2;

    /**
    * <summary>
    * Draws the visible lines and places the cursor.
    * </summary>
    * <param name="context">The render context for the editor area.</param>
    */
    public void Render(RenderContext context)
    {
        if (Document == null)
        {
            return;
        }

        int width = context.Viewport.Width;
        int height = context.Viewport.Height;
        int gutter = GutterWidth;
        int textWidth = Math.Max(0, width - gutter - 1);

        context.SetStyle(context.Viewport, SpikeStyles.Text);

        for (int row = 0; row < height; row++)
        {
            int lineIndex = Document.TopLine + row;
            if (lineIndex >= Document.Lines.Count)
            {
                break;
            }

            bool isCursorLine = lineIndex == Document.CursorLine;
            if (isCursorLine)
            {
                context.SetStyle(new Rectangle(0, row, width - 1, 1), SpikeStyles.CurrentLine);
            }

            // Right-aligned line number in the gutter
            string number = (lineIndex + 1).ToString(CultureInfo.InvariantCulture).PadLeft(gutter - 1);
            context.SetString(0, row, number, isCursorLine ? SpikeStyles.CurrentLine : SpikeStyles.Dim);

            string line = Document.Lines[lineIndex];
            if (isCursorLine)
            {
                // Measure where the cursor goes by drawing the text before it; the full line is
                // drawn over it next. This keeps wide characters in the right columns.
                int column = Math.Min(Document.CursorColumn, line.Length);
                Position end = context.SetString(gutter, row, line[..column], maxWidth: textWidth);
                context.SetCursorPosition(Math.Min(end.X, width - 2), row);
            }

            Color background = isCursorLine ? SpikeStyles.CurrentLineBackground : SpikeStyles.Background;
            context.SetLine(gutter, row, SampleDocument.Highlight(line, background), textWidth);
        }

        RenderScrollbar(context, width - 1, height);
    }

    /**
    * <summary>
    * Draws a one-column scrollbar whose thumb shows the visible part of the document.
    * </summary>
    * <param name="context">The render context.</param>
    * <param name="column">The scrollbar column.</param>
    * <param name="height">The scrollbar height.</param>
    */
    private void RenderScrollbar(RenderContext context, int column, int height)
    {
        int lineCount = Math.Max(1, Document!.Lines.Count);
        int thumbHeight = Math.Max(1, height * height / Math.Max(height, lineCount));
        int thumbTop = (int)((long)Document.TopLine * (height - thumbHeight) / Math.Max(1, lineCount - height));

        for (int row = 0; row < height; row++)
        {
            bool inThumb = row >= thumbTop && row < thumbTop + thumbHeight;
            context.SetString(column, row, inThumb ? "█" : "░", SpikeStyles.Dim);
        }
    }

    /**
    * <summary>
    * Moves the cursor and scrolls so it stays visible.
    * </summary>
    * <param name="lineDelta">Lines to move (negative moves up).</param>
    * <param name="columnDelta">Columns to move (negative moves left).</param>
    * <param name="viewHeight">The visible height in lines.</param>
    */
    public void MoveCursor(int lineDelta, int columnDelta, int viewHeight)
    {
        if (Document == null)
        {
            return;
        }

        Document.CursorLine = Math.Clamp(Document.CursorLine + lineDelta, 0, Document.Lines.Count - 1);
        int lineLength = Document.Lines[Document.CursorLine].Length;
        Document.CursorColumn = Math.Clamp(Document.CursorColumn + columnDelta, 0, lineLength);
        KeepCursorVisible(viewHeight);
    }

    /**
    * <summary>
    * Scrolls the view without moving the cursor off screen.
    * </summary>
    * <param name="lines">Lines to scroll (negative scrolls up).</param>
    * <param name="viewHeight">The visible height in lines.</param>
    */
    public void Scroll(int lines, int viewHeight)
    {
        if (Document == null)
        {
            return;
        }

        int maxTop = Math.Max(0, Document.Lines.Count - viewHeight);
        Document.TopLine = Math.Clamp(Document.TopLine + lines, 0, maxTop);
        Document.CursorLine = Math.Clamp(Document.CursorLine, Document.TopLine, Document.TopLine + viewHeight - 1);
    }

    /**
    * <summary>
    * Scrolls so the cursor line is inside the view.
    * </summary>
    * <param name="viewHeight">The visible height in lines.</param>
    */
    private void KeepCursorVisible(int viewHeight)
    {
        if (Document!.CursorLine < Document.TopLine)
        {
            Document.TopLine = Document.CursorLine;
        }
        else if (Document.CursorLine >= Document.TopLine + viewHeight)
        {
            Document.TopLine = Document.CursorLine - viewHeight + 1;
        }
    }
}

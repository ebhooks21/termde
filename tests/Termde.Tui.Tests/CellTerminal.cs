/**
* CellTerminal.cs
* Author: Eric Hooks, 2026
* Purpose: A Spectre.Tui terminal for tests that keeps the cells it is given (symbol and
* style) in a grid, and where the text cursor shows, so renderer tests can check what each
* cell shows and how it looks.
*/

using Spectre.Console;
using Spectre.Tui;

namespace Termde.Tui.Tests;

/**
* <summary>
* An in-memory <see cref="ITerminal"/> of a fixed size. Cells start blank in the plain
* style, as on a cleared terminal.
* </summary>
*/
internal sealed class CellTerminal : ITerminal
{
    /** <summary>The symbols, row by row.</summary> */
    private readonly string[,] _symbols;

    /** <summary>The styles, row by row.</summary> */
    private readonly Style[,] _styles;

    /** <summary>The column the next cell is written to.</summary> */
    private int _x;

    /** <summary>The row the next cell is written to.</summary> */
    private int _y;

    /**
    * <summary>
    * Creates a blank terminal.
    * </summary>
    * <param name="width">Columns.</param>
    * <param name="height">Rows.</param>
    */
    public CellTerminal(int width, int height)
    {
        Width = width;
        Height = height;
        _symbols = new string[height, width];
        _styles = new Style[height, width];
        Clear();
    }

    /** <summary>Columns.</summary> */
    public int Width { get; }

    /** <summary>Rows.</summary> */
    public int Height { get; }

    /** <summary>Where the last frame showed the text cursor; null when it hid it.</summary> */
    public Position? Cursor { get; private set; }

    /**
    * <summary>
    * Draws one frame of a renderer on a new terminal.
    * </summary>
    * <param name="width">Columns.</param>
    * <param name="height">Rows.</param>
    * <param name="draw">Draws the frame.</param>
    * <returns>The terminal with the frame on it.</returns>
    */
    public static CellTerminal Draw(int width, int height, Action<RenderContext> draw)
    {
        CellTerminal terminal = new(width, height);
        Renderer renderer = new(terminal);
        renderer.NoTargetFps();
        renderer.Draw((context, _) => draw(context));
        return terminal;
    }

    /**
    * <summary>
    * A row's text, without trailing spaces.
    * </summary>
    * <param name="y">The zero-based row.</param>
    * <returns>The text.</returns>
    */
    public string Row(int y)
    {
        return string.Concat(Enumerable.Range(0, Width).Select(x => _symbols[y, x])).TrimEnd();
    }

    /**
    * <summary>
    * The symbol of a cell: what is drawn there, or empty for the second cell of a wide character.
    * </summary>
    * <param name="x">The zero-based column.</param>
    * <param name="y">The zero-based row.</param>
    * <returns>The symbol.</returns>
    */
    public string SymbolAt(int x, int y)
    {
        return _symbols[y, x];
    }

    /**
    * <summary>
    * The style of a cell.
    * </summary>
    * <param name="x">The zero-based column.</param>
    * <param name="y">The zero-based row.</param>
    * <returns>The style.</returns>
    */
    public Style StyleAt(int x, int y)
    {
        return _styles[y, x];
    }

    /** <inheritdoc/> */
    public void Clear()
    {
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                _symbols[y, x] = " ";
                _styles[y, x] = Style.Plain;
            }
        }
    }

    /** <inheritdoc/> */
    public Size GetSize()
    {
        return new Size(Width, Height);
    }

    /** <inheritdoc/> */
    public void MoveTo(int x, int y)
    {
        _x = x;
        _y = y;
    }

    /** <inheritdoc/> */
    public void Write(Cell cell)
    {
        if (_y >= 0 && _y < Height && _x >= 0 && _x < Width)
        {
            _symbols[_y, _x] = cell.Symbol;
            _styles[_y, _x] = cell.Style;
        }

        _x++;
    }

    /** <inheritdoc/> */
    public void Flush()
    {
    }

    /** <inheritdoc/> */
    public void HideCursor()
    {
        Cursor = null;
    }

    /** <inheritdoc/> */
    public void ShowCursor(Position? position)
    {
        Cursor = position;
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
    }
}

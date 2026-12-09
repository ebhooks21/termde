/**
* TerminalScreen.cs
* Author: Eric Hooks, 2026
* Purpose: A small terminal emulator for tests: it applies the output termde writes (text,
* cursor moves, screen clears) to a grid of characters, so tests can read what is on screen
* instead of searching the escape sequences, which skip cells that did not change.
*/

using System.Text.RegularExpressions;

namespace Termde.Tui.Tests;

/**
* <summary>
* The characters on a terminal screen after some output. It understands what termde writes:
* printable text, CUP (cursor position), ED 2 (clear), and entering the alternate screen
* (which clears it); other sequences, colors included, are skipped. Every character takes
* one cell.
* </summary>
*/
internal sealed partial class TerminalScreen
{
    /** <summary>The cells, row by row.</summary> */
    private readonly char[][] _cells;

    /** <summary>The cursor's row.</summary> */
    private int _row;

    /** <summary>The cursor's column.</summary> */
    private int _column;

    /**
    * <summary>
    * Creates a blank screen.
    * </summary>
    * <param name="width">Columns.</param>
    * <param name="height">Rows.</param>
    */
    public TerminalScreen(int width, int height)
    {
        Width = width;
        Height = height;
        _cells = [.. Enumerable.Range(0, height).Select(_ => new char[width])];
        Clear();
    }

    /** <summary>Columns.</summary> */
    public int Width { get; }

    /** <summary>Rows.</summary> */
    public int Height { get; }

    /** <summary>Every row, without trailing spaces.</summary> */
    public IReadOnlyList<string> Rows => [.. Enumerable.Range(0, Height).Select(Row)];

    /**
    * <summary>
    * Applies output to a blank screen.
    * </summary>
    * <param name="output">The output.</param>
    * <param name="width">Columns.</param>
    * <param name="height">Rows.</param>
    * <returns>The screen.</returns>
    */
    public static TerminalScreen Of(string output, int width, int height)
    {
        TerminalScreen screen = new(width, height);
        screen.Feed(output);
        return screen;
    }

    /**
    * <summary>
    * A row's text, without trailing spaces.
    * </summary>
    * <param name="row">The zero-based row.</param>
    * <returns>The text.</returns>
    */
    public string Row(int row)
    {
        return new string(_cells[row]).TrimEnd();
    }

    /**
    * <summary>
    * Whether any row contains the text.
    * </summary>
    * <param name="text">The text.</param>
    * <returns>True when a row contains it.</returns>
    */
    public bool Contains(string text)
    {
        return Rows.Any(row => row.Contains(text, StringComparison.Ordinal));
    }

    /**
    * <summary>
    * The screen as text, one line per row, for failure messages.
    * </summary>
    * <returns>The rows joined with line breaks.</returns>
    */
    public override string ToString()
    {
        return string.Join('\n', Rows);
    }

    /**
    * <summary>
    * Applies output.
    * </summary>
    * <param name="output">The output.</param>
    */
    public void Feed(string output)
    {
        int index = 0;
        while (index < output.Length)
        {
            char character = output[index];
            if (character == '\e' && index + 1 < output.Length)
            {
                index = ApplyEscape(output, index);
                continue;
            }

            if (character == '\r')
            {
                _column = 0;
            }
            else if (character == '\n')
            {
                _row++;
            }
            else if (!char.IsControl(character))
            {
                if (_row >= 0 && _row < Height && _column >= 0 && _column < Width)
                {
                    _cells[_row][_column] = character;
                }

                _column++;
            }

            index++;
        }
    }

    /** <summary>Matches a CSI sequence: parameters, intermediates, and the final byte.</summary> */
    [GeneratedRegex(@"\G\e\[([0-9;?<>=]*)[ -/]*([@-~])")]
    private static partial Regex Csi();

    /**
    * <summary>
    * Applies the escape sequence at a position.
    * </summary>
    * <param name="output">The output.</param>
    * <param name="index">Where the Escape is.</param>
    * <returns>Where the sequence ends.</returns>
    */
    private int ApplyEscape(string output, int index)
    {
        Match csi = Csi().Match(output, index);
        if (csi.Success)
        {
            string parameters = csi.Groups[1].Value;
            switch (csi.Groups[2].Value)
            {
                case "H" when !parameters.StartsWith('?'):
                    int[] position = [.. parameters.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse), 1, 1];
                    _row = position[0] - 1;
                    _column = position[1] - 1;
                    break;
                case "J" when parameters == "2":
                case "h" when parameters == "?1049":
                    Clear();
                    break;
                default:
                    break;
            }

            return index + csi.Length;
        }

        return index + 2;
    }

    /**
    * <summary>
    * Blanks every cell.
    * </summary>
    */
    private void Clear()
    {
        foreach (char[] row in _cells)
        {
            Array.Fill(row, ' ');
        }
    }
}

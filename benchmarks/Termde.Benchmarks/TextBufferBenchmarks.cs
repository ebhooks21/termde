/**
* TextBufferBenchmarks.cs
* Author: Eric Hooks, 2026
* Purpose: Measures edits and lookups in a 100 MB text buffer, freshly loaded and after
* 100,000 scattered edits, against the budget of one frame (16 ms).
*/

using BenchmarkDotNet.Attributes;
using Termde.Core.Text;
using Termde.Sdk.Text;

namespace Termde.Benchmarks;

/**
* <summary>
* Edits and lookups in a buffer of 100 MB (100 million characters of source-like text,
* about 2 million lines). Each edit starts from the same text (a buffer made from one
* snapshot), so every measurement edits the same text however many times it runs.
* </summary>
*/
public class TextBufferBenchmarks
{
    /** <summary>The text's length in characters.</summary> */
    private const int TextLength = 100_000_000;

    /** <summary>How many places the lookups and edits cycle through.</summary> */
    private const int Places = 4096;

    /** <summary>Text pasted by <see cref="PasteLines"/>: 100 lines, longer than typed text, so it gets a chunk of its own.</summary> */
    private static readonly string Pasted = string.Concat(Enumerable.Repeat("        var pasted = value + 1; // a pasted line\n", 100));

    /** <summary>Offsets to edit and look up.</summary> */
    private int[] _offsets = [];

    /** <summary>Lines to look up.</summary> */
    private int[] _lines = [];

    /** <summary>Positions to look up.</summary> */
    private TextPosition[] _positions = [];

    /** <summary>The text every benchmark starts from.</summary> */
    private TextSnapshot _text = null!;

    /** <summary>The next place to use.</summary> */
    private int _next;

    /** <summary>How many scattered edits are made before measuring: none (a freshly loaded file) or 100,000 (a long session), which leaves the text in many more pieces.</summary> */
    [Params(0, 100_000)]
    public int EarlierEdits { get; set; }

    /**
    * <summary>
    * Loads the text, makes the earlier edits, and picks the places.
    * </summary>
    */
    [GlobalSetup]
    public void Setup()
    {
        TextBuffer buffer = TextBuffer.FromText(SampleText.Create(TextLength));
        Random random = new(1);
        for (int edit = 0; edit < EarlierEdits; edit++)
        {
            int offset = random.Next(buffer.Current.Length);
            if (edit % 2 == 0)
            {
                buffer.Insert(offset, "x");
            }
            else
            {
                buffer.Delete(offset, 1);
            }
        }

        _text = buffer.Current;
        _offsets = [.. Enumerable.Range(0, Places).Select(_ => random.Next(_text.Length))];
        _lines = [.. Enumerable.Range(0, Places).Select(_ => random.Next(_text.LineCount))];
        _positions = [.. _offsets.Select(_text.GetPosition)];
    }

    /**
    * <summary>
    * Inserts one character somewhere.
    * </summary>
    * <returns>The changes.</returns>
    */
    [Benchmark]
    public TextChangeSet InsertCharacter()
    {
        return TextBuffer.FromSnapshot(_text, LineEnding.Lf).Insert(_offsets[NextPlace()], "x");
    }

    /**
    * <summary>
    * Types a word, one character at a time, as at the keyboard.
    * </summary>
    * <returns>The last changes.</returns>
    */
    [Benchmark]
    public TextChangeSet TypeWord()
    {
        TextBuffer buffer = TextBuffer.FromSnapshot(_text, LineEnding.Lf);
        int offset = _offsets[NextPlace()];
        buffer.Insert(offset, "w");
        buffer.Insert(offset + 1, "o");
        buffer.Insert(offset + 2, "r");
        return buffer.Insert(offset + 3, "d");
    }

    /**
    * <summary>
    * Types a word as <see cref="TypeWord"/> does, with an undo history recording each
    * character as a step that merges with the last, as typing does.
    * </summary>
    * <returns>The history, with the word as one step.</returns>
    */
    [Benchmark]
    public UndoHistory TypeWordWithUndo()
    {
        UndoHistory history = new(TextBuffer.FromSnapshot(_text, LineEnding.Lf));
        int offset = _offsets[NextPlace()];
        foreach (char character in "word")
        {
            using UndoTransaction transaction = history.Begin(SelectionSet.Caret(offset), "type");
            history.Buffer.Insert(offset, character.ToString());
            transaction.Complete(SelectionSet.Caret(++offset));
        }

        return history;
    }

    /**
    * <summary>
    * Deletes a whole line with its line break.
    * </summary>
    * <returns>The changes.</returns>
    */
    [Benchmark]
    public TextChangeSet DeleteLine()
    {
        int line = Math.Min(_lines[NextPlace()], _text.LineCount - 2);
        return TextBuffer.FromSnapshot(_text, LineEnding.Lf).Delete(_text.GetLineStart(line), _text.GetLineLength(line) + 1);
    }

    /**
    * <summary>
    * Pastes 100 lines.
    * </summary>
    * <returns>The changes.</returns>
    */
    [Benchmark]
    public TextChangeSet PasteLines()
    {
        return TextBuffer.FromSnapshot(_text, LineEnding.Lf).Insert(_offsets[NextPlace()], Pasted);
    }

    /**
    * <summary>
    * Gets a line's text, as drawing a line of the editor does.
    * </summary>
    * <returns>The text.</returns>
    */
    [Benchmark]
    public string GetLineText()
    {
        return _text.GetLineText(_lines[NextPlace()]);
    }

    /**
    * <summary>
    * Converts an offset to a line and column.
    * </summary>
    * <returns>The position.</returns>
    */
    [Benchmark]
    public TextPosition GetPosition()
    {
        return _text.GetPosition(_offsets[NextPlace()]);
    }

    /**
    * <summary>
    * Converts a line and column to an offset.
    * </summary>
    * <returns>The offset.</returns>
    */
    [Benchmark]
    public int GetOffset()
    {
        return _text.GetOffset(_positions[NextPlace()]);
    }

    /**
    * <summary>
    * Gets the place to use next, cycling through them.
    * </summary>
    * <returns>Its index.</returns>
    */
    private int NextPlace()
    {
        _next = (_next + 1) % Places;
        return _next;
    }
}

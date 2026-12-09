/**
* UndoBenchmarks.cs
* Author: Eric Hooks, 2026
* Purpose: Measures undoing and redoing a step in a 100 MB text: a word typed in one place,
* or a replacement in a thousand places, as a replace-all makes. Undo puts back an earlier
* tree, so its cost follows the places changed, not the text's size.
*/

using BenchmarkDotNet.Attributes;
using Termde.Core.Text;
using Termde.Sdk.Text;

namespace Termde.Benchmarks;

/**
* <summary>
* Undo and redo of one step.
* </summary>
*/
[MemoryDiagnoser]
public class UndoBenchmarks : IDisposable
{
    /** <summary>How long the text is.</summary> */
    private const int TextLength = 100_000_000;

    /** <summary>The history, with one step to undo.</summary> */
    private UndoHistory _history = null!;

    /** <summary>How many places the step changed.</summary> */
    [Params(1, 1000)]
    public int Places { get; set; }

    /**
    * <summary>
    * Loads the text and makes one step that replaces a character with a word in each place.
    * </summary>
    */
    [GlobalSetup]
    public void Setup()
    {
        TextBuffer buffer = TextBuffer.FromText(SampleText.Create(TextLength));
        _history = new UndoHistory(buffer);
        Random random = new(1);
        int spacing = TextLength / Places;
        using UndoTransaction transaction = _history.Begin();
        buffer.Edit([.. Enumerable.Range(0, Places).Select(place => new TextEdit((place * spacing) + random.Next(spacing - 1), 1, "word"))]);
    }

    /**
    * <summary>
    * Stops the history recording, after the benchmarks.
    * </summary>
    */
    [GlobalCleanup]
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /**
    * <summary>
    * Undoes the step and redoes it, which leaves the history as it was.
    * </summary>
    * <returns>The redo's result.</returns>
    */
    [Benchmark]
    public UndoResult? UndoAndRedo()
    {
        _history.Undo();
        return _history.Redo();
    }

    /**
    * <summary>
    * Stops the history recording.
    * </summary>
    * <param name="disposing">Whether this was called by <see cref="Dispose()"/>.</param>
    */
    protected virtual void Dispose(bool disposing)
    {
        if (disposing)
        {
            _history?.Dispose();
        }
    }
}

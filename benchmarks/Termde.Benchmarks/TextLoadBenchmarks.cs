/**
* TextLoadBenchmarks.cs
* Author: Eric Hooks, 2026
* Purpose: Measures loading 100 MB of text into a buffer: copying it into chunks, finding
* its line breaks, and making its line endings "\n".
*/

using BenchmarkDotNet.Attributes;
using Termde.Core.Text;

namespace Termde.Benchmarks;

/**
* <summary>
* Loading a 100 MB text with "\n" or "\r\n" line endings, from a string.
* </summary>
*/
public class TextLoadBenchmarks
{
    /** <summary>The text to load.</summary> */
    private string _text = string.Empty;

    /** <summary>Whether the text's lines end in "\r\n" rather than "\n".</summary> */
    [Params(false, true)]
    public bool WindowsLineEndings { get; set; }

    /**
    * <summary>
    * Makes the text.
    * </summary>
    */
    [GlobalSetup]
    public void Setup()
    {
        string text = SampleText.Create(100_000_000);
        _text = WindowsLineEndings ? text.Replace("\n", "\r\n", StringComparison.Ordinal) : text;
    }

    /**
    * <summary>
    * Loads the text.
    * </summary>
    * <returns>The buffer.</returns>
    */
    [Benchmark]
    public TextBuffer Load()
    {
        return TextBuffer.FromText(_text);
    }
}

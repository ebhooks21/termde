/**
* FileBenchmarks.cs
* Author: Eric Hooks, 2026
* Purpose: Measures reading and saving a 100 MB file in memory: detecting UTF-8 and loading
* it, reading it twice when an invalid byte at its end sends it to the fallback encoding,
* checking that the encoding holds every character, and writing it back.
*/

using System.Text;
using BenchmarkDotNet.Attributes;
using Termde.Core.Files;
using Termde.Core.Text;
using Termde.Sdk.Text;

namespace Termde.Benchmarks;

/**
* <summary>
* Reading and writing a 100 MB file.
* </summary>
*/
[MemoryDiagnoser]
public class FileBenchmarks
{
    /** <summary>The file's bytes, in UTF-8.</summary> */
    private byte[] _utf8 = [];

    /** <summary>The same bytes with an invalid UTF-8 byte at the end.</summary> */
    private byte[] _invalidAtEnd = [];

    /** <summary>The file's text, loaded.</summary> */
    private TextSnapshot _text = null!;

    /**
    * <summary>
    * Makes the file.
    * </summary>
    */
    [GlobalSetup]
    public void Setup()
    {
        string text = SampleText.Create(100_000_000);
        _utf8 = Encoding.UTF8.GetBytes(text);
        _invalidAtEnd = [.. _utf8, 0xFF];
        _text = TextBuffer.FromText(text).Current;
    }

    /**
    * <summary>
    * Reads the file: finds it is UTF-8 and loads it.
    * </summary>
    * <returns>What was read.</returns>
    */
    [Benchmark]
    public TextFileReadResult Read()
    {
        using MemoryStream stream = new(_utf8, writable: false);
        return TextFileReader.Read(stream, new TextFileReadOptions());
    }

    /**
    * <summary>
    * Reads a file that turns out invalid at its last byte, so it is read again in the fallback encoding.
    * </summary>
    * <returns>What was read.</returns>
    */
    [Benchmark]
    public TextFileReadResult ReadInvalidAtEnd()
    {
        using MemoryStream stream = new(_invalidAtEnd, writable: false);
        return TextFileReader.Read(stream, new TextFileReadOptions());
    }

    /**
    * <summary>
    * Checks that UTF-8 holds every character, as each save does.
    * </summary>
    * <returns>-1, as it does.</returns>
    */
    [Benchmark]
    public int FindUnencodable()
    {
        return TextFileWriter.FindUnencodable(_text, FileEncoding.Utf8);
    }

    /**
    * <summary>
    * Writes the text in UTF-8 with CRLF line endings, to a stream that keeps nothing.
    * </summary>
    */
    [Benchmark]
    public void Write()
    {
        TextFileWriter.Write(Stream.Null, _text, FileEncoding.Utf8, LineEnding.CrLf);
    }
}

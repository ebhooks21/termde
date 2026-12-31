/**
* CodeLines.cs
* Author: Eric Hooks, 2026
* Purpose: Reads the lines of files places are in, open or not, to list the places and show
* the code around each.
*/

using Termde.Core.Buffers;
using Termde.Core.Files;
using Termde.Sdk.Navigation;
using Termde.Sdk.Text;
using Termde.Sdk.Views;

namespace Termde.Core.Navigation;

/**
* <summary>
* The lines of files, each read once.
* </summary>
* <param name="buffers">The open files, whose text may not be saved.</param>
*/
internal sealed class CodeLines(BufferManager buffers)
{
    /** <summary>The largest file read, in bytes.</summary> */
    private const long MostBytes = 8 * 1024 * 1024;

    /** <summary>The lines shown before a place, and the most in all.</summary> */
    private const int LinesBefore = 6, MostLines = 80;

    /** <summary>What a tab is shown as.</summary> */
    private const string Tab = "    ";

    /** <summary>The most characters of a line shown.</summary> */
    private const int MostCharacters = 400;

    /** <summary>Gives a line of each file, or null after its last.</summary> */
    private readonly Dictionary<string, Func<int, string?>> _files = new(FilePaths.Comparer);

    /**
    * <summary>
    * Reads files, away from the loop.
    * </summary>
    * <param name="paths">The files.</param>
    * <param name="cancellationToken">Gives it up.</param>
    * <returns>A task that completes when their lines can be asked for.</returns>
    */
    public async Task ReadAsync(IEnumerable<string> paths, CancellationToken cancellationToken)
    {
        List<string> closed = [];
        foreach (string path in paths.Distinct(FilePaths.Comparer))
        {
            if (buffers.Find(path)?.Text.Current is { } text)
            {
                _files[path] = line => line < text.LineCount ? ((ITextSnapshot)text).GetText(text.GetLineStart(line), Math.Min(text.GetLineLength(line), MostCharacters)) : null;
            }
            else
            {
                closed.Add(path);
            }
        }

        // Without a file to read, the answer is there at once
        if (closed.Count == 0)
        {
            return;
        }

        string[][] read = await Task.Run(() => closed.Select(path => Read(path, cancellationToken)).ToArray(), cancellationToken);
        foreach ((string path, string[] lines) in closed.Zip(read))
        {
            _files[path] = line => line < lines.Length ? lines[line] : null;
        }
    }

    /**
    * <summary>
    * Gives the line a place starts on.
    * </summary>
    * <param name="location">The place.</param>
    * <returns>The line, without the blanks around it; empty when it could not be read.</returns>
    */
    public string LineOf(CodeLocation location)
    {
        return (Line(location.Path, location.Range.Start.Line) ?? string.Empty).Trim();
    }

    /**
    * <summary>
    * Gives the code around a place, with line numbers, and the place marked.
    * </summary>
    * <param name="location">The place.</param>
    * <returns>The lines.</returns>
    */
    public IReadOnlyList<StyledLine> Around(CodeLocation location)
    {
        (TextPosition start, TextPosition end) = (location.Range.Start, location.Range.End);
        int first = Math.Max(0, start.Line - LinesBefore);
        int last = first;
        while (last < first + MostLines && Line(location.Path, last) is not null)
        {
            last++;
        }

        int digits = last.ToString(System.Globalization.CultureInfo.InvariantCulture).Length;
        List<StyledLine> lines = [];
        for (int number = first; number < last; number++)
        {
            string line = Line(location.Path, number)!;
            List<StyledSpan> spans = [new((number + 1).ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(digits) + " ", StyleTokens.Muted)];
            if (number == start.Line)
            {
                int from = Math.Min(start.Column, line.Length);
                int to = end.Line > number ? line.Length : Math.Clamp(end.Column, from, line.Length);
                spans.AddRange([new(Shown(line[..from])), new(Shown(line[from..to]), StyleTokens.DialogMatch), new(Shown(line[to..]))]);
            }
            else
            {
                spans.Add(new StyledSpan(Shown(line)));
            }

            lines.Add(new StyledLine([.. spans.Where(span => span.Text.Length > 0)]));
        }

        return lines;
    }

    /**
    * <summary>
    * Gives a line of a file that was read.
    * </summary>
    * <param name="path">The file.</param>
    * <param name="line">The line, from zero.</param>
    * <returns>The line; null after the last.</returns>
    */
    private string? Line(string path, int line)
    {
        return _files.GetValueOrDefault(path)?.Invoke(line);
    }

    /**
    * <summary>
    * Writes a part of a line as it is shown.
    * </summary>
    * <param name="text">The part.</param>
    * <returns>It without tabs.</returns>
    */
    private static string Shown(string text)
    {
        return text.Replace("\t", Tab, StringComparison.Ordinal);
    }

    /**
    * <summary>
    * Reads a file.
    * </summary>
    * <param name="path">The file.</param>
    * <param name="cancellationToken">Gives it up.</param>
    * <returns>Its lines; none when it cannot be read.</returns>
    */
    private static string[] Read(string path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            // A pipe or a device has no length, and reading one may wait forever
            return new FileInfo(path) is { Exists: true, Length: > 0 and <= MostBytes }
                ? [.. File.ReadLines(path).Select(line => line.Length > MostCharacters ? line[..MostCharacters] : line)]
                : [];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}

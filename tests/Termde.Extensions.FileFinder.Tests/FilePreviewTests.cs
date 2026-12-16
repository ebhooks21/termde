/**
* FilePreviewTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the File Finder's preview: the first lines of a text file with its tabs
* expanded and its line breaks of every kind, the limits on lines and their length, and the
* notes for a binary file, an empty one, a named pipe (never opened), and one that cannot be
* read.
*/

using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text;
using Termde.Sdk.Views;

namespace Termde.Extensions.FileFinder.Tests;

/**
* <summary>
* Tests for <see cref="FilePreview"/>.
* </summary>
*/
public sealed class FilePreviewTests : IDisposable
{
    /** <summary>A folder for the tests' files, deleted afterwards.</summary> */
    private readonly string _folder = Directory.CreateTempSubdirectory("termde-preview-").FullName;

    /** <inheritdoc/> */
    public void Dispose()
    {
        Directory.Delete(_folder, recursive: true);
    }

    /**
    * <summary>
    * A text file's lines show as they are, without a byte order mark, its tabs expanded to
    * the tab stops, with LF, CR LF, and CR each ending a line, and no line after the last
    * break.
    * </summary>
    */
    [Fact]
    public void ATextFileShowsItsLines()
    {
        string path = Write("a.txt", "﻿first\r\n\tindented\rx\ty\n\nlast\n");

        IReadOnlyList<StyledLine> lines = FilePreview.Read(path, 4, TestContext.Current.CancellationToken);

        Assert.Equal(["first", "    indented", "x   y", string.Empty, "last"], lines.Select(line => line.Text));
        Assert.All(lines, line => Assert.Equal(StyleTokens.Default, line.Spans[0].Style));
        Assert.Equal(["x y"], FilePreview.Read(Write("b.txt", "x\ty"), 2, TestContext.Current.CancellationToken).Select(line => line.Text));
    }

    /**
    * <summary>
    * A long file shows its first lines only, and a long line its start only.
    * </summary>
    */
    [Fact]
    public void ALongFileShowsItsStart()
    {
        string path = Write("long.txt", string.Concat(Enumerable.Range(1, 500).Select(number => $"{number}\n")) + new string('w', 5000));
        IReadOnlyList<StyledLine> lines = FilePreview.Read(path, 4, TestContext.Current.CancellationToken);
        Assert.Equal(FilePreview.MaxLines, lines.Count);
        Assert.Equal("200", lines[^1].Text);

        string wide = Write("wide.txt", new string('w', 5000) + "\n" + new string('\t', 3000));
        lines = FilePreview.Read(wide, 4, TestContext.Current.CancellationToken);
        Assert.Equal([FilePreview.MaxLineLength, FilePreview.MaxLineLength], lines.Select(line => line.Text.Length));
    }

    /**
    * <summary>
    * A binary file, an empty one, and a missing one show a muted note.
    * </summary>
    */
    [Fact]
    public void FilesWithoutTextShowANote()
    {
        string binary = Path.Combine(_folder, "image.bin");
        File.WriteAllBytes(binary, [137, 80, 78, 71, 0, 1, 2]);
        Assert.Equal((FilePreview.BinaryNote, StyleTokens.Muted), Only(FilePreview.Read(binary, 4, TestContext.Current.CancellationToken)));
        Assert.Equal((FilePreview.EmptyNote, StyleTokens.Muted), Only(FilePreview.Read(Write("empty.txt", string.Empty), 4, TestContext.Current.CancellationToken)));

        (string text, string style) = Only(FilePreview.Read(Path.Combine(_folder, "gone.txt"), 4, TestContext.Current.CancellationToken));
        Assert.StartsWith("Could not read the file: ", text, StringComparison.Ordinal);
        Assert.Equal(StyleTokens.Muted, style);
    }

    /**
    * <summary>
    * A named pipe has no length, so it is not opened, which would wait for a writer.
    * </summary>
    */
    [Fact]
    [UnsupportedOSPlatform("windows")]
    public async Task ANamedPipeIsNotOpened()
    {
        string pipe = Path.Combine(_folder, "pipe");
        using (Process mkfifo = Process.Start("mkfifo", [pipe]))
        {
            await mkfifo.WaitForExitAsync(TestContext.Current.CancellationToken);
            Assert.Equal(0, mkfifo.ExitCode);
        }

        IReadOnlyList<StyledLine> lines = await FilePreview.ReadAsync(pipe, 4, TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Equal((FilePreview.EmptyNote, StyleTokens.Muted), Only(lines));
    }

    /**
    * <summary>
    * Writes a file in the tests' folder.
    * </summary>
    * <param name="name">Its name.</param>
    * <param name="text">Its text, written as UTF-8 without a byte order mark of its own.</param>
    * <returns>Its path.</returns>
    */
    private string Write(string name, string text)
    {
        string path = Path.Combine(_folder, name);
        File.WriteAllText(path, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        return path;
    }

    /**
    * <summary>
    * The text and style of a preview of one line in one style.
    * </summary>
    * <param name="lines">The preview.</param>
    * <returns>Its text and style.</returns>
    */
    private static (string Text, string Style) Only(IReadOnlyList<StyledLine> lines)
    {
        StyledLine line = Assert.Single(lines);
        return (line.Text, Assert.Single(line.Spans).Style);
    }
}

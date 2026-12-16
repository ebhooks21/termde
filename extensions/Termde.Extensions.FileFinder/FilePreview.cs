/**
* FilePreview.cs
* Author: Eric Hooks, 2026
* Purpose: Reads the start of a file for the File Finder's preview, off the editor's loop: its
* first lines as text with the tabs expanded, or a note for a binary file, an empty one, or
* one that cannot be read.
*/

using System.Text;
using Termde.Sdk.Views;

namespace Termde.Extensions.FileFinder;

/**
* <summary>
* The preview of a file: up to <see cref="MaxLines"/> lines of its first
* <see cref="MaxBytes"/> bytes, read as UTF-8, each up to <see cref="MaxLineLength"/>
* characters with its tabs expanded to the tab stops. A file with a NUL byte in its first
* <see cref="BinaryCheckBytes"/> bytes is binary, and shows a note instead, as does an empty
* file and one that cannot be read.
* </summary>
*/
internal static class FilePreview
{
    /** <summary>The most bytes read from the start of a file.</summary> */
    public const int MaxBytes = 64 * 1024;

    /** <summary>The most lines in a preview, more than a window shows.</summary> */
    public const int MaxLines = 200;

    /** <summary>The most characters kept of a line, more than a window shows.</summary> */
    public const int MaxLineLength = 1000;

    /** <summary>The bytes at the start of a file searched for a NUL byte, which makes it binary, as git decides.</summary> */
    public const int BinaryCheckBytes = 8 * 1024;

    /** <summary>The note for a binary file.</summary> */
    public const string BinaryNote = "Binary file";

    /** <summary>The note for an empty file.</summary> */
    public const string EmptyNote = "Empty file";

    /**
    * <summary>
    * Reads a file's preview on a thread of the pool.
    * </summary>
    * <param name="path">The file's full path.</param>
    * <param name="tabSize">The cells between tab stops.</param>
    * <param name="cancellationToken">Canceled when the preview is no longer wanted.</param>
    * <returns>The preview's lines.</returns>
    */
    public static Task<IReadOnlyList<StyledLine>> ReadAsync(string path, int tabSize, CancellationToken cancellationToken)
    {
        return Task.Run(() => Read(path, tabSize, cancellationToken), cancellationToken);
    }

    /**
    * <summary>
    * Reads a file's preview.
    * </summary>
    * <param name="path">The file's full path.</param>
    * <param name="tabSize">The cells between tab stops.</param>
    * <param name="cancellationToken">Canceled when the preview is no longer wanted.</param>
    * <returns>The preview's lines.</returns>
    */
    public static IReadOnlyList<StyledLine> Read(string path, int tabSize, CancellationToken cancellationToken)
    {
        byte[] bytes = new byte[MaxBytes];
        int length;
        try
        {
            // Only what has a length is opened: a named pipe, a socket, or a device has none, and opening a pipe waits for a writer
            if (new FileInfo(path).Length == 0)
            {
                return [Note(EmptyNote)];
            }

            using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize: 1, FileOptions.SequentialScan);
            length = stream.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [Note($"Could not read the file: {exception.Message}")];
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (length == 0)
        {
            return [Note(EmptyNote)];
        }

        if (bytes.AsSpan(0, Math.Min(length, BinaryCheckBytes)).Contains((byte)0))
        {
            return [Note(BinaryNote)];
        }

        string text = Encoding.UTF8.GetString(bytes, 0, length);
        if (text.StartsWith('﻿'))
        {
            text = text[1..];
        }

        List<StyledLine> lines = [];
        int start = 0;
        while (start <= text.Length && lines.Count < MaxLines)
        {
            int end = text.AsSpan(start).IndexOfAny('\r', '\n');
            string line = end < 0 ? text[start..] : text.Substring(start, end);
            lines.Add(StyledLine.Plain(ExpandTabs(line, tabSize)));
            if (end < 0)
            {
                break;
            }

            // A CR LF pair ends one line
            start += end + (text[start + end] == '\r' && start + end + 1 < text.Length && text[start + end + 1] == '\n' ? 2 : 1);
            if (start == text.Length)
            {
                break;
            }
        }

        return lines;
    }

    /**
    * <summary>
    * Expands a line's tabs to spaces up to the next tab stop, and keeps up to
    * <see cref="MaxLineLength"/> characters of it.
    * </summary>
    * <param name="line">The line.</param>
    * <param name="tabSize">The cells between tab stops.</param>
    * <returns>The line to show.</returns>
    */
    private static string ExpandTabs(string line, int tabSize)
    {
        if (!line.Contains('\t', StringComparison.Ordinal))
        {
            return line.Length > MaxLineLength ? line[..MaxLineLength] : line;
        }

        StringBuilder expanded = new();
        foreach (char character in line)
        {
            if (expanded.Length >= MaxLineLength)
            {
                break;
            }

            if (character == '\t')
            {
                expanded.Append(' ', tabSize - (expanded.Length % tabSize));
            }
            else
            {
                expanded.Append(character);
            }
        }

        return expanded.Length > MaxLineLength ? expanded.ToString(0, MaxLineLength) : expanded.ToString();
    }

    /**
    * <summary>
    * A note in place of a file's text, muted.
    * </summary>
    * <param name="text">The note.</param>
    * <returns>The line.</returns>
    */
    private static StyledLine Note(string text)
    {
        return StyledLine.Plain(text, StyleTokens.Muted);
    }
}

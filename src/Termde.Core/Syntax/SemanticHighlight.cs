/**
* SemanticHighlight.cs
* Author: Eric Hooks, 2026
* Purpose: What the names in one buffer are, line by line, as finders such as language servers
* told it: follows the text's edits until they tell it again, and draws them over the colors
* of the buffer's grammar.
*/

using Termde.Sdk.Syntax;
using Termde.Sdk.Text;

namespace Termde.Core.Syntax;

/**
* <summary>
* The semantic tokens of a buffer. Use it on the editor loop.
* </summary>
* <param name="text">The text now.</param>
*/
public sealed class SemanticHighlight(ITextSnapshot text)
{
    /** <summary>Each finder's tokens, by line; null for a line without. A line's are in order, and none is over another.</summary> */
    private readonly SortedDictionary<string, List<SemanticToken[]?>> _byOwner = new(StringComparer.Ordinal);

    /** <summary>The text the tokens are in: the one after the last edit applied.</summary> */
    public ITextSnapshot Text { get; private set; } = text;

    /** <summary>Whether there are no tokens.</summary> */
    public bool IsEmpty => _byOwner.Count == 0;

    /**
    * <summary>
    * Replaces a finder's tokens.
    * </summary>
    * <param name="owner">The finder.</param>
    * <param name="tokens">Its tokens in <see cref="Text"/>, by line and start.</param>
    * <returns>Whether there were or are any.</returns>
    */
    public bool Replace(string owner, IReadOnlyList<SemanticToken> tokens)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        if (tokens.Count == 0)
        {
            return _byOwner.Remove(owner);
        }

        List<SemanticToken[]?> lines = [.. Enumerable.Repeat<SemanticToken[]?>(null, Text.LineCount)];
        for (int first = 0; first < tokens.Count;)
        {
            int line = tokens[first].Line;
            int limit = first + 1;
            while (limit < tokens.Count && tokens[limit].Line == line)
            {
                limit++;
            }

            if (line >= 0 && line < lines.Count)
            {
                SemanticToken[] found = new SemanticToken[limit - first];
                for (int index = first; index < limit; index++)
                {
                    found[index - first] = tokens[index];
                }

                lines[line] = found;
            }

            first = limit;
        }

        _byOwner[owner] = lines;
        return true;
    }

    /**
    * <summary>
    * Follows an edit. A name typed on in, or at an end of, stays what it was, whole; one cut
    * in two by anything else is no longer known.
    * </summary>
    * <param name="changes">The edit, whose text before is <see cref="Text"/>.</param>
    */
    public void Apply(TextChangeSet changes)
    {
        ArgumentNullException.ThrowIfNull(changes);
        foreach (List<SemanticToken[]?> lines in _byOwner.Values)
        {
            // From the end of the text to its start, so each change's lines are still where it says
            foreach (TextChange change in changes.Changes)
            {
                Apply(lines, change);
            }
        }

        Text = changes.After;
    }

    /**
    * <summary>
    * Draws a line's tokens over its grammar's spans.
    * </summary>
    * <param name="line">The line, zero-based.</param>
    * <param name="length">How many code units it has.</param>
    * <param name="spans">The grammar's spans, covering the line; none without a grammar.</param>
    * <param name="styles">The theme's styles.</param>
    * <returns>The spans to draw, covering the line; the ones given when no token has a style.</returns>
    */
    public IReadOnlyList<SyntaxSpan> Overlay(int line, int length, IReadOnlyList<SyntaxSpan> spans, SyntaxStyles styles)
    {
        ArgumentNullException.ThrowIfNull(styles);
        foreach (List<SemanticToken[]?> lines in _byOwner.Values)
        {
            if (lines[line] is { } tokens)
            {
                spans = Overlay(tokens, length, spans, styles);
            }
        }

        return spans;
    }

    /**
    * <summary>
    * Draws tokens over spans.
    * </summary>
    * <param name="tokens">The tokens of the line.</param>
    * <param name="length">How many code units the line has.</param>
    * <param name="spans">The spans.</param>
    * <param name="styles">The theme's styles.</param>
    * <returns>The spans, cut where a token starts or ends.</returns>
    */
    private static IReadOnlyList<SyntaxSpan> Overlay(SemanticToken[] tokens, int length, IReadOnlyList<SyntaxSpan> spans, SyntaxStyles styles)
    {
        List<SyntaxSpan> drawn = [];
        int at = 0;
        int under = 0;
        foreach (SemanticToken token in tokens)
        {
            string style = styles.GetStyle(token.Scopes);
            int start = Math.Max(at, token.Start);
            int end = Math.Min(length, token.End);
            if (style.Length > 0 && end > start)
            {
                CopyTo(start, null);
                CopyTo(end, style);
            }
        }

        if (at == 0)
        {
            return spans;
        }

        CopyTo(length, null);
        return drawn;

        // Copies the spans up to a column, in a style of their own or another
        void CopyTo(int limit, string? style)
        {
            while (at < limit)
            {
                while (under < spans.Count && spans[under].End <= at)
                {
                    under++;
                }

                SyntaxSpan span = under < spans.Count ? spans[under] : new SyntaxSpan(at, limit - at, string.Empty, SyntaxKind.Other);
                int end = Math.Min(limit, span.End);
                drawn.Add(new SyntaxSpan(at, end - at, style ?? span.Style, span.Kind));
                at = end;
            }
        }
    }

    /**
    * <summary>
    * Moves tokens with one change.
    * </summary>
    * <param name="lines">The tokens, by line, before the change; after it on return.</param>
    * <param name="change">The change.</param>
    */
    private static void Apply(List<SemanticToken[]?> lines, TextChange change)
    {
        (int first, int column) = (change.Start.Line, change.Start.Column);
        (int last, int oldEnd) = (change.OldEnd.Line, change.OldEnd.Column);
        string added = change.InsertedText;
        int newLast = change.NewEnd.Line;
        int newEnd = change.NewEnd.Column;

        // What was added that goes on a name before it, and a name after it
        int before = 0;
        while (before < added.Length && IsWord(added[before]))
        {
            before++;
        }

        int after = 0;
        while (after < added.Length && IsWord(added[^(after + 1)]))
        {
            after++;
        }

        bool isWord = before == added.Length;
        List<SemanticToken> head = [];
        List<SemanticToken> tail = [];
        SemanticToken? cut = null;
        foreach (SemanticToken token in lines[first] ?? [])
        {
            if (token.End < column || (token.End == column && before == 0))
            {
                head.Add(token);
            }
            else if (token.Start < column && (first != last || token.End <= oldEnd))
            {
                // Its end is taken away, or typed on at
                head.Add(token with { Length = column - token.Start + before });
            }
            else if (token.Start < column)
            {
                // Changed inside
                if (isWord)
                {
                    cut = token with { Length = token.Length - (oldEnd - column) + added.Length };
                }
            }
        }

        foreach (SemanticToken token in lines[last] ?? [])
        {
            bool isWhole = token.Start >= oldEnd;
            if ((first == last && token.Start < column) || token.End <= oldEnd)
            {
                continue;
            }

            // What a name's start had taken away, or was typed on at, unless the name before took it
            bool isTouched = token.Start <= oldEnd;
            int joined = isTouched && !(isWord && head.Count > 0 && head[^1].End > column) ? after : 0;
            int start = isWhole ? newEnd + (token.Start - oldEnd) : newEnd;
            tail.Add(token with { Line = newLast, Start = start - joined, Length = token.End - Math.Max(token.Start, oldEnd) + joined });
        }

        lines.RemoveRange(first + 1, last - first);
        lines.InsertRange(first + 1, Enumerable.Repeat<SemanticToken[]?>(null, newLast - first));
        if (cut is { } whole)
        {
            head.Add(whole);
        }

        if (first == newLast)
        {
            head.AddRange(tail);
        }
        else
        {
            lines[newLast] = tail.Count > 0 ? [.. tail] : null;
        }

        lines[first] = head.Count > 0 ? [.. head] : null;
    }

    /**
    * <summary>
    * Whether a character can be in a name.
    * </summary>
    * <param name="character">The character.</param>
    * <returns>True for a letter, a digit, and _.</returns>
    */
    private static bool IsWord(char character)
    {
        return char.IsLetterOrDigit(character) || character == '_';
    }
}

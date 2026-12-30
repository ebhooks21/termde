/**
* ISyntaxHighlighter.cs
* Author: Eric Hooks, 2026
* Purpose: What highlights a buffer's text: it gives each line's text in runs, each with the
* theme token it is drawn in and the kind of text it is, follows the text's edits, and works
* through the rest of the text a little at a time. The core's highlighter interprets TextMate
* grammars; another, such as one over tree-sitter, can take its place behind this interface.
*/

using Termde.Sdk.Text;
using Termde.Sdk.Themes;

namespace Termde.Sdk.Syntax;

/**
* <summary>
* A run of a line's text drawn in one style.
* </summary>
* <param name="Start">The column it starts at, in UTF-16 code units from the line's start.</param>
* <param name="Length">How many code units it has.</param>
* <param name="Style">The theme token it is drawn in, such as "syntax.keyword"; empty for the editor's own.</param>
* <param name="Kind">What kind of text it is.</param>
*/
public readonly record struct SyntaxSpan(int Start, int Length, string Style, SyntaxKind Kind)
{
    /** <summary>The column after its last.</summary> */
    public int End => Start + Length;
}

/**
* <summary>
* Says that the spans of some lines may have changed without an edit of those lines.
* </summary>
* <param name="FirstLine">The first line, zero-based.</param>
* <param name="LastLine">The last line.</param>
*/
public sealed record SyntaxLinesChanged(int FirstLine, int LastLine);

/**
* <summary>
* Highlights one buffer's text. Use it on the editor loop.
* </summary>
*/
public interface ISyntaxHighlighter
{
    /** <summary>Raised when <see cref="TokenizeMore"/> worked out lines' spans.</summary> */
    event EventHandler<SyntaxLinesChanged>? LinesChanged;

    /** <summary>The text the spans describe: the one after the last edit applied.</summary> */
    ITextSnapshot Text { get; }

    /** <summary>Whether every line's spans are worked out, so <see cref="TokenizeMore"/> has nothing to do.</summary> */
    bool IsComplete { get; }

    /**
    * <summary>
    * The spans of a line, in order and covering all of it. Lines not far above that are not
    * worked out yet are worked out first; for a line far from those, the spans are a guess
    * until <see cref="TokenizeMore"/> reaches it.
    * </summary>
    * <param name="line">The line, zero-based.</param>
    * <returns>The spans; none for an empty line.</returns>
    */
    IReadOnlyList<SyntaxSpan> GetLine(int line);

    /**
    * <summary>
    * The spans of a line if they are known, without working anything out.
    * </summary>
    * <param name="line">The line, zero-based.</param>
    * <returns>The spans; null when they are not known.</returns>
    */
    IReadOnlyList<SyntaxSpan>? PeekLine(int line);

    /**
    * <summary>
    * What kind of text a character typed at a place would be in: a string only while the
    * string is still open there, so not right after the quote that closes it.
    * </summary>
    * <param name="line">The line, zero-based.</param>
    * <param name="column">The column, in UTF-16 code units.</param>
    * <returns>The kind.</returns>
    */
    SyntaxKind GetKindAt(int line, int column);

    /**
    * <summary>
    * Follows an edit of the text.
    * </summary>
    * <param name="changes">The edit, whose text before is <see cref="Text"/>.</param>
    */
    void Apply(TextChangeSet changes);

    /**
    * <summary>
    * Works out more lines, from the first not worked out, until the time is up.
    * </summary>
    * <param name="budget">The time to take, passed by at most a line's.</param>
    * <returns>True when lines remain.</returns>
    */
    bool TokenizeMore(TimeSpan budget);

    /**
    * <summary>
    * Works out the styles again for another theme, which may tell apart other scopes.
    * </summary>
    * <param name="theme">The theme.</param>
    */
    void SetTheme(Theme theme);
}

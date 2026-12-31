/**
* ISemanticTokens.cs
* Author: Eric Hooks, 2026
* Purpose: The contract that takes what the names in a file are, from something that understands
* its code, such as a language server. termde draws them so, over the colors the file's grammar
* gives, which can only guess at names.
*/

using Termde.Sdk.Text;

namespace Termde.Sdk.Syntax;

/**
* <summary>
* What a piece of a line is.
* </summary>
* <param name="Line">The line, zero-based.</param>
* <param name="Start">The column it starts at, in UTF-16 code units from the line's start.</param>
* <param name="Length">How many code units it has.</param>
* <param name="Scopes">The TextMate scopes it has, such as "entity.name.type". The last one the theme has a style for decides how it is drawn, as with a grammar's; when it has one for none, the piece is drawn as the grammar says. Tokens alike share one list.</param>
*/
public readonly record struct SemanticToken(int Line, int Start, int Length, IReadOnlyList<string> Scopes)
{
    /** <summary>The column after its last.</summary> */
    public int End => Start + Length;
}

/**
* <summary>
* Takes what the names in open files are. Each finder has a name of its own, and only ever
* replaces what it found itself. Call it on the editor's loop thread.
* </summary>
*/
public interface ISemanticTokens
{
    /** <summary>Raised when what <see cref="IsWanted"/> says may have changed.</summary> */
    event EventHandler? WantedChanged;

    /**
    * <summary>
    * Whether a file's tokens are drawn, so whether to look for them at all.
    * </summary>
    * <param name="path">The file's full path.</param>
    * <returns>False when it is not open, or the user turned them off for its type.</returns>
    */
    bool IsWanted(string path);

    /**
    * <summary>
    * Replaces what a finder found in an open file. The tokens then move with the text as it
    * is edited, until they are replaced again.
    * </summary>
    * <param name="owner">The finder's name.</param>
    * <param name="path">The file's full path.</param>
    * <param name="text">The text they are of; they are dropped when it was edited since.</param>
    * <param name="tokens">The tokens, by line and start, none over another; empty for none.</param>
    */
    void Replace(string owner, string path, ITextSnapshot text, IReadOnlyList<SemanticToken> tokens);

    /**
    * <summary>
    * Removes what a finder found in a file.
    * </summary>
    * <param name="owner">The finder's name.</param>
    * <param name="path">The file's full path; null for every file.</param>
    */
    void Remove(string owner, string? path = null);
}

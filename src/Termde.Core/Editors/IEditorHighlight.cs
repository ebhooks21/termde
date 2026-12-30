/**
* IEditorHighlight.cs
* Author: Eric Hooks, 2026
* Purpose: Text for an editor to mark as a search's matches, found only in the lines it shows.
*/
using Termde.Sdk.Text;

namespace Termde.Core.Editors;

/**
* <summary>
* What an editor marks as found, such as the matches of a Vim search. An editor asks for the
* part it shows each time it is drawn, so marks can stay on while a long text is edited.
* </summary>
*/
public interface IEditorHighlight
{
    /** <summary>The match to mark as the current one, as selected text is; null for none.</summary> */
    TextSpan? Current { get; }

    /**
    * <summary>
    * Finds what to mark in a part of a text.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="from">The part's first offset, a line's start.</param>
    * <param name="limit">The offset after its last.</param>
    * <returns>The matches, in order, none of them empty.</returns>
    */
    IReadOnlyList<TextSpan> Find(ITextSnapshot text, int from, int limit);
}

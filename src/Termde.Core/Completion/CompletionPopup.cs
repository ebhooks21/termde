/**
* CompletionPopup.cs
* Author: Eric Hooks, 2026
* Purpose: What the workbench shows of the completions found, before it is laid out in the
* window.
*/

using Termde.Core.Editors;
using Termde.Sdk.Completion;
using Termde.Sdk.Views;

namespace Termde.Core.Completion;

/**
* <summary>
* A completion as it is listed.
* </summary>
* <param name="Item">The completion.</param>
* <param name="Query">What is typed of it, whose characters are marked in its label.</param>
*/
public sealed record CompletionEntry(CompletionItem Item, string Query);

/**
* <summary>
* The open list of completions.
* </summary>
* <param name="Editor">The editor it completes in.</param>
* <param name="Start">Where in the text what they replace starts, under which their labels are.</param>
* <param name="Entries">The completions, the best first; one at least.</param>
* <param name="Selected">Which of them is selected.</param>
* <param name="Details">What there is to read about that one, not wrapped; empty for nothing.</param>
*/
public sealed record CompletionPopup(Editor Editor, int Start, IReadOnlyList<CompletionEntry> Entries, int Selected, IReadOnlyList<StyledLine> Details);

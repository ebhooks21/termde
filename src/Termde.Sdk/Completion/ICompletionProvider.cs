/**
* ICompletionProvider.cs
* Author: Eric Hooks, 2026
* Purpose: The contract of whatever knows how to complete the text of a file, such as a
* language server.
*/

using Termde.Sdk.Text;

namespace Termde.Sdk.Completion;

/**
* <summary>
* Asks for what can complete the text at the cursor.
* </summary>
* <param name="Path">The file's full path.</param>
* <param name="Text">Its text.</param>
* <param name="Offset">Where the cursor is.</param>
* <param name="Trigger">The character typed that asks for it, one of the provider's (<see cref="ICompletionProvider.GetTriggers"/>); null when a word, or the user, does.</param>
*/
public sealed record CompletionRequest(string Path, ITextSnapshot Text, int Offset, char? Trigger);

/**
* <summary>
* What can complete the text at the cursor.
* </summary>
* <param name="Items">The items, in any order.</param>
* <param name="IsIncomplete">Whether there may be others once more is typed, so they are to be asked for again.</param>
*/
public sealed record CompletionAnswer(IReadOnlyList<CompletionItem> Items, bool IsIncomplete)
{
    /** <summary>Nothing.</summary> */
    public static CompletionAnswer Empty { get; } = new([], false);
}

/**
* <summary>
* Knows how to complete the text of some files. Its methods are called on the editor's loop.
* </summary>
*/
public interface ICompletionProvider
{
    /**
    * <summary>
    * Tells whether it can complete a file, and which characters ask it to as they are typed,
    * beside those of a word: the . before a member's name, for example. Called at every key, so
    * it must be quick.
    * </summary>
    * <param name="path">The file's full path.</param>
    * <returns>The characters; null when it cannot complete the file now.</returns>
    */
    IReadOnlySet<char>? GetTriggers(string path);

    /**
    * <summary>
    * Finds what can complete the text at the cursor.
    * </summary>
    * <param name="request">The file and the cursor.</param>
    * <param name="cancellationToken">Canceled when the answer is no longer wanted.</param>
    * <returns>The items.</returns>
    */
    Task<CompletionAnswer> CompleteAsync(CompletionRequest request, CancellationToken cancellationToken);

    /**
    * <summary>
    * Finds out the rest about an item it gave (<see cref="CompletionItem.HasMore"/>): its
    * documentation, or what else it changes. Asked for the item selected, and for the one
    * accepted.
    * </summary>
    * <param name="item">The item.</param>
    * <param name="cancellationToken">Canceled when the answer is no longer wanted.</param>
    * <returns>The item with all there is, and <see cref="CompletionItem.HasMore"/> false.</returns>
    */
    Task<CompletionItem> ResolveAsync(CompletionItem item, CancellationToken cancellationToken);
}

/**
* CompletionItem.cs
* Author: Eric Hooks, 2026
* Purpose: Something that can complete what is typed: how it is listed, what it puts in the
* text, and what else it changes, such as adding an import.
*/

using Termde.Sdk.Text;

namespace Termde.Sdk.Completion;

/** <summary>What an item names, with the Language Server Protocol's numbers.</summary> */
public enum CompletionItemKind
{
    /** <summary>Plain text, or something of no other kind.</summary> */
    Text = 1,

    /** <summary>A method.</summary> */
    Method,

    /** <summary>A function.</summary> */
    Function,

    /** <summary>A constructor.</summary> */
    Constructor,

    /** <summary>A field.</summary> */
    Field,

    /** <summary>A variable.</summary> */
    Variable,

    /** <summary>A class.</summary> */
    Class,

    /** <summary>An interface.</summary> */
    Interface,

    /** <summary>A module, a package, or a namespace.</summary> */
    Module,

    /** <summary>A property.</summary> */
    Property,

    /** <summary>A unit, such as px.</summary> */
    Unit,

    /** <summary>A value.</summary> */
    Value,

    /** <summary>An enumeration.</summary> */
    Enumeration,

    /** <summary>A keyword of the language.</summary> */
    Keyword,

    /** <summary>A piece of code to fill in.</summary> */
    Snippet,

    /** <summary>A color.</summary> */
    Color,

    /** <summary>A file.</summary> */
    File,

    /** <summary>A reference.</summary> */
    Reference,

    /** <summary>A folder.</summary> */
    Folder,

    /** <summary>A member of an enumeration.</summary> */
    EnumerationMember,

    /** <summary>A constant.</summary> */
    Constant,

    /** <summary>A structure.</summary> */
    Structure,

    /** <summary>An event.</summary> */
    Happening,

    /** <summary>An operator.</summary> */
    Operation,

    /** <summary>A type parameter.</summary> */
    TypeParameter,
}

/**
* <summary>
* Something that can complete what is typed. Its places are in the text of the
* <see cref="CompletionRequest"/> it answers; termde moves them with what was typed since.
* </summary>
* <param name="Label">What it is listed as, usually the name it puts in the text.</param>
*/
public sealed record CompletionItem(string Label)
{
    /** <summary>What it names, which chooses its icon.</summary> */
    public CompletionItemKind Kind { get; init; } = CompletionItemKind.Text;

    /** <summary>What is listed right after the label, such as a function's parameters; empty for nothing.</summary> */
    public string Signature { get; init; } = string.Empty;

    /** <summary>What is listed at the right, such as its type or the module it comes from; empty for nothing.</summary> */
    public string Description { get; init; } = string.Empty;

    /** <summary>Its declaration, shown above its documentation; empty for none.</summary> */
    public string Detail { get; init; } = string.Empty;

    /** <summary>What there is to read about it; empty for nothing.</summary> */
    public string Documentation { get; init; } = string.Empty;

    /** <summary>Whether <see cref="Documentation"/> is Markdown.</summary> */
    public bool IsMarkdown { get; init; }

    /** <summary>What the text typed is matched against; null for the label.</summary> */
    public string? FilterText { get; init; }

    /** <summary>Orders items that match equally well; null for the label.</summary> */
    public string? SortText { get; init; }

    /** <summary>What it puts in the text; null for the label.</summary> */
    public string? NewText { get; init; }

    /** <summary>What that takes the place of, which the cursor is in or at the end of; null for the word before the cursor.</summary> */
    public TextSpan? Replaced { get; init; }

    /** <summary>What else it changes, away from the cursor, such as an import it adds.</summary> */
    public IReadOnlyList<TextEdit> OtherEdits { get; init; } = [];

    /** <summary>Whether it is deprecated.</summary> */
    public bool IsDeprecated { get; init; }

    /** <summary>Whether it is the likeliest, to be selected first among those that match equally well.</summary> */
    public bool IsLikeliest { get; init; }

    /** <summary>Whether <see cref="ICompletionProvider.ResolveAsync"/> can say more about it.</summary> */
    public bool HasMore { get; init; }

    /** <summary>What its provider keeps with it; termde does not look at it.</summary> */
    public object? Data { get; init; }
}

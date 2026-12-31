/**
* CompletionStyles.cs
* Author: Eric Hooks, 2026
* Purpose: The icon of each kind of completion, and the token it is drawn in: the one the
* code itself has.
*/

using Termde.Sdk.Completion;
using Termde.Sdk.Views;

namespace Termde.Core.Completion;

/**
* <summary>
* The icons and tokens of completions.
* </summary>
*/
public static class CompletionStyles
{
    /** <summary>The token of functions.</summary> */
    private const string FunctionToken = "syntax.entity.name.function";

    /** <summary>The token of types.</summary> */
    private const string TypeToken = "syntax.entity.name.type";

    /** <summary>The token of keywords.</summary> */
    private const string KeywordToken = "syntax.keyword";

    /** <summary>The token of variables.</summary> */
    private const string VariableToken = "syntax.variable";

    /** <summary>The token of constants.</summary> */
    private const string ConstantToken = "syntax.constant";

    /**
    * <summary>
    * Finds how a kind is shown.
    * </summary>
    * <param name="kind">The kind.</param>
    * <returns>Its icon, a Codicon where the font has them, and its token.</returns>
    */
    public static (Icon Icon, string Token) Of(CompletionItemKind kind)
    {
        return kind switch
        {
            CompletionItemKind.Method or CompletionItemKind.Constructor => (new Icon("\uEA8C", "ƒ", "m"), FunctionToken),
            CompletionItemKind.Function => (new Icon("\uEA8C", "ƒ", "f"), FunctionToken),
            CompletionItemKind.Field => (new Icon("\uEB5F", "v", "v"), VariableToken),
            CompletionItemKind.Variable => (new Icon("\uEA88", "v", "v"), VariableToken),
            CompletionItemKind.Property => (new Icon("\uEB65", "p", "p"), VariableToken),
            CompletionItemKind.Class => (new Icon("\uEB5B", "c", "c"), TypeToken),
            CompletionItemKind.Structure => (new Icon("\uEA91", "s", "s"), TypeToken),
            CompletionItemKind.Interface => (new Icon("\uEB61", "i", "i"), TypeToken),
            CompletionItemKind.Enumeration => (new Icon("\uEA95", "e", "e"), TypeToken),
            CompletionItemKind.TypeParameter => (new Icon("\uEA92", "t", "t"), TypeToken),
            CompletionItemKind.Module => (new Icon("\uEA8B", "n", "n"), TypeToken),
            CompletionItemKind.EnumerationMember => (new Icon("\uEB5E", "e", "e"), ConstantToken),
            CompletionItemKind.Constant => (new Icon("\uEB5D", "d", "d"), ConstantToken),
            CompletionItemKind.Value or CompletionItemKind.Unit or CompletionItemKind.Color => (new Icon("\uEA95", "d", "d"), ConstantToken),
            CompletionItemKind.Keyword => (new Icon("\uEB62", "k", "k"), KeywordToken),
            CompletionItemKind.Operation => (new Icon("\uEB64", "o", "o"), KeywordToken),
            CompletionItemKind.Snippet => (new Icon("\uEB66", "+", "+"), StyleTokens.Default),
            CompletionItemKind.File => (new Icon("\uEA7B", "/", "/"), StyleTokens.Default),
            CompletionItemKind.Folder => (new Icon("\uEA83", "/", "/"), StyleTokens.Default),
            CompletionItemKind.Happening => (new Icon("\uEA86", "!", "!"), VariableToken),
            CompletionItemKind.Reference => (new Icon("\uEB36", "r", "r"), StyleTokens.Default),
            _ => (new Icon("\uEA93", "·", "."), StyleTokens.Default),
        };
    }
}

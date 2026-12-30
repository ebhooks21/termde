/**
* SyntaxStyles.cs
* Author: Eric Hooks, 2026
* Purpose: Turns the TextMate scopes of a piece of code into the theme token it is drawn in,
* for one theme, and into the kind of text it is. As in VS Code, the innermost scope a theme
* has a style for decides, by the longest start of its name that has one: a string's quotes,
* "punctuation.definition.string" in "string.quoted", are drawn as the string unless the
* theme styles punctuation.
*/

using System.Text.RegularExpressions;
using Termde.Sdk.Syntax;
using Termde.Sdk.Themes;
using Termde.Sdk.Views;

namespace Termde.Core.Syntax;

/**
* <summary>
* The styles a theme gives TextMate scopes. Use it on one thread: it remembers what it found.
* </summary>
*/
public sealed partial class SyntaxStyles
{
    /** <summary>What the syntax tokens' names start with, before the start of a scope.</summary> */
    public const string Prefix = "syntax.";

    /** <summary>The syntax tokens the theme has a style for, by the start of the scopes they color.</summary> */
    private readonly Dictionary<string, string> _styled;

    /** <summary>The token of each scope looked up; null for none.</summary> */
    private readonly Dictionary<string, string?> _tokens = new(StringComparer.Ordinal);

    /** <summary>The kind each scope looked up gives; null when it says nothing.</summary> */
    private readonly Dictionary<string, SyntaxKind?> _kinds = new(StringComparer.Ordinal);

    /**
    * <summary>
    * Creates the styles of a theme.
    * </summary>
    * <param name="theme">The theme.</param>
    */
    public SyntaxStyles(Theme theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        _styled = theme.Styles
            .Where(style => style.Key.StartsWith(Prefix, StringComparison.Ordinal) && !style.Value.IsEmpty)
            .ToDictionary(style => style.Key[Prefix.Length..], style => style.Key, StringComparer.Ordinal);
    }

    /**
    * <summary>
    * The theme token code is drawn in.
    * </summary>
    * <param name="scopes">The code's scopes, the innermost last.</param>
    * <returns>The token; empty when the theme has no style for any scope.</returns>
    */
    public string GetStyle(IReadOnlyList<string> scopes)
    {
        ArgumentNullException.ThrowIfNull(scopes);
        for (int index = scopes.Count - 1; index >= 0; index--)
        {
            string scope = scopes[index];
            if (!_tokens.TryGetValue(scope, out string? token))
            {
                token = Find(scope);
                _tokens.Add(scope, token);
            }

            if (token is not null)
            {
                return token;
            }
        }

        return StyleTokens.Default;
    }

    /**
    * <summary>
    * The kind of text code is: what its innermost scope that names one says, where code
    * embedded in a string or comment is code again.
    * </summary>
    * <param name="scopes">The code's scopes, the innermost last.</param>
    * <returns>The kind.</returns>
    */
    public SyntaxKind GetKind(IReadOnlyList<string> scopes)
    {
        ArgumentNullException.ThrowIfNull(scopes);
        for (int index = scopes.Count - 1; index >= 0; index--)
        {
            string scope = scopes[index];
            if (!_kinds.TryGetValue(scope, out SyntaxKind? kind))
            {
                kind = KindPattern().Match(scope).Value switch
                {
                    "comment" => SyntaxKind.Comment,
                    "string" => SyntaxKind.StringLiteral,
                    "regex" => SyntaxKind.RegularExpression,
                    "meta.embedded" => SyntaxKind.Other,
                    _ => null,
                };
                _kinds.Add(scope, kind);
            }

            if (kind is { } found)
            {
                return found;
            }
        }

        return SyntaxKind.Other;
    }

    /**
    * <summary>
    * Finds the token of a scope: the one for the longest start of its name.
    * </summary>
    * <param name="scope">The scope, such as "keyword.control.flow.cs".</param>
    * <returns>The token, or null.</returns>
    */
    private string? Find(string scope)
    {
        for (string start = scope; ;)
        {
            if (_styled.TryGetValue(start, out string? token))
            {
                return token;
            }

            int dot = start.LastIndexOf('.');
            if (dot < 0)
            {
                return null;
            }

            start = start[..dot];
        }
    }

    /**
    * <summary>
    * What in a scope's name says the kind of text, as vscode-textmate reads it.
    * </summary>
    * <returns>The pattern.</returns>
    */
    [GeneratedRegex(@"\b(comment|string|regex|meta\.embedded)\b", RegexOptions.CultureInvariant)]
    private static partial Regex KindPattern();
}

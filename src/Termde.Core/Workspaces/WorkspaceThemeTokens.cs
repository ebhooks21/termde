/**
* WorkspaceThemeTokens.cs
* Author: Eric Hooks, 2026
* Purpose: The workspace's theme token and how the default theme draws it: the status bar's
* Restricted, for a workspace whose files the user does not trust, in bold.
*/

using Termde.Sdk.Themes;

namespace Termde.Core.Workspaces;

/**
* <summary>
* Defines and contributes the workspace's theme token.
* </summary>
*/
public sealed class WorkspaceThemeTokens : IThemeTokenContributor
{
    /** <summary>The token of the status bar's Restricted.</summary> */
    public const string RestrictedToken = "statusbar.restricted";

    /** <summary>The status bar's Restricted.</summary> */
    public static readonly ThemeToken Restricted = new(
        RestrictedToken,
        "Restricted in the status bar, while the workspace is not trusted, over statusbar.",
        new ThemeStyle { Bold = true });

    /** <inheritdoc/> */
    public IEnumerable<ThemeToken> GetTokens()
    {
        return [Restricted];
    }
}

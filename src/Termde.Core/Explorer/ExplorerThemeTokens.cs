/**
* ExplorerThemeTokens.cs
* Author: Eric Hooks, 2026
* Purpose: The Explorer's theme tokens and how the default theme draws them: folders in bold
* blue, as ls colors them, and the entries git ignores dimmed, as VS Code shows them.
*/

using Termde.Sdk.Themes;

namespace Termde.Core.Explorer;

/**
* <summary>
* Defines and contributes the Explorer's theme tokens.
* </summary>
*/
public sealed class ExplorerThemeTokens : IThemeTokenContributor
{
    /** <summary>The token of the files' names and icons.</summary> */
    public const string FileToken = "explorer";

    /** <summary>The token of the folders' names and icons.</summary> */
    public const string FolderToken = "explorer.folder";

    /** <summary>The token of the names and icons of what git ignores.</summary> */
    public const string IgnoredToken = "explorer.ignored";

    /** <summary>The files.</summary> */
    public static readonly ThemeToken File = new(
        FileToken,
        "The Explorer's files: their names and icons, over the tree's rows.",
        ThemeStyle.Empty);

    /** <summary>The folders.</summary> */
    public static readonly ThemeToken Folder = new(
        FolderToken,
        "The Explorer's folders: their names and icons, over explorer.",
        new ThemeStyle { Foreground = ThemeColor.Blue, Bold = true });

    /** <summary>What git ignores.</summary> */
    public static readonly ThemeToken Ignored = new(
        IgnoredToken,
        "The files and folders git ignores, in place of explorer or explorer.folder, unless explorer.hide-git-ignored leaves them out.",
        new ThemeStyle { Foreground = ThemeColor.BrightBlack });

    /** <inheritdoc/> */
    public IEnumerable<ThemeToken> GetTokens()
    {
        return [File, Folder, Ignored];
    }
}

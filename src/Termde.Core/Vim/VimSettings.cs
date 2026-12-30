/**
* VimSettings.cs
* Author: Eric Hooks, 2026
* Purpose: The settings of Vim mode.
*/
using Termde.Sdk.Configuration;

namespace Termde.Core.Vim;

/**
* <summary>
* Defines and contributes the settings of Vim mode. They hold only while it is on.
* </summary>
*/
public sealed class VimSettings : ISettingContributor
{
    /** <summary>Whether a search finds text in any case. Vim's 'ignorecase'.</summary> */
    public static readonly Setting<bool> IgnoreCase = new(
        "vim.ignore-case",
        false,
        "Whether a search in Vim mode finds text in any case; \\c and \\C in a pattern say so for one search.");

    /** <summary>Whether a capital letter in a pattern makes the search match case. Vim's 'smartcase'.</summary> */
    public static readonly Setting<bool> SmartCase = new(
        "vim.smart-case",
        false,
        "Whether a capital letter in a pattern makes a search in Vim mode match case, while vim.ignore-case is on.");

    /** <summary>Whether the matches of the last search stay marked. Vim's 'hlsearch'.</summary> */
    public static readonly Setting<bool> HighlightSearch = new(
        "vim.highlight-search",
        true,
        "Whether the matches of the last search in Vim mode stay marked, until Escape in Normal mode.");

    /** <inheritdoc/> */
    public IEnumerable<SettingDefinition> GetSettings()
    {
        yield return IgnoreCase;
        yield return SmartCase;
        yield return HighlightSearch;
    }
}

/**
* ExplorerSettings.cs
* Author: Eric Hooks, 2026
* Purpose: The Explorer's settings: whether entries git ignores are left out or shown dimmed,
* and whether the Explorer follows the active editor's file.
*/

using Termde.Sdk.Configuration;

namespace Termde.Core.Explorer;

/**
* <summary>
* Defines the Explorer's settings.
* </summary>
*/
public sealed class ExplorerSettings : ISettingContributor
{
    /** <summary>Whether the files and folders git ignores are left out.</summary> */
    public static readonly Setting<bool> HideGitIgnored = new(
        "explorer.hide-git-ignored",
        false,
        "Whether the Explorer leaves out the files and folders git ignores, which it otherwise shows dimmed.");

    /** <summary>Whether the Explorer selects the active editor's file as it changes.</summary> */
    public static readonly Setting<bool> AutoReveal = new(
        "explorer.auto-reveal",
        true,
        "Whether the Explorer selects the active editor's file whenever another editor comes to the top, expanding the folders down to it.");

    /** <inheritdoc/> */
    public IEnumerable<SettingDefinition> GetSettings()
    {
        return [HideGitIgnored, AutoReveal];
    }
}

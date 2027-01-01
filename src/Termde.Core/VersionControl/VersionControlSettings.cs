/**
* VersionControlSettings.cs
* Author: Eric Hooks, 2026
* Purpose: The settings of version control.
*/

using Termde.Sdk.Configuration;

namespace Termde.Core.VersionControl;

/**
* <summary>
* Registers the settings of version control; the editor's has whether changed lines are marked.
* </summary>
*/
public sealed class VersionControlSettings : ISettingContributor
{
    /** <summary>Whether termde follows repositories. VS Code's git.enabled.</summary> */
    public static readonly Setting<bool> Enabled = new(
        "vcs.enabled",
        true,
        "Whether termde shows the branch, the changed files, and the changed lines of the git repository the folder is in.");

    /** <summary>The value of <see cref="DiffLayout"/> for one column.</summary> */
    public const string Unified = "unified";

    /** <summary>The value of <see cref="DiffLayout"/> for two columns.</summary> */
    public const string SideBySide = "side-by-side";

    /** <summary>How a file's changes are laid out.</summary> */
    public static readonly Setting<string> DiffLayout = new(
        "vcs.diff-layout",
        Unified,
        "How a diff shows a file's two versions: unified in one column, the old lines above the new ones, or side-by-side in two.",
        [Unified, SideBySide]);

    /** <inheritdoc/> */
    public IEnumerable<SettingDefinition> GetSettings()
    {
        return [Enabled, DiffLayout];
    }
}

/**
* VersionControlSettings.cs
* Author: Eric Hooks, 2026
* Purpose: The setting of version control.
*/

using Termde.Sdk.Configuration;

namespace Termde.Core.VersionControl;

/**
* <summary>
* Registers the setting of version control; the editor's has whether changed lines are marked.
* </summary>
*/
public sealed class VersionControlSettings : ISettingContributor
{
    /** <summary>Whether termde follows repositories. VS Code's git.enabled.</summary> */
    public static readonly Setting<bool> Enabled = new(
        "vcs.enabled",
        true,
        "Whether termde shows the branch, the changed files, and the changed lines of the git repository the folder is in.");

    /** <inheritdoc/> */
    public IEnumerable<SettingDefinition> GetSettings()
    {
        return [Enabled];
    }
}

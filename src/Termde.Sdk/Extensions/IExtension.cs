/**
* IExtension.cs
* Author: Eric Hooks, 2026
* Purpose: The contract of an extension: a part of termde written only against the SDK, which
* the user can turn off with a setting, and which adds its commands, key bindings, menu items,
* and settings through the same contributor contracts as termde's built-in features.
*/

namespace Termde.Sdk.Extensions;

/**
* <summary>
* An extension: a feature written only against <c>Termde.Sdk</c>, such as the file finder,
* that the user can turn off. It adds what it brings by implementing the contributor
* contracts as well: <see cref="Commands.ICommandContributor"/> for its commands,
* <see cref="Keymaps.IKeyBindingContributor"/> and
* <see cref="Keymaps.IPresetKeyBindingContributor"/> for its key bindings,
* <see cref="Views.IMenuContributor"/> for its menu items,
* <see cref="LanguageServers.ILanguageServerContributor"/> for language servers, and
* <see cref="Configuration.ISettingContributor"/> for settings of its own. It is registered
* as an extension only, not as those contributors: termde adds what it brings while the
* setting <c>extensions.&lt;id&gt;.enabled</c> is true (the default), and takes its commands,
* key bindings, and language servers away while it is false, at once, without a restart. Its menu items show
* while its commands are registered, and its settings stay, so it can be turned on again.
* </summary>
*/
public interface IExtension
{
    /**
    * <summary>
    * Names the extension in its setting, <c>extensions.&lt;id&gt;.enabled</c>: lowercase
    * words joined by hyphens, such as "file-finder". Unique among the extensions.
    * </summary>
    */
    string Id { get; }

    /**
    * <summary>
    * Its name for people, such as "File Finder".
    * </summary>
    */
    string Name { get; }

    /**
    * <summary>
    * What it does, in a sentence, for its setting's description and the lists of extensions.
    * </summary>
    */
    string Description { get; }
}

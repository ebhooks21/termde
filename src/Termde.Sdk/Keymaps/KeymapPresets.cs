/**
* KeymapPresets.cs
* Author: Eric Hooks, 2026
* Purpose: The keymap presets, the sets of key bindings the user chooses between with the
* setting keys.preset (standard editing, or Vim), and the contract through which
* features add their bindings to a preset's layer.
*/

namespace Termde.Sdk.Keymaps;

/**
* <summary>
* The names of the keymap presets. The preset chosen fills the keymap's
* <see cref="KeymapLayer.Preset"/> layer, above termde's built-in bindings and below the
* user's own.
* </summary>
*/
public static class KeymapPresets
{
    /** <summary>Conventional editing keys: Ctrl+Z to undo, Shift with the arrows to select, typing to insert.</summary> */
    public const string Standard = "standard";

    /** <summary>Vim's keys and modes: letters are commands until Insert mode types them.</summary> */
    public const string Vim = "vim";

    /** <summary>Every preset, in the order the setting's description lists them.</summary> */
    public static IReadOnlyList<string> All { get; } = [Standard, Vim];
}

/**
* <summary>
* Provides a built-in feature's bindings for the keymap presets. When the preset chosen
* changes, the <see cref="KeymapLayer.Preset"/> layer is filled again from every contributor's
* bindings for the new preset.
* </summary>
*/
public interface IPresetKeyBindingContributor
{
    /**
    * <summary>
    * Returns the feature's bindings for a preset. Like the default bindings, each must work
    * without Alt, Ctrl+Shift, and Super, or be an alternative to one that does.
    * </summary>
    * <param name="preset">The preset, one of <see cref="KeymapPresets"/>.</param>
    * <returns>The bindings; none for a preset the feature adds nothing to.</returns>
    */
    IEnumerable<KeyBindingDefinition> GetKeyBindings(string preset);
}

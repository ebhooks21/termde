/**
* KeymapSettings.cs
* Author: Eric Hooks, 2026
* Purpose: The settings of the key bindings: the preset the bindings start from, and how long
* a key sequence waits for its next key.
*/

using Termde.Sdk.Configuration;
using Termde.Sdk.Keymaps;

namespace Termde.Core.Keymaps;

/**
* <summary>
* Defines and contributes the key binding settings. The bindings themselves are the list
* keys.bindings in the configuration files, read by the configuration reader.
* </summary>
*/
public sealed class KeymapSettings : ISettingContributor
{
    /** <summary>How long a key sequence waits for its next key, in milliseconds; 0 waits until the next key. Vim's 'timeoutlen'.</summary> */
    public static readonly Setting<long> SequenceTimeout = new(
        "keys.sequence-timeout",
        1000,
        "How long a key sequence, such as ctrl+k ctrl+s, waits for its next key, in milliseconds; 0 waits until the next key.",
        value => value is >= 0 and <= 10_000 ? null : "must be between 0 and 10000 milliseconds");

    /** <summary>The preset of key bindings under the user's own, one of <see cref="KeymapPresets.All"/>.</summary> */
    public static readonly Setting<string> Preset = new(
        "keys.preset",
        KeymapPresets.Standard,
        "The set of key bindings under your own: standard, for conventional editing keys (Ctrl+Z to undo, Shift with the arrows to select).",
        value => KeymapPresets.All.Contains(value) ? null : $"must be {string.Join(" or ", KeymapPresets.All)}");

    /** <inheritdoc/> */
    public IEnumerable<SettingDefinition> GetSettings()
    {
        yield return Preset;
        yield return SequenceTimeout;
    }
}

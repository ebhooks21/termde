/**
* InputSettings.cs
* Author: Eric Hooks, 2026
* Purpose: The settings of terminal input: how long a lone Escape waits for the rest of a
* sequence, mouse reports, and the kitty keyboard protocol.
*/

using Termde.Sdk.Configuration;

namespace Termde.Tui.Input;

/**
* <summary>
* Defines and contributes the terminal input settings. The frontend reads them each time it
* needs them, and applies changes to the mouse and keyboard protocol settings at once.
* </summary>
*/
public sealed class InputSettings : ISettingContributor
{
    /**
    * <summary>
    * How long input that may be the start of an escape sequence (a lone Escape, or a
    * sequence cut off between two reads) waits for the rest, in milliseconds; Vim's
    * 'ttimeoutlen'. With the kitty keyboard protocol, Escape never waits.
    * </summary>
    */
    public static readonly Setting<long> EscapeTimeout = new(
        "input.escape-timeout",
        50,
        "How long a lone Escape waits for the rest of an escape sequence before it counts as the Escape key, in milliseconds; 0 does not wait, so sequences split between reads (over slow connections) arrive as separate keys.",
        value => value is >= 0 and <= 1000 ? null : "must be between 0 and 1000 milliseconds");

    /** <summary>Whether the terminal reports mouse clicks, drags, and the wheel to termde.</summary> */
    public static readonly Setting<bool> Mouse = new(
        "input.mouse",
        true,
        "Whether the terminal sends mouse clicks, drags, and the wheel to termde. While on, most terminals select text when Shift is held.");

    /** <summary>Whether termde uses the kitty keyboard protocol when the terminal supports it.</summary> */
    public static readonly Setting<bool> KittyKeyboard = new(
        "input.kitty-keyboard",
        true,
        "Whether termde uses the kitty keyboard protocol when the terminal supports it, so chords such as ctrl+shift+s, ctrl+i, and ctrl+enter can be told apart.");

    /** <inheritdoc/> */
    public IEnumerable<SettingDefinition> GetSettings()
    {
        return [EscapeTimeout, Mouse, KittyKeyboard];
    }
}

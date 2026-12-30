/**
* WorkbenchSettings.cs
* Author: Eric Hooks, 2026
* Purpose: The workbench's settings: the style icons are drawn in, plain Unicode by default
* because Nerd Font glyphs need a Nerd Font in the terminal, which termde cannot detect.
*/

using Termde.Core.Themes;
using Termde.Sdk.Configuration;
using Termde.Sdk.Views;

namespace Termde.Core.Views;

/**
* <summary>
* Defines the workbench's settings.
* </summary>
*/
public sealed class WorkbenchSettings : ISettingContributor
{
    /** <summary>The setting's value for <see cref="IconStyle.Unicode"/>.</summary> */
    public const string UnicodeIcons = "unicode";

    /** <summary>The setting's value for <see cref="IconStyle.NerdFont"/>.</summary> */
    public const string NerdFontIcons = "nerd-font";

    /** <summary>The setting's value for <see cref="IconStyle.Ascii"/>.</summary> */
    public const string AsciiIcons = "ascii";

    /** <summary>The colorscheme, by name.</summary> */
    public static readonly Setting<string> ColorschemeSetting = new(
        "workbench.colorscheme",
        ThemeService.DefaultThemeName,
        "The colorscheme: default for the terminal's own colors; default-dark, default-light, or high-contrast; or the name of a file in the colorschemes folder beside config.toml, without .toml. Edit > Colorscheme shows each as you move through them.");

    /** <summary>How icons are drawn.</summary> */
    public static readonly Setting<string> IconStyleSetting = new(
        "workbench.icon-style",
        UnicodeIcons,
        "How icons are drawn: unicode for plain Unicode symbols, which every font has; nerd-font for Nerd Font glyphs, which need a Nerd Font as the terminal's font or its fallback; or ascii for letters.",
        [UnicodeIcons, NerdFontIcons, AsciiIcons]);

    /**
    * <summary>
    * The icon style a value of the setting names.
    * </summary>
    * <param name="value">The setting's value.</param>
    * <returns>The style; Unicode for a value it does not name.</returns>
    */
    public static IconStyle ParseIconStyle(string value)
    {
        return value switch
        {
            NerdFontIcons => IconStyle.NerdFont,
            AsciiIcons => IconStyle.Ascii,
            _ => IconStyle.Unicode,
        };
    }

    /** <inheritdoc/> */
    public IEnumerable<SettingDefinition> GetSettings()
    {
        return [ColorschemeSetting, IconStyleSetting];
    }
}

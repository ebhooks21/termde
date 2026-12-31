/**
* VimOptions.cs
* Author: Eric Hooks, 2026
* Purpose: The options of Vim that :set takes in Vim mode, each with the setting of termde it
* is, so :set ts=2 and :set nonumber do what they do in Vim.
*/
using Termde.Core.Editors;
using Termde.Sdk.Configuration;

namespace Termde.Core.Vim;

/**
* <summary>
* An option of Vim.
* </summary>
* <param name="Name">Its name.</param>
* <param name="Short">Its short name.</param>
* <param name="Setting">The setting it is.</param>
*/
internal sealed record VimOption(string Name, string Short, SettingDefinition Setting)
{
    /** <summary>The option's value for one of the setting's; null when they are the same.</summary> */
    public Func<object, bool>? Read { get; init; }

    /** <summary>The setting's value for one of the option's, from the setting's value now; null when they are the same.</summary> */
    public Func<object, bool, object>? Write { get; init; }
}

/**
* <summary>
* The options there are.
* </summary>
*/
internal static class VimOptions
{
    /** <summary>Every option, by name.</summary> */
    public static IReadOnlyList<VimOption> All { get; } =
    [
        new("autoindent", "ai", EditorSettings.AutoIndentSetting)
        {
            Read = value => !value.Equals(EditorSettings.NoAutoIndent),
            Write = (value, isOn) => !isOn ? EditorSettings.NoAutoIndent : value.Equals(EditorSettings.NoAutoIndent) ? EditorSettings.FullIndent : value,
        },
        new("expandtab", "et", EditorSettings.InsertSpaces),
        new("hlsearch", "hls", VimSettings.HighlightSearch),
        new("ignorecase", "ic", VimSettings.IgnoreCase),

        // Relative numbers show the cursor's line with its own, as both options together do in Vim
        new("number", "nu", EditorSettings.LineNumbersSetting)
        {
            Read = value => !value.Equals(EditorSettings.NoNumbers),
            Write = (value, isOn) => value.Equals(EditorSettings.RelativeNumbers) ? value : isOn ? EditorSettings.AbsoluteNumbers : EditorSettings.NoNumbers,
        },
        new("relativenumber", "rnu", EditorSettings.LineNumbersSetting)
        {
            Read = value => value.Equals(EditorSettings.RelativeNumbers),
            Write = (value, isOn) => isOn ? EditorSettings.RelativeNumbers : value.Equals(EditorSettings.RelativeNumbers) ? EditorSettings.AbsoluteNumbers : value,
        },
        new("scrolloff", "so", EditorSettings.ScrollOff),

        // An indentation level is as wide as a tab
        new("shiftwidth", "sw", EditorSettings.TabSize),
        new("smartcase", "scs", VimSettings.SmartCase),
        new("tabstop", "ts", EditorSettings.TabSize),
        new("wrap", "wrap", EditorSettings.SoftWrap),
    ];

    /**
    * <summary>
    * Finds an option.
    * </summary>
    * <param name="name">Its name, or its short one.</param>
    * <returns>The option; null when there is none.</returns>
    */
    public static VimOption? Find(string name)
    {
        return All.FirstOrDefault(option => option.Name == name || option.Short == name);
    }
}

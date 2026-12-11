/**
* EditorSettings.cs
* Author: Eric Hooks, 2026
* Purpose: The settings of editors (line numbers, soft wrap, the lines kept around the
* cursor, the tab size, whether to indent with spaces, the cursor's shape, and whether the
* mouse uses the primary selection), and the options an editor reads from them.
*/

using Termde.Sdk.Configuration;
using Termde.Sdk.Views;

namespace Termde.Core.Editors;

/**
* <summary>
* How an editor numbers its lines.
* </summary>
*/
public enum LineNumbers
{
    /** <summary>Each line's own number.</summary> */
    Absolute,

    /** <summary>Each line's distance from the cursor's line, which shows its own number, as Vim's 'number' with 'relativenumber'.</summary> */
    Relative,

    /** <summary>No numbers; the gutter keeps its sign column.</summary> */
    Off,
}

/**
* <summary>
* What an editor reads from the settings, at one moment.
* </summary>
* <param name="LineNumbers">How lines are numbered.</param>
* <param name="SoftWrap">Whether lines too long for the editor wrap onto more rows instead of scrolling sideways.</param>
* <param name="ScrollOff">The rows kept above and below the cursor when it moves.</param>
* <param name="TabSize">The cells between tab stops.</param>
* <param name="CursorShape">The cursor's shape.</param>
* <param name="CursorBlinking">Whether the cursor blinks.</param>
* <param name="InsertSpaces">Whether Tab indents with spaces rather than a tab character.</param>
* <param name="IndentSize">The cells of one indentation level: the tab size.</param>
*/
public sealed record EditorOptions(LineNumbers LineNumbers, bool SoftWrap, int ScrollOff, int TabSize, CursorShape CursorShape, bool CursorBlinking, bool InsertSpaces, int IndentSize);

/**
* <summary>
* Defines and contributes the editor settings.
* </summary>
*/
public sealed class EditorSettings : ISettingContributor
{
    /** <summary>The line numbers setting's value for <see cref="Editors.LineNumbers.Absolute"/>.</summary> */
    public const string AbsoluteNumbers = "absolute";

    /** <summary>The line numbers setting's value for <see cref="Editors.LineNumbers.Relative"/>.</summary> */
    public const string RelativeNumbers = "relative";

    /** <summary>The line numbers setting's value for <see cref="Editors.LineNumbers.Off"/>.</summary> */
    public const string NoNumbers = "off";

    /** <summary>The cursor style setting's value for <see cref="CursorShape.Bar"/>.</summary> */
    public const string BarCursor = "bar";

    /** <summary>The cursor style setting's value for <see cref="CursorShape.Block"/>.</summary> */
    public const string BlockCursor = "block";

    /** <summary>The cursor style setting's value for <see cref="CursorShape.Underline"/>.</summary> */
    public const string UnderlineCursor = "underline";

    /** <summary>How lines are numbered.</summary> */
    public static readonly Setting<string> LineNumbersSetting = new(
        "editor.line-numbers",
        AbsoluteNumbers,
        "How the gutter numbers lines: absolute for each line's number, relative for each line's distance from the cursor's line (which shows its own number), or off.",
        value => value is AbsoluteNumbers or RelativeNumbers or NoNumbers ? null : "must be absolute, relative, or off");

    /** <summary>Whether long lines wrap.</summary> */
    public static readonly Setting<bool> SoftWrap = new(
        "editor.soft-wrap",
        false,
        "Whether lines too long for the editor wrap onto more rows, instead of the editor scrolling sideways.");

    /** <summary>The rows kept around the cursor. Vim's 'scrolloff'.</summary> */
    public static readonly Setting<long> ScrollOff = new(
        "editor.scroll-off",
        5,
        "How many rows the editor keeps above and below the cursor when the keyboard moves it, scrolling as needed; at most half the editor's height counts.",
        value => value is >= 0 and <= 100 ? null : "must be between 0 and 100 rows");

    /** <summary>The cells between tab stops. Vim's 'tabstop'.</summary> */
    public static readonly Setting<long> TabSize = new(
        "editor.tab-size",
        4,
        "How many cells apart tab stops are; a file's .editorconfig tab_width, or indent_size, wins.",
        value => value is >= 1 and <= 32 ? null : "must be between 1 and 32 cells");

    /** <summary>The cursor's shape.</summary> */
    public static readonly Setting<string> CursorStyle = new(
        "editor.cursor-style",
        BarCursor,
        "The text cursor's shape: bar, block, or underline.",
        value => value is BarCursor or BlockCursor or UnderlineCursor ? null : "must be bar, block, or underline");

    /** <summary>Whether the cursor blinks.</summary> */
    public static readonly Setting<bool> CursorBlink = new(
        "editor.cursor-blink",
        true,
        "Whether the text cursor blinks.");

    /** <summary>Whether Tab indents with spaces, as many as the tab size, rather than a tab character.</summary> */
    public static readonly Setting<bool> InsertSpaces = new(
        "editor.insert-spaces",
        true,
        "Whether Tab indents with spaces, as many as the tab size, rather than with a tab character.");

    /** <summary>Whether text selected with the mouse goes to the primary selection, which a middle click pastes.</summary> */
    public static readonly Setting<bool> PrimarySelection = new(
        "editor.primary-selection",
        true,
        "Whether text selected with the mouse goes to the primary selection, and a middle click pastes it, as in other X11 and Wayland programs.");

    /** <summary>The keys of every editor setting, to tell when a change affects editors.</summary> */
    public static readonly IReadOnlySet<string> Keys = new HashSet<string>(StringComparer.Ordinal)
    {
        LineNumbersSetting.Key, SoftWrap.Key, ScrollOff.Key, TabSize.Key, CursorStyle.Key, CursorBlink.Key, InsertSpaces.Key, PrimarySelection.Key,
    };

    /**
    * <summary>
    * Reads the options in effect now.
    * </summary>
    * <param name="settings">The settings.</param>
    * <param name="tabWidth">The tab width a file's .editorconfig gives, which wins; null for none.</param>
    * <returns>The options.</returns>
    */
    public static EditorOptions Read(ISettings settings, int? tabWidth = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        LineNumbers numbers = settings.GetValue(LineNumbersSetting) switch
        {
            RelativeNumbers => LineNumbers.Relative,
            NoNumbers => LineNumbers.Off,
            _ => LineNumbers.Absolute,
        };
        CursorShape shape = settings.GetValue(CursorStyle) switch
        {
            BlockCursor => CursorShape.Block,
            UnderlineCursor => CursorShape.Underline,
            _ => CursorShape.Bar,
        };
        int tabSize = tabWidth ?? (int)settings.GetValue(TabSize);
        return new EditorOptions(
            numbers,
            settings.GetValue(SoftWrap),
            (int)settings.GetValue(ScrollOff),
            tabSize,
            shape,
            settings.GetValue(CursorBlink),
            settings.GetValue(InsertSpaces),
            tabSize);
    }

    /** <inheritdoc/> */
    public IEnumerable<SettingDefinition> GetSettings()
    {
        return [LineNumbersSetting, SoftWrap, ScrollOff, TabSize, CursorStyle, CursorBlink, InsertSpaces, PrimarySelection];
    }
}

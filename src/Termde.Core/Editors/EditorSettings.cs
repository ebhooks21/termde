/**
* EditorSettings.cs
* Author: Eric Hooks, 2026
* Purpose: The settings of editors (line numbers, soft wrap, the lines kept around the
* cursor, the tab size, whether to indent with spaces and to follow a file's own indentation,
* how Enter indents, which pairs close themselves, whether matching brackets are marked, the
* cursor's shape, and whether the mouse uses the primary selection), and the options an editor reads from them for a file's type,
* with its .editorconfig and detected indentation.
*/

using Termde.Core.Files;
using Termde.Sdk.Configuration;
using Termde.Sdk.FileTypes;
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
* How Enter indents the new line.
* </summary>
*/
public enum AutoIndent
{
    /** <summary>Not at all: the new line starts at its first column.</summary> */
    None,

    /** <summary>As the line it breaks is indented.</summary> */
    Keep,

    /** <summary>As the line it breaks, one level more after an opening bracket; a closing bracket typed at the start of a line goes back a level.</summary> */
    Brackets,

    /** <summary>As <see cref="Brackets"/>, and by the rules and patterns of the file type's language, such as a level more after a colon in Python.</summary> */
    Full,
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
* <param name="InsertSpaces">Whether indenting inserts spaces rather than tab characters.</param>
* <param name="IndentSize">The cells of one indentation level.</param>
* <param name="AutoIndent">How Enter indents the new line.</param>
* <param name="AutoCloseBrackets">Whether typing an opening bracket adds its closing one.</param>
* <param name="AutoCloseQuotes">Whether typing a quote adds the one that ends it.</param>
* <param name="MatchBrackets">Whether the bracket next to the cursor and its match are marked.</param>
*/
public sealed record EditorOptions(
    LineNumbers LineNumbers,
    bool SoftWrap,
    int ScrollOff,
    int TabSize,
    CursorShape CursorShape,
    bool CursorBlinking,
    bool InsertSpaces,
    int IndentSize,
    AutoIndent AutoIndent,
    bool AutoCloseBrackets,
    bool AutoCloseQuotes,
    bool MatchBrackets);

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

    /** <summary>The auto-indent setting's value for <see cref="Editors.AutoIndent.None"/>.</summary> */
    public const string NoAutoIndent = "none";

    /** <summary>The auto-indent setting's value for <see cref="Editors.AutoIndent.Keep"/>.</summary> */
    public const string KeepIndent = "keep";

    /** <summary>The auto-indent setting's value for <see cref="Editors.AutoIndent.Brackets"/>.</summary> */
    public const string BracketsIndent = "brackets";

    /** <summary>The auto-indent setting's value for <see cref="Editors.AutoIndent.Full"/>.</summary> */
    public const string FullIndent = "full";

    /** <summary>How lines are numbered.</summary> */
    public static readonly Setting<string> LineNumbersSetting = new(
        "editor.line-numbers",
        AbsoluteNumbers,
        "How the gutter numbers lines: absolute for each line's number, relative for each line's distance from the cursor's line (which shows its own number), or off.",
        [AbsoluteNumbers, RelativeNumbers, NoNumbers])
    {
        PerFileType = true,
    };

    /** <summary>Whether long lines wrap.</summary> */
    public static readonly Setting<bool> SoftWrap = new(
        "editor.soft-wrap",
        false,
        "Whether lines too long for the editor wrap onto more rows, instead of the editor scrolling sideways.")
    {
        PerFileType = true,
    };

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
        "How many cells apart tab stops are, and the cells of an indentation level; a file's .editorconfig tab_width, or indent_size, wins.",
        value => value is >= 1 and <= 32 ? null : "must be between 1 and 32 cells")
    {
        PerFileType = true,
    };

    /** <summary>The cursor's shape.</summary> */
    public static readonly Setting<string> CursorStyle = new(
        "editor.cursor-style",
        BarCursor,
        "The text cursor's shape: bar, block, or underline.",
        [BarCursor, BlockCursor, UnderlineCursor]);

    /** <summary>Whether the cursor blinks.</summary> */
    public static readonly Setting<bool> CursorBlink = new(
        "editor.cursor-blink",
        true,
        "Whether the text cursor blinks.");

    /** <summary>Whether indenting inserts spaces, as many as the tab size, rather than a tab character.</summary> */
    public static readonly Setting<bool> InsertSpaces = new(
        "editor.insert-spaces",
        true,
        "Whether Tab and Enter indent with spaces, as many as the tab size, rather than with tab characters; a file's .editorconfig indent_style, or its own indentation, wins.")
    {
        PerFileType = true,
    };

    /** <summary>Whether a file's own indentation wins over the settings. VS Code's editor.detectIndentation.</summary> */
    public static readonly Setting<bool> DetectIndentation = new(
        "editor.detect-indentation",
        true,
        "Whether a file indented with tabs, or with spaces in levels of some size, keeps to it, over editor.insert-spaces and editor.tab-size; .editorconfig wins over both.")
    {
        PerFileType = true,
    };

    /** <summary>How Enter indents the new line. VS Code's editor.autoIndent; Vim's 'autoindent'.</summary> */
    public static readonly Setting<string> AutoIndentSetting = new(
        "editor.auto-indent",
        FullIndent,
        "How Enter indents the new line: none; keep, as the line it breaks; brackets, one level more after an opening bracket, with a closing bracket typed at the start of a line going back a level; or full, that and the rules of the file type's language, such as a level more after a colon in Python.",
        [NoAutoIndent, KeepIndent, BracketsIndent, FullIndent])
    {
        PerFileType = true,
    };

    /** <summary>Whether typing an opening bracket adds the closing one. VS Code's editor.autoClosingBrackets.</summary> */
    public static readonly Setting<bool> AutoCloseBrackets = new(
        "editor.auto-close-brackets",
        true,
        "Whether typing (, [, or { adds the closing bracket after the cursor, before a space, the end of the line, or punctuation; with text selected, it goes around the text.")
    {
        PerFileType = true,
    };

    /** <summary>Whether typing a quote adds the one that ends it. VS Code's editor.autoClosingQuotes.</summary> */
    public static readonly Setting<bool> AutoCloseQuotes = new(
        "editor.auto-close-quotes",
        true,
        "Whether typing a quote (\", ', or `) adds the one that ends it after the cursor, as for brackets, but not right after a letter or digit; with text selected, it goes around the text.")
    {
        PerFileType = true,
    };

    /** <summary>Whether the bracket next to the cursor and its match are marked. VS Code's editor.matchBrackets.</summary> */
    public static readonly Setting<bool> MatchBrackets = new(
        "editor.match-brackets",
        true,
        "Whether the bracket next to the cursor and the one it goes with are marked; brackets in strings and comments are left out.")
    {
        PerFileType = true,
    };

    /** <summary>Whether completions show while typing. VS Code's editor.quickSuggestions.</summary> */
    public static readonly Setting<bool> AutoComplete = new(
        "editor.auto-complete",
        true,
        "Whether completions show while you type, where a language server has some; Ctrl+Space shows them at any time.")
    {
        PerFileType = true,
    };

    /** <summary>Whether Tab shows completions after a word.</summary> */
    public static readonly Setting<bool> TabCompletes = new(
        "editor.tab-completes",
        true,
        "Whether Tab right after a word, or a . before a member's name, shows completions where a language server has some; elsewhere it indents.")
    {
        PerFileType = true,
    };

    /** <summary>Whether Enter accepts the selected completion. VS Code's editor.acceptSuggestionOnEnter.</summary> */
    public static readonly Setting<bool> EnterCompletes = new(
        "editor.enter-completes",
        true,
        "Whether Enter puts the selected completion in the text while they show, as Tab does; when that changes nothing, it starts a new line.")
    {
        PerFileType = true,
    };

    /** <summary>Whether how a call is written shows while it is typed. VS Code's editor.parameterHints.enabled.</summary> */
    public static readonly Setting<bool> AutoSignatures = new(
        "editor.auto-parameters",
        true,
        "Whether the parameters of a call show while you type it, where a language server knows them; Ctrl+K S shows them at any time.")
    {
        PerFileType = true,
    };

    /** <summary>Whether files are laid out as they are saved. VS Code's editor.formatOnSave.</summary> */
    public static readonly Setting<bool> FormatOnSave = new(
        "editor.format-on-save",
        false,
        "Whether saving a file formats it first, where a language server can; it is saved as it is when that takes longer than 2 seconds.")
    {
        PerFileType = true,
    };

    /** <summary>Whether names are colored by what a language server says they are. VS Code's editor.semanticHighlighting.enabled.</summary> */
    public static readonly Setting<bool> SemanticColors = new(
        "editor.semantic-colors",
        true,
        "Whether names in code are colored by what they are, where a language server says so; otherwise only by how they are written.")
    {
        PerFileType = true,
    };

    /** <summary>Whether lines that differ from what version control has are marked. VS Code's scm.diffDecorations.</summary> */
    public static readonly Setting<bool> ChangeMarks = new(
        "editor.change-marks",
        true,
        "Whether the lines changed since they were last staged or committed are marked beside the text.")
    {
        PerFileType = true,
    };

    /** <summary>Whether text selected with the mouse goes to the primary selection, which a middle click pastes.</summary> */
    public static readonly Setting<bool> PrimarySelection = new(
        "editor.primary-selection",
        true,
        "Whether text selected with the mouse goes to the primary selection, and a middle click pastes it, as in other X11 and Wayland programs.");

    /** <summary>The keys of every editor setting, to tell when a change affects editors.</summary> */
    public static readonly IReadOnlySet<string> Keys = new HashSet<string>(StringComparer.Ordinal)
    {
        LineNumbersSetting.Key, SoftWrap.Key, ScrollOff.Key, TabSize.Key, CursorStyle.Key, CursorBlink.Key, InsertSpaces.Key, DetectIndentation.Key,
        AutoIndentSetting.Key, AutoCloseBrackets.Key, AutoCloseQuotes.Key, MatchBrackets.Key, AutoComplete.Key, TabCompletes.Key, EnterCompletes.Key, AutoSignatures.Key, FormatOnSave.Key, SemanticColors.Key, ChangeMarks.Key, PrimarySelection.Key,
    };

    /**
    * <summary>
    * Reads the options in effect now for a file. Its .editorconfig wins for what it says;
    * then, with <see cref="DetectIndentation"/> on, the file's own indentation decides
    * between tabs and spaces and the size of a level of spaces; then the settings for the
    * file's type; then the settings for every file.
    * </summary>
    * <param name="settings">The settings.</param>
    * <param name="fileType">The file's type; null for the settings for every file.</param>
    * <param name="editorConfig">The file's .editorconfig properties; null for none.</param>
    * <param name="detected">How the file's text is indented; null when nothing tells.</param>
    * <returns>The options.</returns>
    */
    public static EditorOptions Read(ISettings settings, FileTypeDefinition? fileType = null, EditorConfigProperties? editorConfig = null, DetectedIndentation? detected = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        LineNumbers numbers = settings.GetValue(LineNumbersSetting, fileType) switch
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
        AutoIndent autoIndent = settings.GetValue(AutoIndentSetting, fileType) switch
        {
            NoAutoIndent => AutoIndent.None,
            KeepIndent => AutoIndent.Keep,
            BracketsIndent => AutoIndent.Brackets,
            _ => AutoIndent.Full,
        };
        int tabSize = editorConfig?.TabWidth ?? (int)settings.GetValue(TabSize, fileType);
        DetectedIndentation? guess = settings.GetValue(DetectIndentation, fileType) ? detected : null;
        bool insertSpaces = (editorConfig?.IndentStyle ?? guess?.Style) switch
        {
            IndentStyle.Tab => false,
            IndentStyle.Space => true,
            _ => settings.GetValue(InsertSpaces, fileType),
        };

        // A level of tabs is a tab, whatever size the file's spaces suggest
        int indentSize = editorConfig?.IndentSize ?? (insertSpaces ? guess?.Size : null) ?? tabSize;
        return new EditorOptions(
            numbers,
            settings.GetValue(SoftWrap, fileType),
            (int)settings.GetValue(ScrollOff),
            tabSize,
            shape,
            settings.GetValue(CursorBlink),
            insertSpaces,
            indentSize,
            autoIndent,
            settings.GetValue(AutoCloseBrackets, fileType),
            settings.GetValue(AutoCloseQuotes, fileType),
            settings.GetValue(MatchBrackets, fileType));
    }

    /** <inheritdoc/> */
    public IEnumerable<SettingDefinition> GetSettings()
    {
        return [LineNumbersSetting, SoftWrap, ScrollOff, TabSize, CursorStyle, CursorBlink, InsertSpaces, DetectIndentation, AutoIndentSetting, AutoCloseBrackets, AutoCloseQuotes, MatchBrackets, AutoComplete, TabCompletes, EnterCompletes, AutoSignatures, FormatOnSave, SemanticColors, ChangeMarks, PrimarySelection];
    }
}

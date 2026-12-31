/**
* ColorschemeReader.cs
* Author: Eric Hooks, 2026
* Purpose: Reads one colorscheme file: what it is called and extends, its palette, the styles
* of theme tokens and of syntax scopes, and the 16 terminal colors, describing each problem
* with its line. Colors stay as written until the schemes it extends are known, since their
* palettes count too.
*/

using System.Globalization;
using System.Text.RegularExpressions;
using Tomlyn.Model;
using Tomlyn.Serialization;
using Termde.Core.Configuration;
using Termde.Core.Syntax;
using Termde.Sdk.Notifications;
using Termde.Sdk.Themes;

namespace Termde.Core.Themes;

/**
* <summary>
* A color as a colorscheme file writes it: a name of the palette, or a color.
* </summary>
* <param name="Text">The text, such as "blue" or "#61afef".</param>
* <param name="Location">Where it is, for messages.</param>
*/
internal sealed record ColorschemeColor(string Text, string Location);

/**
* <summary>
* A style as a colorscheme file writes it.
* </summary>
* <param name="Foreground">Its foreground; null when it sets none.</param>
* <param name="Background">Its background; null when it sets none.</param>
* <param name="UnderlineColor">Its underline's color; null when it sets none.</param>
* <param name="Attributes">Its attributes, with no colors.</param>
*/
internal sealed record ColorschemeStyle(ColorschemeColor? Foreground, ColorschemeColor? Background, ColorschemeColor? UnderlineColor, ThemeStyle Attributes)
{
    /** <summary>A style that sets nothing.</summary> */
    public static ColorschemeStyle Empty { get; } = new(null, null, null, ThemeStyle.Empty);
}

/**
* <summary>
* What a colorscheme file contains.
* </summary>
*/
internal sealed record ColorschemeFile
{
    /** <summary>False when the file is not valid TOML: nothing in it applies.</summary> */
    public required bool IsValid { get; init; }

    /** <summary>What it calls itself (<c>meta.name</c>); null when it does not say.</summary> */
    public string? Title { get; init; }

    /** <summary>The scheme it extends (<c>meta.extends</c>), with where it says so; null for none.</summary> */
    public ColorschemeColor? Extends { get; init; }

    /** <summary>The palette: colors by the names the file gives them.</summary> */
    public required IReadOnlyDictionary<string, ThemeColor> Palette { get; init; }

    /** <summary>The styles, by theme token; those of syntax scopes under <c>syntax.</c>.</summary> */
    public required IReadOnlyDictionary<string, ColorschemeStyle> Styles { get; init; }

    /** <summary>The terminal's 16 colors, by number.</summary> */
    public required IReadOnlyDictionary<int, ColorschemeColor> AnsiColors { get; init; }

    /** <summary>The problems found, in the order of the file.</summary> */
    public required IReadOnlyList<ConfigurationProblem> Problems { get; init; }
}

/**
* <summary>
* Reads colorscheme files.
* </summary>
*/
internal static partial class ColorschemeReader
{
    /** <summary>The names of the terminal's 16 colors, in the order of their numbers.</summary> */
    public static readonly string[] AnsiNames =
    [
        "black", "red", "green", "yellow", "blue", "magenta", "cyan", "white",
        "bright-black", "bright-red", "bright-green", "bright-yellow", "bright-blue", "bright-magenta", "bright-cyan", "bright-white",
    ];

    /** <summary>The tables of a file.</summary> */
    private static readonly string[] Tables = ["meta", "palette", "ui", "syntax", "ansi"];

    /** <summary>The keys of the <c>[meta]</c> table.</summary> */
    private static readonly string[] MetaKeys = ["name", "extends"];

    /** <summary>The keys of a style.</summary> */
    private static readonly string[] StyleKeys = ["fg", "bg", "bold", "dim", "italic", "underline", "underline-color", "strikethrough", "reverse"];

    /** <summary>The first parts of TextMate's scope names, which grammars agree on.</summary> */
    private static readonly string[] ScopeRoots =
    [
        "comment", "constant", "entity", "invalid", "keyword", "markup", "meta", "punctuation", "source", "storage", "string", "support", "text", "variable",
    ];

    /**
    * <summary>
    * Reads a colorscheme file's text.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="location">The file as messages name it.</param>
    * <param name="tokens">The names of the theme tokens defined, which <c>[ui]</c> is checked against.</param>
    * <returns>What it contains, and the problems found.</returns>
    */
    public static ColorschemeFile Read(string text, string location, IReadOnlyCollection<string> tokens)
    {
        List<ConfigurationProblem> problems = [];
        bool isValid = ConfigurationReader.TryParse(text, location, problems, out TomlTable model, out TomlMetadataStore positions);
        FileReader reader = new(location, tokens, positions, problems);
        if (isValid)
        {
            reader.Read(model);
        }

        return new ColorschemeFile
        {
            IsValid = isValid,
            Title = reader.Title,
            Extends = reader.Extends,
            Palette = reader.Palette,
            Styles = reader.Styles,
            AnsiColors = reader.AnsiColors,
            Problems = problems,
        };
    }

    /**
    * <summary>
    * The start of a TextMate scope's name, which grammars write in any case, some with signs
    * such as "source.c++".
    * </summary>
    * <returns>The pattern.</returns>
    */
    [GeneratedRegex(@"^[A-Za-z0-9_+#-]+(\.[A-Za-z0-9_+#-]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex ScopePattern();

    /**
    * <summary>
    * Reads one parsed file, collecting what it sets and the problems.
    * </summary>
    * <param name="location">The file as messages name it.</param>
    * <param name="tokens">The names of the theme tokens defined.</param>
    * <param name="positions">The source positions of the file's keys.</param>
    * <param name="problems">Where problems go.</param>
    */
    private sealed class FileReader(string location, IReadOnlyCollection<string> tokens, TomlMetadataStore positions, List<ConfigurationProblem> problems)
    {
        /** <summary>The file's name for itself.</summary> */
        public string? Title { get; private set; }

        /** <summary>The scheme it extends.</summary> */
        public ColorschemeColor? Extends { get; private set; }

        /** <summary>The palette.</summary> */
        public Dictionary<string, ThemeColor> Palette { get; } = new(StringComparer.Ordinal);

        /** <summary>The styles, by theme token.</summary> */
        public Dictionary<string, ColorschemeStyle> Styles { get; } = new(StringComparer.Ordinal);

        /** <summary>The terminal's colors, by number.</summary> */
        public Dictionary<int, ColorschemeColor> AnsiColors { get; } = [];

        /**
        * <summary>
        * Reads the file's tables.
        * </summary>
        * <param name="file">The file's top table.</param>
        */
        public void Read(TomlTable file)
        {
            foreach (KeyValuePair<string, object> entry in file)
            {
                string where = At(file, entry.Key);
                if (!Tables.Contains(entry.Key, StringComparer.Ordinal))
                {
                    Unknown(where, $"A colorscheme has no {(entry.Value is TomlTable ? "table" : "key")} {entry.Key}", entry.Key, Tables, "its tables are [meta], [palette], [ui], [syntax], and [ansi]");
                }
                else if (entry.Value is not TomlTable table)
                {
                    Add(NotificationSeverity.Error, where, $"{entry.Key} must be a table, written as [{entry.Key}], not {ConfigurationReader.Describe(entry.Value)}.");
                }
                else
                {
                    switch (entry.Key)
                    {
                        case "meta":
                            ReadMeta(table);
                            break;
                        case "palette":
                            ReadPalette(table);
                            break;
                        case "ansi":
                            ReadAnsiColors(table);
                            break;
                        default:
                            ReadStyles(table, string.Empty, entry.Key == "syntax");
                            break;
                    }
                }
            }
        }

        /**
        * <summary>
        * Reads what the file is called and extends.
        * </summary>
        * <param name="table">The <c>[meta]</c> table.</param>
        */
        private void ReadMeta(TomlTable table)
        {
            foreach (KeyValuePair<string, object> entry in table)
            {
                string where = At(table, entry.Key);
                if (!MetaKeys.Contains(entry.Key, StringComparer.Ordinal))
                {
                    Unknown(where, $"[meta] has no key {entry.Key}", entry.Key, MetaKeys, "its keys are name and extends");
                }
                else if (entry.Value is not string text || string.IsNullOrWhiteSpace(text))
                {
                    Add(NotificationSeverity.Error, where, $"meta.{entry.Key} must be text in quotes, not {ConfigurationReader.Describe(entry.Value)}; it was ignored.");
                }
                else if (entry.Key == "name")
                {
                    Title = text.Trim();
                }
                else
                {
                    Extends = new ColorschemeColor(text.Trim(), where);
                }
            }
        }

        /**
        * <summary>
        * Reads the palette's colors.
        * </summary>
        * <param name="table">The <c>[palette]</c> table.</param>
        */
        private void ReadPalette(TomlTable table)
        {
            foreach (KeyValuePair<string, object> entry in table)
            {
                if (entry.Value is string text && ThemeColor.TryParse(text, out ThemeColor color))
                {
                    Palette[entry.Key] = color;
                }
                else
                {
                    Add(NotificationSeverity.Error, At(table, entry.Key), $"The palette's {entry.Key} must be a color in quotes, such as \"#61afef\", \"color75\", or \"bright-blue\", not {ConfigurationReader.Describe(entry.Value)}; it was ignored.");
                }
            }
        }

        /**
        * <summary>
        * Reads the terminal's 16 colors.
        * </summary>
        * <param name="table">The <c>[ansi]</c> table.</param>
        */
        private void ReadAnsiColors(TomlTable table)
        {
            foreach (KeyValuePair<string, object> entry in table)
            {
                string where = At(table, entry.Key);
                int number = Array.IndexOf(AnsiNames, entry.Key);
                if (number < 0)
                {
                    Unknown(where, $"[ansi] has no color {entry.Key}", entry.Key, AnsiNames, "its colors are black, red, green, yellow, blue, magenta, cyan, and white, and the same with bright- before them");
                }
                else if (ReadColor(entry.Value, where, $"ansi.{entry.Key}") is { } color)
                {
                    AnsiColors[number] = color;
                }
            }
        }

        /**
        * <summary>
        * Reads a table of styles. A name with dots may be written in quotes, as one key, or as
        * tables within tables, as TOML reads it without quotes or in a header such as
        * <c>[ui.statusbar]</c>: a table is a style, and the tables in it are the styles of the
        * names that extend its name.
        * </summary>
        * <param name="table">The table.</param>
        * <param name="name">The name of the token or scope it is the table of; empty for <c>[ui]</c> or <c>[syntax]</c> itself.</param>
        * <param name="isSyntax">Whether the names are scopes, not tokens.</param>
        */
        private void ReadStyles(TomlTable table, string name, bool isSyntax)
        {
            ColorschemeStyle style = ColorschemeStyle.Empty;
            bool isStyle = table.Count == 0;
            foreach (KeyValuePair<string, object> entry in table)
            {
                string where = At(table, entry.Key);
                string full = name.Length == 0 ? entry.Key : $"{name}.{entry.Key}";
                if (entry.Value is TomlTable inner)
                {
                    if (CheckName(full, where, isSyntax, inner))
                    {
                        ReadStyles(inner, full, isSyntax);
                    }
                }
                else if (name.Length == 0)
                {
                    Add(NotificationSeverity.Error, where, $"The style of {full} must be a table, such as {{ fg = \"blue\", bold = true }}, not {ConfigurationReader.Describe(entry.Value)}; it was ignored.");
                }
                else
                {
                    isStyle = true;
                    style = ReadStyleKey(style, name, entry, where);
                }
            }

            if (name.Length > 0 && isStyle)
            {
                Styles[isSyntax ? SyntaxStyles.Prefix + name : name] = style;
            }
        }

        /**
        * <summary>
        * Checks the name of a token or scope. An unknown token is reported and kept, since an
        * extension that is not loaded may define it; what cannot be a name is refused.
        * </summary>
        * <param name="name">The name.</param>
        * <param name="where">Where it is.</param>
        * <param name="isSyntax">Whether it is a scope.</param>
        * <param name="style">Its table; one that holds only tables names no style of its own, so its name is not checked against the tokens.</param>
        * <returns>False when it cannot be a name.</returns>
        */
        private bool CheckName(string name, string where, bool isSyntax, TomlTable style)
        {
            if (isSyntax)
            {
                if (!ScopePattern().IsMatch(name))
                {
                    Add(NotificationSeverity.Error, where, $"'{name}' is not the start of a scope, such as keyword.control; it was ignored.");
                    return false;
                }

                string root = name.Split('.')[0];
                if (!name.Contains('.') && !ScopeRoots.Contains(root, StringComparer.Ordinal) && ConfigurationReader.FindClosest(root, ScopeRoots) is { } closestRoot)
                {
                    Add(NotificationSeverity.Warning, where, $"No scope starts with {root}; did you mean {closestRoot}?");
                }

                return true;
            }

            if (!ThemeToken.IsValidName(name))
            {
                Add(NotificationSeverity.Error, where, $"'{name}' is not a theme token's name, such as statusbar.mode; it was ignored.");
                return false;
            }

            if (style.Any(entry => entry.Value is not TomlTable) && !tokens.Contains(name))
            {
                string? closest = ConfigurationReader.FindClosest(name, tokens);
                Add(NotificationSeverity.Warning, where, closest is null ? $"There is no theme token {name}." : $"There is no theme token {name}; did you mean {closest}?");
            }

            return true;
        }

        /**
        * <summary>
        * Reads one key of a style.
        * </summary>
        * <param name="style">The style so far.</param>
        * <param name="name">The token or scope, for messages.</param>
        * <param name="entry">The key and its value.</param>
        * <param name="where">Where it is.</param>
        * <returns>The style with it; as it was when the key or its value is wrong.</returns>
        */
        private ColorschemeStyle ReadStyleKey(ColorschemeStyle style, string name, KeyValuePair<string, object> entry, string where)
        {
            string key = entry.Key;
            if (!StyleKeys.Contains(key, StringComparer.Ordinal))
            {
                Unknown(where, $"A style has no key {key}", key, StyleKeys, "its keys are fg, bg, bold, dim, italic, underline, underline-color, strikethrough, and reverse");
                return style;
            }

            if (key is "fg" or "bg" or "underline-color")
            {
                return ReadColor(entry.Value, where, $"{name}'s {key}") is not { } color ? style : key switch
                {
                    "fg" => style with { Foreground = color },
                    "bg" => style with { Background = color },
                    _ => style with { UnderlineColor = color },
                };
            }

            if (entry.Value is not bool on)
            {
                Add(NotificationSeverity.Error, where, $"{name}'s {key} must be true or false, not {ConfigurationReader.Describe(entry.Value)}; it was ignored.");
                return style;
            }

            ThemeStyle attributes = style.Attributes;
            return style with
            {
                Attributes = key switch
                {
                    "bold" => attributes with { Bold = on },
                    "dim" => attributes with { Dim = on },
                    "italic" => attributes with { Italic = on },
                    "underline" => attributes with { Underline = on },
                    "strikethrough" => attributes with { Strikethrough = on },
                    _ => attributes with { Reverse = on },
                },
            };
        }

        /**
        * <summary>
        * Reads a color as written.
        * </summary>
        * <param name="value">The value.</param>
        * <param name="where">Where it is.</param>
        * <param name="what">What it colors, for messages.</param>
        * <returns>The color; null when it is not text.</returns>
        */
        private ColorschemeColor? ReadColor(object value, string where, string what)
        {
            if (value is string text)
            {
                return new ColorschemeColor(text, where);
            }

            Add(NotificationSeverity.Error, where, $"{what} must be a color in quotes, such as \"blue\" or \"#61afef\", not {ConfigurationReader.Describe(value)}; it was ignored.");
            return null;
        }

        /**
        * <summary>
        * Reports a key that means nothing, naming the one meant when one is close, or else
        * those there are.
        * </summary>
        * <param name="where">Where it is.</param>
        * <param name="what">What is wrong, without a period.</param>
        * <param name="name">The key.</param>
        * <param name="known">The keys there are.</param>
        * <param name="list">The sentence part that lists them.</param>
        */
        private void Unknown(string where, string what, string name, string[] known, string list)
        {
            string? closest = ConfigurationReader.FindClosest(name, known);
            Add(NotificationSeverity.Warning, where, closest is null ? $"{what}; {list}." : $"{what}; did you mean {closest}?");
        }

        /**
        * <summary>
        * Names the place of a key.
        * </summary>
        * <param name="table">The table it is in.</param>
        * <param name="key">The key.</param>
        * <returns>The file, with the line when known.</returns>
        */
        private string At(TomlTable table, string key)
        {
            return ConfigurationReader.LineOf(positions, table, key) is { } line
                ? string.Create(CultureInfo.InvariantCulture, $"{location} line {line}")
                : location;
        }

        /**
        * <summary>
        * Adds a problem.
        * </summary>
        * <param name="severity">Its severity.</param>
        * <param name="where">Where it is.</param>
        * <param name="message">What is wrong.</param>
        */
        private void Add(NotificationSeverity severity, string where, string message)
        {
            problems.Add(new ConfigurationProblem(severity, where, message));
        }
    }
}

/**
* EditorConfig.cs
* Author: Eric Hooks, 2026
* Purpose: Reads .editorconfig files (https://editorconfig.org): from a file's folder up to
* one marked root, sections whose globs match the file give its properties, nearer files and
* later sections winning. termde applies indentation, line endings, charset, trailing
* whitespace, and the final line break.
*/

using Termde.Sdk.Text;

namespace Termde.Core.Files;

/**
* <summary>
* How a file is indented.
* </summary>
*/
public enum IndentStyle
{
    /** <summary>With spaces.</summary> */
    Space,

    /** <summary>With tabs.</summary> */
    Tab,
}

/**
* <summary>
* The .editorconfig properties of one file. Values the file's sections do not set, or set
* to something termde does not understand, are null.
* </summary>
*/
public sealed class EditorConfigProperties
{
    /**
    * <summary>
    * Creates the properties.
    * </summary>
    * <param name="values">Every property, keys and known values in lowercase.</param>
    */
    internal EditorConfigProperties(IReadOnlyDictionary<string, string> values)
    {
        Values = values;
    }

    /** <summary>No properties, for files without .editorconfig, or when it is turned off.</summary> */
    public static EditorConfigProperties Empty { get; } = new(new Dictionary<string, string>());

    /** <summary>Every property that applies, including those termde does not use.</summary> */
    public IReadOnlyDictionary<string, string> Values { get; }

    /** <summary>indent_style: tabs or spaces.</summary> */
    public IndentStyle? IndentStyle => Get("indent_style") switch
    {
        "tab" => Files.IndentStyle.Tab,
        "space" => Files.IndentStyle.Space,
        _ => null,
    };

    /** <summary>indent_size: the columns of one indentation level; with "tab", the tab width.</summary> */
    public int? IndentSize => Get("indent_size") == "tab" ? TabWidth : GetPositive("indent_size");

    /** <summary>tab_width: the columns a tab takes; indent_size when not set.</summary> */
    public int? TabWidth => GetPositive("tab_width");

    /** <summary>end_of_line: the line ending to save with.</summary> */
    public LineEnding? EndOfLine => Get("end_of_line") switch
    {
        "lf" => LineEnding.Lf,
        "crlf" => LineEnding.CrLf,
        "cr" => LineEnding.Cr,
        _ => null,
    };

    /** <summary>charset: the encoding to read files without a byte order mark in, and to save in.</summary> */
    public FileEncoding? Charset => FileEncoding.TryParse(Get("charset"), out FileEncoding? encoding) ? encoding : null;

    /** <summary>trim_trailing_whitespace: whether saving removes spaces and tabs at the ends of lines.</summary> */
    public bool? TrimTrailingWhitespace => GetBoolean("trim_trailing_whitespace");

    /** <summary>insert_final_newline: whether saving ends the text with a line break (false leaves the text as it is).</summary> */
    public bool? InsertFinalNewline => GetBoolean("insert_final_newline");

    /**
    * <summary>
    * Gets a property's value.
    * </summary>
    * <param name="key">The key.</param>
    * <returns>The value, or null.</returns>
    */
    private string? Get(string key)
    {
        return Values.TryGetValue(key, out string? value) ? value : null;
    }

    /**
    * <summary>
    * Gets a property that is a positive whole number.
    * </summary>
    * <param name="key">The key.</param>
    * <returns>The number, or null.</returns>
    */
    private int? GetPositive(string key)
    {
        return int.TryParse(Get(key), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int value) && value > 0 ? value : null;
    }

    /**
    * <summary>
    * Gets a property that is true or false.
    * </summary>
    * <param name="key">The key.</param>
    * <returns>The value, or null.</returns>
    */
    private bool? GetBoolean(string key)
    {
        return Get(key) switch
        {
            "true" => true,
            "false" => false,
            _ => null,
        };
    }
}

/**
* <summary>
* Finds the .editorconfig properties of files.
* </summary>
*/
public static class EditorConfig
{
    /** <summary>The name of EditorConfig files.</summary> */
    public const string FileName = ".editorconfig";

    /** <summary>The properties whose values are not case-sensitive, kept in lowercase.</summary> */
    private static readonly HashSet<string> KnownProperties =
    [
        "indent_style", "indent_size", "tab_width", "end_of_line", "charset", "trim_trailing_whitespace", "insert_final_newline", "max_line_length",
    ];

    /**
    * <summary>
    * Finds a file's properties: reads every .editorconfig from the file's folder up to the
    * first marked root = true, and applies the sections that match the file, the farthest
    * file first, so nearer files and later sections win. A value of "unset" removes a
    * property. .editorconfig files that cannot be read are skipped.
    * </summary>
    * <param name="path">The file, which need not exist yet.</param>
    * <returns>The properties.</returns>
    */
    public static EditorConfigProperties Resolve(string path)
    {
        string file = Path.GetFullPath(path);
        List<(string Folder, EditorConfigDocument Document)> found = [];
        for (string? folder = Path.GetDirectoryName(file); folder is not null; folder = Path.GetDirectoryName(folder))
        {
            if (Read(Path.Combine(folder, FileName)) is { } document)
            {
                found.Add((folder, document));
                if (document.Root)
                {
                    break;
                }
            }
        }

        Dictionary<string, string> values = new(StringComparer.Ordinal);
        for (int index = found.Count - 1; index >= 0; index--)
        {
            (string folder, EditorConfigDocument document) = found[index];
            string relative = Path.GetRelativePath(folder, file).Replace(Path.DirectorySeparatorChar, '/');
            foreach (EditorConfigSection section in document.Sections.Where(section => section.Glob.IsMatch(relative)))
            {
                foreach ((string key, string value) in section.Properties)
                {
                    values[key] = value;
                }
            }
        }

        return Complete(values);
    }

    /**
    * <summary>
    * Reads the text of an .editorconfig file: a preamble that may say root = true, then
    * sections named by globs in brackets, each with key = value lines. Lines starting with
    * "#" or ";" are comments; keys, and the values of known properties, are not case-sensitive.
    * </summary>
    * <param name="text">The file's text.</param>
    * <returns>The file's root mark and sections.</returns>
    */
    internal static EditorConfigDocument Parse(string text)
    {
        bool root = false;
        List<EditorConfigSection> sections = [];
        List<KeyValuePair<string, string>>? properties = null;
        foreach (string rawLine in text.Split('\n'))
        {
            string line = rawLine.Trim();
            if (line.Length == 0 || line[0] is '#' or ';')
            {
                continue;
            }

            if (line[0] == '[' && line[^1] == ']')
            {
                properties = [];
                sections.Add(new EditorConfigSection(EditorConfigGlob.Parse(line[1..^1]), properties));
                continue;
            }

            int equals = line.IndexOf('=', StringComparison.Ordinal);
            if (equals <= 0)
            {
                continue;
            }

            string key = line[..equals].Trim().ToLowerInvariant();
            string value = line[(equals + 1)..].Trim();
            if (properties is null)
            {
                root |= key == "root" && value.Equals("true", StringComparison.OrdinalIgnoreCase);
            }
            else
            {
                properties.Add(new KeyValuePair<string, string>(key, KnownProperties.Contains(key) ? value.ToLowerInvariant() : value));
            }
        }

        return new EditorConfigDocument(root, sections);
    }

    /**
    * <summary>
    * Removes unset properties and fills in the indentation ones the specification derives:
    * tab indentation indents by a tab, a tab width defaults to the indent size, and an indent
    * size of "tab" is the tab width.
    * </summary>
    * <param name="values">The properties found.</param>
    * <returns>The properties.</returns>
    */
    private static EditorConfigProperties Complete(Dictionary<string, string> values)
    {
        foreach (string key in values.Where(pair => pair.Value.Equals("unset", StringComparison.OrdinalIgnoreCase)).Select(pair => pair.Key).ToList())
        {
            values.Remove(key);
        }

        if (values.GetValueOrDefault("indent_style") == "tab" && !values.ContainsKey("indent_size"))
        {
            values["indent_size"] = "tab";
        }

        if (values.TryGetValue("indent_size", out string? size) && size != "tab" && !values.ContainsKey("tab_width"))
        {
            values["tab_width"] = size;
        }

        if (values.GetValueOrDefault("indent_size") == "tab" && values.TryGetValue("tab_width", out string? width))
        {
            values["indent_size"] = width;
        }

        return new EditorConfigProperties(values);
    }

    /**
    * <summary>
    * Reads an .editorconfig file if there is one.
    * </summary>
    * <param name="path">The file.</param>
    * <returns>The file's contents, or null when it does not exist or cannot be read.</returns>
    */
    private static EditorConfigDocument? Read(string path)
    {
        try
        {
            return File.Exists(path) ? Parse(File.ReadAllText(path)) : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}

/**
* <summary>
* The contents of one .editorconfig file.
* </summary>
* <param name="Root">Whether it is marked root = true, so files above it are not read.</param>
* <param name="Sections">The sections, in order.</param>
*/
internal sealed record EditorConfigDocument(bool Root, IReadOnlyList<EditorConfigSection> Sections);

/**
* <summary>
* One section of an .editorconfig file.
* </summary>
* <param name="Glob">The files it applies to.</param>
* <param name="Properties">Its properties, in order.</param>
*/
internal sealed record EditorConfigSection(EditorConfigGlob Glob, IReadOnlyList<KeyValuePair<string, string>> Properties);

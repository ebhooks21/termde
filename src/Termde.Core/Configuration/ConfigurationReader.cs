/**
* ConfigurationReader.cs
* Author: Eric Hooks, 2026
* Purpose: Reads a TOML configuration file into setting values, for every file and for file
* types, file associations, and key bindings, checking every value against the registered
* settings and file types and describing each problem with its line.
*/

using System.Globalization;
using Termde.Core.FileTypes;
using Termde.Core.LanguageServers;
using Termde.Sdk.Commands;
using Termde.Sdk.Configuration;
using Termde.Sdk.FileTypes;
using Termde.Sdk.Keymaps;
using Termde.Sdk.LanguageServers;
using Termde.Sdk.Notifications;
using Tomlyn;
using Tomlyn.Model;
using Tomlyn.Parsing;
using Tomlyn.Serialization;
using Tomlyn.Syntax;

namespace Termde.Core.Configuration;

/**
* <summary>
* A problem in a configuration file.
* </summary>
* <param name="Severity">Error: something was ignored. Warning: something may not work as meant. Information: worth knowing.</param>
* <param name="Location">Where: the file, with the line (and column) when known, such as "~/.config/termde/config.toml line 3".</param>
* <param name="Message">What is wrong.</param>
*/
public sealed record ConfigurationProblem(NotificationSeverity Severity, string Location, string Message)
{
    /**
    * <summary>
    * Formats the problem as one line, such as "error: config.toml line 3: ...".
    * </summary>
    * <returns>The line.</returns>
    */
    public override string ToString()
    {
        string severity = Severity switch
        {
            NotificationSeverity.Error => "error",
            NotificationSeverity.Warning => "warning",
            _ => "info",
        };
        return $"{severity}: {Location}: {Message}";
    }
}

/**
* <summary>
* What a configuration file contains.
* </summary>
* <param name="IsValid">False when the file is not valid TOML: nothing in it applies.</param>
* <param name="Values">The accepted setting values by key, converted to their settings' types.</param>
* <param name="Bindings">The key bindings, in order, each with its line as its origin.</param>
* <param name="Problems">The problems found, in the order of the file.</param>
*/
public sealed record ConfigurationFileContents(
    bool IsValid,
    IReadOnlyDictionary<string, object> Values,
    IReadOnlyList<KeyBindingDefinition> Bindings,
    IReadOnlyList<ConfigurationProblem> Problems)
{
    /** <summary>The contents of a file that does not exist: nothing set, nothing wrong.</summary> */
    public static ConfigurationFileContents Empty { get; } = new(true, new Dictionary<string, object>(), [], []);

    /** <summary>The accepted values for file types, by the type's id, then by setting key, from <c>[file-types.&lt;id&gt;]</c>.</summary> */
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, object>> FileTypeValues { get; init; } = new Dictionary<string, IReadOnlyDictionary<string, object>>();

    /** <summary>The file associations of <c>[files.associations]</c>, in the order of the file.</summary> */
    public IReadOnlyList<FileAssociation> Associations { get; init; } = [];

    /** <summary>What the file says of language servers, in <c>[language-servers.&lt;id&gt;]</c>, in its order.</summary> */
    public IReadOnlyList<LanguageServerConfiguration> LanguageServers { get; init; } = [];
}

/**
* <summary>
* Reads configuration files. The file is checked as TOML first (syntax, keys defined twice),
* then each key: a registered setting, the key bindings (keys.bindings), the file associations
* (files.associations), the settings for file types (file-types), the language servers
* (language-servers), or a table of them.
* </summary>
*/
public static class ConfigurationReader
{
    /** <summary>The key of the key binding list.</summary> */
    public const string BindingsKey = "keys.bindings";

    /** <summary>The key of the file associations' table, of patterns and the file types of the files they match.</summary> */
    public const string AssociationsKey = "files.associations";

    /** <summary>The key of the table of settings for file types, one table for each type's id.</summary> */
    public const string FileTypesKey = "file-types";

    /** <summary>The key of the table of language servers, one table for each server's id.</summary> */
    public const string LanguageServersKey = "language-servers";

    /** <summary>The fields of a key binding.</summary> */
    private static readonly string[] BindingFields = ["keys", "command", "when", "args"];

    /**
    * <summary>
    * Reads a configuration file's text.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="location">The file as messages name it, such as "~/.config/termde/config.toml".</param>
    * <param name="settings">The registered settings.</param>
    * <param name="fileTypes">The file types known, which file associations and the settings for file types are checked against; null not to check them.</param>
    * <returns>The values, key bindings, and problems.</returns>
    */
    public static ConfigurationFileContents Read(string text, string location, ISettings settings, IFileTypes? fileTypes = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(location);
        ArgumentNullException.ThrowIfNull(settings);

        List<ConfigurationProblem> problems = [];
        if (!TryParse(text, location, problems, out TomlTable model, out TomlMetadataStore positions))
        {
            return new ConfigurationFileContents(false, new Dictionary<string, object>(), [], problems);
        }

        FileReader reader = new(location, settings, fileTypes, positions, problems);
        reader.ReadTable(model, string.Empty, null);
        return new ConfigurationFileContents(true, reader.Values, reader.Bindings, problems)
        {
            FileTypeValues = reader.FileTypeValues.ToDictionary(type => type.Key, type => (IReadOnlyDictionary<string, object>)type.Value, StringComparer.Ordinal),
            Associations = reader.Associations,
            LanguageServers = reader.LanguageServers,
        };
    }

    /**
    * <summary>
    * Parses a TOML file's text into a table, with the position of every key. Syntax errors
    * and keys defined twice are added to the problems with their lines and columns.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="location">The file as messages name it.</param>
    * <param name="problems">Where the problems found go.</param>
    * <param name="model">The file's top table; empty when it is not valid TOML.</param>
    * <param name="positions">The positions of its keys, for <see cref="LineOf"/>.</param>
    * <returns>False when the file is not valid TOML: nothing in it may apply.</returns>
    */
    internal static bool TryParse(string text, string location, List<ConfigurationProblem> problems, out TomlTable model, out TomlMetadataStore positions)
    {
        model = [];
        positions = new TomlMetadataStore();
        DocumentSyntax syntax = SyntaxParser.Parse(text, location, true);
        foreach (DiagnosticMessage message in syntax.Diagnostics)
        {
            NotificationSeverity severity = message.Kind == DiagnosticMessageKind.Error ? NotificationSeverity.Error : NotificationSeverity.Warning;
            string where = $"{location} line {message.Span.Start.Line + 1}, column {message.Span.Start.Column + 1}";
            problems.Add(new ConfigurationProblem(severity, where, Sentence(message.Message)));
        }

        if (syntax.HasErrors)
        {
            return false;
        }

        try
        {
            model = TomlSerializer.Deserialize<TomlTable>(text, new TomlSerializerOptions { MetadataStore = positions, SourceName = location }) ?? [];
            return true;
        }
        catch (TomlException exception)
        {
            string where = exception.Line is { } line ? $"{location} line {line}" : location;
            problems.Add(new ConfigurationProblem(NotificationSeverity.Error, where, Sentence(exception.Message)));
            return false;
        }
    }

    /**
    * <summary>
    * Finds the line of a key in a table parsed by <see cref="TryParse"/>.
    * </summary>
    * <param name="positions">The positions of the file's keys.</param>
    * <param name="table">The table.</param>
    * <param name="key">The key.</param>
    * <returns>The 1-based line, or null when unknown.</returns>
    */
    internal static int? LineOf(TomlMetadataStore positions, TomlTable table, string key)
    {
        return positions.TryGetProperties(table, out TomlPropertiesMetadata? properties)
            && properties is not null
            && properties.TryGetProperty(key, out TomlPropertyMetadata? property)
            && property is not null
            ? property.Span.Start.Line + 1
            : null;
    }

    /**
    * <summary>
    * Describes a TOML value for a message: text in quotes, numbers and booleans as written,
    * and "a table", "an array", or "a date" for the rest.
    * </summary>
    * <param name="value">The value.</param>
    * <returns>The description.</returns>
    */
    internal static string Describe(object? value)
    {
        return value switch
        {
            string text => $"\"{text}\"",
            bool flag => flag ? "true" : "false",
            long number => number.ToString(CultureInfo.InvariantCulture),
            double number => number.ToString(CultureInfo.InvariantCulture),
            TomlTable => "a table",
            TomlArray or TomlTableArray => "an array",
            TomlDateTime => "a date",
            null => "nothing",
            _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty,
        };
    }

    /**
    * <summary>
    * Finds the candidate closest to a misspelled name, if it is close enough to be meant.
    * </summary>
    * <param name="name">The name as written.</param>
    * <param name="candidates">The names that exist.</param>
    * <returns>The closest candidate, or null.</returns>
    */
    internal static string? FindClosest(string name, IEnumerable<string> candidates)
    {
        int allowed = Math.Max(2, name.Length / 4);
        return candidates
            .Select(candidate => (Candidate: candidate, Distance: EditDistance(name, candidate)))
            .Where(match => match.Distance <= allowed)
            .OrderBy(match => match.Distance)
            .ThenBy(match => match.Candidate, StringComparer.Ordinal)
            .Select(match => match.Candidate)
            .FirstOrDefault();
    }

    /**
    * <summary>
    * Counts the single-character insertions, deletions, and substitutions that turn one
    * text into another (Levenshtein distance).
    * </summary>
    * <param name="from">The first text.</param>
    * <param name="to">The second text.</param>
    * <returns>The distance.</returns>
    */
    private static int EditDistance(string from, string to)
    {
        int[] previous = [.. Enumerable.Range(0, to.Length + 1)];
        int[] current = new int[to.Length + 1];
        for (int row = 1; row <= from.Length; row++)
        {
            current[0] = row;
            for (int column = 1; column <= to.Length; column++)
            {
                int substitution = previous[column - 1] + (from[row - 1] == to[column - 1] ? 0 : 1);
                current[column] = Math.Min(substitution, Math.Min(previous[column], current[column - 1]) + 1);
            }

            (previous, current) = (current, previous);
        }

        return previous[to.Length];
    }

    /**
    * <summary>
    * Ends a message with a period.
    * </summary>
    * <param name="message">The message.</param>
    * <returns>The message ending with a period.</returns>
    */
    internal static string Sentence(string message)
    {
        message = message.Trim();
        return message.EndsWith('.') ? message : message + ".";
    }

    /**
    * <summary>
    * Reads one parsed file, collecting the values, bindings, and problems.
    * </summary>
    * <param name="location">The file as messages name it.</param>
    * <param name="settings">The registered settings.</param>
    * <param name="fileTypes">The file types known; null not to check names of file types.</param>
    * <param name="positions">The source positions of the file's keys.</param>
    * <param name="problems">Where problems go.</param>
    */
    private sealed class FileReader(string location, ISettings settings, IFileTypes? fileTypes, TomlMetadataStore positions, List<ConfigurationProblem> problems)
    {
        /** <summary>The accepted setting values.</summary> */
        public Dictionary<string, object> Values { get; } = new(StringComparer.Ordinal);

        /** <summary>The accepted values for file types, by the type's id.</summary> */
        public Dictionary<string, Dictionary<string, object>> FileTypeValues { get; } = new(StringComparer.Ordinal);

        /** <summary>The file associations read.</summary> */
        public List<FileAssociation> Associations { get; } = [];

        /** <summary>The language servers read.</summary> */
        public List<LanguageServerConfiguration> LanguageServers { get; } = [];

        /** <summary>The key bindings read.</summary> */
        public List<KeyBindingDefinition> Bindings { get; } = [];

        /**
        * <summary>
        * Reads a table's keys: settings, the key bindings, the file associations, the settings
        * for file types, and tables of them. In a file type's table only settings that can
        * differ by file type are read.
        * </summary>
        * <param name="table">The table.</param>
        * <param name="prefix">The keys of the tables around it, joined with dots, within the file type's table for one; empty for the file.</param>
        * <param name="fileType">The id of the file type whose table this is in; null for the values for every file.</param>
        */
        public void ReadTable(TomlTable table, string prefix, string? fileType)
        {
            foreach (KeyValuePair<string, object> entry in table)
            {
                string key = prefix.Length == 0 ? entry.Key : $"{prefix}.{entry.Key}";
                string shown = fileType is null ? key : $"{FileTypesKey}.{fileType}.{key}";
                string where = At(LineOf(table, entry.Key));
                if (fileType is not null && key is BindingsKey or AssociationsKey or FileTypesKey or LanguageServersKey)
                {
                    Add(NotificationSeverity.Warning, where, $"{key} cannot be set for a file type, so {shown} is ignored; set it outside [{FileTypesKey}.{fileType}].");
                }
                else if (key == BindingsKey)
                {
                    ReadBindings(entry.Value, where);
                }
                else if (key == AssociationsKey)
                {
                    ReadAssociations(entry.Value, where);
                }
                else if (key == FileTypesKey)
                {
                    ReadFileTypes(entry.Value, where);
                }
                else if (key == LanguageServersKey)
                {
                    ReadLanguageServers(entry.Value, where);
                }
                else if (settings.TryGetDefinition(key, out SettingDefinition? setting))
                {
                    if (fileType is not null && !setting.PerFileType)
                    {
                        Add(NotificationSeverity.Warning, where, $"{key} cannot differ by file type, so {shown} is ignored; set {key} for every file instead.");
                    }
                    else if (setting.TryConvert(entry.Value, out object converted, out string problem))
                    {
                        Dictionary<string, object> values = fileType is null ? Values : ValuesFor(fileType);
                        values[key] = converted;
                    }
                    else
                    {
                        Add(NotificationSeverity.Error, where, $"{shown} {problem}, not {Describe(entry.Value)}; it keeps the value it would have without this line.");
                    }
                }
                else if (entry.Value is TomlTable inner)
                {
                    ReadTable(inner, key, fileType);
                }
                else
                {
                    IEnumerable<string> known = fileType is null
                        ? settings.Definitions.Select(definition => definition.Key).Append(BindingsKey).Append(AssociationsKey).Append(LanguageServersKey)
                        : settings.Definitions.Where(definition => definition.PerFileType).Select(definition => definition.Key);
                    string? closest = FindClosest(key, known);
                    Add(NotificationSeverity.Warning, where, closest is null ? $"There is no setting {key}." : $"There is no setting {key}; did you mean {closest}?");
                }
            }
        }

        /**
        * <summary>
        * Reads the file associations: a table of globs, each with the id of the file type of
        * the files it matches.
        * </summary>
        * <param name="value">The table.</param>
        * <param name="where">Where the table is.</param>
        */
        private void ReadAssociations(object value, string where)
        {
            if (value is not TomlTable table)
            {
                Add(NotificationSeverity.Error, where, $"{AssociationsKey} must be a table of patterns and file types, such as {{ \"*.h\" = \"c\" }}, not {Describe(value)}.");
                return;
            }

            foreach (KeyValuePair<string, object> entry in table)
            {
                string at = At(LineOf(table, entry.Key));
                if (string.IsNullOrWhiteSpace(entry.Key))
                {
                    Add(NotificationSeverity.Error, at, $"A pattern of {AssociationsKey} is empty, so it was ignored.");
                }
                else if (entry.Value is not string id || !FileTypeDefinition.IsValidId(id))
                {
                    Add(NotificationSeverity.Error, at, $"The file type of \"{entry.Key}\" in {AssociationsKey} must be a file type's id in quotes, such as \"python\", not {Describe(entry.Value)}; the pattern was ignored.");
                }
                else
                {
                    WarnIfUnknown(id, at, $"files matching \"{entry.Key}\" keep the type they would have without this line");
                    Associations.Add(new FileAssociation(entry.Key, id));
                }
            }
        }

        /**
        * <summary>
        * Reads the settings for file types: a table for each file type's id.
        * </summary>
        * <param name="value">The table of tables.</param>
        * <param name="where">Where the table is.</param>
        */
        private void ReadFileTypes(object value, string where)
        {
            if (value is not TomlTable table)
            {
                Add(NotificationSeverity.Error, where, $"{FileTypesKey} must hold a table for each file type, such as [{FileTypesKey}.makefile], not {Describe(value)}.");
                return;
            }

            foreach (KeyValuePair<string, object> entry in table)
            {
                string at = At(LineOf(table, entry.Key));
                if (!FileTypeDefinition.IsValidId(entry.Key))
                {
                    Add(NotificationSeverity.Error, at, $"'{entry.Key}' is not a file type's id, such as python or git-commit, so [{FileTypesKey}.{entry.Key}] was ignored.");
                }
                else if (entry.Value is not TomlTable settingsTable)
                {
                    Add(NotificationSeverity.Error, at, $"{FileTypesKey}.{entry.Key} must be a table of settings, such as [{FileTypesKey}.{entry.Key}] with editor.tab-size = 2 below it, not {Describe(entry.Value)}.");
                }
                else
                {
                    WarnIfUnknown(entry.Key, at, "its settings wait for a file type with that id");
                    ReadTable(settingsTable, string.Empty, entry.Key);
                }
            }
        }

        /**
        * <summary>
        * Reads the language servers: a table for each server's id.
        * </summary>
        * <param name="value">The table of tables.</param>
        * <param name="where">Where the table is.</param>
        */
        private void ReadLanguageServers(object value, string where)
        {
            if (value is not TomlTable table)
            {
                Add(NotificationSeverity.Error, where, $"{LanguageServersKey} must hold a table for each language server, such as [{LanguageServersKey}.clangd], not {Describe(value)}.");
                return;
            }

            foreach (KeyValuePair<string, object> entry in table)
            {
                string at = At(LineOf(table, entry.Key));
                if (!LanguageServerDefinition.IsValidId(entry.Key))
                {
                    Add(NotificationSeverity.Error, at, $"'{entry.Key}' cannot be a language server's id, such as clangd or rust-analyzer, so [{LanguageServersKey}.{entry.Key}] was ignored.");
                }
                else if (entry.Value is not TomlTable server)
                {
                    Add(NotificationSeverity.Error, at, $"{LanguageServersKey}.{entry.Key} must be a table, such as [{LanguageServersKey}.{entry.Key}] with enabled = false below it, not {Describe(entry.Value)}.");
                }
                else
                {
                    LanguageServerConfiguration configuration = new LanguageServerTableReader(server, entry.Key, (isError, field, message) =>
                        Add(isError ? NotificationSeverity.Error : NotificationSeverity.Warning, At(LineOf(server, field)), message)).Read(at);
                    foreach (string language in configuration.Languages ?? [])
                    {
                        WarnIfUnknown(language, At(LineOf(server, LanguageServerTableReader.LanguagesField)), "the server waits for files of a type with that id");
                    }

                    LanguageServers.Add(configuration);
                }
            }
        }

        /**
        * <summary>
        * Warns about a file type's id that names no known file type, naming the one meant when
        * one is close.
        * </summary>
        * <param name="id">The id.</param>
        * <param name="where">Where it is.</param>
        * <param name="consequence">What happens meanwhile, for the end of the message.</param>
        */
        private void WarnIfUnknown(string id, string where, string consequence)
        {
            if (fileTypes is null || fileTypes.TryGet(id, out _))
            {
                return;
            }

            string? closest = FindClosest(id, fileTypes.All.Select(type => type.Id));
            Add(NotificationSeverity.Warning, where, closest is null
                ? $"There is no file type {id}; {consequence}."
                : $"There is no file type {id}; did you mean {closest}? Meanwhile {consequence}.");
        }

        /**
        * <summary>
        * The values read for a file type, made when its first is read.
        * </summary>
        * <param name="fileType">The file type's id.</param>
        * <returns>Its values.</returns>
        */
        private Dictionary<string, object> ValuesFor(string fileType)
        {
            if (!FileTypeValues.TryGetValue(fileType, out Dictionary<string, object>? values))
            {
                values = new Dictionary<string, object>(StringComparer.Ordinal);
                FileTypeValues[fileType] = values;
            }

            return values;
        }

        /**
        * <summary>
        * Reads the key binding list: [[keys.bindings]] tables, or an array of inline tables.
        * </summary>
        * <param name="value">The list.</param>
        * <param name="where">Where the list is.</param>
        */
        private void ReadBindings(object value, string where)
        {
            IEnumerable<object?> items;
            switch (value)
            {
                case TomlTableArray tables:
                    items = tables;
                    break;

                case TomlArray array:
                    items = array;
                    break;

                default:
                    Add(NotificationSeverity.Error, where, $"{BindingsKey} must be a list of key bindings, written as [[{BindingsKey}]] tables, not {Describe(value)}.");
                    return;
            }

            int number = 0;
            foreach (object? item in items)
            {
                number++;
                if (item is TomlTable binding)
                {
                    ReadBinding(binding, where);
                }
                else
                {
                    Add(NotificationSeverity.Error, where, $"Key binding {number} of {BindingsKey} must be a table, such as {{ keys = \"ctrl+t\", command = \"app.quit\" }}, not {Describe(item)}.");
                }
            }
        }

        /**
        * <summary>
        * Reads one key binding; one with a missing or wrong field is reported and skipped.
        * </summary>
        * <param name="table">The binding's table.</param>
        * <param name="listLocation">Where the list is, when the binding's own line is unknown.</param>
        */
        private void ReadBinding(TomlTable table, string listLocation)
        {
            int? line = LineOf(table, "keys") ?? table.Keys.Select(key => LineOf(table, key)).FirstOrDefault(found => found is not null);
            string where = line is null ? listLocation : At(line);
            List<string> errors = [];
            string? keys = ReadText(table, "keys", "keys = \"ctrl+t\"", errors);
            string? command = ReadText(table, "command", "command = \"app.quit\"", errors);
            string? when = ReadText(table, "when", null, errors);
            CommandArguments? arguments = ReadArguments(table, errors);

            foreach (string field in table.Keys.Where(field => !BindingFields.Contains(field, StringComparer.Ordinal)))
            {
                string? closest = FindClosest(field, BindingFields);
                Add(NotificationSeverity.Warning, At(LineOf(table, field)), closest is null
                    ? $"A key binding has no field '{field}'; its fields are keys, command, when, and args."
                    : $"A key binding has no field '{field}'; did you mean '{closest}'?");
            }

            if (errors.Count > 0)
            {
                Add(NotificationSeverity.Error, where, $"The key binding was ignored: {string.Join(" ", errors)}");
                return;
            }

            Bindings.Add(new KeyBindingDefinition { Keys = keys!, Command = command!, When = when, Arguments = arguments, Origin = where });
        }

        /**
        * <summary>
        * Reads a text field of a key binding.
        * </summary>
        * <param name="table">The binding's table.</param>
        * <param name="field">The field.</param>
        * <param name="example">An example for a required field, or null when the field is optional.</param>
        * <param name="errors">Where problems go.</param>
        * <returns>The text, or null when it is missing or not text.</returns>
        */
        private static string? ReadText(TomlTable table, string field, string? example, List<string> errors)
        {
            if (!table.TryGetValue(field, out object? value))
            {
                if (example is not null)
                {
                    errors.Add($"It needs '{field}', such as {example}.");
                }

                return null;
            }

            if (value is string text)
            {
                return text;
            }

            errors.Add($"'{field}' must be text in quotes, not {Describe(value)}.");
            return null;
        }

        /**
        * <summary>
        * Reads the arguments of a key binding: a table of text, numbers, and true or false.
        * </summary>
        * <param name="table">The binding's table.</param>
        * <param name="errors">Where problems go.</param>
        * <returns>The arguments, or null when there are none or they are not valid.</returns>
        */
        private static CommandArguments? ReadArguments(TomlTable table, List<string> errors)
        {
            if (!table.TryGetValue("args", out object? value))
            {
                return null;
            }

            if (value is not TomlTable arguments)
            {
                errors.Add($"'args' must be a table, such as {{ line = 42 }}, not {Describe(value)}.");
                return null;
            }

            Dictionary<string, object> values = new(StringComparer.Ordinal);
            foreach (KeyValuePair<string, object> argument in arguments)
            {
                if (argument.Value is string or long or bool or double)
                {
                    values[argument.Key] = argument.Value;
                }
                else
                {
                    errors.Add($"The argument '{argument.Key}' must be text, a number, or true or false, not {Describe(argument.Value)}.");
                }
            }

            return values.Count == arguments.Count ? new CommandArguments(values) : null;
        }

        /**
        * <summary>
        * Finds the line of a key in a table.
        * </summary>
        * <param name="table">The table.</param>
        * <param name="key">The key.</param>
        * <returns>The 1-based line, or null when unknown.</returns>
        */
        private int? LineOf(TomlTable table, string key)
        {
            return ConfigurationReader.LineOf(positions, table, key);
        }

        /**
        * <summary>
        * Names a place in the file.
        * </summary>
        * <param name="line">The line, or null when unknown.</param>
        * <returns>The location, such as "config.toml line 3".</returns>
        */
        private string At(int? line)
        {
            return line is null ? location : string.Create(CultureInfo.InvariantCulture, $"{location} line {line}");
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

/**
* LanguageServerTableReader.cs
* Author: Eric Hooks, 2026
* Purpose: Reads a language server's table of a configuration file, [language-servers.ID]:
* checks each field, and writes TOML as the JSON that servers take their settings in.
*/

using System.Globalization;
using System.Text.Json.Nodes;
using Termde.Core.LanguageServers;
using Tomlyn.Model;

namespace Termde.Core.Configuration;

/**
* <summary>
* Reads the table of one language server. A field that is wrong is reported and left out; the
* others count.
* </summary>
* <param name="table">The table.</param>
* <param name="id">The server's id.</param>
* <param name="report">Takes each problem: whether it is an error, the field, and the message.</param>
*/
internal sealed class LanguageServerTableReader(TomlTable table, string id, Action<bool, string, string> report)
{
    /** <summary>The field that turns the server on or off.</summary> */
    private const string EnabledField = "enabled";

    /** <summary>The field of the languages.</summary> */
    internal const string LanguagesField = "languages";

    /** <summary>The fields a server has.</summary> */
    private static readonly string[] Fields =
        [EnabledField, "name", LanguagesField, "command", "arguments", "environment", "root-markers", "initialization-options", "settings", "install-hint"];

    /**
    * <summary>
    * Reads the table.
    * </summary>
    * <param name="origin">Where it is, for messages.</param>
    * <returns>What it says.</returns>
    */
    public LanguageServerConfiguration Read(string origin)
    {
        foreach (string field in table.Keys.Where(field => !Fields.Contains(field, StringComparer.Ordinal)))
        {
            string? closest = ConfigurationReader.FindClosest(field, Fields);
            report(false, field, closest is null
                ? $"A language server has no field '{field}'; its fields are {string.Join(", ", Fields)}."
                : $"A language server has no field '{field}'; did you mean '{closest}'?");
        }

        return new LanguageServerConfiguration(id, origin)
        {
            IsEnabled = Get<bool?>(EnabledField, "true or false", value => value is bool flag ? flag : null),
            Name = Get("name", "text", AsText),
            Languages = Get(LanguagesField, "a list of file types' ids, such as [\"c\", \"cpp\"]", value => AsList(value) is { Count: > 0 } list ? list : null),
            Command = Get("command", "a program, such as \"clangd\", with what follows it in arguments", AsText),
            Arguments = Get("arguments", "a list of texts, such as [\"--stdio\"]", AsList),
            Environment = Get("environment", "a table of texts, such as { RUST_LOG = \"info\" }", AsVariables),
            RootMarkers = Get("root-markers", "a list of file names, such as [\"*.sln\", \".git\"]", AsList),
            InitializationOptions = Get("initialization-options", "a table", value => (value as TomlTable) is { } options ? ToJson(options) : null),
            Settings = Get("settings", "a table", value => (value as TomlTable) is { } settings ? ToJson(settings) : null),
            InstallHint = Get("install-hint", "text", AsText),
        };
    }

    /**
    * <summary>
    * Reads a field.
    * </summary>
    * <typeparam name="T">The type of its value.</typeparam>
    * <param name="field">The field.</param>
    * <param name="expected">What it takes, for the message.</param>
    * <param name="convert">Converts the value; null when it is not what the field takes.</param>
    * <returns>The value; null when the field is missing or wrong.</returns>
    */
    private T? Get<T>(string field, string expected, Func<object, T?> convert)
    {
        if (!table.TryGetValue(field, out object? value))
        {
            return default;
        }

        T? converted = convert(value);
        if (converted is null)
        {
            report(true, field, $"{ConfigurationReader.LanguageServersKey}.{id}.{field} must be {expected}, not {ConfigurationReader.Describe(value)}; it was ignored.");
        }

        return converted;
    }

    /**
    * <summary>
    * A text that says something.
    * </summary>
    * <param name="value">The value.</param>
    * <returns>The text; null when it is none.</returns>
    */
    private static string? AsText(object value)
    {
        return value is string text && !string.IsNullOrWhiteSpace(text) ? text : null;
    }

    /**
    * <summary>
    * A list of texts.
    * </summary>
    * <param name="value">The value.</param>
    * <returns>The list; null when it is none.</returns>
    */
    private static IReadOnlyList<string>? AsList(object value)
    {
        return value is TomlArray array && array.All(item => item is string) ? [.. array.Cast<string>()] : null;
    }

    /**
    * <summary>
    * A table of texts.
    * </summary>
    * <param name="value">The value.</param>
    * <returns>The texts by name; null when it is none.</returns>
    */
    private static Dictionary<string, string>? AsVariables(object value)
    {
        return value is TomlTable variables && variables.All(variable => variable.Value is string)
            ? variables.ToDictionary(variable => variable.Key, variable => (string)variable.Value, StringComparer.Ordinal)
            : null;
    }

    /**
    * <summary>
    * Writes a TOML table as a JSON object.
    * </summary>
    * <param name="toml">The table.</param>
    * <returns>The object.</returns>
    */
    private static JsonObject ToJson(TomlTable toml)
    {
        JsonObject json = [];
        foreach (KeyValuePair<string, object> entry in toml)
        {
            json[entry.Key] = ToJson(entry.Value);
        }

        return json;
    }

    /**
    * <summary>
    * Writes a TOML value as JSON; a date, which JSON has none of, as its text.
    * </summary>
    * <param name="value">The value.</param>
    * <returns>The JSON.</returns>
    */
    private static JsonNode? ToJson(object? value)
    {
        return value switch
        {
            null => null,
            TomlTable inner => ToJson(inner),
            TomlTableArray tables => new JsonArray([.. tables.Select(ToJson)]),
            TomlArray array => new JsonArray([.. array.Select(ToJson)]),
            string text => JsonValue.Create(text),
            bool flag => JsonValue.Create(flag),
            long number => JsonValue.Create(number),
            double number => double.IsFinite(number) ? JsonValue.Create(number) : null,
            _ => JsonValue.Create(Convert.ToString(value, CultureInfo.InvariantCulture)),
        };
    }
}

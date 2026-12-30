/**
* LanguagePackageReader.cs
* Author: Eric Hooks, 2026
* Purpose: Reads a language package's package.json, as VS Code reads an extension's: the
* languages and grammars under "contributes", leaving out each entry that cannot be used and
* saying why, so a user's package with one mistake still gives the rest. The JSON may have
* comments and trailing commas, as VS Code's files often do.
*/

using System.Text.Json;

namespace Termde.Core.Languages;

/**
* <summary>
* Reads language packages.
* </summary>
*/
public static class LanguagePackageReader
{
    /** <summary>How package files are parsed: with comments and trailing commas allowed, as VS Code allows them.</summary> */
    internal static readonly JsonDocumentOptions Options = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /**
    * <summary>
    * Reads a package's <c>package.json</c>.
    * </summary>
    * <param name="files">The package's files.</param>
    * <param name="problems">Gets a message for each problem found.</param>
    * <returns>The package; null when it has no <c>package.json</c> or that is not JSON.</returns>
    */
    public static LanguagePackage? Read(LanguagePackageFiles files, ICollection<string> problems)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(problems);
        string manifest = files.Describe(LanguagePackageFiles.ManifestName);
        if (files.ReadText(LanguagePackageFiles.ManifestName) is not { } text)
        {
            problems.Add($"{manifest}: there is no such file, so the package is left out.");
            return null;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(text, Options);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                problems.Add($"{manifest}: the file is not a JSON object, so the package is left out.");
                return null;
            }

            string name = String(root, "name") ?? files.Location;
            List<LanguageContribution> languages = [];
            List<GrammarContribution> grammars = [];
            if (root.TryGetProperty("contributes", out JsonElement contributes) && contributes.ValueKind == JsonValueKind.Object)
            {
                ReadLanguages(contributes, manifest, languages, problems);
                ReadGrammars(contributes, manifest, grammars, problems);
            }

            return new LanguagePackage(name, files, languages, grammars);
        }
        catch (JsonException exception)
        {
            problems.Add($"{manifest}: the file is not valid JSON ({exception.Message}), so the package is left out.");
            return null;
        }
    }

    /**
    * <summary>
    * Reads the languages a package contributes.
    * </summary>
    * <param name="contributes">The package's <c>contributes</c> object.</param>
    * <param name="manifest">The manifest, for messages.</param>
    * <param name="languages">Gets the languages.</param>
    * <param name="problems">Gets a message for each problem found.</param>
    */
    private static void ReadLanguages(JsonElement contributes, string manifest, List<LanguageContribution> languages, ICollection<string> problems)
    {
        int index = 0;
        foreach (JsonElement entry in Array(contributes, "languages"))
        {
            string where = $"{manifest}: contributes.languages[{index++}]";
            if (String(entry, "id") is not { Length: > 0 } id)
            {
                problems.Add($"{where} has no id, so it is left out.");
                continue;
            }

            languages.Add(new LanguageContribution
            {
                Id = id,
                Aliases = Strings(entry, "aliases"),
                Extensions = Strings(entry, "extensions"),
                FileNames = Strings(entry, "filenames"),
                FileNamePatterns = Strings(entry, "filenamePatterns"),
                FirstLine = String(entry, "firstLine"),
                Configuration = String(entry, "configuration"),
            });
        }
    }

    /**
    * <summary>
    * Reads the grammars a package contributes.
    * </summary>
    * <param name="contributes">The package's <c>contributes</c> object.</param>
    * <param name="manifest">The manifest, for messages.</param>
    * <param name="grammars">Gets the grammars.</param>
    * <param name="problems">Gets a message for each problem found.</param>
    */
    private static void ReadGrammars(JsonElement contributes, string manifest, List<GrammarContribution> grammars, ICollection<string> problems)
    {
        int index = 0;
        foreach (JsonElement entry in Array(contributes, "grammars"))
        {
            string where = $"{manifest}: contributes.grammars[{index++}]";
            string? scopeName = String(entry, "scopeName");
            string? path = String(entry, "path");
            if (scopeName is not { Length: > 0 } || path is not { Length: > 0 })
            {
                problems.Add($"{where} needs a scopeName and a path, so it is left out.");
                continue;
            }

            Dictionary<string, string> embedded = new(StringComparer.Ordinal);
            if (entry.TryGetProperty("embeddedLanguages", out JsonElement languages) && languages.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty language in languages.EnumerateObject().Where(property => property.Value.ValueKind == JsonValueKind.String))
                {
                    embedded[language.Name] = language.Value.GetString()!;
                }
            }

            grammars.Add(new GrammarContribution
            {
                Language = String(entry, "language"),
                ScopeName = scopeName,
                Path = path,
                InjectTo = Strings(entry, "injectTo"),
                EmbeddedLanguages = embedded,
            });
        }
    }

    /**
    * <summary>
    * The objects of an array property.
    * </summary>
    * <param name="element">The object with the property.</param>
    * <param name="name">The property's name.</param>
    * <returns>The objects; none when the property is missing or not an array.</returns>
    */
    private static List<JsonElement> Array(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out JsonElement array) && array.ValueKind == JsonValueKind.Array
            ? array.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.Object).ToList()
            : [];
    }

    /**
    * <summary>
    * A string property.
    * </summary>
    * <param name="element">The object with the property.</param>
    * <param name="name">The property's name.</param>
    * <returns>The string; null when the property is missing or not a string.</returns>
    */
    internal static string? String(JsonElement element, string name)
    {
        return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }

    /**
    * <summary>
    * The strings of an array property, leaving out what is not a string or is empty.
    * </summary>
    * <param name="element">The object with the property.</param>
    * <param name="name">The property's name.</param>
    * <returns>The strings; none when the property is missing or not an array.</returns>
    */
    private static IReadOnlyList<string> Strings(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out JsonElement array) && array.ValueKind == JsonValueKind.Array
            ? [.. array.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String).Select(item => item.GetString()!).Where(text => text.Length > 0)]
            : [];
    }
}

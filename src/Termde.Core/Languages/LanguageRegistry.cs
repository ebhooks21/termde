/**
* LanguageRegistry.cs
* Author: Eric Hooks, 2026
* Purpose: Every language package termde has: the bundled ones (VS Code's built-in languages,
* from TextMateSharp.Grammars, and termde's own for languages those lack) and the user's, in
* folders under the configuration folder's grammars/. A user's package comes last, so its
* grammars and configurations replace the bundled ones for the same scope or language. The
* registry gives the file types the packages' languages make, the grammar of each language and
* each grammar's file by scope name, the grammars injected into another, and each language's
* configuration, read when it is first asked for.
*/

using System.Collections.Concurrent;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Termde.Core.FileTypes;
using Termde.Sdk.FileTypes;

namespace Termde.Core.Languages;

/**
* <summary>
* The language packages, and what they contribute.
* </summary>
*/
public sealed partial class LanguageRegistry : IFileTypeContributor
{
    /** <summary>The folder in the configuration folder that holds the user's packages, one folder each.</summary> */
    public const string UserPackagesFolder = "grammars";

    /** <summary>What the names of TextMateSharp.Grammars' resources start with: then a package's folder, and its path with "." between folders.</summary> */
    private const string BundlePrefix = "TextMateSharp.Grammars.Resources.Grammars.";

    /** <summary>What the names of termde's own package resources start with: then a package's folder, and its path with "/" between folders.</summary> */
    private const string OwnPrefix = "termde/languages/";

    /** <summary>The logger.</summary> */
    private readonly ILogger<LanguageRegistry> _logger;

    /** <summary>Each language's configuration, read when first asked for; null when it has none or it could not be read.</summary> */
    private readonly ConcurrentDictionary<string, LanguageConfiguration?> _configurations = new(StringComparer.Ordinal);

    /** <summary>The file types the packages' languages make.</summary> */
    private readonly IReadOnlyList<FileTypeDefinition> _fileTypes;

    /**
    * <summary>
    * Reads the packages.
    * </summary>
    * <param name="packages">The packages' files, the bundled first and the user's last: a later package's grammar or configuration replaces an earlier one's.</param>
    * <param name="logger">Gets each problem with a package.</param>
    */
    public LanguageRegistry(IEnumerable<LanguagePackageFiles> packages, ILogger<LanguageRegistry> logger)
    {
        ArgumentNullException.ThrowIfNull(packages);
        ArgumentNullException.ThrowIfNull(logger);
        _logger = logger;
        List<LanguagePackage> read = [];
        foreach (LanguagePackageFiles files in packages)
        {
            List<string> problems = [];
            if (LanguagePackageReader.Read(files, problems) is { } package)
            {
                read.Add(package);
            }

            problems.ForEach(LogProblem);
        }

        Packages = read;
        _fileTypes = MakeFileTypes();
    }

    /** <summary>The packages read, the bundled first.</summary> */
    public IReadOnlyList<LanguagePackage> Packages { get; }

    /**
    * <summary>
    * The bundled packages: TextMateSharp.Grammars' (VS Code's built-in languages), then
    * termde's own.
    * </summary>
    * <returns>The packages' files.</returns>
    */
    public static IReadOnlyList<LanguagePackageFiles> BundledPackages()
    {
        Assembly bundle = typeof(TextMateSharp.Grammars.RegistryOptions).Assembly;
        Assembly own = typeof(LanguageRegistry).Assembly;
        IEnumerable<LanguagePackageFiles> bundled = bundle.GetManifestResourceNames()
            .Where(name => name.StartsWith(BundlePrefix, StringComparison.Ordinal) && name.EndsWith("." + LanguagePackageFiles.ManifestName, StringComparison.Ordinal))
            .Select(name => name[BundlePrefix.Length..^(LanguagePackageFiles.ManifestName.Length + 1)])
            .Where(folder => !folder.Contains('.', StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .Select(folder => new ResourcePackageFiles(bundle, $"{BundlePrefix}{folder}.", '.', $"bundled package {folder}"));
        IEnumerable<LanguagePackageFiles> owned = own.GetManifestResourceNames()
            .Where(name => name.StartsWith(OwnPrefix, StringComparison.Ordinal) && name.EndsWith("/" + LanguagePackageFiles.ManifestName, StringComparison.Ordinal))
            .Select(name => name[OwnPrefix.Length..^(LanguagePackageFiles.ManifestName.Length + 1)])
            .Where(folder => !folder.Contains('/', StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .Select(folder => new ResourcePackageFiles(own, $"{OwnPrefix}{folder}/", '/', $"termde package {folder}"));
        return [.. bundled, .. owned];
    }

    /**
    * <summary>
    * The user's packages: each folder under the configuration folder's
    * <see cref="UserPackagesFolder"/> with a <c>package.json</c>, by name.
    * </summary>
    * <param name="configDirectory">The configuration folder, such as ~/.config/termde.</param>
    * <returns>The packages' files; none when there is no such folder.</returns>
    */
    public static IReadOnlyList<LanguagePackageFiles> UserPackages(string configDirectory)
    {
        ArgumentNullException.ThrowIfNull(configDirectory);
        string folder = Path.Combine(configDirectory, UserPackagesFolder);
        try
        {
            return Directory.Exists(folder)
                ? [.. Directory.EnumerateDirectories(folder)
                    .Where(directory => File.Exists(Path.Combine(directory, LanguagePackageFiles.ManifestName)))
                    .Order(StringComparer.Ordinal)
                    .Select(directory => new DirectoryPackageFiles(directory))]
                : [];
        }
        catch (IOException)
        {
            return [];
        }
        catch (UnauthorizedAccessException)
        {
            return [];
        }
    }

    /**
    * <summary>
    * The file types the packages' languages make: one for each language whose id is a file
    * type's id and that something recognizes (a file name, an extension, a pattern, or a first
    * line), with what every package says of it, the user's first. The registry keeps a file
    * type contributed before, such as a built-in one, rather than one of these.
    * </summary>
    * <returns>The file types.</returns>
    */
    public IEnumerable<FileTypeDefinition> GetFileTypes()
    {
        return _fileTypes;
    }

    /**
    * <summary>
    * The grammar that highlights a language: the last package's that has one for it, and in
    * a package the first listed.
    * </summary>
    * <param name="languageId">The language's id, a file type's id.</param>
    * <returns>The grammar, or null when no package has one.</returns>
    */
    public GrammarContribution? GetGrammar(string languageId)
    {
        ArgumentNullException.ThrowIfNull(languageId);
        for (int index = Packages.Count - 1; index >= 0; index--)
        {
            if (Packages[index].Grammars.FirstOrDefault(grammar => grammar.Language == languageId) is { } grammar)
            {
                return grammar;
            }
        }

        return null;
    }

    /**
    * <summary>
    * Reads the file of the grammar with a scope name: the last package's that has one.
    * </summary>
    * <param name="scopeName">The scope name, such as "source.cmake".</param>
    * <returns>The grammar's text and where it is; null when no package has the grammar or its file cannot be read.</returns>
    */
    public (string Text, string Location)? ReadGrammar(string scopeName)
    {
        ArgumentNullException.ThrowIfNull(scopeName);
        for (int index = Packages.Count - 1; index >= 0; index--)
        {
            LanguagePackage package = Packages[index];
            if (package.Grammars.FirstOrDefault(grammar => grammar.ScopeName == scopeName) is { } grammar)
            {
                string location = package.Files.Describe(grammar.Path);
                if (package.Files.ReadText(grammar.Path) is { } text)
                {
                    return (text, location);
                }

                LogProblem($"{location}: the grammar {scopeName} has no such file, so it is not used.");
                return null;
            }
        }

        return null;
    }

    /**
    * <summary>
    * The scope names of the grammars injected into another (<c>injectTo</c>).
    * </summary>
    * <param name="scopeName">The other grammar's scope name.</param>
    * <returns>The scope names.</returns>
    */
    public IReadOnlyList<string> GetInjections(string scopeName)
    {
        ArgumentNullException.ThrowIfNull(scopeName);
        return [.. Packages.SelectMany(package => package.Grammars)
            .Where(grammar => grammar.InjectTo.Contains(scopeName, StringComparer.Ordinal))
            .Select(grammar => grammar.ScopeName)
            .Distinct(StringComparer.Ordinal)];
    }

    /**
    * <summary>
    * A language's configuration: the last package's that has one for it, read the first time
    * it is asked for.
    * </summary>
    * <param name="languageId">The language's id, a file type's id.</param>
    * <returns>The configuration; null when no package has one, or it could not be read.</returns>
    */
    public LanguageConfiguration? GetConfiguration(string languageId)
    {
        ArgumentNullException.ThrowIfNull(languageId);
        return _configurations.GetOrAdd(languageId, ReadConfiguration);
    }

    /**
    * <summary>
    * Reads a language's configuration.
    * </summary>
    * <param name="languageId">The language's id.</param>
    * <returns>The configuration, or null.</returns>
    */
    private LanguageConfiguration? ReadConfiguration(string languageId)
    {
        for (int index = Packages.Count - 1; index >= 0; index--)
        {
            LanguagePackage package = Packages[index];
            if (package.Languages.FirstOrDefault(language => language.Id == languageId && language.Configuration is not null) is { } language)
            {
                string location = package.Files.Describe(language.Configuration!);
                if (package.Files.ReadText(language.Configuration!) is not { } text)
                {
                    LogProblem($"{location}: the configuration of {languageId} has no such file, so it is not used.");
                    return null;
                }

                List<string> problems = [];
                LanguageConfiguration configuration = LanguageConfigurationReader.Read(text, location, problems);
                problems.ForEach(LogProblem);
                return configuration;
            }
        }

        return null;
    }

    /**
    * <summary>
    * Makes the file types of the packages' languages, merging what every package says of a
    * language, the user's packages first so their names and patterns win.
    * </summary>
    * <returns>The file types.</returns>
    */
    private List<FileTypeDefinition> MakeFileTypes()
    {
        List<FileTypeDefinition> types = [];
        foreach (IGrouping<string, LanguageContribution> group in Packages.Reverse().SelectMany(package => package.Languages).GroupBy(language => language.Id, StringComparer.Ordinal))
        {
            string id = group.Key;
            List<LanguageContribution> all = [.. group];
            string? firstLine = all.Select(language => language.FirstLine).FirstOrDefault(pattern => pattern is not null && IsPattern(pattern));
            FileTypeDefinition type = new()
            {
                Id = id,
                Name = all.SelectMany(language => language.Aliases).FirstOrDefault() ?? id,
                Extensions = Merge(all, language => language.Extensions.Where(extension => extension.Length > 1 && extension.StartsWith('.'))),
                FileNames = Merge(all, language => language.FileNames),
                FileNamePatterns = Merge(all, language => language.FileNamePatterns),
                Aliases = Merge(all, language => language.Aliases),
                FirstLine = firstLine,
            };
            if (FileTypeDefinition.IsValidId(id) && id != FileTypeDefinition.PlainTextId
                && (type.Extensions.Count > 0 || type.FileNames.Count > 0 || type.FileNamePatterns.Count > 0 || type.FirstLine is not null))
            {
                types.Add(type);
            }
        }

        return types;
    }

    /**
    * <summary>
    * Gathers a list from every package's language, each item once, in order.
    * </summary>
    * <param name="languages">What the packages say of a language.</param>
    * <param name="list">The list of each.</param>
    * <returns>The list.</returns>
    */
    private static IReadOnlyList<string> Merge(IEnumerable<LanguageContribution> languages, Func<LanguageContribution, IEnumerable<string>> list)
    {
        return [.. languages.SelectMany(list).Distinct(StringComparer.Ordinal)];
    }

    /**
    * <summary>
    * Whether a first-line pattern is a regular expression .NET reads, as the file type
    * registry needs.
    * </summary>
    * <param name="pattern">The pattern.</param>
    * <returns>True when it is.</returns>
    */
    private static bool IsPattern(string pattern)
    {
        try
        {
            _ = new Regex(pattern, RegexOptions.CultureInvariant, FileTypeDetector.MatchTimeout);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    /**
    * <summary>Logs a problem with a package.</summary>
    * <param name="problem">The problem.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "{Problem}")]
    private partial void LogProblem(string problem);
}

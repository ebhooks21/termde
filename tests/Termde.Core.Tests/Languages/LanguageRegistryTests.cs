/**
* LanguageRegistryTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the language registry: the bundled packages read without problems and
* give a grammar to every language the plan names, their grammars' files and configurations
* can be read, a user's package replaces a bundled grammar and configuration and adds file
* types, and the file types of packages come after the built-in ones.
*/

using Microsoft.Extensions.Logging;
using Termde.Core.FileTypes;
using Termde.Core.Languages;
using Termde.Sdk.FileTypes;

namespace Termde.Core.Tests.Languages;

/**
* <summary>
* Tests for <see cref="LanguageRegistry"/>.
* </summary>
*/
public sealed class LanguageRegistryTests : IDisposable
{
    /** <summary>A configuration folder, with the user's packages under grammars/.</summary> */
    private readonly string _config = Directory.CreateTempSubdirectory("termde-languages-").FullName;

    /** <summary>Gets the problems the registry logs.</summary> */
    private readonly ListLogger _logger = new();

    /** <summary>Deletes the configuration folder.</summary> */
    public void Dispose()
    {
        Directory.Delete(_config, recursive: true);
    }

    /**
    * <summary>
    * The bundled packages, VS Code's and termde's own, read without a problem, and every
    * language the plan names has a grammar.
    * </summary>
    * <param name="language">A language's id.</param>
    * <param name="scopeName">The scope of its grammar.</param>
    */
    [Theory]
    [InlineData("csharp", "source.cs")]
    [InlineData("javascript", "source.js")]
    [InlineData("typescript", "source.ts")]
    [InlineData("json", "source.json")]
    [InlineData("xml", "text.xml")]
    [InlineData("c", "source.c")]
    [InlineData("cpp", "source.cpp")]
    [InlineData("cmake", "source.cmake")]
    [InlineData("makefile", "source.makefile")]
    [InlineData("markdown", "text.html.markdown")]
    [InlineData("shellscript", "source.shell")]
    [InlineData("python", "source.python")]
    [InlineData("toml", "source.toml")]
    public void TheBundledPackagesHaveTheLanguagesThePlanNames(string language, string scopeName)
    {
        LanguageRegistry registry = Create();

        Assert.Empty(_logger.Messages);
        Assert.Equal(scopeName, registry.GetGrammar(language)?.ScopeName);
        Assert.NotNull(registry.ReadGrammar(scopeName));
        Assert.NotEmpty(registry.GetConfiguration(language)!.Brackets);
    }

    /**
    * <summary>
    * Every grammar file the bundled packages name can be read, but the one plist grammar
    * TextMateSharp.Grammars leaves out; and every configuration reads without a problem.
    * </summary>
    */
    [Fact]
    public void EveryBundledGrammarAndConfigurationCanBeRead()
    {
        LanguageRegistry registry = Create();

        string[] unread = [.. registry.Packages.SelectMany(package => package.Grammars)
            .Where(grammar => registry.ReadGrammar(grammar.ScopeName) is null)
            .Select(grammar => grammar.ScopeName)];
        foreach (string language in registry.Packages.SelectMany(package => package.Languages).Select(language => language.Id).Distinct())
        {
            registry.GetConfiguration(language);
        }

        Assert.Equal(["source.js.regexp"], unread);
        Assert.Equal(
            [$"bundled package javascript: syntaxes/Regular Expressions (JavaScript).tmLanguage: the grammar source.js.regexp has no such file, so it is not used."],
            _logger.Messages);
    }

    /**
    * <summary>
    * A user's package comes after the bundled ones: its grammar and configuration for a
    * language replace the bundled ones, and its grammar file is read from its folder.
    * </summary>
    */
    [Fact]
    public void AUsersPackageReplacesABundledGrammarAndConfiguration()
    {
        WritePackage("my-cmake", """
            { "contributes": {
                "languages": [{ "id": "cmake", "configuration": "./conf.json" }],
                "grammars": [{ "language": "cmake", "scopeName": "source.cmake.mine", "path": "./cmake.json" }]
            } }
            """);
        File.WriteAllText(Path.Combine(_config, "grammars", "my-cmake", "cmake.json"), "{ \"scopeName\": \"source.cmake.mine\" }");
        File.WriteAllText(Path.Combine(_config, "grammars", "my-cmake", "conf.json"), "{ \"brackets\": [[\"<\", \">\"]] }");

        LanguageRegistry registry = Create();

        Assert.Equal("source.cmake.mine", registry.GetGrammar("cmake")?.ScopeName);
        Assert.Equal("{ \"scopeName\": \"source.cmake.mine\" }", registry.ReadGrammar("source.cmake.mine")?.Text);
        Assert.Equal(new CharacterPair("<", ">"), Assert.Single(registry.GetConfiguration("cmake")!.Brackets));
        Assert.NotNull(registry.ReadGrammar("source.cmake"));
    }

    /**
    * <summary>
    * The packages' languages become file types, after the built-in ones: a built-in type
    * keeps its own rules, a new language is detected by its package's, and a language
    * nothing recognizes, or whose id is not a file type's, makes none.
    * </summary>
    */
    [Fact]
    public void LanguagesBecomeFileTypesAfterTheBuiltInOnes()
    {
        WritePackage("applog", """
            { "contributes": { "languages": [
                { "id": "applog", "aliases": ["App Log"], "extensions": [".applog", "bad"], "firstLine": "^LOG " },
                { "id": "markdown", "extensions": [".notes"] },
                { "id": "hidden", "aliases": ["Hidden"] },
                { "id": "Not_An_Id", "extensions": [".nai"] }
            ] } }
            """);
        LanguageRegistry languages = Create();
        FileTypeRegistry fileTypes = new([new BuiltInFileTypes(), languages]);

        Assert.True(fileTypes.TryGet("applog", out FileTypeDefinition? applog));
        Assert.Equal(("App Log", ".applog", "^LOG "), (applog.Name, string.Join(',', applog.Extensions), applog.FirstLine));
        Assert.Equal("applog", fileTypes.Detect("/p/a.applog", [], []).FileType.Id);
        Assert.Equal("applog", fileTypes.Detect("/p/run", ["LOG start"], []).FileType.Id);
        Assert.Equal("plaintext", fileTypes.Detect("/p/a.notes", [], []).FileType.Id);
        Assert.False(fileTypes.TryGet("hidden", out _));
        Assert.Equal("dart", fileTypes.Detect("/p/main.dart", [], []).FileType.Id);
    }

    /**
    * <summary>
    * Only folders under grammars/ that have a package.json are a user's packages, by name.
    * </summary>
    */
    [Fact]
    public void TheUsersPackagesAreTheFoldersWithAManifest()
    {
        WritePackage("b", "{}");
        WritePackage("a", "{}");
        Directory.CreateDirectory(Path.Combine(_config, "grammars", "empty"));

        Assert.Equal(["a", "b"], LanguageRegistry.UserPackages(_config).Select(files => Path.GetFileName(((DirectoryPackageFiles)files).Directory)));
        Assert.Empty(LanguageRegistry.UserPackages(Path.Combine(_config, "missing")));
    }

    /**
    * <summary>
    * Creates the registry of the bundled packages and the user's.
    * </summary>
    * <returns>The registry.</returns>
    */
    private LanguageRegistry Create()
    {
        return new LanguageRegistry([.. LanguageRegistry.BundledPackages(), .. LanguageRegistry.UserPackages(_config)], _logger);
    }

    /**
    * <summary>
    * Writes a user's package's manifest.
    * </summary>
    * <param name="name">The package's folder.</param>
    * <param name="manifest">Its package.json.</param>
    */
    private void WritePackage(string name, string manifest)
    {
        string folder = Path.Combine(_config, "grammars", name);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "package.json"), manifest);
    }

    /**
    * <summary>
    * A logger that keeps what is logged.
    * </summary>
    */
    private sealed class ListLogger : ILogger<LanguageRegistry>
    {
        /** <summary>The messages logged.</summary> */
        public List<string> Messages { get; } = [];

        /** <inheritdoc/> */
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            return null;
        }

        /** <inheritdoc/> */
        public bool IsEnabled(LogLevel logLevel)
        {
            return true;
        }

        /** <inheritdoc/> */
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Messages.Add(formatter(state, exception));
        }
    }
}

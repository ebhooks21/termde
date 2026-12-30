/**
* LanguagePackageReaderTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for reading a language package's package.json from a folder: its languages
* and grammars, the entries left out with a message, comments and trailing commas, a package
* without a manifest or with one that is not JSON, and paths that leave the package.
*/

using Termde.Core.Languages;

namespace Termde.Core.Tests.Languages;

/**
* <summary>
* Tests for <see cref="LanguagePackageReader"/> and <see cref="DirectoryPackageFiles"/>.
* </summary>
*/
public sealed class LanguagePackageReaderTests : IDisposable
{
    /** <summary>The package's folder.</summary> */
    private readonly string _folder = Directory.CreateTempSubdirectory("termde-package-").FullName;

    /** <summary>Deletes the package's folder.</summary> */
    public void Dispose()
    {
        Directory.Delete(_folder, recursive: true);
    }

    /**
    * <summary>
    * A package's languages and grammars are read with every part VS Code gives them, and the
    * JSON may have comments and trailing commas.
    * </summary>
    */
    [Fact]
    public void ReadsLanguagesAndGrammars()
    {
        Write("package.json", """
            {
                // A user's package
                "name": "logs",
                "contributes": {
                    "languages": [{
                        "id": "applog",
                        "aliases": ["App Log", "applog"],
                        "extensions": [".applog"],
                        "filenames": ["APPLOG"],
                        "filenamePatterns": ["*.applog.*"],
                        "firstLine": "^LOG ",
                        "configuration": "./language-configuration.json",
                    }],
                    "grammars": [{
                        "language": "applog",
                        "scopeName": "text.applog",
                        "path": "./syntaxes/applog.json",
                        "injectTo": ["text.log"],
                        "embeddedLanguages": { "meta.embedded.json": "json" },
                    }],
                },
            }
            """);
        List<string> problems = [];

        LanguagePackage? package = LanguagePackageReader.Read(new DirectoryPackageFiles(_folder), problems);

        Assert.NotNull(package);
        Assert.Empty(problems);
        Assert.Equal("logs", package.Name);
        LanguageContribution language = Assert.Single(package.Languages);
        Assert.Equal(
            ("applog", "App Log,applog", ".applog", "APPLOG", "*.applog.*", "^LOG ", "./language-configuration.json"),
            (language.Id, string.Join(',', language.Aliases), string.Join(',', language.Extensions), string.Join(',', language.FileNames), string.Join(',', language.FileNamePatterns), language.FirstLine, language.Configuration));
        GrammarContribution grammar = Assert.Single(package.Grammars);
        Assert.Equal(("applog", "text.applog", "./syntaxes/applog.json", "text.log"), (grammar.Language, grammar.ScopeName, grammar.Path, string.Join(',', grammar.InjectTo)));
        Assert.Equal("json", grammar.EmbeddedLanguages["meta.embedded.json"]);
    }

    /**
    * <summary>
    * An entry that cannot be used is left out with a message naming it, and the rest are
    * read.
    * </summary>
    */
    [Fact]
    public void EntriesThatCannotBeUsedAreLeftOut()
    {
        Write("package.json", """
            {
                "contributes": {
                    "languages": [{ "aliases": ["Nothing"] }, { "id": "kept" }],
                    "grammars": [{ "language": "kept", "path": "./a.json" }, { "scopeName": "source.kept", "path": "./kept.json" }]
                }
            }
            """);
        List<string> problems = [];

        LanguagePackage? package = LanguagePackageReader.Read(new DirectoryPackageFiles(_folder), problems);

        Assert.NotNull(package);
        Assert.Equal(_folder, package.Name);
        Assert.Equal("kept", Assert.Single(package.Languages).Id);
        Assert.Equal("source.kept", Assert.Single(package.Grammars).ScopeName);
        Assert.Collection(
            problems,
            problem => Assert.EndsWith("package.json: contributes.languages[0] has no id, so it is left out.", problem, StringComparison.Ordinal),
            problem => Assert.EndsWith("package.json: contributes.grammars[0] needs a scopeName and a path, so it is left out.", problem, StringComparison.Ordinal));
    }

    /**
    * <summary>
    * A package without a manifest, or with one that is not a JSON object, is left out with
    * a message.
    * </summary>
    * <param name="manifest">The manifest's text; null for none.</param>
    * <param name="problem">The end of the message expected.</param>
    */
    [Theory]
    [InlineData(null, "there is no such file, so the package is left out.")]
    [InlineData("{ \"name\": ", "so the package is left out.")]
    [InlineData("[1, 2]", "the file is not a JSON object, so the package is left out.")]
    public void APackageThatCannotBeReadIsLeftOut(string? manifest, string problem)
    {
        if (manifest is not null)
        {
            Write("package.json", manifest);
        }

        List<string> problems = [];

        Assert.Null(LanguagePackageReader.Read(new DirectoryPackageFiles(_folder), problems));
        Assert.EndsWith(problem, Assert.Single(problems), StringComparison.Ordinal);
    }

    /**
    * <summary>
    * A package reads its own files by paths from its root, with or without "./", but no
    * path that leaves it.
    * </summary>
    */
    [Fact]
    public void FilesAreReadOnlyFromInsideThePackage()
    {
        Write(Path.Combine("syntaxes", "a.json"), "{}");
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(_folder)!, "outside.json"), "secret");
        DirectoryPackageFiles files = new(_folder);

        Assert.Equal("{}", files.ReadText("./syntaxes/a.json"));
        Assert.Equal("{}", files.ReadText("syntaxes/./a.json"));
        Assert.Null(files.ReadText("../outside.json"));
        Assert.Null(files.ReadText("syntaxes/../../outside.json"));
        Assert.Null(files.ReadText("/etc/passwd"));
        Assert.Null(files.ReadText("./syntaxes/missing.json"));
        File.Delete(Path.Combine(Path.GetDirectoryName(_folder)!, "outside.json"));
    }

    /**
    * <summary>
    * Writes a file of the package.
    * </summary>
    * <param name="path">Its path in the package.</param>
    * <param name="text">Its text.</param>
    */
    private void Write(string path, string text)
    {
        string full = Path.Combine(_folder, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }
}

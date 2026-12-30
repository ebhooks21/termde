/**
* LanguagePackage.cs
* Author: Eric Hooks, 2026
* Purpose: A language package as a VS Code extension describes one in its package.json: the
* languages it contributes (their ids, names, the file names, extensions, patterns, and first
* lines that recognize them, and each one's language-configuration.json) and the TextMate
* grammars it contributes (each one's scope name, file, the language it is for, the grammars
* it is injected into, and the languages embedded in it). termde's bundled grammars and a
* user's grammars come as such packages, and Phase 17 reads VS Code extensions as such.
*/

namespace Termde.Core.Languages;

/**
* <summary>
* A language a package contributes (<c>contributes.languages</c>).
* </summary>
*/
public sealed record LanguageContribution
{
    /** <summary>The language's id, such as "cmake": a file type's id.</summary> */
    public required string Id { get; init; }

    /** <summary>Its names: the first is the one shown, the rest find it too.</summary> */
    public IReadOnlyList<string> Aliases { get; init; } = [];

    /** <summary>The extensions of its files, each with its dot, such as ".cmake".</summary> */
    public IReadOnlyList<string> Extensions { get; init; } = [];

    /** <summary>The whole names of its files, such as "CMakeLists.txt".</summary> */
    public IReadOnlyList<string> FileNames { get; init; } = [];

    /** <summary>Patterns of the names of its files, such as "*.cmake.in".</summary> */
    public IReadOnlyList<string> FileNamePatterns { get; init; } = [];

    /** <summary>A regular expression a file's first line matches, or null.</summary> */
    public string? FirstLine { get; init; }

    /** <summary>The path of its <c>language-configuration.json</c> from the package's root, or null.</summary> */
    public string? Configuration { get; init; }
}

/**
* <summary>
* A TextMate grammar a package contributes (<c>contributes.grammars</c>).
* </summary>
*/
public sealed record GrammarContribution
{
    /** <summary>The language the grammar highlights, or null for one only included or injected into others.</summary> */
    public string? Language { get; init; }

    /** <summary>The grammar's scope name, such as "source.cmake", which other grammars include it by.</summary> */
    public required string ScopeName { get; init; }

    /** <summary>The path of the grammar's file from the package's root: TextMate JSON.</summary> */
    public required string Path { get; init; }

    /** <summary>The scope names of the grammars this one is injected into, such as "source.js".</summary> */
    public IReadOnlyList<string> InjectTo { get; init; } = [];

    /** <summary>The languages embedded in the grammar, by the scope that holds each, such as "meta.embedded.block.css" to "css".</summary> */
    public IReadOnlyDictionary<string, string> EmbeddedLanguages { get; init; } = new Dictionary<string, string>();
}

/**
* <summary>
* A language package: what its <c>package.json</c> contributes, and where its files are.
* </summary>
* <param name="Name">The package's name, from its <c>package.json</c>, or where it is.</param>
* <param name="Files">Its files.</param>
* <param name="Languages">The languages it contributes.</param>
* <param name="Grammars">The grammars it contributes.</param>
*/
public sealed record LanguagePackage(string Name, LanguagePackageFiles Files, IReadOnlyList<LanguageContribution> Languages, IReadOnlyList<GrammarContribution> Grammars);

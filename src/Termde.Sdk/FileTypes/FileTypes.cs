/**
* FileTypes.cs
* Author: Eric Hooks, 2026
* Purpose: Declares file types: what a file type is and how its files are recognized (by name,
* extension, interpreter, modeline name, and first line), the settings it gives its files, the
* contract of a feature that contributes file types, and the file types termde knows.
*/

using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace Termde.Sdk.FileTypes;

/**
* <summary>
* A kind of file, such as C# or Makefile, which decides the settings its files get and, from
* Phase 6 on, how they are highlighted. Its id is the language id VS Code uses ("csharp",
* "makefile", "shellscript"), so grammars and language servers described for VS Code name the
* same file types. termde recognizes a file by what its definition lists, in this order: the
* exact file name, a file name pattern, the extension, the interpreter its first line names,
* a modeline's name, then the first line's pattern.
* </summary>
*/
public sealed partial record FileTypeDefinition
{
    /** <summary>The id that named file types for plain text, which every file not recognized has.</summary> */
    public const string PlainTextId = "plaintext";

    /**
    * <summary>
    * The id: lowercase words of letters and digits joined by '-', as VS Code's language ids
    * ("csharp", "git-commit"). The configuration names it in <c>[file-types.&lt;id&gt;]</c>.
    * </summary>
    */
    public required string Id { get; init; }

    /** <summary>The name shown in the status bar and the Change File Type list, such as "C#".</summary> */
    public required string Name { get; init; }

    /** <summary>Extensions with their dot, such as ".cs" or ".d.ts", matched ignoring case; the longest that ends the name wins.</summary> */
    public IReadOnlyList<string> Extensions { get; init; } = [];

    /** <summary>Whole file names, such as "Makefile" or ".bashrc", matched ignoring case.</summary> */
    public IReadOnlyList<string> FileNames { get; init; } = [];

    /** <summary>Globs a whole file name matches, such as "Dockerfile.*", matched ignoring case: * is any text, ? one character.</summary> */
    public IReadOnlyList<string> FileNamePatterns { get; init; } = [];

    /**
    * <summary>
    * The programs a first line of <c>#!</c> runs files of this type with, such as "python3"
    * or "bash". A name with a version ("python3.12") matches without its trailing digits and
    * dots too.
    * </summary>
    */
    public IReadOnlyList<string> Interpreters { get; init; } = [];

    /**
    * <summary>
    * Other names of the type, matched ignoring case, which modelines use: Vim's
    * <c>vim: ft=sh</c> and Emacs's <c>-*- mode: shell-script -*-</c> name file types their
    * own way.
    * </summary>
    */
    public IReadOnlyList<string> Aliases { get; init; } = [];

    /** <summary>A regular expression the first line matches, as VS Code's firstLine, such as <c>^&lt;\?xml</c>; tried after everything else.</summary> */
    public string? FirstLine { get; init; }

    /**
    * <summary>
    * Settings its files get by default, by key, with values of the settings' types (true or
    * false, a whole number as a <see cref="long"/>, or text), such as
    * <c>editor.insert-spaces = false</c> for Makefiles. Only settings that can differ by file
    * type count. The user's and the workspace's settings for the type win over these, and
    * these win over the user's and the workspace's settings for every file.
    * </summary>
    */
    public IReadOnlyDictionary<string, object> Settings { get; init; } = new Dictionary<string, object>();

    /**
    * <summary>
    * Whether a text is a file type id: lowercase words of letters and digits joined by '-'.
    * </summary>
    * <param name="id">The text.</param>
    * <returns>True when it is one.</returns>
    */
    public static bool IsValidId([NotNullWhen(true)] string? id)
    {
        return id is not null && IdPattern().IsMatch(id);
    }

    /** <summary>The form of an id.</summary> */
    [GeneratedRegex("^[a-z][a-z0-9]*(-[a-z0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex IdPattern();
}

/**
* <summary>
* Provides file types, so files of those types are recognized and get their settings. Each
* is registered when termde starts.
* </summary>
*/
public interface IFileTypeContributor
{
    /**
    * <summary>
    * Returns the file types.
    * </summary>
    * <returns>The definitions.</returns>
    */
    IEnumerable<FileTypeDefinition> GetFileTypes();
}

/**
* <summary>
* The file types termde knows, which may be read from any thread.
* </summary>
*/
public interface IFileTypes
{
    /** <summary>Every file type, by name.</summary> */
    IReadOnlyList<FileTypeDefinition> All { get; }

    /** <summary>Plain text, the type of every file not recognized.</summary> */
    FileTypeDefinition PlainText { get; }

    /**
    * <summary>
    * Finds a file type by its id.
    * </summary>
    * <param name="id">The id.</param>
    * <param name="fileType">The file type, when there is one.</param>
    * <returns>True when there is a file type with the id.</returns>
    */
    bool TryGet(string id, [NotNullWhen(true)] out FileTypeDefinition? fileType);
}

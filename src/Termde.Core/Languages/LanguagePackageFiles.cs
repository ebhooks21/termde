/**
* LanguagePackageFiles.cs
* Author: Eric Hooks, 2026
* Purpose: Where a language package's files are read from: a folder on disk, as a user's
* package in the configuration folder is, or an assembly's resources, as the bundled packages
* are. A package names its files by paths relative to its root ("./syntaxes/cmake.json"), the
* way a VS Code extension's package.json does; a path that leaves the root is refused.
*/

using System.Reflection;

namespace Termde.Core.Languages;

/**
* <summary>
* The files of one language package, read by the paths its <c>package.json</c> gives,
* relative to the package's root.
* </summary>
*/
public abstract class LanguagePackageFiles
{
    /** <summary>The name of every package's manifest, at its root.</summary> */
    public const string ManifestName = "package.json";

    /**
    * <summary>
    * Creates the files of a package.
    * </summary>
    * <param name="location">Where the package is, for messages, such as a folder or "the bundled csharp package".</param>
    * <param name="isBundled">Whether the package comes with termde rather than from the user.</param>
    */
    protected LanguagePackageFiles(string location, bool isBundled)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(location);
        Location = location;
        IsBundled = isBundled;
    }

    /** <summary>Where the package is, for messages.</summary> */
    public string Location { get; }

    /** <summary>Whether the package comes with termde: a user's package can replace its grammars and configurations.</summary> */
    public bool IsBundled { get; }

    /**
    * <summary>
    * Reads a file of the package as text: UTF-8, with or without a byte order mark.
    * </summary>
    * <param name="path">The file's path from the package's root, such as "./syntaxes/cmake.tmLanguage.json".</param>
    * <returns>The text; null when the package has no such file, or the path leaves the package.</returns>
    */
    public string? ReadText(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (Normalize(path) is not { } relative)
        {
            return null;
        }

        try
        {
            using Stream? stream = Open(relative);
            if (stream is null)
            {
                return null;
            }

            using StreamReader reader = new(stream, detectEncodingFromByteOrderMarks: true);
            return reader.ReadToEnd();
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    /**
    * <summary>
    * Describes a file of the package for messages.
    * </summary>
    * <param name="path">The file's path from the package's root.</param>
    * <returns>The description, such as "~/.config/termde/grammars/cmake/syntaxes/cmake.json".</returns>
    */
    public virtual string Describe(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return $"{Location}: {Normalize(path) ?? path}";
    }

    /** <inheritdoc/> */
    public override string ToString()
    {
        return Location;
    }

    /**
    * <summary>
    * Opens a file of the package.
    * </summary>
    * <param name="relative">The file's path from the package's root, its folders joined by "/", never leaving the root.</param>
    * <returns>The file's contents; null when there is no such file.</returns>
    */
    protected abstract Stream? Open(string relative);

    /**
    * <summary>
    * Turns a path a package gives into one from its root: "./" and "." parts go, and "\"
    * joins folders as "/" does.
    * </summary>
    * <param name="path">The path, such as "./syntaxes/cmake.json".</param>
    * <returns>The path, such as "syntaxes/cmake.json"; null when it is empty, rooted, or leaves the package with "..".</returns>
    */
    private static string? Normalize(string path)
    {
        string[] parts = path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (path.StartsWith('/') || path.StartsWith('\\') || Path.IsPathRooted(path) || parts.Contains(".."))
        {
            return null;
        }

        string[] kept = [.. parts.Where(part => part != ".")];
        return kept.Length == 0 ? null : string.Join('/', kept);
    }
}

/**
* <summary>
* A package in a folder on disk, as a user's package is.
* </summary>
*/
public sealed class DirectoryPackageFiles : LanguagePackageFiles
{
    /**
    * <summary>
    * Creates the files of the package in a folder.
    * </summary>
    * <param name="directory">The package's folder, which holds its <c>package.json</c>.</param>
    */
    public DirectoryPackageFiles(string directory)
        : base(directory, isBundled: false)
    {
        Directory = Path.GetFullPath(directory);
    }

    /** <summary>The package's folder.</summary> */
    public string Directory { get; }

    /** <inheritdoc/> */
    public override string Describe(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return Path.Combine(Directory, path.Replace('\\', '/').TrimStart('.', '/'));
    }

    /** <inheritdoc/> */
    protected override Stream? Open(string relative)
    {
        string full = Path.GetFullPath(Path.Combine(Directory, relative));
        return File.Exists(full) ? File.OpenRead(full) : null;
    }
}

/**
* <summary>
* A package in an assembly's resources, as the bundled packages are: each file is a resource
* named after its path, from a prefix, with the folders joined by a separator.
* </summary>
*/
public sealed class ResourcePackageFiles : LanguagePackageFiles
{
    /** <summary>The assembly the resources are in.</summary> */
    private readonly Assembly _assembly;

    /** <summary>What every resource name of the package starts with.</summary> */
    private readonly string _prefix;

    /** <summary>What joins the folders of a path in a resource name.</summary> */
    private readonly char _separator;

    /**
    * <summary>
    * Creates the files of a package in an assembly's resources.
    * </summary>
    * <param name="assembly">The assembly.</param>
    * <param name="prefix">What every resource name of the package starts with, separator included, such as "termde/languages/cmake/".</param>
    * <param name="separator">What joins the folders of a path in a resource name, such as '/' or '.'.</param>
    * <param name="location">Where the package is, for messages.</param>
    */
    public ResourcePackageFiles(Assembly assembly, string prefix, char separator, string location)
        : base(location, isBundled: true)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        ArgumentNullException.ThrowIfNull(prefix);
        _assembly = assembly;
        _prefix = prefix;
        _separator = separator;
    }

    /** <inheritdoc/> */
    protected override Stream? Open(string relative)
    {
        return _assembly.GetManifestResourceStream(_prefix + relative.Replace('/', _separator));
    }
}

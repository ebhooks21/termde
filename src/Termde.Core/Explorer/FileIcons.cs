/**
* FileIcons.cs
* Author: Eric Hooks, 2026
* Purpose: The Explorer's icons for files and folders: Nerd Font glyphs by file name or
* extension (codepoints from Nerd Fonts 3.5.1, all in the Basic Multilingual Plane, so each
* is one character and one cell), and none in the Unicode and ASCII styles, where the
* marks before folders and the folders' color tell folders from files.
*/

using System.Collections.Frozen;
using Termde.Sdk.Views;

namespace Termde.Core.Explorer;

/**
* <summary>
* Gives the icon for a file or folder.
* </summary>
*/
public static class FileIcons
{
    /** <summary>A closed folder: Font Awesome's folder.</summary> */
    public static readonly Icon Folder = Glyph('\uF07B');

    /** <summary>An expanded folder: Font Awesome's open folder.</summary> */
    public static readonly Icon OpenFolder = Glyph('\uF07C');

    /** <summary>A file of a type without its own icon: Seti's default file.</summary> */
    public static readonly Icon File = Glyph('\uE64E');

    /** <summary>Icons for whole file names, which win over their extensions; case ignored.</summary> */
    private static readonly FrozenDictionary<string, Icon> Names = Table(
        ('\uE702', [".gitignore", ".gitattributes", ".gitmodules", ".gitkeep", ".mailmap"]),
        ('\uE652', [".editorconfig"]),
        ('\uE650', ["Dockerfile", "Containerfile", ".dockerignore", "docker-compose.yml", "docker-compose.yaml", "compose.yml", "compose.yaml"]),
        ('\uE673', ["Makefile", "GNUmakefile"]),
        ('\uE794', ["CMakeLists.txt"]),
        ('\uE60A', ["LICENSE", "LICENSE.md", "LICENSE.txt", "LICENCE", "COPYING"]),
        ('\uE71E', ["package.json", "package-lock.json", ".npmrc"]),
        ('\uE849', ["nuget.config", "Directory.Packages.props"]),
        ('\uF023', ["yarn.lock", "pnpm-lock.yaml", "Cargo.lock", "packages.lock.json"]));

    /** <summary>Icons for extensions, without their dot; case ignored.</summary> */
    private static readonly FrozenDictionary<string, Icon> Extensions = Table(
        ('\uE648', ["cs", "csx"]),
        ('\uE7A7', ["fs", "fsx", "fsi"]),
        ('\uE70C', ["sln", "slnx", "csproj", "fsproj", "vbproj", "props", "targets"]),
        ('\uE60C', ["js", "mjs", "cjs"]),
        ('\uE625', ["jsx", "tsx"]),
        ('\uE628', ["ts", "mts", "cts"]),
        ('\uE60B', ["json", "jsonc"]),
        ('\uE609', ["md", "markdown"]),
        ('\uE606', ["py", "pyi"]),
        ('\uE7A8', ["rs"]),
        ('\uE627', ["go"]),
        ('\uE60E', ["html", "htm"]),
        ('\uE614', ["css"]),
        ('\uE603', ["scss", "sass"]),
        ('\uE691', ["sh", "bash", "zsh", "fish"]),
        ('\uE683', ["ps1", "psm1", "psd1"]),
        ('\uE6B2', ["toml"]),
        ('\uE6A8', ["yml", "yaml"]),
        ('\uE619', ["xml", "xaml", "axaml", "resx"]),
        ('\uE649', ["c", "h"]),
        ('\uE646', ["cpp", "cc", "cxx", "hpp", "hh", "hxx"]),
        ('\uE66D', ["java"]),
        ('\uE634', ["kt", "kts"]),
        ('\uE68E', ["scala", "sc"]),
        ('\uE660', ["gradle"]),
        ('\uE620', ["lua"]),
        ('\uE605', ["rb"]),
        ('\uE608', ["php"]),
        ('\uE699', ["swift"]),
        ('\uE64C', ["dart"]),
        ('\uE61F', ["hs", "lhs"]),
        ('\uE62D', ["ex", "exs"]),
        ('\uE624', ["jl"]),
        ('\uE68A', ["r"]),
        ('\uE67E', ["pl", "pm"]),
        ('\uE642', ["clj", "cljs", "cljc", "edn"]),
        ('\uE8EF', ["zig"]),
        ('\uE843', ["nix"]),
        ('\uE62B', ["vim"]),
        ('\uE8B7', ["svelte"]),
        ('\uE6A0', ["vue"]),
        ('\uE7C4', ["db", "sqlite", "sqlite3"]),
        ('\uF1C0', ["sql"]),
        ('\uE64A', ["csv", "tsv"]),
        ('\uF0F6', ["txt", "log"]),
        ('\uE60D', ["png", "jpg", "jpeg", "gif", "bmp", "ico", "webp"]),
        ('\uE698', ["svg"]),
        ('\uE67D', ["pdf"]),
        ('\uE6AA', ["zip", "tar", "gz", "tgz", "xz", "bz2", "7z", "rar", "zst"]),
        ('\uF023', ["lock"]),
        ('\uE659', ["ttf", "otf", "woff", "woff2"]));

    /**
    * <summary>
    * The icon for a file: by its whole name, then by its extension, then the default.
    * </summary>
    * <param name="name">The file's name.</param>
    * <returns>The icon.</returns>
    */
    public static Icon For(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (Names.TryGetValue(name, out Icon? icon))
        {
            return icon;
        }

        int dot = name.LastIndexOf('.');
        return dot > 0 && Extensions.TryGetValue(name[(dot + 1)..], out icon) ? icon : File;
    }

    /**
    * <summary>
    * Makes an icon drawn only in the Nerd Font style.
    * </summary>
    * <param name="glyph">The Nerd Font glyph.</param>
    * <returns>The icon, with no glyph in the other styles.</returns>
    */
    private static Icon Glyph(char glyph)
    {
        return new Icon(glyph.ToString(), string.Empty, string.Empty);
    }

    /**
    * <summary>
    * Makes a lookup table from glyphs and the names or extensions that take them.
    * </summary>
    * <param name="rows">Each glyph with its names.</param>
    * <returns>The table, ignoring case.</returns>
    */
    private static FrozenDictionary<string, Icon> Table(params (char Glyph, string[] Keys)[] rows)
    {
        return rows
            .SelectMany(row => row.Keys.Select(key => (Key: key, Icon: Glyph(row.Glyph))))
            .ToFrozenDictionary(entry => entry.Key, entry => entry.Icon, StringComparer.OrdinalIgnoreCase);
    }
}

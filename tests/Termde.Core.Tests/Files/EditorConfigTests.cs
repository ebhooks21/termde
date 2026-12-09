/**
* EditorConfigTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for .editorconfig support: globs as the specification defines them, reading
* files, resolving properties through nested folders up to a root, unset values, the
* indentation values derived, and the typed properties termde uses.
*/

using Termde.Core.Files;
using Termde.Sdk.Text;

namespace Termde.Core.Tests.Files;

/**
* <summary>
* Tests for <see cref="EditorConfig"/>, <see cref="EditorConfigProperties"/>, and the section globs.
* </summary>
*/
public sealed class EditorConfigTests : IDisposable
{
    /** <summary>A folder for the test's files.</summary> */
    private readonly string _folder = Directory.CreateTempSubdirectory("termde-editorconfig-").FullName;

    /**
    * <summary>
    * Globs match paths as the EditorConfig specification says.
    * </summary>
    * <param name="glob">The section name.</param>
    * <param name="path">The path relative to the .editorconfig file.</param>
    * <param name="matches">Whether it matches.</param>
    */
    [Theory]
    [InlineData("*", "a.txt", true)]
    [InlineData("*", "dir/a.txt", true)]
    [InlineData("*.js", "a.js", true)]
    [InlineData("*.js", "lib/a.js", true)]
    [InlineData("*.js", "a.jsx", false)]
    [InlineData("lib/*.js", "lib/a.js", true)]
    [InlineData("lib/*.js", "lib/x/a.js", false)]
    [InlineData("lib/*.js", "src/lib/a.js", false)]
    [InlineData("lib/**.js", "lib/x/y/a.js", true)]
    [InlineData("/a.txt", "a.txt", true)]
    [InlineData("/a.txt", "d/a.txt", false)]
    [InlineData("a/**/b.txt", "a/b.txt", true)]
    [InlineData("a/**/b.txt", "a/x/y/b.txt", true)]
    [InlineData("**/b.txt", "b.txt", true)]
    [InlineData("**/b.txt", "x/b.txt", true)]
    [InlineData("?.c", "a.c", true)]
    [InlineData("?.c", "ab.c", false)]
    [InlineData("[ab].c", "a.c", true)]
    [InlineData("[!ab].c", "a.c", false)]
    [InlineData("[!ab].c", "c.c", true)]
    [InlineData("[a-c].c", "b.c", true)]
    [InlineData("a[b", "a[b", true)]
    [InlineData("{a,b}.c", "a.c", true)]
    [InlineData("{a,b}.c", "c.c", false)]
    [InlineData("{a,{b,c}}.d", "c.d", true)]
    [InlineData("{single}.c", "{single}.c", true)]
    [InlineData("{single}.c", "single.c", false)]
    [InlineData("file{1..3}.c", "file2.c", true)]
    [InlineData("file{1..3}.c", "file4.c", false)]
    [InlineData("file{-2..2}.c", "file-1.c", true)]
    [InlineData("\\*.c", "*.c", true)]
    [InlineData("\\*.c", "a.c", false)]
    [InlineData("*.{js,py}", "x/a.py", true)]
    [InlineData("{package.json,.travis.yml}", "package.json", true)]
    [InlineData("a b.txt", "a b.txt", true)]
    public void GlobsMatchAsSpecified(string glob, string path, bool matches)
    {
        Assert.Equal(matches, EditorConfigGlob.Parse(glob).IsMatch(path));
    }

    /**
    * <summary>
    * Files are read as sections of properties: comments and lines without "=" are skipped,
    * root is read only before the first section, and keys and known values are lowercase.
    * </summary>
    */
    [Fact]
    public void FilesAreReadAsSections()
    {
        EditorConfigDocument document = EditorConfig.Parse("# top\r\nroot = TRUE\r\n\r\n[*.cs]\r\n; comment\r\nIndent_Style = Space\r\nnot a property\r\nmy_key = Mixed Case\r\n[*.md]\r\nroot = false\r\n");

        Assert.True(document.Root);
        Assert.Equal(2, document.Sections.Count);
        Assert.Equal(
            [new KeyValuePair<string, string>("indent_style", "space"), new KeyValuePair<string, string>("my_key", "Mixed Case")],
            document.Sections[0].Properties);
        Assert.True(document.Sections[0].Glob.IsMatch("src/a.cs"));
        Assert.Equal([new KeyValuePair<string, string>("root", "false")], document.Sections[1].Properties);
    }

    /**
    * <summary>
    * Nearer files and later sections win, and files above the root are not read.
    * </summary>
    */
    [Fact]
    public void NearerFilesWin()
    {
        Write(".editorconfig", "[*]\nend_of_line = crlf\n");
        Write("project/.editorconfig", "root = true\n[*]\nindent_style = space\nindent_size = 4\n[*.md]\ntrim_trailing_whitespace = false\n");
        Write("project/docs/.editorconfig", "[*.md]\nindent_size = 2\n[*]\ncharset = latin1\n");

        EditorConfigProperties properties = EditorConfig.Resolve(Path.Combine(_folder, "project", "docs", "guide", "readme.md"));

        Assert.Equal(IndentStyle.Space, properties.IndentStyle);
        Assert.Equal(2, properties.IndentSize);
        Assert.Equal(2, properties.TabWidth);
        Assert.False(properties.TrimTrailingWhitespace);
        Assert.Equal(FileEncoding.Latin1, properties.Charset);
        Assert.Null(properties.EndOfLine);
        Assert.Null(properties.InsertFinalNewline);
    }

    /**
    * <summary>
    * A value of "unset" removes a property set further away.
    * </summary>
    */
    [Fact]
    public void UnsetRemovesProperties()
    {
        Write(".editorconfig", "root = true\n[*]\nindent_size = 4\nend_of_line = lf\n");
        Write("sub/.editorconfig", "[*]\nindent_size = unset\n");

        EditorConfigProperties properties = EditorConfig.Resolve(Path.Combine(_folder, "sub", "a.txt"));

        Assert.False(properties.Values.ContainsKey("indent_size"));
        Assert.Equal(LineEnding.Lf, properties.EndOfLine);
    }

    /**
    * <summary>
    * Indentation values are derived from each other as the specification says.
    * </summary>
    * <param name="lines">The section's properties.</param>
    * <param name="indentSize">The indent size expected.</param>
    * <param name="tabWidth">The tab width expected.</param>
    */
    [Theory]
    [InlineData("indent_style = tab", null, null)]
    [InlineData("indent_style = tab\ntab_width = 8", 8, 8)]
    [InlineData("indent_size = 3", 3, 3)]
    [InlineData("indent_size = 2\ntab_width = 8", 2, 8)]
    [InlineData("indent_size = tab\ntab_width = 4", 4, 4)]
    [InlineData("indent_size = big", null, null)]
    public void IndentationIsDerived(string lines, int? indentSize, int? tabWidth)
    {
        Write(".editorconfig", "root = true\n[*]\n" + lines + "\n");

        EditorConfigProperties properties = EditorConfig.Resolve(Path.Combine(_folder, "a.txt"));

        Assert.Equal(indentSize, properties.IndentSize);
        Assert.Equal(tabWidth, properties.TabWidth);
    }

    /**
    * <summary>
    * The properties termde uses are read as their types; values it does not understand are null.
    * </summary>
    */
    [Fact]
    public void PropertiesHaveTypes()
    {
        Write(".editorconfig", "root = true\n[*.a]\nend_of_line = CRLF\ncharset = utf-8-bom\ntrim_trailing_whitespace = true\ninsert_final_newline = false\nindent_style = tab\n[*.b]\nend_of_line = native\ncharset = klingon\ntrim_trailing_whitespace = maybe\nindent_style = both\n");

        EditorConfigProperties a = EditorConfig.Resolve(Path.Combine(_folder, "x.a"));
        EditorConfigProperties b = EditorConfig.Resolve(Path.Combine(_folder, "x.b"));

        Assert.Equal(LineEnding.CrLf, a.EndOfLine);
        Assert.Equal(FileEncoding.Utf8Bom, a.Charset);
        Assert.True(a.TrimTrailingWhitespace);
        Assert.False(a.InsertFinalNewline);
        Assert.Equal(IndentStyle.Tab, a.IndentStyle);
        Assert.Null(b.EndOfLine);
        Assert.Null(b.Charset);
        Assert.Null(b.TrimTrailingWhitespace);
        Assert.Null(b.IndentStyle);
    }

    /**
    * <summary>
    * A file with no .editorconfig in its folders has no properties.
    * </summary>
    */
    [Fact]
    public void FilesWithoutEditorConfigHaveNoProperties()
    {
        Write("other/.editorconfig", "root = true\n[*]\nindent_size = 4\n");

        Assert.False(EditorConfig.Resolve(Path.Combine(_folder, "project", "a.txt")).Values.ContainsKey("indent_size"));
        Assert.Empty(EditorConfigProperties.Empty.Values);
    }

    /**
    * <summary>
    * Removes the test's files.
    * </summary>
    */
    public void Dispose()
    {
        Directory.Delete(_folder, recursive: true);
    }

    /**
    * <summary>
    * Writes a file under the test's folder.
    * </summary>
    * <param name="path">The file, relative to the folder.</param>
    * <param name="text">Its text.</param>
    */
    private void Write(string path, string text)
    {
        string file = Path.Combine(_folder, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }
}

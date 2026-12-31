/**
* ProtocolTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the conversions between termde and the protocol: places in a text, files'
* addresses, and the root folders of projects.
*/

using Termde.Core.Text;
using Termde.Lsp.Protocol;
using Termde.Sdk.Text;

namespace Termde.Lsp.Tests;

/**
* <summary>
* Tests for <see cref="Positions"/>, <see cref="DocumentUri"/>, and <see cref="ProjectRoot"/>.
* </summary>
*/
public sealed class ProtocolTests : IDisposable
{
    /** <summary>A folder for the test's files.</summary> */
    private readonly string _folder = Directory.CreateTempSubdirectory("termde-lsp-").FullName;

    /** <inheritdoc/> */
    public void Dispose()
    {
        Directory.Delete(_folder, recursive: true);
    }

    /** <summary>Columns are the server's own units, and come back the same.</summary> */
    [Theory]
    [InlineData(0, 0, 0, 0)]
    [InlineData(0, 1, 1, 1)]
    [InlineData(0, 2, 2, 3)]
    [InlineData(0, 4, 4, 7)]
    [InlineData(0, 5, 5, 8)]
    [InlineData(1, 1, 1, 3)]
    public void PlacesAreConverted(int line, int column, int utf16, int utf8)
    {
        // a é 😀 b, then 日
        TextSnapshot text = TextBuffer.FromText("aé😀b\n日").Current;
        TextPosition position = new(line, column);

        Assert.Equal(new LspPosition(line, utf16), Positions.ToServer(text, position, PositionEncoding.Utf16));
        Assert.Equal(new LspPosition(line, utf8), Positions.ToServer(text, position, PositionEncoding.Utf8));
        Assert.Equal(position, Positions.FromServer(text, new LspPosition(line, utf16), PositionEncoding.Utf16));
        Assert.Equal(position, Positions.FromServer(text, new LspPosition(line, utf8), PositionEncoding.Utf8));
    }

    /** <summary>A server's place outside the text, or inside a character, is the nearest before it.</summary> */
    [Theory]
    [InlineData(0, 99, 0, 5)]
    [InlineData(9, 0, 1, 1)]
    [InlineData(-1, 4, 0, 0)]
    [InlineData(0, -4, 0, 0)]
    public void APlaceOutsideIsMovedIn(int line, int character, int expectedLine, int expectedColumn)
    {
        TextSnapshot text = TextBuffer.FromText("aé😀b\n日").Current;

        Assert.All([PositionEncoding.Utf16, PositionEncoding.Utf8], encoding =>
            Assert.Equal(new TextPosition(expectedLine, expectedColumn), Positions.FromServer(text, new LspPosition(line, character), encoding)));
        Assert.Equal(new TextPosition(0, 2), Positions.FromServer(text, new LspPosition(0, 5), PositionEncoding.Utf8));
        Assert.Equal(new TextRange(new TextPosition(0, 1), new TextPosition(1, 1)), Positions.FromServer(text, new LspRange(new LspPosition(0, 1), new LspPosition(1, 3)), PositionEncoding.Utf8));
    }

    /** <summary>Paths are escaped, and read back from any way of escaping them.</summary> */
    [Theory]
    [InlineData("/home/me/a b.cs", "file:///home/me/a%20b.cs")]
    [InlineData("/c#/50%/%20/é?.cs", "file:///c%23/50%25/%2520/%C3%A9%3F.cs")]
    [InlineData("/", "file:///")]
    public void PathsAreAddresses(string path, string uri)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Uses POSIX paths.");
        Assert.Equal(uri, DocumentUri.FromPath(path));
        Assert.Equal(path, DocumentUri.ToPath(uri));
    }

    /** <summary>Other ways to write an address are read too, and those of no file have no path.</summary> */
    [Theory]
    [InlineData("file://localhost/a/b.cs", "/a/b.cs")]
    [InlineData("FILE:///a/(b).cs", "/a/(b).cs")]
    [InlineData("untitled:Untitled-1", null)]
    [InlineData("csharp:/metadata/a.cs", null)]
    public void AddressesAreRead(string uri, string? path)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Uses POSIX paths.");
        Assert.Equal(path, DocumentUri.ToPath(uri));
    }

    /** <summary>A project's root is the nearest folder with the first marker found, inside the workspace's folder when the file is in it.</summary> */
    [Theory]
    [InlineData("*.sln,*.proj", "in/a/b", "in")]
    [InlineData("*.proj,*.sln", "in/a/b", "in/a")]
    [InlineData(".git", "in/a/b", "in")]
    [InlineData("none,?.proj", "in/a/b", "in/a")]
    [InlineData("outer", "in/a/b", "in")]
    [InlineData("outer", "out/c", "")]
    [InlineData("none", "out/c", null)]
    [InlineData("", "out/c", null)]
    [InlineData("", "in/a", "in")]
    public void AProjectsRootIsFound(string markers, string folder, string? expected)
    {
        foreach (string file in (string[])["outer", "in/all.sln", "in/.git/HEAD", "in/a/a.proj", "in/a/b/x.cs", "out/c/x.cs"])
        {
            string path = Path.Combine(_folder, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, string.Empty);
        }

        string? root = ProjectRoot.Find(Path.Combine(_folder, folder, "x.cs"), markers.Split(',', StringSplitOptions.RemoveEmptyEntries), [Path.Combine(_folder, "in"), "/elsewhere"]);

        Assert.Equal(expected is null ? null : Path.Combine(_folder, expected).TrimEnd('/'), root);
    }

    /** <summary>A section of the settings is found by its name, whole or in parts.</summary> */
    [Theory]
    [InlineData("a", """{"b":{"c":1}}""")]
    [InlineData("a.b.c", "1")]
    [InlineData("x.y", "2")]
    [InlineData("x.y.z", null)]
    [InlineData("p.q.r", "3")]
    [InlineData("none", null)]
    public void ASectionIsFound(string section, string? expected)
    {
        System.Text.Json.Nodes.JsonObject settings = System.Text.Json.Nodes.JsonNode.Parse("""{ "a": { "b": { "c": 1 } }, "x.y": 2, "p.q": { "r": 3 } }""")!.AsObject();

        Assert.Equal(expected, LspClient.FindSection(settings, section)?.ToJsonString());
    }
}

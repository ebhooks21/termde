/**
* NavigationReaderTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests reading what servers write about code, in each of the shapes they use.
*/

using System.Text.Json.Nodes;
using Termde.Core.Text;
using Termde.Lsp.Protocol;
using Termde.Sdk.Navigation;
using Termde.Sdk.Text;

namespace Termde.Lsp.Tests;

/**
* <summary>
* Tests for <see cref="NavigationReader"/>.
* </summary>
*/
public sealed class NavigationReaderTests
{
    /**
    * <summary>
    * What a name means is read in every shape there is.
    * </summary>
    * <param name="contents">What the server writes.</param>
    * <param name="expected">The notes: M for Markdown and P for plain, each with its text.</param>
    */
    [Theory]
    [InlineData("""{ "kind": "markdown", "value": "a" }""", "Ma")]
    [InlineData("""{ "kind": "plaintext", "value": "a" }""", "Pa")]
    [InlineData("""{ "language": "c", "value": "int *a" }""", "Pint *a")]
    [InlineData("\"a\"", "Ma")]
    [InlineData("""["a", { "language": "c", "value": "b" }, " "]""", "Ma;Pb")]
    [InlineData("""{ "kind": "markdown", "value": "" }""", "")]
    [InlineData("null", "")]
    [InlineData("5", "")]
    public void NotesAreRead(string contents, string expected)
    {
        Assert.Equal(expected, string.Join(';', NavigationReader.ReadNotes(JsonNode.Parse(contents)).Select(note => (note.IsMarkdown ? "M" : "P") + note.Text)));
    }

    /**
    * <summary>
    * The parameter at the cursor is found by its place, or by its name where that is a word
    * after the parameters before it.
    * </summary>
    * <param name="help">What the server writes.</param>
    * <param name="expected">The signature that fits, its parameter in brackets.</param>
    */
    [Theory]
    [InlineData("""{ "signatures": [{ "label": "add(int a, int b)", "parameters": [{ "label": [4, 9] }, { "label": [11, 16] }] }], "activeParameter": 1 }""", "add(int a, [int b])")]
    [InlineData("""{ "signatures": [{ "label": "int A.a(int a, int b)", "parameters": [{ "label": "a" }, { "label": "b" }] }], "activeParameter": 0 }""", "int A.a(int [a], int b)")]
    [InlineData("""{ "signatures": [{ "label": "f(x: x, y)", "parameters": [{ "label": "x: x" }, { "label": "y" }], "activeParameter": 1 }], "activeParameter": 0 }""", "f(x: x, [y])")]
    [InlineData("""{ "signatures": [{ "label": "f()" }, { "label": "f(a)", "parameters": [{ "label": "a" }] }], "activeSignature": 1 }""", "f([a])")]
    [InlineData("""{ "signatures": [{ "label": "f(a)", "parameters": [{ "label": "a" }] }], "activeSignature": 7, "activeParameter": 3 }""", "f(a)")]
    [InlineData("""{ "signatures": [{ "label": "f(a)", "parameters": [{ "label": [2, 90] }] }] }""", "f(a)")]
    [InlineData("""{ "signatures": [] }""", null)]
    [InlineData("null", null)]
    public void SignaturesAreRead(string help, string? expected)
    {
        CodeSignatures? read = NavigationReader.ReadSignatures(JsonNode.Parse(help));
        CodeSignature? active = read?.Signatures[read.Active];
        Assert.Equal(expected, active?.Parameter is { } parameter ? active.Label.Insert(parameter.End, "]").Insert(parameter.Offset, "[") : active?.Label);
    }

    /**
    * <summary>
    * Places are read alone, in a list, and as links, of which the name counts.
    * </summary>
    * <param name="answer">What the server writes; R1 and R2 stand for ranges.</param>
    * <param name="expected">Each place's address and line.</param>
    */
    [Theory]
    [InlineData("""{ "uri": "a", "range": R1 }""", "a1")]
    [InlineData("""[{ "uri": "a", "range": R1 }, { "uri": "b", "range": R2 }, { "uri": "c" }]""", "a1 b2")]
    [InlineData("""[{ "targetUri": "a", "targetRange": R1, "targetSelectionRange": R2 }]""", "a2")]
    [InlineData("null", "")]
    public void PlacesAreRead(string answer, string expected)
    {
        Assert.Equal(expected, string.Join(' ', NavigationReader.ReadLocations(Parse(answer)).Select(place => $"{place.Uri}{place.Range.Start.Line}")));
    }

    /**
    * <summary>
    * Changes to several files are read in both shapes, and refused when files would come or go.
    * </summary>
    * <param name="answer">What the server writes.</param>
    * <param name="expected">Each file's address, version, and count of changes.</param>
    */
    [Theory]
    [InlineData("""{ "changes": { "a": [{ "range": R1, "newText": "x" }], "b": [] } }""", "a::1 b::0")]
    [InlineData("""{ "documentChanges": [{ "textDocument": { "uri": "a", "version": 3 }, "edits": [{}, {}] }] }""", "a:3:2")]
    [InlineData("""{ "documentChanges": [{ "kind": "rename", "oldUri": "a", "newUri": "b" }] }""", null)]
    [InlineData("null", "")]
    public void ChangesAreRead(string answer, string? expected)
    {
        IReadOnlyList<(string Uri, int? Version, JsonArray Edits)>? read = NavigationReader.ReadWorkspaceEdit(Parse(answer));
        Assert.Equal(expected, read is null ? null : string.Join(' ', read.Select(file => $"{file.Uri}:{file.Version}:{file.Edits.Count}")));
    }

    /** <summary>What a file declares is read as a tree without the variables of functions, and as the older flat list.</summary> */
    [Fact]
    public void SymbolsAreRead()
    {
        ITextSnapshot text = TextBuffer.FromText("a\nb\nc\nd\n").Current;
        JsonNode? tree = Parse("""
            [
                { "name": "g", "kind": 12, "range": R2, "selectionRange": R2, "children": [{ "name": "v", "kind": 13, "range": R2, "selectionRange": R2 }] },
                { "name": "C", "kind": 5, "range": R1, "selectionRange": R1, "children": [{ "name": "v", "kind": 13, "range": R1, "selectionRange": R1 }] }
            ]
            """);
        Assert.Equal(["0 C class 1", "1 v variable 1", "0 g function 2"], Written(tree));
        Assert.Equal(["0 x method 2"], Written(Parse("""[{ "name": "x", "kind": 6, "location": { "uri": "a", "range": R2 } }, { "name": "" }]""")));
        Assert.Empty(Written(null));

        IEnumerable<string> Written(JsonNode? answer)
        {
            return NavigationReader.ReadSymbols(answer, text, PositionEncoding.Utf16).Select(symbol => $"{symbol.Depth} {symbol.Name} {symbol.Kind} {symbol.Range.Start.Line}");
        }
    }

    /**
    * <summary>
    * Parses what a server writes.
    * </summary>
    * <param name="json">The JSON; R1 and R2 stand for ranges in the lines 1 and 2.</param>
    * <returns>What it says.</returns>
    */
    private static JsonNode? Parse(string json)
    {
        return JsonNode.Parse(json.Replace("R1", Range(1), StringComparison.Ordinal).Replace("R2", Range(2), StringComparison.Ordinal));

        static string Range(int line)
        {
            return $$"""{ "start": { "line": {{line}}, "character": 0 }, "end": { "line": {{line}}, "character": 1 } }""";
        }
    }
}

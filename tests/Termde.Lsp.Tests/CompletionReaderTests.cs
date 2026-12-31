/**
* CompletionReaderTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests reading what servers answer for completions, in the shapes real ones use.
*/

using System.Text.Json.Nodes;
using Termde.Core.Text;
using Termde.Lsp.Protocol;
using Termde.Sdk.Completion;
using Termde.Sdk.Text;

namespace Termde.Lsp.Tests;

/**
* <summary>
* Tests for <see cref="CompletionReader"/>.
* </summary>
*/
public sealed class CompletionReaderTests
{
    /** <summary>The text asked about.</summary> */
    private static readonly TextSnapshot _text = TextBuffer.FromText("é😀.ab\nx").Current;

    /** <summary>An item says everything itself.</summary> */
    [Fact]
    public void AnItemIsRead()
    {
        CompletionItem item = Assert.Single(Read("""
            [{ "label": "abs", "kind": 3, "labelDetails": { "detail": "(x)", "description": "math" }, "detail": "int abs(int x)", "filterText": ".abs", "sortText": "1",
               "textEdit": { "range": { "start": { "line": 0, "character": 3 }, "end": { "line": 0, "character": 6 } }, "newText": ".abs" },
               "documentation": { "kind": "markdown", "value": "Good" }, "tags": [1], "preselect": true,
               "additionalTextEdits": [{ "range": { "start": { "line": 1, "character": 0 }, "end": { "line": 1, "character": 1 } }, "newText": "a\r\nb" }, { "newText": "lost" }] }]
            """).Items);
        Assert.Equal(new TextSpan(3, 3), item.Replaced);
        Assert.Equal((CompletionItemKind.Function, "(x)", "math", "int abs(int x)", ".abs", "1", ".abs"), (item.Kind, item.Signature, item.Description, item.Detail, item.FilterText, item.SortText, item.NewText));
        Assert.Equal(("Good", true, true, true), (item.Documentation, item.IsMarkdown, item.IsDeprecated, item.IsLikeliest));
        Assert.Equal(new TextEdit(7, 1, "a\nb"), Assert.Single(item.OtherEdits));
    }

    /** <summary>A list says what its items have in common, as Roslyn's does.</summary> */
    [Fact]
    public void AListHasDefaults()
    {
        CompletionAnswer answer = Read("""
            { "isIncomplete": true,
              "itemDefaults": { "editRange": { "start": { "line": 0, "character": 4 }, "end": { "line": 0, "character": 6 } }, "data": 7, "insertTextFormat": 2 },
              "items": [{ "label": "one", "textEditText": "one($1)$0" }, { "label": "two", "insertText": "2", "insertTextFormat": 1, "data": 8 }, { "label": "three" }, { "label": 4 }, { "label": "" }, null, "x"] }
            """);
        Assert.True(answer.IsIncomplete);
        Assert.Equal([("one", "one()"), ("two", "2"), ("three", null), ("4", null)], answer.Items.Select(item => (item.Label, item.NewText)));
        Assert.All(answer.Items, item => Assert.Equal((new TextSpan(4, 2), CompletionItemKind.Text), (item.Replaced, item.Kind)));
        Assert.All(answer.Items, item => Assert.Equal("7", item.Data));
    }

    /** <summary>What marks clangd's labels goes, a range may be for inserting and replacing, and a detail stands in for a description.</summary> */
    [Fact]
    public void OtherShapesAreRead()
    {
        CompletionItem item = Assert.Single(Read("""
            { "items": [{ "label": "•printf", "kind": 99, "detail": "int\nmore", "deprecated": true, "documentation": "Plain",
                          "textEdit": { "newText": "printf", "insert": { "start": { "line": 0, "character": 4 }, "end": { "line": 0, "character": 5 } }, "replace": { "start": { "line": 0, "character": 4 }, "end": { "line": 0, "character": 6 } } } }] }
            """).Items);
        Assert.Equal(("printf", "int", "int\nmore", new TextSpan(4, 1), CompletionItemKind.Text, true), (item.Label, item.Description, item.Detail, item.Replaced, item.Kind, item.IsDeprecated));
        Assert.Equal(("Plain", false), (item.Documentation, item.IsMarkdown));
    }

    /** <summary>What is no list is an empty one.</summary> */
    [Fact]
    public void NothingIsEmpty()
    {
        Assert.Empty(CompletionReader.Read(null, _text, PositionEncoding.Utf16, false, (_, _) => null).Items);
        Assert.Empty(Read("3").Items);
        Assert.Empty(Read("""{ "items": 3 }""").Items);
    }

    /**
    * <summary>
    * Places to fill in become what they suggest.
    * </summary>
    * <param name="snippet">The text with places.</param>
    * <param name="expected">The plain text.</param>
    */
    [Theory]
    [InlineData("for (${1:item} in $2) { $0 }", "for (item in ) {  }")]
    [InlineData("${1:a${2:b}c}d", "abcd")]
    [InlineData("${1|one,two|} ${2} ${TM_FILENAME}x", "one  x")]
    [InlineData("\\$5 \\} \\\\ \\n { } $ $x", "$5 } \\ \\n { } $ $x")]
    [InlineData("${1", "")]
    [InlineData("${1:open", "open")]
    public void SnippetsBecomePlain(string snippet, string expected)
    {
        Assert.Equal(expected, CompletionReader.ToPlainText(snippet));
    }

    /**
    * <summary>
    * Reads an answer.
    * </summary>
    * <param name="json">The answer.</param>
    * <returns>The completions, each with the list's data as text.</returns>
    */
    private static CompletionAnswer Read(string json)
    {
        return CompletionReader.Read(JsonNode.Parse(json), _text, PositionEncoding.Utf16, canResolve: true, (_, data) => data?.ToString());
    }
}

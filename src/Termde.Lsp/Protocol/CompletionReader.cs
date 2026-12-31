/**
* CompletionReader.cs
* Author: Eric Hooks, 2026
* Purpose: Reads the completions a language server answers with, leaving out what cannot be
* read rather than the rest of them.
*/

using System.Text;
using System.Text.Json.Nodes;
using Termde.Sdk.Completion;
using Termde.Sdk.Text;

namespace Termde.Lsp.Protocol;

/**
* <summary>
* Reads the protocol's <c>CompletionList</c> and <c>CompletionItem</c> objects.
* </summary>
*/
public static class CompletionReader
{
    /** <summary>The number of a text with places to fill in.</summary> */
    private const int SnippetFormat = 2;

    /**
    * <summary>
    * Reads a list of completions.
    * </summary>
    * <param name="answer">The protocol's list of items, or its object with one; null for none.</param>
    * <param name="text">The text asked about.</param>
    * <param name="encoding">What the server counts columns in.</param>
    * <param name="canResolve">Whether the server says more about an item when asked.</param>
    * <param name="source">Makes what is kept with an item, from the item as the server wrote it, with the data it has from the list.</param>
    * <returns>The completions.</returns>
    */
    public static CompletionAnswer Read(JsonNode? answer, ITextSnapshot text, PositionEncoding encoding, bool canResolve, Func<JsonObject, JsonNode?, object?> source)
    {
        ArgumentNullException.ThrowIfNull(source);
        JsonObject? list = answer as JsonObject;
        JsonObject? defaults = list?["itemDefaults"] as JsonObject;
        TextSpan? replaced = ReadSpan(defaults?["editRange"], text, encoding);
        int? format = DiagnosticReader.NumberOf(defaults?["insertTextFormat"]);
        List<CompletionItem> items = [];
        foreach (JsonNode? node in (list?["items"] ?? answer) as JsonArray ?? [])
        {
            if (node is not JsonObject item || DiagnosticReader.TextOf(item["label"])?.Trim(' ', '•') is not { Length: > 0 } label)
            {
                continue;
            }

            JsonObject? edit = item["textEdit"] as JsonObject;
            JsonObject? beside = item["labelDetails"] as JsonObject;
            string detail = DiagnosticReader.TextOf(item["detail"]) ?? string.Empty;
            string? newText = DiagnosticReader.TextOf(edit?["newText"])
                ?? (replaced is null ? null : DiagnosticReader.TextOf(item["textEditText"]))
                ?? DiagnosticReader.TextOf(item["insertText"]);
            if (newText is not null && (DiagnosticReader.NumberOf(item["insertTextFormat"]) ?? format) == SnippetFormat)
            {
                newText = ToPlainText(newText);
            }

            CompletionItem read = new(label)
            {
                Kind = DiagnosticReader.NumberOf(item["kind"]) is { } number && Enum.IsDefined((CompletionItemKind)number) ? (CompletionItemKind)number : CompletionItemKind.Text,
                Signature = DiagnosticReader.TextOf(beside?["detail"]) ?? string.Empty,
                Description = OneLine(DiagnosticReader.TextOf(beside?["description"]) ?? detail),
                FilterText = DiagnosticReader.TextOf(item["filterText"]),
                SortText = DiagnosticReader.TextOf(item["sortText"]),
                NewText = newText?.ReplaceLineEndings("\n"),
                Replaced = ReadSpan(edit, text, encoding) ?? replaced,
                IsDeprecated = IsTrue(item["deprecated"]) || (item["tags"] as JsonArray ?? []).Any(tag => DiagnosticReader.NumberOf(tag) == CompletionItemTagSupport.Deprecated),
                IsLikeliest = IsTrue(item["preselect"]),
                HasMore = canResolve,
                Data = source(item, defaults?["data"]),
            };
            items.Add(AddRest(read, item, text, encoding));
        }

        return new CompletionAnswer(items, IsTrue(list?["isIncomplete"]));
    }

    /**
    * <summary>
    * Adds what a server may tell of an item later: its declaration, its documentation, and what
    * else it changes.
    * </summary>
    * <param name="item">The item.</param>
    * <param name="told">What the server tells of it.</param>
    * <param name="text">The text asked about.</param>
    * <param name="encoding">What the server counts columns in.</param>
    * <returns>The item with them; what is not told stays.</returns>
    */
    public static CompletionItem AddRest(CompletionItem item, JsonObject told, ITextSnapshot text, PositionEncoding encoding)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(told);
        List<TextEdit> edits = [];
        foreach (JsonObject edit in (told["additionalTextEdits"] as JsonArray ?? []).OfType<JsonObject>())
        {
            if (ReadSpan(edit, text, encoding) is { } span && DiagnosticReader.TextOf(edit["newText"]) is { } added)
            {
                edits.Add(new TextEdit(span.Offset, span.Length, added.ReplaceLineEndings("\n")));
            }
        }

        JsonNode? documentation = told["documentation"];
        JsonObject? markup = documentation as JsonObject;
        string? read = DiagnosticReader.TextOf(markup?["value"] ?? documentation);
        return item with
        {
            Detail = DiagnosticReader.TextOf(told["detail"]) ?? item.Detail,
            Documentation = read ?? item.Documentation,
            IsMarkdown = read is null ? item.IsMarkdown : DiagnosticReader.TextOf(markup?["kind"]) == CompletionItemClientCapabilities.Markdown,
            OtherEdits = edits.Count > 0 ? edits : item.OtherEdits,
        };
    }

    /**
    * <summary>
    * Writes a text with places to fill in as plain text: each place as what it suggests, or
    * nothing. termde says it takes none, which some servers do not mind.
    * </summary>
    * <param name="snippet">The text, as <c>for (${1:item} in $2) { $0 }</c>.</param>
    * <returns>The text, as <c>for (item in ) {  }</c>.</returns>
    */
    internal static string ToPlainText(string snippet)
    {
        StringBuilder plain = new();
        int places = 0;
        for (int index = 0; index < snippet.Length; index++)
        {
            char character = snippet[index];
            if (character == '\\' && index + 1 < snippet.Length && snippet[index + 1] is '$' or '}' or '\\' or ',' or '|')
            {
                plain.Append(snippet[++index]);
            }
            else if (character == '}' && places > 0)
            {
                places--;
            }
            else if (character != '$' || index + 1 == snippet.Length)
            {
                plain.Append(character);
            }
            else if (char.IsAsciiDigit(snippet[index + 1]))
            {
                index = PastWord(snippet, index + 1) - 1;
            }
            else if (snippet[index + 1] == '{')
            {
                int end = PastWord(snippet, index + 2);
                char next = end < snippet.Length ? snippet[end] : '}';
                int close = snippet.IndexOf('}', end);
                if (next == ':')
                {
                    // What it suggests may have places of its own
                    places++;
                    index = end;
                }
                else if (next == '|' && snippet.IndexOf('|', end + 1) is > 0 and int last)
                {
                    plain.Append(snippet[(end + 1)..last].Split(',')[0]);
                    index = Math.Max(last, snippet.IndexOf('}', last));
                }
                else
                {
                    index = close < 0 ? snippet.Length : close;
                }
            }
            else
            {
                plain.Append(character);
            }
        }

        return plain.ToString();
    }

    /**
    * <summary>
    * Finds the end of a place's number or name.
    * </summary>
    * <param name="snippet">The text.</param>
    * <param name="index">Where it starts.</param>
    * <returns>The index after it.</returns>
    */
    private static int PastWord(string snippet, int index)
    {
        while (index < snippet.Length && (char.IsAsciiLetterOrDigit(snippet[index]) || snippet[index] == '_'))
        {
            index++;
        }

        return index;
    }

    /**
    * <summary>
    * Reads the text an edit takes the place of: its range, or, of two, the one for inserting.
    * </summary>
    * <param name="value">The edit, the range, or the object with both ranges.</param>
    * <param name="text">The text.</param>
    * <param name="encoding">What the server counts columns in.</param>
    * <returns>The place; null when there is none.</returns>
    */
    private static TextSpan? ReadSpan(JsonNode? value, ITextSnapshot text, PositionEncoding encoding)
    {
        if (value is not JsonObject edit || DiagnosticReader.ReadRange(edit["range"] ?? edit["insert"] ?? edit) is not { } range)
        {
            return null;
        }

        TextRange place = Positions.FromServer(text, range, encoding);
        int start = text.GetOffset(place.Start);
        return TextSpan.FromBounds(start, Math.Max(start, text.GetOffset(place.End)));
    }

    /**
    * <summary>
    * Whether a value is true.
    * </summary>
    * <param name="value">The value.</param>
    * <returns>True when it is; false for anything else.</returns>
    */
    private static bool IsTrue(JsonNode? value)
    {
        return value is JsonValue flag && flag.TryGetValue(out bool isTrue) && isTrue;
    }

    /**
    * <summary>
    * Takes the first line of a text.
    * </summary>
    * <param name="text">The text.</param>
    * <returns>The line.</returns>
    */
    private static string OneLine(string text)
    {
        int end = text.AsSpan().IndexOfAny('\r', '\n');
        return end < 0 ? text : text[..end];
    }
}

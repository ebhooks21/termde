/**
* NavigationReader.cs
* Author: Eric Hooks, 2026
* Purpose: Reads what servers write about code: notes on names, how calls are written, places,
* changes, and what a document declares.
*/

using System.Text.Json;
using System.Text.Json.Nodes;
using Termde.Sdk.Navigation;
using Termde.Sdk.Text;

namespace Termde.Lsp.Protocol;

/**
* <summary>
* Reads the protocol's answers about code. What is not as the protocol says is left out.
* </summary>
*/
public static class NavigationReader
{
    /** <summary>The protocol's number of a variable among the kinds of symbols.</summary> */
    private const int VariableKind = 13;

    /** <summary>What the protocol's kinds of symbols are called, from 1.</summary> */
    private static readonly string[] SymbolKinds =
    [
        "file", "module", "namespace", "package", "class", "method", "property", "field", "constructor", "enum", "interface", "function", "variable",
        "constant", "string", "number", "boolean", "array", "object", "key", "null", "enum member", "struct", "event", "operator", "type parameter",
    ];

    /**
    * <summary>
    * Reads what a name means.
    * </summary>
    * <param name="contents">The contents of the protocol's <c>Hover</c>: marked up text, a text in Markdown, code in some language, or a list of those.</param>
    * <returns>The notes; none when there is nothing to read.</returns>
    */
    public static IReadOnlyList<CodeNote> ReadNotes(JsonNode? contents)
    {
        return contents is JsonArray list
            ? [.. list.SelectMany(ReadNotes)]
            : ReadNote(contents, isMarkdown: true) is { } note ? [note] : [];
    }

    /**
    * <summary>
    * Reads how a call is written.
    * </summary>
    * <param name="answer">The protocol's <c>SignatureHelp</c>; null for none.</param>
    * <returns>The ways to write it; null for none.</returns>
    */
    public static CodeSignatures? ReadSignatures(JsonNode? answer)
    {
        if (answer is not JsonObject help)
        {
            return null;
        }

        int? active = DiagnosticReader.NumberOf(help["activeParameter"]);
        List<CodeSignature> signatures = [];
        foreach (JsonObject signature in (help["signatures"] as JsonArray ?? []).OfType<JsonObject>())
        {
            if (DiagnosticReader.TextOf(signature["label"]) is not { Length: > 0 } label)
            {
                continue;
            }

            // Each may say which parameter it is; past the last one there is none to mark
            int index = DiagnosticReader.NumberOf(signature["activeParameter"]) ?? active ?? 0;
            JsonArray parameters = signature["parameters"] as JsonArray ?? [];
            JsonObject? parameter = index >= 0 && index < parameters.Count ? parameters[index] as JsonObject : null;
            signatures.Add(new CodeSignature(label)
            {
                Parameter = parameter is null ? null : FindParameter(label, parameters, index),
                ParameterNote = ReadNote(parameter?["documentation"], isMarkdown: false),
                Note = ReadNote(signature["documentation"], isMarkdown: false),
            });
        }

        return signatures.Count == 0 ? null : new CodeSignatures(signatures, Math.Clamp(DiagnosticReader.NumberOf(help["activeSignature"]) ?? 0, 0, signatures.Count - 1));
    }

    /**
    * <summary>
    * Reads places.
    * </summary>
    * <param name="answer">A <c>Location</c>, a list of them, or a list of <c>LocationLink</c>s; null for none.</param>
    * <returns>Each document's address, and the part of it: the name, where the server tells it apart.</returns>
    */
    public static IReadOnlyList<(string Uri, LspRange Range)> ReadLocations(JsonNode? answer)
    {
        List<(string, LspRange)> locations = [];
        foreach (JsonObject place in (answer as JsonArray ?? [answer?.DeepClone()]).OfType<JsonObject>())
        {
            if (DiagnosticReader.TextOf(place["uri"] ?? place["targetUri"]) is { } uri
                && DiagnosticReader.ReadRange(place["range"] ?? place["targetSelectionRange"] ?? place["targetRange"]) is { } range)
            {
                locations.Add((uri, range));
            }
        }

        return locations;
    }

    /**
    * <summary>
    * Reads the changes of a document.
    * </summary>
    * <param name="edits">The protocol's list of <c>TextEdit</c>s; null for none.</param>
    * <param name="text">The document's text.</param>
    * <param name="encoding">What the server counts columns in.</param>
    * <returns>The changes.</returns>
    */
    public static IReadOnlyList<TextEdit> ReadEdits(JsonNode? edits, ITextSnapshot text, PositionEncoding encoding)
    {
        ArgumentNullException.ThrowIfNull(text);
        List<TextEdit> read = [];
        foreach (JsonObject edit in (edits as JsonArray ?? []).OfType<JsonObject>())
        {
            if (DiagnosticReader.ReadRange(edit["range"]) is { } range && DiagnosticReader.TextOf(edit["newText"]) is { } added)
            {
                TextSpan span = ToSpan(Positions.FromServer(text, range, encoding), text);
                read.Add(new TextEdit(span.Offset, span.Length, added.ReplaceLineEndings("\n")));
            }
        }

        return read;
    }

    /**
    * <summary>
    * Reads the changes of several documents.
    * </summary>
    * <param name="answer">The protocol's <c>WorkspaceEdit</c>; null for none.</param>
    * <returns>Each document's address, the number of the text the changes are for, null when it does not say, and the changes as the server wrote them; null when they would create, move, or delete files, which termde did not offer.</returns>
    */
    public static IReadOnlyList<(string Uri, int? Version, JsonArray Edits)>? ReadWorkspaceEdit(JsonNode? answer)
    {
        List<(string, int?, JsonArray)> documents = [];
        if (answer is not JsonObject workspace)
        {
            return documents;
        }

        if (workspace["documentChanges"] is JsonArray changes)
        {
            foreach (JsonObject change in changes.OfType<JsonObject>())
            {
                if (change["kind"] is not null)
                {
                    return null;
                }

                if (DiagnosticReader.TextOf(change["textDocument"]?["uri"]) is { } uri && change["edits"] is JsonArray edits)
                {
                    documents.Add((uri, DiagnosticReader.NumberOf(change["textDocument"]!["version"]), edits));
                }
            }

            return documents;
        }

        foreach ((string uri, JsonNode? edits) in workspace["changes"] as JsonObject ?? [])
        {
            if (edits is JsonArray list)
            {
                documents.Add((uri, null, list));
            }
        }

        return documents;
    }

    /**
    * <summary>
    * Reads what a document declares, but not the variables of a function.
    * </summary>
    * <param name="answer">The protocol's list of <c>DocumentSymbol</c>s, or the older <c>SymbolInformation</c>; null for none.</param>
    * <param name="text">The document's text.</param>
    * <param name="encoding">What the server counts columns in.</param>
    * <returns>What it declares, each before what is in it, in the order of the text.</returns>
    */
    public static IReadOnlyList<CodeSymbol> ReadSymbols(JsonNode? answer, ITextSnapshot text, PositionEncoding encoding)
    {
        ArgumentNullException.ThrowIfNull(text);
        List<CodeSymbol> symbols = [];
        Add(answer as JsonArray, 0, isInFunction: false);
        return symbols;

        void Add(JsonArray? level, int depth, bool isInFunction)
        {
            List<(CodeSymbol Symbol, int Kind, JsonArray? Children)> read = [];
            foreach (JsonObject symbol in (level ?? []).OfType<JsonObject>())
            {
                int kind = DiagnosticReader.NumberOf(symbol["kind"]) ?? 0;
                if (DiagnosticReader.TextOf(symbol["name"])?.ReplaceLineEndings(" ") is not { Length: > 0 } name
                    || DiagnosticReader.ReadRange(symbol["range"] ?? symbol["location"]?["range"]) is not { } whole
                    || (isInFunction && kind == VariableKind))
                {
                    continue;
                }

                LspRange named = DiagnosticReader.ReadRange(symbol["selectionRange"]) ?? whole;
                read.Add((
                    new CodeSymbol(name, kind >= 1 && kind <= SymbolKinds.Length ? SymbolKinds[kind - 1] : string.Empty, Positions.FromServer(text, named, encoding), Positions.FromServer(text, whole, encoding), depth),
                    kind,
                    symbol["children"] as JsonArray));
            }

            foreach ((CodeSymbol symbol, int kind, JsonArray? children) in read.OrderBy(entry => entry.Symbol.Range.Start))
            {
                symbols.Add(symbol);
                Add(children, depth + 1, isInFunction || (kind >= 1 && kind <= SymbolKinds.Length && SymbolKinds[kind - 1] is "function" or "method" or "constructor"));
            }
        }
    }

    /**
    * <summary>
    * Gives a range as offsets.
    * </summary>
    * <param name="range">The range, in the text.</param>
    * <param name="text">The text.</param>
    * <returns>The span; empty at its start for one that ends before it starts.</returns>
    */
    internal static TextSpan ToSpan(TextRange range, ITextSnapshot text)
    {
        int start = text.GetLineStart(range.Start.Line) + range.Start.Column;
        return TextSpan.FromBounds(start, Math.Max(start, text.GetLineStart(range.End.Line) + range.End.Column));
    }

    /**
    * <summary>
    * Reads something to read.
    * </summary>
    * <param name="value">Marked up text with its kind, code with its language, or a text.</param>
    * <param name="isMarkdown">Whether a text by itself is Markdown.</param>
    * <returns>The note; null when it is empty.</returns>
    */
    private static CodeNote? ReadNote(JsonNode? value, bool isMarkdown)
    {
        JsonObject? markup = value as JsonObject;
        string? text = value is JsonValue && value.GetValueKind() == JsonValueKind.String ? value.ToString() : DiagnosticReader.TextOf(markup?["value"]);
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        // Code with its language is shown as it is
        return new CodeNote(text, markup is null ? isMarkdown : DiagnosticReader.TextOf(markup["kind"]) == CompletionItemClientCapabilities.Markdown);
    }

    /**
    * <summary>
    * Finds a parameter in the text of a call.
    * </summary>
    * <param name="label">The text.</param>
    * <param name="parameters">The parameters: each says where it is, or its text, which may be only its name.</param>
    * <param name="index">Which.</param>
    * <returns>Where it is; null when it is not there.</returns>
    */
    private static TextSpan? FindParameter(string label, JsonArray parameters, int index)
    {
        if (parameters[index]?["label"] is JsonArray place)
        {
            return place is [{ } from, { } to] && DiagnosticReader.NumberOf(from) is { } start && DiagnosticReader.NumberOf(to) is { } end && start >= 0 && start <= end && end <= label.Length
                ? TextSpan.FromBounds(start, end)
                : null;
        }

        // A name such as a may be in the names before it, so each is looked for after the one before
        int after = Math.Max(0, label.IndexOf('(', StringComparison.Ordinal));
        for (int number = 0; number <= index; number++)
        {
            if (DiagnosticReader.TextOf(parameters[number]?["label"]) is not { Length: > 0 } name || FindWord(label, name, after) is not (>= 0 and int found))
            {
                return null;
            }

            if (number == index)
            {
                return new TextSpan(found, name.Length);
            }

            after = found + name.Length;
        }

        return null;
    }

    /**
    * <summary>
    * Finds a text in another where it is no part of a longer word.
    * </summary>
    * <param name="text">Where to look.</param>
    * <param name="word">What for.</param>
    * <param name="from">Where to start.</param>
    * <returns>Where it is; negative when it is not there.</returns>
    */
    private static int FindWord(string text, string word, int from)
    {
        for (int found = text.IndexOf(word, from, StringComparison.Ordinal); found >= 0; found = text.IndexOf(word, found + 1, StringComparison.Ordinal))
        {
            int end = found + word.Length;
            if ((found == 0 || !IsWord(text[found - 1]) || !IsWord(word[0])) && (end == text.Length || !IsWord(text[end]) || !IsWord(word[^1])))
            {
                return found;
            }
        }

        return -1;
    }

    /**
    * <summary>
    * Whether a character is part of a word.
    * </summary>
    * <param name="character">The character.</param>
    * <returns>True when it is.</returns>
    */
    private static bool IsWord(char character)
    {
        return char.IsLetterOrDigit(character) || character == '_';
    }
}

/**
* DiagnosticReader.cs
* Author: Eric Hooks, 2026
* Purpose: Reads the problems a language server tells or answers with, leaving out what cannot
* be read rather than the rest of them.
*/

using System.Text.Json;
using System.Text.Json.Nodes;
using Termde.Sdk.Diagnostics;
using Termde.Sdk.Text;

namespace Termde.Lsp.Protocol;

/**
* <summary>
* Reads the protocol's <c>Diagnostic</c> objects.
* </summary>
*/
public static class DiagnosticReader
{
    /**
    * <summary>
    * Reads the problems of a document.
    * </summary>
    * <param name="items">The protocol's list of them; null for none.</param>
    * <param name="text">The document's text; null when it is not open, which leaves columns as they are.</param>
    * <param name="encoding">What the server counts columns in.</param>
    * <param name="serverName">Names a problem that does not say what found it.</param>
    * <param name="keep">Makes what is kept with a problem, from the problem as the server wrote it; null to keep nothing.</param>
    * <returns>The problems.</returns>
    */
    public static IReadOnlyList<Diagnostic> Read(JsonNode? items, ITextSnapshot? text, PositionEncoding encoding, string serverName, Func<JsonObject, object>? keep = null)
    {
        List<Diagnostic> diagnostics = [];
        foreach (JsonNode? item in items as JsonArray ?? [])
        {
            if (item is not JsonObject problem || ReadRange(problem["range"]) is not { } range || TextOf(problem["message"]) is not { Length: > 0 } message)
            {
                continue;
            }

            TextRange place = text is null
                ? new TextRange(new TextPosition(Math.Max(0, range.Start.Line), Math.Max(0, range.Start.Character)), new TextPosition(Math.Max(0, range.End.Line), Math.Max(0, range.End.Character)))
                : Positions.FromServer(text, range, encoding);
            int[] tags = [.. (problem["tags"] as JsonArray ?? []).Select(NumberOf).OfType<int>()];
            diagnostics.Add(new Diagnostic(place, ToSeverity(NumberOf(problem["severity"])), message)
            {
                Code = TextOf(problem["code"]),
                Source = TextOf(problem["source"]) ?? serverName,
                IsUnnecessary = tags.Contains(DiagnosticTagSupport.Unnecessary),
                IsDeprecated = tags.Contains(DiagnosticTagSupport.Deprecated),
                Data = keep?.Invoke(problem),
            });
        }

        return diagnostics;
    }

    /**
    * <summary>
    * Reads a whole number.
    * </summary>
    * <param name="value">The value.</param>
    * <returns>The number; null for anything else.</returns>
    */
    internal static int? NumberOf(JsonNode? value)
    {
        return value is JsonValue number && number.TryGetValue(out int read) ? read : null;
    }

    /**
    * <summary>
    * Reads a text, or a number as one: codes are either.
    * </summary>
    * <param name="value">The value.</param>
    * <returns>The text; null for anything else.</returns>
    */
    internal static string? TextOf(JsonNode? value)
    {
        return value is JsonValue && value.GetValueKind() is JsonValueKind.String or JsonValueKind.Number ? value.ToString() : null;
    }

    /**
    * <summary>
    * Reads where something is.
    * </summary>
    * <param name="value">The protocol's range.</param>
    * <returns>The range; null when it is none.</returns>
    */
    internal static LspRange? ReadRange(JsonNode? value)
    {
        return value is JsonObject range && ReadPosition(range["start"]) is { } start && ReadPosition(range["end"]) is { } end ? new LspRange(start, end) : null;
    }

    /**
    * <summary>
    * Reads a place.
    * </summary>
    * <param name="value">The protocol's position.</param>
    * <returns>The place; null when it is none.</returns>
    */
    private static LspPosition? ReadPosition(JsonNode? value)
    {
        return value is JsonObject place && NumberOf(place["line"]) is { } line && NumberOf(place["character"]) is { } character ? new LspPosition(line, character) : null;
    }

    /**
    * <summary>
    * Reads how bad a problem is.
    * </summary>
    * <param name="number">The protocol's number, from 1; null when it does not say.</param>
    * <returns>The severity; an error for what is not known, so nothing is missed.</returns>
    */
    private static DiagnosticSeverity ToSeverity(int? number)
    {
        return number switch
        {
            2 => DiagnosticSeverity.Warning,
            3 => DiagnosticSeverity.Information,
            4 => DiagnosticSeverity.Hint,
            _ => DiagnosticSeverity.Error,
        };
    }
}

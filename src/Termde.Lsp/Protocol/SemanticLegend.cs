/**
* SemanticLegend.cs
* Author: Eric Hooks, 2026
* Purpose: Reads the semantic tokens a server writes: five numbers each, which name what they
* are by their place in lists the server gives as it starts. Only names are taken: the file's
* grammar knows keywords, strings, and numbers as well, and tells them apart more finely.
*/

using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Text.Json.Nodes;
using Termde.Sdk.Syntax;
using Termde.Sdk.Text;

namespace Termde.Lsp.Protocol;

/**
* <summary>
* What the numbers in a server's semantic tokens mean. Reading may be done on any thread.
* </summary>
*/
public sealed class SemanticLegend
{
    /** <summary>How many numbers a token has.</summary> */
    private const int Numbers = 5;

    /** <summary>The scopes of the protocol's types that are names, as VS Code gives them; the last with a style decides.</summary> */
    private static readonly FrozenDictionary<string, string[]> Names = new Dictionary<string, string[]>
    {
        ["namespace"] = ["entity.name.type.namespace", "entity.name.namespace"],
        ["type"] = ["entity.name.type"],
        ["class"] = ["entity.name.type.class"],
        ["enum"] = ["entity.name.type.enum"],
        ["interface"] = ["entity.name.type.interface"],
        ["struct"] = ["entity.name.type.struct"],
        ["typeParameter"] = ["entity.name.type.parameter"],
        ["parameter"] = ["variable.parameter"],
        ["variable"] = ["variable.other.readwrite"],
        ["property"] = ["variable.other.property"],
        ["enumMember"] = ["constant", "variable.other.enummember"],
        ["event"] = ["variable.other.event"],
        ["function"] = ["entity.name.function"],
        ["method"] = ["entity.name.function.member"],
        ["member"] = ["entity.name.function.member"],
        ["macro"] = ["entity.name.function.preprocessor"],
        ["decorator"] = ["entity.name.function", "entity.name.decorator"],
        ["label"] = ["entity.name.label"],
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /** <summary>The scopes of names the language's own library defines, tried before the others.</summary> */
    private static readonly FrozenDictionary<string, string> LibraryNames = new Dictionary<string, string>
    {
        ["type"] = "support.type",
        ["class"] = "support.class",
        ["enum"] = "support.class",
        ["interface"] = "support.class",
        ["struct"] = "support.class",
        ["function"] = "support.function",
        ["method"] = "support.function",
        ["member"] = "support.function",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /** <summary>The server's types, by their numbers.</summary> */
    private readonly string[] _types;

    /** <summary>The bit that says a name is the library's; 0 when the server has none.</summary> */
    private readonly int _library;

    /** <summary>The bit that says a name's value never changes; 0 when the server has none.</summary> */
    private readonly int _readonly;

    /** <summary>The scopes of the server's own types.</summary> */
    private readonly IReadOnlyDictionary<string, string> _own;

    /** <summary>The scopes found, by type and the two bits; null for what is not drawn.</summary> */
    private readonly ConcurrentDictionary<(int Type, int Bits), string[]?> _scopes = [];

    /**
    * <summary>
    * Reads a legend.
    * </summary>
    * <param name="legend">What the server wrote.</param>
    * <param name="own">The scopes of types only it has, by their names; they come before the protocol's.</param>
    */
    public SemanticLegend(JsonNode? legend, IReadOnlyDictionary<string, string> own)
    {
        _own = own;
        _types = [.. (legend?["tokenTypes"] as JsonArray ?? []).Select(type => DiagnosticReader.TextOf(type) ?? string.Empty)];
        string?[] modifiers = [.. (legend?["tokenModifiers"] as JsonArray ?? []).Select(DiagnosticReader.TextOf)];
        _library = BitOf("defaultLibrary");
        _readonly = BitOf("readonly");

        int BitOf(string name)
        {
            int index = Array.IndexOf(modifiers, name);
            return index is >= 0 and < 31 ? 1 << index : 0;
        }
    }

    /**
    * <summary>
    * Reads tokens.
    * </summary>
    * <param name="data">The numbers.</param>
    * <param name="text">The text they are of.</param>
    * <param name="encoding">How the server counts columns.</param>
    * <returns>The tokens that are drawn, by line and start; those that are nowhere in the text are left out.</returns>
    */
    public IReadOnlyList<SemanticToken> Read(JsonArray data, ITextSnapshot text, PositionEncoding encoding)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(text);
        List<SemanticToken> tokens = [];
        int line = 0;
        int column = 0;
        for (int index = 0; index + Numbers <= data.Count; index += Numbers)
        {
            // Each starts so many lines, and in its line so many columns, after the one before
            int lines = NumberAt(index);
            line += lines;
            column = NumberAt(index + 1) + (lines == 0 ? column : 0);
            int length = NumberAt(index + 2);
            if (line < 0 || line >= text.LineCount || column < 0 || length <= 0 || ScopesOf(NumberAt(index + 3), NumberAt(index + 4)) is not { } scopes)
            {
                continue;
            }

            TextRange range = Positions.FromServer(text, new LspRange(new LspPosition(line, column), new LspPosition(line, column + length)), encoding);
            int start = range.Start.Column;
            if (range.End.Line == line && range.End.Column > start && (tokens.Count == 0 || tokens[^1].Line < line || tokens[^1].End <= start))
            {
                tokens.Add(new SemanticToken(line, start, range.End.Column - start, scopes));
            }
        }

        return tokens;

        int NumberAt(int index)
        {
            return DiagnosticReader.NumberOf(data[index]) ?? 0;
        }
    }

    /**
    * <summary>
    * Finds the scopes of a kind of token.
    * </summary>
    * <param name="type">Its type's number.</param>
    * <param name="modifiers">Its modifiers' bits.</param>
    * <returns>The scopes; null for one that is not drawn.</returns>
    */
    private string[]? ScopesOf(int type, int modifiers)
    {
        (int, int) key = (type, modifiers & (_library | _readonly));
        if (!_scopes.TryGetValue(key, out string[]? scopes))
        {
            string name = type >= 0 && type < _types.Length ? _types[type] : string.Empty;
            scopes = _own.TryGetValue(name, out string? own) ? [own]
                : !Names.TryGetValue(name, out string[]? names) ? null
                : (modifiers & _library) != 0 && LibraryNames.TryGetValue(name, out string? library) ? [.. names, library]
                : (modifiers & _readonly) != 0 && name == "variable" ? [.. names, "variable.other.constant"]
                : names;
            _scopes[key] = scopes;
        }

        return scopes;
    }
}

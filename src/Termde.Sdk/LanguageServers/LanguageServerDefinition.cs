/**
* LanguageServerDefinition.cs
* Author: Eric Hooks, 2026
* Purpose: Describes a language server: the program, the languages it serves, how its project
* is found, and what it is told; and the contract that provides such descriptions.
*/

using System.Text.Json.Nodes;
using Termde.Sdk.FileTypes;

namespace Termde.Sdk.LanguageServers;

/**
* <summary>
* A language server: a program that knows a language, such as clangd, which termde talks to
* with the Language Server Protocol. termde's client knows no language: everything about a
* server is here. The user's and the workspace's configuration can change every value but
* <see cref="Handlers"/>, in <c>[language-servers.&lt;id&gt;]</c>, turn the server off, and add
* servers of their own.
* </summary>
*/
public sealed record LanguageServerDefinition
{
    /** <summary>The id, which the configuration names it by: lowercase words of letters and digits joined by '-', such as "rust-analyzer".</summary> */
    public required string Id { get; init; }

    /** <summary>The name shown, such as "rust-analyzer".</summary> */
    public required string Name { get; init; }

    /** <summary>The ids of the file types it serves (<see cref="FileTypeDefinition.Id"/>), which are the protocol's language ids too.</summary> */
    public required IReadOnlyList<string> Languages { get; init; }

    /** <summary>The program: a name searched for in PATH, or a full path.</summary> */
    public required string Command { get; init; }

    /** <summary>Its arguments, such as "--stdio"; it must speak the protocol on its standard input and output.</summary> */
    public IReadOnlyList<string> Arguments { get; init; } = [];

    /** <summary>Environment variables set for it, on top of termde's own.</summary> */
    public IReadOnlyDictionary<string, string> Environment { get; init; } = new Dictionary<string, string>();

    /**
    * <summary>
    * Names of files and folders in the root folder of its projects, such as "Cargo.toml" or
    * "*.sln" (* is any text, ? one character), the most telling first: the root is the
    * nearest folder above a file with the first of them that is found at all. Without one,
    * it is the workspace's folder.
    * </summary>
    */
    public IReadOnlyList<string> RootMarkers { get; init; } = [];

    /** <summary>What it is given when it starts (initializationOptions), as its documentation says; null for nothing.</summary> */
    public JsonObject? InitializationOptions { get; init; }

    /** <summary>Its settings, by section as its documentation names them, such as "rust-analyzer": told when it has started, and when it asks; null for none.</summary> */
    public JsonObject? Settings { get; init; }

    /** <summary>How to install it, such as "rustup component add rust-analyzer", shown while its program is not found.</summary> */
    public string? InstallHint { get; init; }

    /**
    * <summary>
    * Answers requests and takes notifications that only this server sends, by method, such
    * as "rust-analyzer/serverStatus". One for a method termde handles itself is not called.
    * </summary>
    */
    public IReadOnlyDictionary<string, LanguageServerHandler> Handlers { get; init; } = new Dictionary<string, LanguageServerHandler>();

    /**
    * <summary>
    * Gives the actions to choose from in the place of one, as the server writes them, for a
    * server that puts several under one title in a way of its own; null, or null from it, for
    * an action that is one itself.
    * </summary>
    */
    public Func<JsonObject, IReadOnlyList<JsonObject>?>? NestedActions { get; init; }

    /**
    * <summary>
    * The TextMate scopes of the semantic token types only this server has, by their names,
    * such as "entity.name.type" for "recordClass", which decide their colors. The protocol's
    * own types have theirs, unless named here; any other type is drawn as the grammar says.
    * </summary>
    */
    public IReadOnlyDictionary<string, string> TokenScopes { get; init; } = new Dictionary<string, string>();

    /**
    * <summary>
    * Whether a text can be a server's id: lowercase words of letters and digits joined by '-'.
    * </summary>
    * <param name="id">The text.</param>
    * <returns>True when it can.</returns>
    */
    public static bool IsValidId(string? id)
    {
        return FileTypeDefinition.IsValidId(id);
    }
}

/**
* <summary>
* Provides language servers. Each is started when a file of one of its languages is opened
* and its program is installed. An extension that implements this has its servers known while
* it is on.
* </summary>
*/
public interface ILanguageServerContributor
{
    /**
    * <summary>
    * Returns the servers.
    * </summary>
    * <returns>The definitions.</returns>
    */
    IEnumerable<LanguageServerDefinition> GetLanguageServers();
}

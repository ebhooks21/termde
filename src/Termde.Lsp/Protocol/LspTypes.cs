/**
* LspTypes.cs
* Author: Eric Hooks, 2026
* Purpose: The messages of the Language Server Protocol 3.17 that termde's client uses to start
* a server, keep its text the same, and stop it. The names are the protocol's.
*/

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Termde.Lsp.Protocol;

/**
* <summary>
* How the protocol's messages are written as JSON.
* </summary>
*/
public static class LspJson
{
    /** <summary>Names in camel case, and nothing for a missing value.</summary> */
    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
}

/**
* <summary>
* A place in a text, from zero.
* </summary>
* <param name="Line">The line.</param>
* <param name="Character">The column, in the units of the encoding agreed on (<see cref="PositionEncoding"/>).</param>
*/
public readonly record struct LspPosition(int Line, int Character);

/**
* <summary>
* A part of a text.
* </summary>
* <param name="Start">Where it starts.</param>
* <param name="End">Where it ends, after its last character.</param>
*/
public readonly record struct LspRange(LspPosition Start, LspPosition End);

/**
* <summary>
* Names termde to a server.
* </summary>
* <param name="Name">The program's name.</param>
* <param name="Version">Its version.</param>
*/
public sealed record ClientInfo(string Name, string Version);

/**
* <summary>
* A folder of the project a server is started for.
* </summary>
* <param name="Uri">Its address.</param>
* <param name="Name">Its name.</param>
*/
public sealed record LspWorkspaceFolder(string Uri, string Name);

/**
* <summary>
* The first request, which starts a server's work.
* </summary>
* <param name="ProcessId">termde's process id: the server exits when it is gone.</param>
* <param name="ClientInfo">termde's name.</param>
* <param name="RootUri">The project's root folder.</param>
* <param name="Capabilities">What termde understands.</param>
* <param name="InitializationOptions">What the server's definition gives it.</param>
* <param name="WorkspaceFolders">The root folder, for servers that take several.</param>
*/
public sealed record InitializeParams(
    int ProcessId,
    ClientInfo ClientInfo,
    string RootUri,
    ClientCapabilities Capabilities,
    JsonNode? InitializationOptions,
    IReadOnlyList<LspWorkspaceFolder> WorkspaceFolders);

/**
* <summary>
* What termde understands. A server uses nothing that is not here.
* </summary>
*/
public sealed record ClientCapabilities
{
    /** <summary>What it understands of the workspace.</summary> */
    public WorkspaceClientCapabilities Workspace { get; init; } = new();

    /** <summary>What it understands of documents.</summary> */
    public TextDocumentClientCapabilities TextDocument { get; init; } = new();

    /** <summary>What it understands of the protocol itself.</summary> */
    public GeneralClientCapabilities General { get; init; } = new();
}

/**
* <summary>
* What termde understands of the workspace.
* </summary>
*/
public sealed record WorkspaceClientCapabilities
{
    /** <summary>That a server may ask for its settings.</summary> */
    public bool Configuration { get; init; } = true;

    /** <summary>That a server may ask for the project's folders.</summary> */
    public bool WorkspaceFolders { get; init; } = true;

    /** <summary>That a server may ask to be told of new settings.</summary> */
    public DynamicRegistration DidChangeConfiguration { get; init; } = new(true);

    /** <summary>That a server may have the problems of the open documents asked for again.</summary> */
    public DiagnosticWorkspaceClientCapabilities Diagnostics { get; init; } = new();
}

/**
* <summary>
* What termde understands of problems in the workspace.
* </summary>
*/
public sealed record DiagnosticWorkspaceClientCapabilities
{
    /** <summary>That a server may have them asked for again.</summary> */
    public bool RefreshSupport { get; init; } = true;
}

/**
* <summary>
* Whether a server may ask for something while it runs.
* </summary>
* <param name="IsDynamic">Whether it may.</param>
*/
public sealed record DynamicRegistration([property: JsonPropertyName("dynamicRegistration")] bool IsDynamic);

/**
* <summary>
* What termde understands of documents.
* </summary>
*/
public sealed record TextDocumentClientCapabilities
{
    /** <summary>What it tells of an open document.</summary> */
    public SynchronizationClientCapabilities Synchronization { get; init; } = new();

    /** <summary>What it understands of the problems a server tells by itself.</summary> */
    public PublishDiagnosticsClientCapabilities PublishDiagnostics { get; init; } = new();

    /** <summary>That it asks for problems. Not dynamically: a server that may register for it does so once for each kind it finds, and one request for all would become ten.</summary> */
    public DynamicRegistration Diagnostic { get; init; } = new(false);
}

/**
* <summary>
* What termde understands of the problems a server tells by itself.
* </summary>
*/
public sealed record PublishDiagnosticsClientCapabilities
{
    /** <summary>That they may say which text they were found in.</summary> */
    public bool VersionSupport { get; init; } = true;

    /** <summary>What a problem may say of the code.</summary> */
    public DiagnosticTagSupport TagSupport { get; init; } = new([DiagnosticTagSupport.Unnecessary, DiagnosticTagSupport.Deprecated]);
}

/**
* <summary>
* What a problem may say of the code, by the protocol's numbers.
* </summary>
* <param name="ValueSet">The numbers termde understands.</param>
*/
public sealed record DiagnosticTagSupport(IReadOnlyList<int> ValueSet)
{
    /** <summary>It has no use.</summary> */
    public const int Unnecessary = 1;

    /** <summary>It is deprecated.</summary> */
    public const int Deprecated = 2;
}

/**
* <summary>
* What termde tells of an open document.
* </summary>
*/
public sealed record SynchronizationClientCapabilities
{
    /** <summary>That it tells of a save.</summary> */
    public bool DidSave { get; init; } = true;
}

/**
* <summary>
* What termde understands of the protocol itself.
* </summary>
*/
public sealed record GeneralClientCapabilities
{
    /** <summary>The units it can count columns in, the preferred first.</summary> */
    public IReadOnlyList<string> PositionEncodings { get; init; } = [Positions.Utf16Name, Positions.Utf8Name];
}

/**
* <summary>
* The answer to <see cref="InitializeParams"/>.
* </summary>
* <param name="Capabilities">What the server can do, as it wrote it: later features read the parts they need.</param>
* <param name="ServerInfo">Its name; null when it does not say.</param>
*/
public sealed record InitializeResult(JsonObject? Capabilities, ServerInfo? ServerInfo);

/**
* <summary>
* A server's name for itself.
* </summary>
* <param name="Name">Its name.</param>
* <param name="Version">Its version; null when it does not say.</param>
*/
public sealed record ServerInfo(string? Name, string? Version);

/**
* <summary>
* A document as it is opened in a server.
* </summary>
* <param name="Uri">Its address.</param>
* <param name="LanguageId">Its language.</param>
* <param name="Version">The number of its text.</param>
* <param name="Text">The text.</param>
*/
public sealed record TextDocumentItem(string Uri, string LanguageId, int Version, string Text);

/**
* <summary>
* Names a document.
* </summary>
* <param name="Uri">Its address.</param>
* <param name="Version">The number of its text; null where the protocol takes none.</param>
*/
public sealed record TextDocumentIdentifier(string Uri, int? Version = null);

/**
* <summary>
* Tells that a document was opened.
* </summary>
* <param name="TextDocument">The document.</param>
*/
public sealed record DidOpenTextDocumentParams(TextDocumentItem TextDocument);

/**
* <summary>
* A change of a document's text.
* </summary>
* <param name="Range">What was replaced, in the text after the changes before this one; null for the whole text.</param>
* <param name="Text">What is there now.</param>
*/
public sealed record TextDocumentContentChange(LspRange? Range, string Text);

/**
* <summary>
* Tells that a document's text changed.
* </summary>
* <param name="TextDocument">The document, with the number of its text after the changes.</param>
* <param name="ContentChanges">The changes, one after another.</param>
*/
public sealed record DidChangeTextDocumentParams(TextDocumentIdentifier TextDocument, IReadOnlyList<TextDocumentContentChange> ContentChanges);

/**
* <summary>
* Tells that a document was saved.
* </summary>
* <param name="TextDocument">The document.</param>
* <param name="Text">Its text, for a server that asks for it.</param>
*/
public sealed record DidSaveTextDocumentParams(TextDocumentIdentifier TextDocument, string? Text);

/**
* <summary>
* Tells that a document was closed.
* </summary>
* <param name="TextDocument">The document.</param>
*/
public sealed record DidCloseTextDocumentParams(TextDocumentIdentifier TextDocument);

/**
* <summary>
* Tells a server its settings.
* </summary>
* <param name="Settings">The settings, by section.</param>
*/
public sealed record DidChangeConfigurationParams(JsonNode Settings);

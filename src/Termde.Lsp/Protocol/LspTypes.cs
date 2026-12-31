/**
* LspTypes.cs
* Author: Eric Hooks, 2026
* Purpose: The messages of the Language Server Protocol 3.17 that termde's client uses to start
* a server, keep its text the same, and stop it. The names are the protocol's.
*/

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Termde.Sdk.Completion;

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

    /** <summary>That a server may change documents, as some do for an action.</summary> */
    public bool ApplyEdit { get; init; } = true;

    /** <summary>What it understands of changes to several documents.</summary> */
    public WorkspaceEditClientCapabilities WorkspaceEdit { get; init; } = new();

    /** <summary>That it has a server run its commands, as some do for an action.</summary> */
    public DynamicRegistration ExecuteCommand { get; init; } = new(false);

    /** <summary>That a server may have the problems of the open documents asked for again.</summary> */
    public DiagnosticWorkspaceClientCapabilities Diagnostics { get; init; } = new();

    /** <summary>Semantic tokens of the whole project: the server may say that they are out of date.</summary> */
    public DiagnosticWorkspaceClientCapabilities SemanticTokens { get; init; } = new();
}

/**
* <summary>
* What termde understands of changes to several documents. It does not say it can create, move,
* or delete files, so servers do not ask it to.
* </summary>
*/
public sealed record WorkspaceEditClientCapabilities
{
    /** <summary>That the changes may say which text they are for.</summary> */
    public bool DocumentChanges { get; init; } = true;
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

    /** <summary>What it understands of completions.</summary> */
    public CompletionClientCapabilities Completion { get; init; } = new();

    /** <summary>How what a name means may be written.</summary> */
    public HoverClientCapabilities Hover { get; init; } = new([CompletionItemClientCapabilities.Markdown, CompletionItemClientCapabilities.PlainText]);

    /** <summary>What it understands of how a call is written.</summary> */
    public SignatureHelpClientCapabilities SignatureHelp { get; init; } = new();

    /** <summary>What it understands of where a name is defined.</summary> */
    public LinkClientCapabilities Definition { get; init; } = new(true);

    /** <summary>What it understands of where a name is declared.</summary> */
    public LinkClientCapabilities Declaration { get; init; } = new(true);

    /** <summary>What it understands of where the type of a name is defined.</summary> */
    public LinkClientCapabilities TypeDefinition { get; init; } = new(true);

    /** <summary>What it understands of where a name is implemented.</summary> */
    public LinkClientCapabilities Implementation { get; init; } = new(true);

    /** <summary>That it asks where a name is used.</summary> */
    public DynamicRegistration References { get; init; } = new(false);

    /** <summary>What it understands of renaming.</summary> */
    public RenameClientCapabilities Rename { get; init; } = new(true);

    /** <summary>That it has documents laid out.</summary> */
    public DynamicRegistration Formatting { get; init; } = new(false);

    /** <summary>That it has parts of documents laid out.</summary> */
    public DynamicRegistration RangeFormatting { get; init; } = new(false);

    /** <summary>What it understands of fixes and refactorings.</summary> */
    public CodeActionClientCapabilities CodeAction { get; init; } = new();

    /** <summary>What it understands of what a document declares.</summary> */
    public DocumentSymbolClientCapabilities DocumentSymbol { get; init; } = new(true);

    /** <summary>What the names in a document are.</summary> */
    public SemanticTokensClientCapabilities SemanticTokens { get; init; } = new();
}

/**
* <summary>
* What termde does with semantic tokens.
* </summary>
*/
public sealed record SemanticTokensClientCapabilities
{
    /** <summary>What it asks for.</summary> */
    public SemanticTokensRequests Requests { get; init; } = new(Range: true, Full: true);

    /** <summary>The types it knows.</summary> */
    public IReadOnlyList<string> TokenTypes { get; init; } =
    [
        "namespace", "type", "class", "enum", "interface", "struct", "typeParameter", "parameter", "variable", "property", "enumMember", "event",
        "function", "method", "macro", "keyword", "modifier", "comment", "string", "number", "regexp", "operator", "decorator", "label",
    ];

    /** <summary>The modifiers it knows.</summary> */
    public IReadOnlyList<string> TokenModifiers { get; init; } = ["declaration", "definition", "readonly", "static", "deprecated", "abstract", "async", "modification", "documentation", "defaultLibrary"];

    /** <summary>How they are written: each after the one before.</summary> */
    public IReadOnlyList<string> Formats { get; init; } = ["relative"];

    /** <summary>Whether they add to the colors of a grammar, so a server may leave out what one knows.</summary> */
    public bool AugmentsSyntaxTokens { get; init; } = true;

    /** <summary>Whether the server may give a request up.</summary> */
    public bool ServerCancelSupport { get; init; } = true;
}

/**
* <summary>
* What termde asks for semantic tokens of.
* </summary>
* <param name="Range">Whether of a part of a document.</param>
* <param name="Full">Whether of a whole one.</param>
*/
public sealed record SemanticTokensRequests(bool Range, bool Full);

/**
* <summary>
* How what a name means may be written.
* </summary>
* <param name="ContentFormat">The formats, the preferred first.</param>
*/
public sealed record HoverClientCapabilities(IReadOnlyList<string> ContentFormat);

/**
* <summary>
* What termde understands of how a call is written.
* </summary>
*/
public sealed record SignatureHelpClientCapabilities
{
    /** <summary>What it understands of each way to write it.</summary> */
    public SignatureInformationClientCapabilities SignatureInformation { get; init; } = new();
}

/**
* <summary>
* What termde understands of a way to write a call.
* </summary>
*/
public sealed record SignatureInformationClientCapabilities
{
    /** <summary>How its documentation may be written, the preferred first.</summary> */
    public IReadOnlyList<string> DocumentationFormat { get; init; } = [CompletionItemClientCapabilities.Markdown, CompletionItemClientCapabilities.PlainText];

    /** <summary>That a parameter may be told by its place in the text.</summary> */
    public ParameterInformationClientCapabilities ParameterInformation { get; init; } = new(true);

    /** <summary>That each way may say which parameter is at the cursor.</summary> */
    public bool ActiveParameterSupport { get; init; } = true;
}

/**
* <summary>
* What termde understands of a parameter.
* </summary>
* <param name="LabelOffsetSupport">Whether it may be told by its place in the text of the call.</param>
*/
public sealed record ParameterInformationClientCapabilities(bool LabelOffsetSupport);

/**
* <summary>
* What termde understands of a place.
* </summary>
* <param name="LinkSupport">Whether the place may be told with all of what is there.</param>
*/
public sealed record LinkClientCapabilities(bool LinkSupport);

/**
* <summary>
* What termde understands of renaming.
* </summary>
* <param name="PrepareSupport">Whether it asks what can be renamed first.</param>
*/
public sealed record RenameClientCapabilities(bool PrepareSupport);

/**
* <summary>
* What termde understands of what a document declares.
* </summary>
* <param name="HierarchicalDocumentSymbolSupport">Whether each may have others in it.</param>
*/
public sealed record DocumentSymbolClientCapabilities(bool HierarchicalDocumentSymbolSupport);

/**
* <summary>
* What termde understands of fixes and refactorings.
* </summary>
*/
public sealed record CodeActionClientCapabilities
{
    /** <summary>That they may be more than commands, and of which kinds.</summary> */
    public CodeActionLiteralSupport CodeActionLiteralSupport { get; init; } = new(new CodeActionKindSupport(
        [string.Empty, "quickfix", "refactor", "refactor.extract", "refactor.inline", "refactor.rewrite", "source", "source.organizeImports", "source.fixAll"]));

    /** <summary>That one may be the likeliest.</summary> */
    public bool IsPreferredSupport { get; init; } = true;

    /** <summary>That one may say why it cannot be done.</summary> */
    public bool DisabledSupport { get; init; } = true;

    /** <summary>That one may have data of the server's.</summary> */
    public bool DataSupport { get; init; } = true;

    /** <summary>What may be told once an action is chosen.</summary> */
    public CompletionResolveSupport ResolveSupport { get; init; } = new(["edit", "command"]);
}

/**
* <summary>
* The actions a server may give.
* </summary>
* <param name="CodeActionKind">Their kinds.</param>
*/
public sealed record CodeActionLiteralSupport(CodeActionKindSupport CodeActionKind);

/**
* <summary>
* The kinds of actions.
* </summary>
* <param name="ValueSet">Their names.</param>
*/
public sealed record CodeActionKindSupport(IReadOnlyList<string> ValueSet);

/**
* <summary>
* What termde understands of completions.
* </summary>
*/
public sealed record CompletionClientCapabilities
{
    /** <summary>What it understands of each.</summary> */
    public CompletionItemClientCapabilities CompletionItem { get; init; } = new();

    /** <summary>The kinds it knows.</summary> */
    public CompletionItemKindSupport CompletionItemKind { get; init; } = new([.. Enum.GetValues<CompletionItemKind>()]);

    /** <summary>What a list may say once for all its items.</summary> */
    public CompletionListClientCapabilities CompletionList { get; init; } = new(["editRange", "insertTextFormat", "data"]);

    /** <summary>That it says what asked for them.</summary> */
    public bool ContextSupport { get; init; } = true;
}

/**
* <summary>
* What termde understands of a completion.
* </summary>
*/
public sealed record CompletionItemClientCapabilities
{
    /** <summary>The protocol's name for documentation in Markdown.</summary> */
    public const string Markdown = "markdown";

    /** <summary>The protocol's name for plain documentation.</summary> */
    public const string PlainText = "plaintext";

    /** <summary>Whether its text may have places to fill in.</summary> */
    public bool SnippetSupport { get; init; }

    /** <summary>How its documentation may be written, the preferred first.</summary> */
    public IReadOnlyList<string> DocumentationFormat { get; init; } = [Markdown, PlainText];

    /** <summary>What it may say of itself.</summary> */
    public CompletionItemTagSupport TagSupport { get; init; } = new([CompletionItemTagSupport.Deprecated]);

    /** <summary>That it may be the one to select first.</summary> */
    public bool PreselectSupport { get; init; } = true;

    /** <summary>That more may be written beside its name.</summary> */
    public bool LabelDetailsSupport { get; init; } = true;

    /** <summary>What may be told once it is asked for: servers leave out imports when they may not tell them so.</summary> */
    public CompletionResolveSupport ResolveSupport { get; init; } = new(["documentation", "detail", "additionalTextEdits"]);
}

/**
* <summary>
* What a completion may say of itself, by the protocol's numbers.
* </summary>
* <param name="ValueSet">The numbers termde understands.</param>
*/
public sealed record CompletionItemTagSupport(IReadOnlyList<int> ValueSet)
{
    /** <summary>It is deprecated.</summary> */
    public const int Deprecated = 1;
}

/**
* <summary>
* The kinds of completions, by the protocol's numbers.
* </summary>
* <param name="ValueSet">The kinds termde knows.</param>
*/
public sealed record CompletionItemKindSupport(IReadOnlyList<CompletionItemKind> ValueSet);

/**
* <summary>
* What may be told of a completion once it is asked for.
* </summary>
* <param name="Properties">The names of its properties.</param>
*/
public sealed record CompletionResolveSupport(IReadOnlyList<string> Properties);

/**
* <summary>
* What a list may say once for all its items.
* </summary>
* <param name="ItemDefaults">The names of the properties.</param>
*/
public sealed record CompletionListClientCapabilities(IReadOnlyList<string> ItemDefaults);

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

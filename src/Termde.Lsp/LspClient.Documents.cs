/**
* LspClient.Documents.cs
* Author: Eric Hooks, 2026
* Purpose: Keeps the text of the open files the same in a language server: opened, each edit,
* saved, and closed.
*/

using System.Text.Json.Nodes;
using Termde.Lsp.Protocol;
using Termde.Sdk.Text;

namespace Termde.Lsp;

/** <summary>How a server is told of edits, with the protocol's numbers.</summary> */
public enum DocumentChangeKind
{
    /** <summary>Not at all.</summary> */
    None = 0,

    /** <summary>With the whole text.</summary> */
    Full = 1,

    /** <summary>With what changed.</summary> */
    Incremental = 2,
}

/**
* <summary>
* What a server wants to be told of documents.
* </summary>
* <param name="OpenClose">Whether they are opened and closed.</param>
* <param name="Change">How they are edited.</param>
* <param name="Save">Whether they are saved.</param>
* <param name="SaveIncludesText">Whether a save has the text.</param>
*/
internal sealed record DocumentSyncOptions(bool OpenClose, DocumentChangeKind Change, bool Save, bool SaveIncludesText)
{
    /** <summary>Nothing.</summary> */
    public static DocumentSyncOptions None { get; } = new(false, DocumentChangeKind.None, false, false);

    /**
    * <summary>
    * Reads a server's <c>textDocumentSync</c>: a number, as older servers give, or an object.
    * </summary>
    * <param name="value">The value; null when it gave none.</param>
    * <returns>The options.</returns>
    */
    public static DocumentSyncOptions Read(JsonNode? value)
    {
        if (value is JsonObject options)
        {
            JsonNode? save = options["save"];
            return new DocumentSyncOptions(IsTrue(options["openClose"]), ToKind(options["change"]), save is JsonObject || IsTrue(save), IsTrue((save as JsonObject)?["includeText"]));
        }

        // The number stood for opening, closing, and saving too
        DocumentChangeKind kind = ToKind(value);
        return kind == DocumentChangeKind.None ? None : new DocumentSyncOptions(true, kind, true, false);
    }

    /**
    * <summary>
    * Whether a value is true.
    * </summary>
    * <param name="value">The value.</param>
    * <returns>True when it is.</returns>
    */
    private static bool IsTrue(JsonNode? value)
    {
        return value is JsonValue flag && flag.TryGetValue(out bool isTrue) && isTrue;
    }

    /**
    * <summary>
    * Reads how edits are told.
    * </summary>
    * <param name="value">The number.</param>
    * <returns>The kind; none for anything else.</returns>
    */
    private static DocumentChangeKind ToKind(JsonNode? value)
    {
        return value is JsonValue number && number.TryGetValue(out int kind) && kind is 1 or 2 ? (DocumentChangeKind)number.GetValue<int>() : DocumentChangeKind.None;
    }
}

/**
* <summary>
* The part of the client that tells of documents. Used on the editor's loop, where the texts
* change; the texts it is given never change, and are read and written as messages on the
* sending thread.
* </summary>
*/
public sealed partial class LspClient
{
    /** <summary>The number of the last text told, by document address.</summary> */
    private readonly Dictionary<string, int> _versions = new(StringComparer.Ordinal);

    /**
    * <summary>
    * Tells of a document opened.
    * </summary>
    * <param name="uri">Its address.</param>
    * <param name="languageId">Its language.</param>
    * <param name="text">Its text.</param>
    */
    public void OpenDocument(string uri, string languageId, ITextSnapshot text)
    {
        ArgumentNullException.ThrowIfNull(text);
        _versions[uri] = 1;
        Enqueue(() => Sync.OpenClose
            ? _connection.NotifyAsync("textDocument/didOpen", new DidOpenTextDocumentParams(new TextDocumentItem(uri, languageId, 1, text.GetText())))
            : Task.CompletedTask);
    }

    /**
    * <summary>
    * Tells of an edit. Edits made while earlier ones wait to be sent go with them.
    * </summary>
    * <param name="uri">The document's address.</param>
    * <param name="edit">The edit.</param>
    */
    public void ChangeDocument(string uri, TextChangeSet edit)
    {
        ArgumentNullException.ThrowIfNull(edit);
        lock (_gate)
        {
            if (_batch is { } waiting && waiting.Uri == uri)
            {
                waiting.Edits.Add(edit);
                return;
            }

            EditBatch batch = new(uri, ++_versions[uri], [edit]);
            if (_outgoing.Writer.TryWrite(() => SendAsync(batch)))
            {
                _batch = batch;
            }
        }
    }

    /**
    * <summary>
    * Tells of a document saved.
    * </summary>
    * <param name="uri">Its address.</param>
    * <param name="text">The text saved.</param>
    */
    public void SaveDocument(string uri, ITextSnapshot text)
    {
        ArgumentNullException.ThrowIfNull(text);
        Enqueue(() => Sync.Save
            ? _connection.NotifyAsync("textDocument/didSave", new DidSaveTextDocumentParams(new TextDocumentIdentifier(uri), Sync.SaveIncludesText ? text.GetText() : null))
            : Task.CompletedTask);
    }

    /**
    * <summary>
    * Tells of a document closed.
    * </summary>
    * <param name="uri">Its address.</param>
    */
    public void CloseDocument(string uri)
    {
        _versions.Remove(uri);
        Enqueue(() => Sync.OpenClose
            ? _connection.NotifyAsync("textDocument/didClose", new DidCloseTextDocumentParams(new TextDocumentIdentifier(uri)))
            : Task.CompletedTask);
    }

    /**
    * <summary>
    * Whether what a server says of a document is of the text it has now.
    * </summary>
    * <param name="uri">The document's address.</param>
    * <param name="version">The number of the text it speaks of; null when it does not say, which is taken as the text now.</param>
    * <returns>True when it is, or the document is not open.</returns>
    */
    public bool IsCurrent(string uri, int? version)
    {
        return version is null || !_versions.TryGetValue(uri, out int last) || last == version;
    }

    /**
    * <summary>
    * Sends the edits of a batch, which takes no more from now on.
    * </summary>
    * <param name="batch">The batch.</param>
    * <returns>A task that completes when they are sent.</returns>
    */
    private Task SendAsync(EditBatch batch)
    {
        lock (_gate)
        {
            if (_batch == batch)
            {
                _batch = null;
            }
        }

        if (Sync.Change == DocumentChangeKind.None)
        {
            return Task.CompletedTask;
        }

        // The changes of one edit go from the end of the text to its start, so the places of each hold in the text before the edit
        TextDocumentContentChange[] changes = Sync.Change == DocumentChangeKind.Full || batch.Edits.Count > EditLimit
            ? [new TextDocumentContentChange(null, batch.Edits[^1].After.GetText())]
            : [.. batch.Edits.SelectMany(edit => edit.Changes.Select(change => new TextDocumentContentChange(
                new LspRange(Positions.ToServer(edit.Before, change.Start, Encoding), Positions.ToServer(edit.Before, change.OldEnd, Encoding)),
                change.InsertedText)))];
        return _connection.NotifyAsync("textDocument/didChange", new DidChangeTextDocumentParams(new TextDocumentIdentifier(batch.Uri, batch.Version), changes));
    }

    /**
    * <summary>
    * Edits of one document sent together.
    * </summary>
    * <param name="Uri">The document's address.</param>
    * <param name="Version">The number of the text after them.</param>
    * <param name="Edits">The edits, in order.</param>
    */
    private sealed record EditBatch(string Uri, int Version, List<TextChangeSet> Edits);
}

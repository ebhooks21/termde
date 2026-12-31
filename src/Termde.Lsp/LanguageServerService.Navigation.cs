/**
* LanguageServerService.Navigation.cs
* Author: Eric Hooks, 2026
* Purpose: Asks a file's language servers about its code, and has them change it.
*/

using System.Collections.Frozen;
using System.Text.Json;
using System.Text.Json.Nodes;
using Termde.Core.Files;
using Termde.Core.Text;
using Termde.Lsp.Protocol;
using Termde.Sdk.Commands;
using Termde.Sdk.Diagnostics;
using Termde.Sdk.LanguageServers;
using Termde.Sdk.Navigation;
using Termde.Sdk.Notifications;
using Termde.Sdk.Text;

namespace Termde.Lsp;

/**
* <summary>
* The part of the <see cref="LanguageServerService"/> that knows its way around code.
* </summary>
*/
public sealed partial class LanguageServerService : ICodeNavigator
{
    /** <summary>The name of what a server says it can do for each feature.</summary> */
    private static readonly FrozenDictionary<CodeFeature, string> Providers = new Dictionary<CodeFeature, string>
    {
        [CodeFeature.Hover] = "hoverProvider",
        [CodeFeature.Signatures] = "signatureHelpProvider",
        [CodeFeature.Definition] = "definitionProvider",
        [CodeFeature.Declaration] = "declarationProvider",
        [CodeFeature.TypeDefinition] = "typeDefinitionProvider",
        [CodeFeature.Implementation] = "implementationProvider",
        [CodeFeature.References] = "referencesProvider",
        [CodeFeature.Rename] = "renameProvider",
        [CodeFeature.Format] = "documentFormattingProvider",
        [CodeFeature.FormatSelection] = "documentRangeFormattingProvider",
        [CodeFeature.Actions] = "codeActionProvider",
        [CodeFeature.Symbols] = "documentSymbolProvider",
    }.ToFrozenDictionary();

    /** <inheritdoc/> */
    public bool Supports(CodeFeature feature, string path)
    {
        return Knowing(feature, path, out _).Any();
    }

    /** <inheritdoc/> */
    public IReadOnlySet<char> GetSignatureTriggers(string path)
    {
        FrozenSet<char>[] triggers = [.. Knowing(CodeFeature.Signatures, path, out _).Select(session => session.SignatureTriggers)];
        return triggers.Length == 1 ? triggers[0] : triggers.SelectMany(set => set).ToHashSet();
    }

    /** <inheritdoc/> */
    public async Task<IReadOnlyList<CodeNote>> HoverAsync(CodePlace place, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(place);
        IReadOnlyList<(LspClient Client, JsonNode? Answer)> answers = await AskEachAsync(CodeFeature.Hover, "textDocument/hover", place.Path, client => At(place, client), cancellationToken).ConfigureAwait(false);
        return [.. answers.SelectMany(answer => NavigationReader.ReadNotes(answer.Answer?["contents"]))];
    }

    /** <inheritdoc/> */
    public async Task<CodeSignatures?> GetSignaturesAsync(CodePlace place, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(place);
        IReadOnlyList<(LspClient Client, JsonNode? Answer)> answers = await AskEachAsync(CodeFeature.Signatures, "textDocument/signatureHelp", place.Path, client => At(place, client), cancellationToken).ConfigureAwait(false);
        return answers.Select(answer => NavigationReader.ReadSignatures(answer.Answer)).FirstOrDefault(signatures => signatures is not null);
    }

    /** <inheritdoc/> */
    public async Task<IReadOnlyList<CodeLocation>> FindAsync(CodeFeature feature, CodePlace place, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(place);
        string method = feature switch
        {
            CodeFeature.Definition => "textDocument/definition",
            CodeFeature.Declaration => "textDocument/declaration",
            CodeFeature.TypeDefinition => "textDocument/typeDefinition",
            CodeFeature.Implementation => "textDocument/implementation",
            CodeFeature.References => "textDocument/references",
            _ => throw new ArgumentOutOfRangeException(nameof(feature), feature, "It is no place."),
        };
        Dictionary<string, ITextSnapshot?> texts = OpenTexts();
        IReadOnlyList<(LspClient Client, JsonNode? Answer)> answers = await AskEachAsync(
            feature,
            method,
            place.Path,
            client =>
            {
                JsonObject parameters = At(place, client);
                if (feature == CodeFeature.References)
                {
                    parameters["context"] = new JsonObject { ["includeDeclaration"] = true };
                }

                return parameters;
            },
            cancellationToken).ConfigureAwait(false);
        List<CodeLocation> found = [];
        foreach ((LspClient client, JsonNode? answer) in answers)
        {
            foreach ((string uri, LspRange range) in NavigationReader.ReadLocations(answer))
            {
                if (DocumentUri.ToPath(uri) is { } path)
                {
                    found.Add(new CodeLocation(path, RangeIn(path, range, client.Encoding, texts)));
                }
            }
        }

        // In the order of the files as the server gives them, and of the text in each
        return [.. found.Distinct().GroupBy(location => location.Path, FilePaths.Comparer).SelectMany(file => file.OrderBy(location => location.Range.Start))];
    }

    /** <inheritdoc/> */
    public async Task<CodeName?> GetNameAsync(CodePlace place, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(place);
        if (Knowing(CodeFeature.Rename, place.Path, out Document? document).FirstOrDefault()?.Client is not { } client)
        {
            return null;
        }

        (int start, int end) = WordMotions.WordAt(place.Text, place.Offset);
        CodeName? word = start < end && !string.IsNullOrWhiteSpace(place.Text.GetText(start, end - start)) ? new CodeName(TextSpan.FromBounds(start, end), place.Text.GetText(start, end - start)) : null;
        if (!IsTrue((client.Capabilities["renameProvider"] as JsonObject)?["prepareProvider"]))
        {
            return word;
        }

        JsonObject? answer = await client.RequestAsync("textDocument/prepareRename", At(place, client, document!.Uri), cancellationToken).ConfigureAwait(false) as JsonObject;
        if (DiagnosticReader.ReadRange(answer?["range"] ?? answer) is { } range)
        {
            TextSpan span = NavigationReader.ToSpan(Positions.FromServer(place.Text, range, client.Encoding), place.Text);
            return new CodeName(span, DiagnosticReader.TextOf(answer!["placeholder"]) ?? place.Text.GetText(span.Offset, span.Length));
        }

        return IsTrue(answer?["defaultBehavior"]) ? word : null;
    }

    /** <inheritdoc/> */
    public async Task<IReadOnlyList<FileEdits>> RenameAsync(CodePlace place, string name, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(place);
        if (Knowing(CodeFeature.Rename, place.Path, out Document? document).FirstOrDefault()?.Client is not { } client)
        {
            return [];
        }

        Dictionary<string, ITextSnapshot?> texts = OpenTexts();
        JsonObject parameters = At(place, client, document!.Uri);
        parameters["newName"] = name;
        return ToFileEdits(client, await client.RequestAsync("textDocument/rename", parameters, cancellationToken).ConfigureAwait(false), texts);
    }

    /** <inheritdoc/> */
    public async Task<FileEdits?> FormatAsync(FormatRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        CodeFeature feature = request.Span is null ? CodeFeature.Format : CodeFeature.FormatSelection;
        if (Knowing(feature, request.Path, out Document? document).FirstOrDefault()?.Client is not { } client)
        {
            return null;
        }

        JsonObject parameters = new()
        {
            ["textDocument"] = new JsonObject { ["uri"] = document!.Uri },
            ["options"] = new JsonObject { ["tabSize"] = request.IndentSize, ["insertSpaces"] = request.InsertSpaces },
        };
        if (request.Span is { } span)
        {
            parameters["range"] = RangeOf(request.Text, span, client.Encoding);
        }

        JsonNode? answer = await client.RequestAsync(request.Span is null ? "textDocument/formatting" : "textDocument/rangeFormatting", parameters, cancellationToken).ConfigureAwait(false);
        return answer is JsonArray { Count: > 0 } edits ? new FileEdits(request.Path, request.Text, text => NavigationReader.ReadEdits(edits, text, client.Encoding)) : null;
    }

    /** <inheritdoc/> */
    public async Task<IReadOnlyList<CodeAction>> GetActionsAsync(CodeActionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        IReadOnlyList<(LspClient Client, JsonNode? Answer)> answers = await AskEachAsync(
            CodeFeature.Actions,
            "textDocument/codeAction",
            request.Path,
            client => new JsonObject
            {
                ["range"] = RangeOf(request.Text, request.Span, client.Encoding),
                ["context"] = new JsonObject { ["diagnostics"] = ProblemsOf(client, request), ["triggerKind"] = Invoked },
            },
            cancellationToken).ConfigureAwait(false);
        List<(CodeAction Action, int Order)> actions = [];
        foreach ((LspClient client, JsonNode? answer) in answers)
        {
            foreach (JsonObject written in (answer as JsonArray ?? []).OfType<JsonObject>())
            {
                if (ReadAction(client, written) is { } action)
                {
                    string kind = DiagnosticReader.TextOf(written["kind"]) ?? string.Empty;
                    int order = kind.StartsWith("quickfix", StringComparison.Ordinal) ? 1 : kind.StartsWith("source", StringComparison.Ordinal) ? 3 : 2;
                    actions.Add((action, action.IsPreferred ? 0 : order));
                }
            }
        }

        return [.. actions.OrderBy(action => action.Order).Select(action => action.Action)];
    }

    /** <inheritdoc/> */
    public async Task RunActionAsync(CodeAction action, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (action.Data is not ActionSource source)
        {
            return;
        }

        (LspClient client, JsonObject written) = source;
        Dictionary<string, ITextSnapshot?> texts = OpenTexts();
        if (written["edit"] is null && (written["data"] is not null || written["command"] is null) && IsTrue((client.Capabilities["codeActionProvider"] as JsonObject)?["resolveProvider"]))
        {
            written = await client.RequestAsync("codeAction/resolve", written.DeepClone(), cancellationToken) as JsonObject ?? written;
        }

        bool isDone = false;
        if (written["edit"] is { } edit)
        {
            _editor.Apply(ToFileEdits(client, edit, texts));
            isDone = true;
        }

        if (CommandOf(client, written) is { } command)
        {
            // Most have the server send the changes in a request of its own, while this one waits
            await client.RequestAsync("workspace/executeCommand", command, cancellationToken);
            isDone = true;
        }

        if (!isDone)
        {
            throw new LanguageServerException($"{client.Definition.Name} did not say how to do that.");
        }
    }

    /** <inheritdoc/> */
    public async Task<IReadOnlyList<CodeSymbol>> GetSymbolsAsync(CodePlace place, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(place);
        IReadOnlyList<(LspClient Client, JsonNode? Answer)> answers = await AskEachAsync(CodeFeature.Symbols, "textDocument/documentSymbol", place.Path, _ => [], cancellationToken).ConfigureAwait(false);
        return answers.Select(answer => NavigationReader.ReadSymbols(answer.Answer, place.Text, answer.Client.Encoding)).FirstOrDefault(symbols => symbols.Count > 0) ?? [];
    }

    /**
    * <summary>
    * Changes files as a server asks, on the editor's loop, and tells it whether they were.
    * </summary>
    * <param name="client">The server.</param>
    * <param name="parameters">What it sent.</param>
    * <returns>The answer.</returns>
    */
    private Task<JsonNode?> OnApplyEditAsync(LspClient client, JsonNode? parameters)
    {
        TaskCompletionSource<JsonNode?> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _loop.Post(() =>
        {
            string? problem = null;
            try
            {
                if (FindSession(client) is not { } session)
                {
                    problem = "The server was stopped.";
                }
                else if (NavigationReader.ReadWorkspaceEdit(parameters?["edit"])?.Any(file => !IsCurrent(session, client, file.Uri, file.Version)) == true)
                {
                    problem = "The text was edited meanwhile.";
                }
                else
                {
                    _editor.Apply(ToFileEdits(client, parameters?["edit"], OpenTexts()));
                }
            }
            catch (CommandException exception)
            {
                problem = exception.Message;
            }
            catch (Exception exception)
            {
                // The server waits for an answer whatever happens
                answer.TrySetException(exception);
                return;
            }

            if (problem is not null)
            {
                _notifications.Post(NotificationSeverity.Warning, problem, client.Definition.Name);
            }

            JsonObject result = new() { ["applied"] = problem is null };
            if (problem is not null)
            {
                result["failureReason"] = problem;
            }

            answer.TrySetResult(result);
        });
        return answer.Task;
    }

    /**
    * <summary>
    * Whether changes are for the text a document has now.
    * </summary>
    * <param name="session">The server that wrote them.</param>
    * <param name="client">Its client.</param>
    * <param name="uri">The document's address.</param>
    * <param name="version">The number of the text; null when the server does not say.</param>
    * <returns>True when they are, or the document is not open.</returns>
    */
    private bool IsCurrent(Session session, LspClient client, string uri, int? version)
    {
        return DocumentUri.ToPath(uri) is not { } path || FindDocument(session, uri, path) is not { } document || client.IsCurrent(document.Uri, version);
    }

    /**
    * <summary>
    * Finds the servers that can do something for a file now.
    * </summary>
    * <param name="feature">What.</param>
    * <param name="path">The file.</param>
    * <param name="document">The file as it is open in them; null when it is not.</param>
    * <returns>The servers, each running.</returns>
    */
    private IEnumerable<Session> Knowing(CodeFeature feature, string path, out Document? document)
    {
        document = _disposed ? null : _documents.Values.FirstOrDefault(document => FilePaths.Comparer.Equals(document.Path, path));
        return document?.Sessions.Where(session => session is { State: LanguageServerState.Running, Client: { } client }
            && client.Capabilities[Providers[feature]] is { } provider && (provider is JsonObject || IsTrue(provider))) ?? [];
    }

    /**
    * <summary>
    * Asks every server that can do something for a file.
    * </summary>
    * <param name="feature">What.</param>
    * <param name="method">The request.</param>
    * <param name="path">The file.</param>
    * <param name="parameters">Makes the request's parameters for a server, all but the document.</param>
    * <param name="cancellationToken">Gives it up.</param>
    * <returns>The answers of those that did not fail.</returns>
    * <exception cref="LanguageServerException">Every one failed.</exception>
    */
    private async Task<IReadOnlyList<(LspClient Client, JsonNode? Answer)>> AskEachAsync(CodeFeature feature, string method, string path, Func<LspClient, JsonObject> parameters, CancellationToken cancellationToken)
    {
        List<(LspClient Client, Task<JsonNode?> Answer)> asked = [];
        foreach (Session session in Knowing(feature, path, out Document? document))
        {
            LspClient client = session.Client!;
            JsonObject sent = parameters(client);
            sent["textDocument"] = new JsonObject { ["uri"] = document!.Uri };
            asked.Add((client, client.RequestAsync(method, sent, cancellationToken)));
        }

        await ((Task)Task.WhenAll(asked.Select(request => request.Answer))).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        cancellationToken.ThrowIfCancellationRequested();
        if (asked.Count > 0 && asked.TrueForAll(request => !request.Answer.IsCompletedSuccessfully))
        {
            await asked[0].Answer.ConfigureAwait(false);
        }

        return [.. asked.Where(request => request.Answer.IsCompletedSuccessfully).Select(request => (request.Client, request.Answer.Result))];
    }

    /**
    * <summary>
    * Writes a place, without its document.
    * </summary>
    * <param name="place">The place.</param>
    * <param name="client">The server it is for.</param>
    * <param name="uri">The document's address, to write it too; null to leave it out.</param>
    * <returns>The parameters.</returns>
    */
    private static JsonObject At(CodePlace place, LspClient client, string? uri = null)
    {
        JsonObject written = new()
        {
            ["position"] = JsonSerializer.SerializeToNode(Positions.ToServer(place.Text, place.Text.GetPosition(place.Offset), client.Encoding), LspJson.Options),
        };
        if (uri is not null)
        {
            written["textDocument"] = new JsonObject { ["uri"] = uri };
        }

        return written;
    }

    /**
    * <summary>
    * Writes a part of a text.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="span">The part.</param>
    * <param name="encoding">What the server counts columns in.</param>
    * <returns>The protocol's range.</returns>
    */
    private static JsonNode? RangeOf(ITextSnapshot text, TextSpan span, PositionEncoding encoding)
    {
        return RangeOf(text, new TextRange(text.GetPosition(span.Offset), text.GetPosition(span.End)), encoding);
    }

    /**
    * <summary>
    * Writes a part of a text.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="range">The part.</param>
    * <param name="encoding">What the server counts columns in.</param>
    * <returns>The protocol's range.</returns>
    */
    private static JsonNode? RangeOf(ITextSnapshot text, TextRange range, PositionEncoding encoding)
    {
        return JsonSerializer.SerializeToNode(new LspRange(Positions.ToServer(text, range.Start, encoding), Positions.ToServer(text, range.End, encoding)), LspJson.Options);
    }

    /**
    * <summary>
    * Gives the text of each open file as it is now, which answers are read with.
    * </summary>
    * <returns>The texts, by path.</returns>
    */
    private Dictionary<string, ITextSnapshot?> OpenTexts()
    {
        Dictionary<string, ITextSnapshot?> texts = new(FilePaths.Comparer);
        foreach (Document document in _documents.Values)
        {
            texts[document.Path] = document.Buffer.Text.Current;
        }

        return texts;
    }

    /**
    * <summary>
    * Reads a part of a file. A server that counts columns in bytes needs the file's text for
    * that, read when it is not open.
    * </summary>
    * <param name="path">The file.</param>
    * <param name="range">The part, as the server wrote it.</param>
    * <param name="encoding">What the server counts columns in.</param>
    * <param name="texts">The texts known, which one read is added to; null in it for a file that cannot be read.</param>
    * <returns>The part.</returns>
    */
    private static TextRange RangeIn(string path, LspRange range, PositionEncoding encoding, Dictionary<string, ITextSnapshot?> texts)
    {
        if (!texts.TryGetValue(path, out ITextSnapshot? text) && encoding == PositionEncoding.Utf8)
        {
            try
            {
                text = TextBuffer.FromText(File.ReadAllText(path)).Current;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or TextTooLongException)
            {
                // The line is right, and the column nearly
            }

            texts[path] = text;
        }

        return text is null
            ? new TextRange(new TextPosition(Math.Max(0, range.Start.Line), Math.Max(0, range.Start.Character)), new TextPosition(Math.Max(0, range.End.Line), Math.Max(0, range.End.Character)))
            : Positions.FromServer(text, range, encoding);
    }

    /**
    * <summary>
    * Reads the changes a server gives for several files.
    * </summary>
    * <param name="client">The server.</param>
    * <param name="answer">Its <c>WorkspaceEdit</c>.</param>
    * <param name="texts">The texts of the open files the changes are for.</param>
    * <returns>The changes.</returns>
    * <exception cref="LanguageServerException">They would do more than change files.</exception>
    */
    private static IReadOnlyList<FileEdits> ToFileEdits(LspClient client, JsonNode? answer, Dictionary<string, ITextSnapshot?> texts)
    {
        IReadOnlyList<(string Uri, int? Version, JsonArray Edits)> documents = NavigationReader.ReadWorkspaceEdit(answer)
            ?? throw new LanguageServerException($"{client.Definition.Name} wants to create, move, or delete files for that, which termde does not let it.");
        return
        [
            .. documents.Where(document => document.Edits.Count > 0).Select(document =>
            {
                string path = DocumentUri.ToPath(document.Uri) ?? throw new LanguageServerException($"{client.Definition.Name} wants to change {document.Uri}, which is no file.");
                return new FileEdits(path, texts.GetValueOrDefault(path), text => NavigationReader.ReadEdits(document.Edits, text, client.Encoding));
            }),
        ];
    }

    /**
    * <summary>
    * Writes the problems a server found where actions are asked for, as it wrote them, but
    * where they are now.
    * </summary>
    * <param name="client">The server.</param>
    * <param name="request">What is asked.</param>
    * <returns>The protocol's list of them.</returns>
    */
    private static JsonArray ProblemsOf(LspClient client, CodeActionRequest request)
    {
        JsonArray problems = [];
        foreach (Diagnostic diagnostic in request.Diagnostics)
        {
            if (diagnostic.Data is ServerProblem problem && problem.Client == client)
            {
                JsonObject written = (JsonObject)problem.Written.DeepClone();
                written["range"] = RangeOf(request.Text, diagnostic.Range, client.Encoding);
                problems.Add((JsonNode)written);
            }
        }

        return problems;
    }

    /**
    * <summary>
    * Reads an action.
    * </summary>
    * <param name="client">The server.</param>
    * <param name="written">The protocol's <c>CodeAction</c>, or its older <c>Command</c>.</param>
    * <returns>The action; null for one that cannot be done now, or only by another program than termde.</returns>
    */
    private static CodeAction? ReadAction(LspClient client, JsonObject written)
    {
        if (DiagnosticReader.TextOf(written["title"])?.ReplaceLineEndings(" ") is not { Length: > 0 } title || written["disabled"] is not null)
        {
            return null;
        }

        CodeAction[] choices = [.. (client.Definition.NestedActions?.Invoke(written) ?? []).Select(nested => ReadAction(client, nested)).OfType<CodeAction>()];
        if (choices.Length == 0 && written["edit"] is null && written["command"] is not null && CommandOf(client, written) is null)
        {
            return null;
        }

        string kind = DiagnosticReader.TextOf(written["kind"])?.Split('.')[0] ?? string.Empty;
        return new CodeAction(title)
        {
            Kind = kind switch
            {
                "quickfix" => "quick fix",
                "refactor" => "refactoring",
                "source" => "whole file",
                _ => string.Empty,
            },
            IsPreferred = IsTrue(written["isPreferred"]),
            Choices = choices,
            Data = new ActionSource(client, written),
        };
    }

    /**
    * <summary>
    * Finds the command an action has the server run. A few servers give commands their own
    * editors are to run, which are not among those they say they have.
    * </summary>
    * <param name="client">The server.</param>
    * <param name="written">The action, or a command by itself.</param>
    * <returns>What to send; null for none.</returns>
    */
    private static JsonObject? CommandOf(LspClient client, JsonObject written)
    {
        JsonObject? command = written["command"] as JsonObject ?? (written["command"] is JsonValue ? written : null);
        if (DiagnosticReader.TextOf(command?["command"]) is not { } name
            || client.Capabilities["executeCommandProvider"]?["commands"] is not JsonArray known
            || !known.Any(one => DiagnosticReader.TextOf(one) == name))
        {
            return null;
        }

        JsonObject sent = new() { ["command"] = name };
        if (command!["arguments"] is { } arguments)
        {
            sent["arguments"] = arguments.DeepClone();
        }

        return sent;
    }

    /**
    * <summary>
    * Whether a value is true.
    * </summary>
    * <param name="value">The value.</param>
    * <returns>True for true, and nothing else.</returns>
    */
    private static bool IsTrue(JsonNode? value)
    {
        return value?.GetValueKind() == JsonValueKind.True;
    }

    /**
    * <summary>
    * What is kept with a problem to ask its server for fixes.
    * </summary>
    * <param name="Client">The server.</param>
    * <param name="Written">The problem, as the server wrote it.</param>
    */
    private sealed record ServerProblem(LspClient Client, JsonObject Written);

    /**
    * <summary>
    * What is kept with an action to do it.
    * </summary>
    * <param name="Client">The server.</param>
    * <param name="Written">The action, as the server wrote it.</param>
    */
    private sealed record ActionSource(LspClient Client, JsonObject Written);

    /**
    * <summary>
    * What a server knows of calls.
    * </summary>
    */
    private sealed partial class Session
    {
        /** <summary>The client <see cref="SignatureTriggers"/> was read from.</summary> */
        private LspClient? _signaturesFrom;

        /** <summary>The characters that ask it how a call is written, once it runs.</summary> */
        private FrozenSet<char> _signatureTriggers = [];

        /** <summary>The characters that ask it how a call is written; it must run.</summary> */
        public FrozenSet<char> SignatureTriggers
        {
            get
            {
                // Read once: it is asked for at every key
                if (Client != _signaturesFrom)
                {
                    _signaturesFrom = Client;
                    _signatureTriggers = (Client?.Capabilities["signatureHelpProvider"]?["triggerCharacters"] as JsonArray ?? [])
                        .Select(DiagnosticReader.TextOf).Where(text => text?.Length == 1).Select(text => text![0]).ToFrozenSet();
                }

                return _signatureTriggers;
            }
        }
    }
}

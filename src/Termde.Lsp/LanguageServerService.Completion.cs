/**
* LanguageServerService.Completion.cs
* Author: Eric Hooks, 2026
* Purpose: Asks a file's language servers what can complete the text at the cursor.
*/

using System.Collections.Frozen;
using System.Text.Json;
using System.Text.Json.Nodes;
using Termde.Core.Files;
using Termde.Lsp.Protocol;
using Termde.Sdk.Completion;
using Termde.Sdk.Text;

namespace Termde.Lsp;

/**
* <summary>
* The completing part of the <see cref="LanguageServerService"/>.
* </summary>
*/
public sealed partial class LanguageServerService : ICompletionProvider
{
    /** <summary>The protocol's numbers for what asks for completions: a word or the user, and a character.</summary> */
    private const int Invoked = 1, TriggerCharacter = 2;

    /** <inheritdoc/> */
    public IReadOnlySet<char>? GetTriggers(string path)
    {
        FrozenSet<char>[] triggers = [.. CompletingSessions(path, out _).Select(session => session.Triggers!)];
        return triggers.Length switch
        {
            0 => null,
            1 => triggers[0],
            _ => triggers.SelectMany(set => set).ToHashSet(),
        };
    }

    /** <inheritdoc/> */
    public async Task<CompletionAnswer> CompleteAsync(CompletionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        Task<CompletionAnswer>[] asked =
        [
            .. CompletingSessions(request.Path, out Document? document)
                .Where(session => request.Trigger is not { } trigger || session.Triggers!.Contains(trigger))
                .Select(session => CompleteAsync(session.Client!, document!.Uri, request, cancellationToken)),
        ];
        await ((Task)Task.WhenAll(asked)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        cancellationToken.ThrowIfCancellationRequested();
        CompletionAnswer[] answers = [.. asked.Where(task => task.IsCompletedSuccessfully).Select(task => task.Result)];
        if (answers.Length == 0 && asked.Length > 0)
        {
            // Every one failed: with its own reason, rather than nothing found
            await asked[0].ConfigureAwait(false);
        }

        return new CompletionAnswer([.. answers.SelectMany(answer => answer.Items)], answers.Any(answer => answer.IsIncomplete));
    }

    /** <inheritdoc/> */
    public async Task<CompletionItem> ResolveAsync(CompletionItem item, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        CompletionItem whole = item with { HasMore = false };
        if (item.Data is not CompletionSource source)
        {
            return whole;
        }

        // Servers find the item again by its data, which may be written once for the whole list
        JsonObject written = (JsonObject)source.Item.DeepClone();
        if (written["data"] is null && source.Data is not null)
        {
            written["data"] = source.Data.DeepClone();
        }

        return await source.Client.RequestAsync("completionItem/resolve", written, cancellationToken).ConfigureAwait(false) is JsonObject told
            ? CompletionReader.AddRest(whole, told, source.Text, source.Client.Encoding)
            : whole;
    }

    /**
    * <summary>
    * Asks one server.
    * </summary>
    * <param name="client">The server.</param>
    * <param name="uri">The document's address.</param>
    * <param name="request">What to ask.</param>
    * <param name="cancellationToken">Canceled when the answer is no longer wanted.</param>
    * <returns>Its completions.</returns>
    */
    private static async Task<CompletionAnswer> CompleteAsync(LspClient client, string uri, CompletionRequest request, CancellationToken cancellationToken)
    {
        JsonObject context = request.Trigger is { } trigger
            ? new JsonObject { ["triggerKind"] = TriggerCharacter, ["triggerCharacter"] = trigger.ToString() }
            : new JsonObject { ["triggerKind"] = Invoked };
        JsonObject parameters = new()
        {
            ["textDocument"] = new JsonObject { ["uri"] = uri },
            ["position"] = JsonSerializer.SerializeToNode(Positions.ToServer(request.Text, request.Text.GetPosition(request.Offset), client.Encoding), LspJson.Options),
            ["context"] = context,
        };
        JsonNode? answer = await client.RequestAsync("textDocument/completion", parameters, cancellationToken).ConfigureAwait(false);
        bool canResolve = client.Capabilities["completionProvider"]?["resolveProvider"] is JsonValue value && value.TryGetValue(out bool resolves) && resolves;
        return CompletionReader.Read(answer, request.Text, client.Encoding, canResolve, (item, data) => new CompletionSource(client, item, data, request.Text));
    }

    /**
    * <summary>
    * Finds the servers that can complete a file now.
    * </summary>
    * <param name="path">The file.</param>
    * <param name="document">The file as it is open in them; null when it is not.</param>
    * <returns>The servers, each running and with its triggers.</returns>
    */
    private IEnumerable<Session> CompletingSessions(string path, out Document? document)
    {
        document = _disposed ? null : _documents.Values.FirstOrDefault(document => FilePaths.Comparer.Equals(document.Path, path));
        return document?.Sessions.Where(session => session is { Client: not null, Triggers: not null }) ?? [];
    }

    /**
    * <summary>
    * What is kept with an item to ask its server for the rest of it.
    * </summary>
    * <param name="Client">The server.</param>
    * <param name="Item">The item, as the server wrote it.</param>
    * <param name="Data">The data its list has for every item; null for none.</param>
    * <param name="Text">The text it was asked about, which its places are in.</param>
    */
    private sealed record CompletionSource(LspClient Client, JsonObject Item, JsonNode? Data, ITextSnapshot Text);

    /**
    * <summary>
    * What a server can complete.
    * </summary>
    */
    private sealed partial class Session
    {
        /** <summary>The client <see cref="Triggers"/> was read from.</summary> */
        private LspClient? _readFrom;

        /** <summary>The characters that ask it for completions; null when it has none, or does not run.</summary> */
        private FrozenSet<char>? _triggers;

        /** <summary>The characters that ask it for completions; null when it has none, or does not run.</summary> */
        public FrozenSet<char>? Triggers
        {
            get
            {
                // What it can do is known once it has answered the first request
                if (State != LanguageServerState.Running)
                {
                    return null;
                }

                // Read once: it is asked for at every key
                if (Client != _readFrom)
                {
                    _readFrom = Client;
                    _triggers = Client?.Capabilities["completionProvider"] is JsonObject provider
                        ? (provider["triggerCharacters"] as JsonArray ?? []).Select(DiagnosticReader.TextOf).Where(text => text?.Length == 1).Select(text => text![0]).ToFrozenSet()
                        : null;
                }

                return _triggers;
            }
        }
    }
}

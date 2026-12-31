/**
* LanguageServerService.SemanticTokens.cs
* Author: Eric Hooks, 2026
* Purpose: What the names in the file shown are: each of its servers that knows is asked when
* the file is shown, once typing pauses, and when the server says it knows more.
*/

using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Termde.Core.Text;
using Termde.Lsp.Protocol;
using Termde.Sdk.LanguageServers;
using Termde.Sdk.Syntax;
using Termde.Sdk.Text;

namespace Termde.Lsp;

/**
* <summary>
* The part of the service that asks for semantic tokens.
* </summary>
*/
public sealed partial class LanguageServerService
{
    /** <summary>How long after the last edit a server is asked what the names are.</summary> */
    public static readonly TimeSpan SemanticTokensDelay = TimeSpan.FromMilliseconds(250);

    /** <summary>The document of the file shown; null when no server has it.</summary> */
    private Document? ShownDocument => _buffers.RecentlyUsed is [{ } shown, ..] ? _documents.GetValueOrDefault(shown) : null;

    /**
    * <summary>
    * Asks a server again, as it wants once it knows more.
    * </summary>
    * <param name="client">The server.</param>
    */
    private void OnTokensRefresh(LspClient client)
    {
        _loop.Post(() =>
        {
            if (FindSession(client) is { } session)
            {
                AskForTokens(session, TimeSpan.Zero);
            }
        });
    }

    /**
    * <summary>
    * Asks again where the setting now wants what it did not.
    * </summary>
    * <param name="sender">What takes the tokens.</param>
    * <param name="e">Nothing.</param>
    */
    private void OnTokensWanted(object? sender, EventArgs e)
    {
        AskForShownTokens();
    }

    /**
    * <summary>
    * Asks every server of the file shown, as when another is shown or the setting changed.
    * </summary>
    */
    private void AskForShownTokens()
    {
        foreach (Session session in ShownDocument?.Sessions ?? [])
        {
            AskForTokens(session, TimeSpan.Zero);
        }
    }

    /**
    * <summary>
    * Has a server asked about the file shown. What it is asked now is given up: it is of
    * another file, of an older text, or of less than it knows.
    * </summary>
    * <param name="session">The server.</param>
    * <param name="delay">How long to wait; a wait for a pause in typing goes on when this is zero.</param>
    */
    private void AskForTokens(Session session, TimeSpan delay)
    {
        if (session.Legend is null || _disposed)
        {
            return;
        }

        session.TokensRetries = 0;
        session.TokensAsking?.Cancel();
        session.TokensAsking = null;
        if (delay > TimeSpan.Zero || session.TokensTimer is null)
        {
            WaitForTokens(session, delay);
        }
    }

    /**
    * <summary>
    * Asks a server about the file shown after a wait.
    * </summary>
    * <param name="session">The server.</param>
    * <param name="delay">How long, from now; zero for at once.</param>
    */
    private void WaitForTokens(Session session, TimeSpan delay)
    {
        session.TokensTimer?.Dispose();
        session.TokensTimer = null;
        if (delay == TimeSpan.Zero)
        {
            AskTokens(session);
            return;
        }

        ITimer? timer = null;
        timer = _time.CreateTimer(
            _ => _loop.Post(() =>
            {
                // Another wait may have begun since
                if (session.TokensTimer == timer && timer is not null)
                {
                    timer.Dispose();
                    session.TokensTimer = null;
                    AskTokens(session);
                }
            }),
            null,
            delay,
            Timeout.InfiniteTimeSpan);
        session.TokensTimer = timer;
    }

    /**
    * <summary>
    * Asks a server about the file shown, if it has it and the user wants to know.
    * </summary>
    * <param name="session">The server.</param>
    */
    private void AskTokens(Session session)
    {
        if (!_disposed && session is { Client: { } client, Legend: { } legend } && ShownDocument is { } document && document.Sessions.Contains(session) && _tokens.IsWanted(document.Path))
        {
            CancellationTokenSource asking = new();
            session.TokensAsking = asking;
            _ = AskTokensAsync(session, client, legend, document, asking);
        }
    }

    /**
    * <summary>
    * Asks a server what the names in a document are.
    * </summary>
    * <param name="session">The server.</param>
    * <param name="client">Its client.</param>
    * <param name="legend">What its numbers mean.</param>
    * <param name="document">The document.</param>
    * <param name="asking">Takes the request back.</param>
    * <returns>A task that completes when it has answered.</returns>
    */
    private async Task AskTokensAsync(Session session, LspClient client, SemanticLegend legend, Document document, CancellationTokenSource asking)
    {
        TextSnapshot text = document.Buffer.Text.Current;
        JsonObject parameters = new() { ["textDocument"] = new JsonObject { ["uri"] = document.Uri } };
        if (!session.GivesAllTokens)
        {
            parameters["range"] = RangeOf(text, new TextSpan(0, text.Length), client.Encoding);
        }

        IReadOnlyList<SemanticToken>? tokens = null;
        bool isUnready = false;
        try
        {
            JsonNode? answer = await client.RequestAsync(session.GivesAllTokens ? "textDocument/semanticTokens/full" : "textDocument/semanticTokens/range", parameters, asking.Token).ConfigureAwait(false);

            // Read here, not on the loop: a long file has tens of thousands
            tokens = (answer as JsonObject)?["data"] is JsonArray data ? legend.Read(data, text, client.Encoding) : null;
        }
        catch (OperationCanceledException)
        {
            // The text was edited, another file is shown, or the server is stopped
        }
        catch (LanguageServerException exception)
        {
            isUnready = exception.Code is ContentModified or ServerCancelled;
            LogNoTokens(client.Definition.Id, document.Uri, exception.Message);
        }

        _loop.Post(() =>
        {
            asking.Dispose();
            if (session.TokensAsking != asking)
            {
                return;
            }

            session.TokensAsking = null;
            if (isUnready && session.TokensRetries < DiagnosticsRetries)
            {
                session.TokensRetries++;
                WaitForTokens(session, SemanticTokensDelay * (1 << session.TokensRetries));
            }
            else if (tokens is not null && document.Sessions.Contains(session))
            {
                _tokens.Replace(session.TokensOwner, document.Path, text, tokens);
            }
        });
    }

    /**
    * <summary>
    * Forgets what a server said of a document, or of all as it stops.
    * </summary>
    * <param name="session">The server.</param>
    * <param name="document">The document; null when the server stops.</param>
    */
    private void ForgetTokens(Session session, Document? document = null)
    {
        if (document is null)
        {
            session.StopTokens();
        }

        if (!_disposed)
        {
            _tokens.Remove(session.TokensOwner, document?.Path);
        }
    }

    /**
    * <summary>Logs a server that did not say what the names are.</summary>
    * <param name="id">The server.</param>
    * <param name="uri">The document it was asked for.</param>
    * <param name="problem">Why not.</param>
    */
    [LoggerMessage(Level = LogLevel.Debug, Message = "{Id} gave no semantic tokens of {Uri}: {Problem}")]
    private partial void LogNoTokens(string id, string uri, string problem);

    /** <summary>What a server is asked for semantic tokens.</summary> */
    private sealed partial class Session
    {
        /** <summary>Names the tokens it gives.</summary> */
        public string TokensOwner => $"{Definition.Id} in {RootFolder}";

        /** <summary>What the numbers in its tokens mean; null while it gives none.</summary> */
        public SemanticLegend? Legend { get; private set; }

        /** <summary>Whether it is asked for a whole file as such, rather than for a range that is all of it.</summary> */
        public bool GivesAllTokens { get; private set; }

        /** <summary>Takes the request under way back; null for none.</summary> */
        public CancellationTokenSource? TokensAsking { get; set; }

        /** <summary>Ends the wait before it is asked; null for none.</summary> */
        public ITimer? TokensTimer { get; set; }

        /** <summary>How often it was asked again since the last edit, or word from it.</summary> */
        public int TokensRetries { get; set; }

        /**
        * <summary>
        * Reads whether it gives tokens, and how.
        * </summary>
        * <param name="provider">What it said it can do; null when it cannot.</param>
        */
        public void ReadTokenOptions(JsonNode? provider)
        {
            JsonObject? options = provider as JsonObject;
            GivesAllTokens = Has(options?["full"]);
            Legend = GivesAllTokens || Has(options?["range"]) ? new SemanticLegend(options!["legend"], Definition.TokenScopes) : null;

            static bool Has(JsonNode? value)
            {
                return value is JsonObject || value?.GetValueKind() == JsonValueKind.True;
            }
        }

        /** <summary>Asks it nothing any more.</summary> */
        public void StopTokens()
        {
            TokensTimer?.Dispose();
            TokensTimer = null;
            TokensAsking?.Cancel();
            TokensAsking = null;
            Legend = null;
        }
    }
}

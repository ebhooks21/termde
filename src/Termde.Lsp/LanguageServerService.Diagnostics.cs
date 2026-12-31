/**
* LanguageServerService.Diagnostics.cs
* Author: Eric Hooks, 2026
* Purpose: What the language servers find wrong: some tell it by themselves, others are asked,
* once typing pauses, and some do both.
*/

using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Termde.Core.Files;
using Termde.Lsp.Protocol;
using Termde.Sdk.LanguageServers;
using Termde.Sdk.Text;

namespace Termde.Lsp;

/**
* <summary>
* The part of the service that takes the problems the servers find.
* </summary>
*/
public sealed partial class LanguageServerService
{
    /** <summary>How long after the last edit a server is asked for problems, so it is not at every key.</summary> */
    public static readonly TimeSpan DiagnosticsDelay = TimeSpan.FromMilliseconds(250);

    /** <summary>How often a server that is not ready to answer is asked again, without an edit or a word from it.</summary> */
    public const int DiagnosticsRetries = 5;

    /** <summary>The error of a server that gave a request up because the text changed.</summary> */
    private const int ContentModified = -32801;

    /** <summary>The error of a server that gave a request up for reasons of its own.</summary> */
    private const int ServerCancelled = -32802;

    /**
    * <summary>
    * Takes the problems a server tells of a document, unless they are of a text it no longer
    * has: it tells those of the text now shortly.
    * </summary>
    * <param name="client">The server.</param>
    * <param name="parameters">What it sent.</param>
    */
    private void OnDiagnostics(LspClient client, JsonNode? parameters)
    {
        _loop.Post(() =>
        {
            if (FindSession(client) is not { } session || parameters is not JsonObject told || DiagnosticReader.TextOf(told["uri"]) is not { } uri || DocumentUri.ToPath(uri) is not { } path)
            {
                return;
            }

            // It may write the address another way than termde did, or tell of a file that is not open
            Document? document = FindDocument(session, uri, path);
            if (client.IsCurrent(document?.Uri ?? uri, DiagnosticReader.NumberOf(told["version"])))
            {
                _diagnostics.Replace(session.ToldOwner, path, DiagnosticReader.Read(told["diagnostics"], document?.Buffer.Text.Current, client.Encoding, session.Definition.Name, problem => new ServerProblem(client, problem)));
            }
        });
    }

    /**
    * <summary>
    * Asks a server for everything again, as it wants once it knows more, such as after it has
    * read the project.
    * </summary>
    * <param name="client">The server.</param>
    */
    private void OnRefresh(LspClient client)
    {
        _loop.Post(() =>
        {
            if (FindSession(client) is { } session)
            {
                AskForAllDiagnostics(session);
            }
        });
    }

    /**
    * <summary>
    * Finds the server that has a client.
    * </summary>
    * <param name="client">The client.</param>
    * <returns>The server; null when it was stopped.</returns>
    */
    private Session? FindSession(LspClient client)
    {
        return _disposed ? null : _sessions.Find(session => session.Client == client);
    }

    /**
    * <summary>
    * Finds an open document of a server.
    * </summary>
    * <param name="session">The server.</param>
    * <param name="uri">The document's address, as the server writes it.</param>
    * <param name="path">Its path.</param>
    * <returns>The document; null when it is not open in the server.</returns>
    */
    private Document? FindDocument(Session session, string uri, string path)
    {
        return _documents.Values.FirstOrDefault(document => document.Sessions.Contains(session) && (document.Uri == uri || FilePaths.Comparer.Equals(document.Path, path)));
    }

    /**
    * <summary>
    * Has a server asked for the problems of each of its documents.
    * </summary>
    * <param name="session">The server.</param>
    */
    private void AskForAllDiagnostics(Session session)
    {
        if (session.AsksDiagnostics)
        {
            session.Retries = 0;
            AddDue(session);
            AskNext(session);
        }
    }

    /**
    * <summary>
    * Has a server asked for the problems of a document, before those of others. After an
    * edit it is asked once typing pauses, and for those of its other documents too when they
    * depend on one another.
    * </summary>
    * <param name="session">The server.</param>
    * <param name="document">The document.</param>
    * <param name="delay">How long to wait; zero for at once, unless a wait is on.</param>
    */
    private void AskForDiagnostics(Session session, Document document, TimeSpan delay)
    {
        if (!session.AsksDiagnostics)
        {
            return;
        }

        session.Retries = 0;
        session.Due.Remove(document);
        session.Due.Insert(0, document);
        if (delay > TimeSpan.Zero)
        {
            if (session.DependsOnOthers)
            {
                AddDue(session);
            }

            // The edit may have taken problems away, so an answer that nothing changed would not do
            session.ResultIds.Remove(document);

            // What it is asked now is of an old text, unless it is of a file the edit has no part in
            if (session.DependsOnOthers || session.AskingFor == document)
            {
                session.Asking?.Cancel();
            }

            Wait(session, delay);
        }

        AskNext(session);
    }

    /**
    * <summary>
    * Adds a server's documents to those it is asked for, after those it is already.
    * </summary>
    * <param name="session">The server.</param>
    */
    private void AddDue(Session session)
    {
        session.Due.AddRange(_documents.Values.Where(document => document.Sessions.Contains(session)).Except(session.Due).ToArray());
    }

    /**
    * <summary>
    * Asks a server nothing for a while, and then for what is due.
    * </summary>
    * <param name="session">The server.</param>
    * <param name="delay">How long, from now.</param>
    */
    private void Wait(Session session, TimeSpan delay)
    {
        session.AskTimer?.Dispose();
        object wait = new();
        session.Waiting = wait;
        session.AskTimer = _time.CreateTimer(
            _ => _loop.Post(() =>
            {
                // Another wait may have begun since
                if (session.Waiting == wait)
                {
                    session.StopWaiting();
                    AskNext(session);
                }
            }),
            null,
            delay,
            Timeout.InfiniteTimeSpan);
    }

    /**
    * <summary>
    * Asks a server for the problems of the next document due, one at a time, so one it is
    * asked for later but needed sooner does not wait for all the others.
    * </summary>
    * <param name="session">The server.</param>
    */
    private void AskNext(Session session)
    {
        if (_disposed || session.Client is not { } client || session.Asking is not null || session.Waiting is not null || session.Due.Count == 0)
        {
            return;
        }

        Document document = session.Due[0];
        session.Due.RemoveAt(0);
        CancellationTokenSource asking = new();
        session.Asking = asking;
        session.AskingFor = document;
        _ = AskAsync(session, client, document, asking);
    }

    /**
    * <summary>
    * Asks a server for the problems of a document, and then for the next.
    * </summary>
    * <param name="session">The server.</param>
    * <param name="client">Its client.</param>
    * <param name="document">The document.</param>
    * <param name="asking">Takes the request back.</param>
    * <returns>A task that completes when it has answered.</returns>
    */
    private async Task AskAsync(Session session, LspClient client, Document document, CancellationTokenSource asking)
    {
        ITextSnapshot text = document.Buffer.Text.Current;
        JsonObject parameters = new() { ["textDocument"] = new JsonObject { ["uri"] = document.Uri } };
        if (session.DiagnosticsIdentifier is { } identifier)
        {
            parameters["identifier"] = identifier;
        }

        if (session.ResultIds.TryGetValue(document, out string? last))
        {
            parameters["previousResultId"] = last;
        }

        JsonObject? answer = null;
        bool isUnready = false;
        try
        {
            answer = await client.RequestAsync("textDocument/diagnostic", parameters, asking.Token).ConfigureAwait(false) as JsonObject;
        }
        catch (OperationCanceledException)
        {
            // The text was edited, or the server is stopped
        }
        catch (LanguageServerException exception)
        {
            isUnready = exception.Code is ContentModified or ServerCancelled;
            LogNoDiagnostics(client.Definition.Id, document.Uri, exception.Message);
        }

        _loop.Post(() =>
        {
            asking.Dispose();
            if (session.Asking != asking)
            {
                return;
            }

            session.Asking = null;
            session.AskingFor = null;
            if (isUnready && session.Retries < DiagnosticsRetries && session.Waiting is null)
            {
                session.Retries++;
                session.Due.Insert(0, document);
                Wait(session, DiagnosticsDelay * (1 << session.Retries));
            }
            else if (answer is not null && document.Sessions.Contains(session) && ReferenceEquals(document.Buffer.Text.Current, text))
            {
                Take(session, client, document, answer);
            }

            AskNext(session);
        });
    }

    /**
    * <summary>
    * Takes a server's answer: the problems of a document, or that they are as they were; and
    * those of others that are not open.
    * </summary>
    * <param name="session">The server.</param>
    * <param name="client">Its client.</param>
    * <param name="document">The document asked for.</param>
    * <param name="answer">The answer.</param>
    */
    private void Take(Session session, LspClient client, Document document, JsonObject answer)
    {
        if (DiagnosticReader.TextOf(answer["kind"]) == "full")
        {
            _diagnostics.Replace(session.AskedOwner, document.Path, DiagnosticReader.Read(answer["items"], document.Buffer.Text.Current, client.Encoding, session.Definition.Name, problem => new ServerProblem(client, problem)));
        }

        if (DiagnosticReader.TextOf(answer["resultId"]) is { } id)
        {
            session.ResultIds[document] = id;
        }
        else
        {
            session.ResultIds.Remove(document);
        }

        foreach ((string uri, JsonNode? related) in answer["relatedDocuments"] as JsonObject ?? [])
        {
            if (DiagnosticReader.TextOf(related?["kind"]) == "full" && DocumentUri.ToPath(uri) is { } path && FindDocument(session, uri, path) is null)
            {
                _diagnostics.Replace(session.AskedOwner, path, DiagnosticReader.Read(related!["items"], null, client.Encoding, session.Definition.Name, problem => new ServerProblem(client, problem)));
            }
        }
    }

    /**
    * <summary>
    * Forgets what a server answered for a document that is closed in it. What it told by
    * itself it takes back by itself, or keeps, when it knows the whole project.
    * </summary>
    * <param name="session">The server.</param>
    * <param name="document">The document.</param>
    */
    private void ForgetDiagnostics(Session session, Document document)
    {
        session.Due.Remove(document);
        session.ResultIds.Remove(document);
        _diagnostics.Replace(session.AskedOwner, document.Path, []);
    }

    /**
    * <summary>
    * Forgets everything a server found, as it stops.
    * </summary>
    * <param name="session">The server.</param>
    */
    private void ForgetDiagnostics(Session session)
    {
        session.StopAsking();
        if (!_disposed)
        {
            _diagnostics.Clear(session.ToldOwner);
            _diagnostics.Clear(session.AskedOwner);
        }
    }

    /**
    * <summary>Logs a server that did not answer with problems.</summary>
    * <param name="id">The server.</param>
    * <param name="uri">The document it was asked for.</param>
    * <param name="problem">Why not.</param>
    */
    [LoggerMessage(Level = LogLevel.Debug, Message = "{Id} gave no diagnostics of {Uri}: {Problem}")]
    private partial void LogNoDiagnostics(string id, string uri, string problem);

    /** <summary>What a server is asked for problems.</summary> */
    private sealed partial class Session
    {
        /** <summary>Names the problems it tells by itself.</summary> */
        public string ToldOwner => $"{Definition.Id} in {RootFolder}, told";

        /** <summary>Names the problems it answers with, which are others than those it tells: rust-analyzer finds some itself, and has the compiler find some.</summary> */
        public string AskedOwner => $"{Definition.Id} in {RootFolder}, asked";

        /** <summary>Whether it is asked for problems at all.</summary> */
        public bool AsksDiagnostics { get; private set; }

        /** <summary>Whether an edit of a document can change the problems of another.</summary> */
        public bool DependsOnOthers { get; private set; }

        /** <summary>What it is asked with, when it gave a name for it.</summary> */
        public string? DiagnosticsIdentifier { get; private set; }

        /** <summary>The documents it is to be asked for, the next first.</summary> */
        public List<Document> Due { get; } = [];

        /** <summary>Its names for its last answers, with which it can say that nothing changed.</summary> */
        public Dictionary<Document, string> ResultIds { get; } = [];

        /** <summary>Takes the request under way back; null for none.</summary> */
        public CancellationTokenSource? Asking { get; set; }

        /** <summary>The document of the request under way; null for none.</summary> */
        public Document? AskingFor { get; set; }

        /** <summary>Ends the wait before it is asked again; null for none.</summary> */
        public ITimer? AskTimer { get; set; }

        /** <summary>The wait under way; null for none.</summary> */
        public object? Waiting { get; set; }

        /** <summary>How often it was asked again since the last edit, or word from it.</summary> */
        public int Retries { get; set; }

        /**
        * <summary>
        * Reads whether it is asked for problems, and how.
        * </summary>
        * <param name="provider">What it said it can do; null when it cannot.</param>
        */
        public void ReadDiagnosticOptions(JsonNode? provider)
        {
            JsonObject? options = provider as JsonObject;
            AsksDiagnostics = options is not null;
            DependsOnOthers = options?["interFileDependencies"] is JsonValue value && value.TryGetValue(out bool depends) && depends;
            DiagnosticsIdentifier = DiagnosticReader.TextOf(options?["identifier"]);
        }

        /** <summary>Ends the wait.</summary> */
        public void StopWaiting()
        {
            AskTimer?.Dispose();
            AskTimer = null;
            Waiting = null;
        }

        /** <summary>Asks it nothing any more.</summary> */
        public void StopAsking()
        {
            StopWaiting();
            Asking?.Cancel();
            Asking = null;
            AskingFor = null;
            Due.Clear();
            ResultIds.Clear();
            AsksDiagnostics = false;
        }
    }
}

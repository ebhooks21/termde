/**
* LspClient.cs
* Author: Eric Hooks, 2026
* Purpose: One running language server: starts it and agrees on what both can do, sends what
* it is told in order, answers what it asks, and shuts it down.
*/

using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using Termde.Core;
using Termde.Core.Platform.Processes;
using Termde.Lsp.Protocol;
using Termde.Sdk.LanguageServers;
using Termde.Sdk.Notifications;

namespace Termde.Lsp;

/**
* <summary>
* Answers a server's request.
* </summary>
* <param name="client">The server.</param>
* <param name="parameters">What it sent.</param>
* <returns>The answer.</returns>
*/
public delegate Task<JsonNode?> LspRequestHandler(LspClient client, JsonNode? parameters);

/**
* <summary>
* A running language server. What is sent waits until the server has answered the first
* request (<c>initialize</c>), and then goes out in the order it was asked for, from a
* background thread, so a slow server never holds up the editor. Safe to use from any thread.
* </summary>
*/
public sealed partial class LspClient : ILanguageServer, IAsyncDisposable
{
    /** <summary>How long a server may take to answer the first request.</summary> */
    public static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(60);

    /** <summary>How long a server may take to shut down before it is stopped.</summary> */
    public static readonly TimeSpan StopLimit = TimeSpan.FromSeconds(2);

    /** <summary>The most edits of a document sent one by one; after more at once, as from a command on every line, the whole text is sent.</summary> */
    private const int EditLimit = 500;

    /** <summary>The program.</summary> */
    private readonly IRunningProcess _process;

    /** <summary>The last line of its standard error.</summary> */
    private readonly LastLine _lastError;

    /** <summary>The messages.</summary> */
    private readonly LspConnection _connection;

    /** <summary>Shows the server's messages for the user.</summary> */
    private readonly INotificationService _notifications;

    /** <summary>Records the server's messages and errors.</summary> */
    private readonly ILogger _logger;

    /** <summary>Canceled when the client is stopped, or the server ends.</summary> */
    private readonly CancellationTokenSource _ended = new();

    /** <summary>What waits to be sent.</summary> */
    private readonly Channel<Func<Task>> _outgoing = Channel.CreateUnbounded<Func<Task>>(new UnboundedChannelOptions { SingleReader = true });

    /** <summary>Guards the order of what is sent, and the batch.</summary> */
    private readonly Lock _gate = new();

    /** <summary>The edits asked for last, while nothing was asked for after them and they are not sent, which more of the same document join; null for none.</summary> */
    private EditBatch? _batch;

    /** <summary>The server's settings.</summary> */
    private JsonObject? _settings;

    /** <summary>Takes the problems the server tells; null for nobody.</summary> */
    private readonly Action<LspClient, JsonNode?>? _onDiagnostics;

    /** <summary>Hears that the server wants the problems asked for again; null for nobody.</summary> */
    private readonly Action<LspClient>? _onRefresh;

    /** <summary>Changes documents as the server asks; null when nothing does.</summary> */
    private readonly LspRequestHandler? _onApplyEdit;

    /** <summary>Hears that the server wants the semantic tokens asked for again; null for nobody.</summary> */
    private readonly Action<LspClient>? _onTokensRefresh;

    /** <summary>Whether it was disposed of.</summary> */
    private int _disposed;

    /**
    * <summary>
    * Follows a started server and sends the first request.
    * </summary>
    * <param name="definition">What describes it.</param>
    * <param name="rootFolder">The project's root folder.</param>
    * <param name="process">The program.</param>
    * <param name="lastError">The last line of its standard error.</param>
    * <param name="notifications">Shows its messages for the user.</param>
    * <param name="logger">Records its messages and errors.</param>
    * <param name="onDiagnostics">Takes the problems the server tells, as it sent them, on any thread; null to ignore them.</param>
    * <param name="onRefresh">Hears that the server wants the problems asked for again, on any thread; null for nobody.</param>
    * <param name="onApplyEdit">Changes documents as the server asks, on any thread; null for nobody.</param>
    * <param name="onTokensRefresh">Hears that the server wants the semantic tokens asked for again, on any thread; null for nobody.</param>
    */
    private LspClient(LanguageServerDefinition definition, string rootFolder, IRunningProcess process, LastLine lastError, INotificationService notifications, ILogger logger, Action<LspClient, JsonNode?>? onDiagnostics, Action<LspClient>? onRefresh, LspRequestHandler? onApplyEdit, Action<LspClient>? onTokensRefresh)
    {
        Definition = definition;
        RootFolder = rootFolder;
        _settings = definition.Settings;
        _onDiagnostics = onDiagnostics;
        _onRefresh = onRefresh;
        _onApplyEdit = onApplyEdit;
        _onTokensRefresh = onTokensRefresh;
        _process = process;
        _lastError = lastError;
        _notifications = notifications;
        _logger = logger;
        _connection = new LspConnection(process.Input, process.Output, Handlers());
        _connection.Listen();
        Ready = InitializeAsync();
        Ended = WaitForEndAsync();
        _ = SendAllAsync();
    }

    /** <inheritdoc/> */
    public LanguageServerDefinition Definition { get; }

    /** <inheritdoc/> */
    public string RootFolder { get; }

    /** <summary>Completes when the server has answered the first request; fails with a <see cref="LanguageServerException"/> when it does not.</summary> */
    public Task Ready { get; }

    /** <summary>Completes with the exit code when the server has ended, for whatever reason; never fails.</summary> */
    public Task<int> Ended { get; }

    /** <summary>The last line the server wrote to its standard error, which mostly says why it ended; null for none.</summary> */
    public string? LastError => _lastError.Text;

    /** <summary>What the server can do, as it said; empty until it is <see cref="Ready"/>.</summary> */
    public JsonObject Capabilities { get; private set; } = [];

    /** <summary>What the server counts columns in, once it is <see cref="Ready"/>.</summary> */
    public PositionEncoding Encoding { get; private set; }

    /** <summary>What the server is told of documents, once it is <see cref="Ready"/>.</summary> */
    internal DocumentSyncOptions Sync { get; private set; } = DocumentSyncOptions.None;

    /**
    * <summary>
    * Starts a server.
    * </summary>
    * <param name="definition">What describes it.</param>
    * <param name="rootFolder">The project's root folder, which it runs in.</param>
    * <param name="starter">Starts the program.</param>
    * <param name="notifications">Shows its messages for the user.</param>
    * <param name="logger">Records its messages and errors.</param>
    * <param name="onDiagnostics">Takes the problems the server tells, as it sent them, on any thread; null to ignore them.</param>
    * <param name="onRefresh">Hears that the server wants the problems asked for again, on any thread; null for nobody.</param>
    * <param name="onApplyEdit">Changes documents as the server asks, on any thread; null for nobody.</param>
    * <param name="onTokensRefresh">Hears that the server wants the semantic tokens asked for again, on any thread; null for nobody.</param>
    * <returns>The client.</returns>
    * <exception cref="FileNotFoundException">The program is not installed.</exception>
    * <exception cref="DirectoryNotFoundException">The root folder does not exist.</exception>
    * <exception cref="System.ComponentModel.Win32Exception">The program cannot be run.</exception>
    */
    public static LspClient Start(LanguageServerDefinition definition, string rootFolder, IProcessStarter starter, INotificationService notifications, ILogger logger, Action<LspClient, JsonNode?>? onDiagnostics = null, Action<LspClient>? onRefresh = null, LspRequestHandler? onApplyEdit = null, Action<LspClient>? onTokensRefresh = null)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(starter);
        ProcessRequest request = new()
        {
            FileName = definition.Command,
            Arguments = definition.Arguments,
            WorkingDirectory = rootFolder,
            Environment = definition.Environment.ToDictionary(variable => variable.Key, variable => (string?)variable.Value),
        };
        LastLine last = new();
        IRunningProcess process = starter.Start(request, line =>
        {
            last.Text = string.IsNullOrWhiteSpace(line) ? last.Text : line.Trim();
            LogErrorLine(logger, definition.Id, line);
        });
        return new LspClient(definition, rootFolder, process, last, notifications, logger, onDiagnostics, onRefresh, onApplyEdit, onTokensRefresh);
    }

    /** <inheritdoc/> */
    public Task<JsonNode?> RequestAsync(string method, JsonNode? parameters = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(method);
        TaskCompletionSource<JsonNode?> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        bool queued = Enqueue(() =>
        {
            // Not awaited: the messages after it do not wait for its answer
            _ = AnswerAsync(_connection.RequestAsync(method, parameters, cancellationToken), answer);
            return Task.CompletedTask;
        });
        if (!queued)
        {
            answer.TrySetException(NotRunning());
        }

        // One still waiting to be sent when the server ends, or taken back, is not left without an answer
        return answer.Task.IsCompleted ? answer.Task : WaitAsync(answer, cancellationToken);
    }

    /** <inheritdoc/> */
    public void Notify(string method, JsonNode? parameters = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(method);
        Enqueue(() => _connection.NotifyAsync(method, parameters));
    }

    /**
    * <summary>
    * Gives the server new settings.
    * </summary>
    * <param name="settings">The settings; null for none.</param>
    */
    public void SetSettings(JsonObject? settings)
    {
        Volatile.Write(ref _settings, settings);
        Enqueue(SendSettingsAsync);
    }

    /**
    * <summary>
    * Shuts the server down as the protocol says, and stops it when it does not exit in
    * <see cref="StopLimit"/>.
    * </summary>
    * <returns>A task that completes when it is gone.</returns>
    */
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            await Ended.ConfigureAwait(false);
            return;
        }

        if (Ready.IsCompletedSuccessfully && !_process.Exited.IsCompleted)
        {
            using CancellationTokenSource limit = new(StopLimit);
            try
            {
                try
                {
                    await RequestAsync("shutdown", null, limit.Token).ConfigureAwait(false);
                }
                catch (LanguageServerException exception) when (exception.Code != LanguageServerException.NotRunning)
                {
                    LogDidNotShutDown(Definition.Id);
                }

                Notify("exit");
                await _process.Exited.WaitAsync(limit.Token).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is OperationCanceledException or LanguageServerException)
            {
                LogDidNotShutDown(Definition.Id);
            }
        }

        _outgoing.Writer.TryComplete();
        await _process.DisposeAsync().ConfigureAwait(false);
        await Ended.ConfigureAwait(false);
        _connection.Dispose();
        _ended.Dispose();
    }

    /**
    * <summary>
    * Adds something to send.
    * </summary>
    * <param name="send">Sends it.</param>
    * <returns>False when the server has ended.</returns>
    */
    private bool Enqueue(Func<Task> send)
    {
        lock (_gate)
        {
            _batch = null;
            return _outgoing.Writer.TryWrite(send);
        }
    }

    /**
    * <summary>
    * Sends everything asked for, one after another, once the server is ready.
    * </summary>
    * <returns>A task that completes when the server has ended.</returns>
    */
    private async Task SendAllAsync()
    {
        try
        {
            await Ready.ConfigureAwait(false);
            await foreach (Func<Task> send in _outgoing.Reader.ReadAllAsync().ConfigureAwait(false))
            {
                await send().ConfigureAwait(false);
            }
        }
        catch (LanguageServerException)
        {
            // It did not start, which Ready tells whoever started it
        }
    }

    /**
    * <summary>
    * Sends the first request, and takes the answer.
    * </summary>
    * <returns>A task that completes when the server is ready.</returns>
    */
    private async Task InitializeAsync()
    {
        string root = DocumentUri.FromPath(RootFolder);
        InitializeParams parameters = new(
            Environment.ProcessId,
            new ClientInfo(ProductInfo.Name, ProductInfo.Version),
            root,
            new ClientCapabilities(),
            Definition.InitializationOptions,
            [new LspWorkspaceFolder(root, Path.GetFileName(RootFolder))]);
        long started = Stopwatch.GetTimestamp();
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(_ended.Token);
        limit.CancelAfter(StartLimit);
        InitializeResult? result;
        try
        {
            JsonNode? answer = await _connection.RequestAsync("initialize", parameters, limit.Token).ConfigureAwait(false);
            result = answer.Deserialize<InitializeResult>(LspJson.Options);
        }
        catch (OperationCanceledException exception)
        {
            throw new LanguageServerException(_ended.IsCancellationRequested ? "It exited as it started." : $"It did not answer in {StartLimit.TotalSeconds:0} seconds.", exception);
        }
        catch (JsonException exception)
        {
            throw new LanguageServerException($"Its answer could not be read: {exception.Message}", exception);
        }

        Capabilities = result?.Capabilities ?? [];
        Encoding = Capabilities["positionEncoding"] is JsonValue named && named.TryGetValue(out string? encoding) && encoding == Positions.Utf8Name ? PositionEncoding.Utf8 : PositionEncoding.Utf16;
        Sync = DocumentSyncOptions.Read(Capabilities["textDocumentSync"]);
        await _connection.NotifyAsync("initialized", new JsonObject()).ConfigureAwait(false);
        await SendSettingsAsync().ConfigureAwait(false);
        if (_logger.IsEnabled(LogLevel.Information))
        {
            string name = $"{result?.ServerInfo?.Name ?? Definition.Name} {result?.ServerInfo?.Version}".TrimEnd();
            long milliseconds = (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            LogReady(Definition.Id, name, RootFolder, milliseconds, Encoding, Sync.Change);
        }
    }

    /**
    * <summary>
    * Tells the server its settings, if it has any.
    * </summary>
    * <returns>A task that completes when they are sent.</returns>
    */
    private Task SendSettingsAsync()
    {
        return Volatile.Read(ref _settings) is { } settings
            ? _connection.NotifyAsync("workspace/didChangeConfiguration", new DidChangeConfigurationParams(settings))
            : Task.CompletedTask;
    }

    /**
    * <summary>
    * Waits for the server's end: its exit, or its closing the connection, after which it is
    * of no use and is stopped.
    * </summary>
    * <returns>The exit code.</returns>
    */
    private async Task<int> WaitForEndAsync()
    {
        await Task.WhenAny(_process.Exited, _connection.Ended).ConfigureAwait(false);
        if (!_process.Exited.IsCompleted)
        {
            // It is most likely about to exit by itself
            await Task.WhenAny(_process.Exited, Task.Delay(StopLimit)).ConfigureAwait(false);
            await _process.DisposeAsync().ConfigureAwait(false);
        }

        int code = await _process.Exited.ConfigureAwait(false);
        _outgoing.Writer.TryComplete();
        await _ended.CancelAsync().ConfigureAwait(false);
        return code;
    }

    /**
    * <summary>
    * Hands on the answer to a request.
    * </summary>
    * <param name="request">The request.</param>
    * <param name="answer">Takes the answer.</param>
    * <returns>A task that completes when it is handed on.</returns>
    */
    private static async Task AnswerAsync(Task<JsonNode?> request, TaskCompletionSource<JsonNode?> answer)
    {
        try
        {
            answer.TrySetResult(await request.ConfigureAwait(false));
        }
        catch (OperationCanceledException exception)
        {
            answer.TrySetCanceled(exception.CancellationToken);
        }
        catch (Exception exception)
        {
            answer.TrySetException(exception);
        }
    }

    /**
    * <summary>
    * Waits for an answer, the request being taken back, or the server's end.
    * </summary>
    * <param name="answer">The answer.</param>
    * <param name="cancellationToken">Takes the request back.</param>
    * <returns>The answer.</returns>
    */
    private async Task<JsonNode?> WaitAsync(TaskCompletionSource<JsonNode?> answer, CancellationToken cancellationToken)
    {
        await Task.WhenAny(answer.Task, Ended).WaitAsync(cancellationToken).ConfigureAwait(false);
        return answer.Task.IsCompleted ? await answer.Task.ConfigureAwait(false) : throw NotRunning();
    }

    /**
    * <summary>
    * The failure of a request to a server that has ended.
    * </summary>
    * <returns>The exception.</returns>
    */
    private LanguageServerException NotRunning()
    {
        return new LanguageServerException($"{Definition.Name} is not running.");
    }

    /**
    * <summary>
    * What answers the server's requests and takes its notifications: the definition's own,
    * and those of the protocol.
    * </summary>
    * <returns>The handlers, by method.</returns>
    */
    private Dictionary<string, LspMessageHandler> Handlers()
    {
        Dictionary<string, LspMessageHandler> handlers = new(StringComparer.Ordinal);
        foreach ((string method, LanguageServerHandler handler) in Definition.Handlers)
        {
            handlers[method] = (parameters, cancellationToken) => handler(this, parameters, cancellationToken);
        }

        handlers["workspace/configuration"] = (parameters, _) => Task.FromResult<JsonNode?>(FindSettings(parameters));
        handlers["workspace/workspaceFolders"] = (_, _) =>
            Task.FromResult(JsonSerializer.SerializeToNode<LspWorkspaceFolder[]>([new(DocumentUri.FromPath(RootFolder), Path.GetFileName(RootFolder))], LspJson.Options));
        handlers["textDocument/publishDiagnostics"] = (parameters, _) => Take(() => _onDiagnostics?.Invoke(this, parameters));
        handlers["workspace/diagnostic/refresh"] = (_, _) => Take(() => _onRefresh?.Invoke(this));
        handlers["workspace/semanticTokens/refresh"] = (_, _) => Take(() => _onTokensRefresh?.Invoke(this));
        if (_onApplyEdit is { } apply)
        {
            handlers["workspace/applyEdit"] = (parameters, _) => apply(this, parameters);
        }

        handlers["window/logMessage"] = (parameters, _) => Take(() => Log(parameters));
        handlers["window/showMessage"] = (parameters, _) => Take(() => Show(parameters));
        handlers["window/showMessageRequest"] = (parameters, _) => Take(() => Show(parameters));

        // Asked for by some servers although termde does not offer them; refusing makes a few of them give up
        handlers["client/registerCapability"] = (_, _) => Task.FromResult<JsonNode?>(null);
        handlers["client/unregisterCapability"] = (_, _) => Task.FromResult<JsonNode?>(null);
        handlers["window/workDoneProgress/create"] = (_, _) => Task.FromResult<JsonNode?>(null);
        return handlers;
    }

    /**
    * <summary>
    * Does something for a message that has no answer.
    * </summary>
    * <param name="action">What to do.</param>
    * <returns>The empty answer.</returns>
    */
    private static Task<JsonNode?> Take(Action action)
    {
        action();
        return Task.FromResult<JsonNode?>(null);
    }

    /**
    * <summary>
    * Shows a server's message to the user when it is a warning or an error; others go to the
    * log.
    * </summary>
    * <param name="parameters">The message and its type.</param>
    */
    private void Show(JsonNode? parameters)
    {
        string message = parameters?["message"]?.ToString() ?? string.Empty;
        int type = parameters?["type"] is JsonValue value && value.TryGetValue(out int number) ? number : 0;
        if (type is 1 or 2 && message.Length > 0)
        {
            _notifications.Post(type == 1 ? NotificationSeverity.Error : NotificationSeverity.Warning, message, Definition.Name);
            return;
        }

        Log(parameters);
    }

    /**
    * <summary>
    * Records a server's message.
    * </summary>
    * <param name="parameters">The message.</param>
    */
    private void Log(JsonNode? parameters)
    {
        if (_logger.IsEnabled(LogLevel.Debug))
        {
            string message = parameters?["message"]?.ToString() ?? string.Empty;
            LogServerMessage(Definition.Id, message);
        }
    }

    /**
    * <summary>
    * Finds the settings a server asks for.
    * </summary>
    * <param name="parameters">The sections asked for.</param>
    * <returns>The settings of each, in the same order; null for one there is nothing for.</returns>
    */
    private JsonArray FindSettings(JsonNode? parameters)
    {
        JsonObject? settings = Volatile.Read(ref _settings);
        return parameters?["items"] is JsonArray items
            ? new JsonArray([.. items.Select(item => FindSection(settings, item?["section"]?.ToString())?.DeepClone())])
            : [];
    }

    /**
    * <summary>
    * Finds a section of the settings.
    * </summary>
    * <param name="settings">The settings.</param>
    * <param name="section">The section, its parts joined by dots, such as "python.analysis"; null or empty for all.</param>
    * <returns>The section; null when there is none.</returns>
    */
    internal static JsonNode? FindSection(JsonObject? settings, string? section)
    {
        if (settings is null || string.IsNullOrEmpty(section))
        {
            return settings;
        }

        // A name with dots may be written whole, or as tables in tables, up to any dot
        for (int end = section.Length; end > 0; end = section.LastIndexOf('.', end - 1))
        {
            if (settings.TryGetPropertyValue(section[..end], out JsonNode? found))
            {
                return end == section.Length ? found : FindSection(found as JsonObject, section[(end + 1)..]);
            }
        }

        return null;
    }

    /** <summary>Holds the last line of a server's standard error, which may come before there is a client.</summary> */
    private sealed class LastLine
    {
        /** <summary>The line; null for none.</summary> */
        public volatile string? Text;
    }

    /**
    * <summary>Logs a line of a server's standard error.</summary>
    * <param name="logger">The log.</param>
    * <param name="id">The server.</param>
    * <param name="line">The line.</param>
    */
    [LoggerMessage(Level = LogLevel.Debug, Message = "{Id} (standard error): {Line}")]
    private static partial void LogErrorLine(ILogger logger, string id, string line);

    /**
    * <summary>Logs a server that is ready.</summary>
    * <param name="id">The server.</param>
    * <param name="name">What it calls itself, with its version.</param>
    * <param name="folder">Its root folder.</param>
    * <param name="milliseconds">How long it took.</param>
    * <param name="encoding">What it counts columns in.</param>
    * <param name="change">How it is told of edits.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "{Id} is ready: {Name} in {Folder} after {Milliseconds} ms (columns in {Encoding}, changes {Change})")]
    private partial void LogReady(string id, string name, string folder, long milliseconds, PositionEncoding encoding, DocumentChangeKind change);

    /**
    * <summary>Logs a server's message.</summary>
    * <param name="id">The server.</param>
    * <param name="message">The message.</param>
    */
    [LoggerMessage(Level = LogLevel.Debug, Message = "{Id}: {Message}")]
    private partial void LogServerMessage(string id, string message);

    /**
    * <summary>Logs a server that had to be stopped.</summary>
    * <param name="id">The server.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "{Id} did not shut down in time and is stopped")]
    private partial void LogDidNotShutDown(string id);
}

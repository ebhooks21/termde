/**
* FakeServer.cs
* Author: Eric Hooks, 2026
* Purpose: A language server the tests play: it reads and writes the protocol's framing and
* JSON itself, so what termde sends is checked as a server gets it.
*/

using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Pipelines;
using System.Text;
using System.Text.Json.Nodes;
using Termde.Core.Platform.Processes;

namespace Termde.Lsp.Tests;

/**
* <summary>
* Starts fake servers in place of programs.
* </summary>
*/
internal sealed class FakeStarter : IProcessStarter, IExecutableLocator
{
    /** <summary>The servers started, in order.</summary> */
    public List<FakeServer> Servers { get; } = [];

    /** <summary>What was run for each.</summary> */
    public List<ProcessRequest> Requests { get; } = [];

    /** <summary>The programs that are not installed.</summary> */
    public HashSet<string> Missing { get; } = [];

    /** <summary>What each new server answers to the first request; null to answer nothing.</summary> */
    public JsonNode? Initialize { get; set; } = JsonNode.Parse("""{ "capabilities": { "textDocumentSync": { "openClose": true, "change": 2, "save": true } } }""");

    /** <summary>What each new server does as soon as it is started.</summary> */
    public Action<FakeServer>? OnStarted { get; set; }

    /** <inheritdoc/> */
    public IRunningProcess Start(ProcessRequest request, Action<string> onErrorLine)
    {
        FakeServer server = new(Initialize?.DeepClone(), onErrorLine);
        Requests.Add(request);
        Servers.Add(server);
        OnStarted?.Invoke(server);
        return server;
    }

    /** <inheritdoc/> */
    public string? Find(string name)
    {
        return Missing.Contains(name) ? null : $"/bin/{name}";
    }
}

/**
* <summary>
* A fake server. It answers the first request, and <c>shutdown</c>, and exits when told to;
* everything it gets is kept.
* </summary>
*/
internal sealed class FakeServer : IRunningProcess
{
    /** <summary>What termde writes.</summary> */
    private readonly Pipe _input = new();

    /** <summary>What termde reads.</summary> */
    private readonly Pipe _output = new();

    /** <summary>Completes with the exit code.</summary> */
    private readonly TaskCompletionSource<int> _exited = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /** <summary>What it answers to the first request.</summary> */
    private readonly JsonNode? _initialize;

    /** <summary>The answers to its own requests, by id.</summary> */
    private readonly ConcurrentDictionary<int, TaskCompletionSource<JsonObject>> _asked = new();

    /** <summary>Lets one message out at a time.</summary> */
    private readonly SemaphoreSlim _writing = new(1);

    /** <summary>The id of its last request.</summary> */
    private int _lastId;

    /**
    * <summary>
    * Starts the server.
    * </summary>
    * <param name="initialize">What it answers to the first request; null to answer nothing.</param>
    * <param name="onErrorLine">Takes its standard error.</param>
    */
    public FakeServer(JsonNode? initialize, Action<string> onErrorLine)
    {
        _initialize = initialize;
        WriteError = onErrorLine;
        Input = _input.Writer.AsStream();
        Output = _output.Reader.AsStream();
        _ = Task.Run(ReadAsync);
    }

    /** <summary>Writes a line to its standard error.</summary> */
    public Action<string> WriteError { get; }

    /** <summary>What it got, in order.</summary> */
    public ConcurrentQueue<JsonObject> Received { get; } = new();

    /** <summary>What it answers to requests, by method; others are never answered.</summary> */
    public ConcurrentDictionary<string, Func<JsonNode?, JsonNode?>> Answers { get; } = new();

    /** <summary>Whether it ignores being told to shut down.</summary> */
    public bool IsStubborn { get; set; }

    /** <summary>Whether it was stopped rather than exiting by itself.</summary> */
    public bool WasKilled { get; private set; }

    /** <inheritdoc/> */
    public int Id => 1;

    /** <inheritdoc/> */
    public Stream Input { get; }

    /** <inheritdoc/> */
    public Stream Output { get; }

    /** <inheritdoc/> */
    public Task<int> Exited => _exited.Task;

    /** <summary>The methods it got, in order.</summary> */
    public IEnumerable<string> Methods => Received.Select(message => message["method"]?.ToString() ?? "(answer)");

    /**
    * <summary>
    * The parameters of the messages it got for a method.
    * </summary>
    * <param name="method">The method.</param>
    * <returns>The parameters, in order.</returns>
    */
    public JsonNode?[] Of(string method)
    {
        return [.. Received.Where(message => message["method"]?.ToString() == method).Select(message => message["params"])];
    }

    /**
    * <summary>
    * Ends the server, as a crash does.
    * </summary>
    * <param name="code">The exit code.</param>
    */
    public void Exit(int code)
    {
        if (_exited.TrySetResult(code))
        {
            _output.Writer.Complete();
            _input.Reader.CancelPendingRead();
        }
    }

    /**
    * <summary>
    * Sends a notification.
    * </summary>
    * <param name="method">The method.</param>
    * <param name="parameters">Its parameters.</param>
    * <returns>A task that completes when it is written.</returns>
    */
    public Task NotifyAsync(string method, JsonNode? parameters)
    {
        return WriteAsync(new JsonObject { ["jsonrpc"] = "2.0", ["method"] = method, ["params"] = parameters });
    }

    /**
    * <summary>
    * Sends a request.
    * </summary>
    * <param name="method">The method.</param>
    * <param name="parameters">Its parameters; null to leave them out.</param>
    * <returns>The whole answer, with its result or error.</returns>
    */
    public async Task<JsonObject> RequestAsync(string method, JsonNode? parameters = null)
    {
        int id = Interlocked.Increment(ref _lastId);
        TaskCompletionSource<JsonObject> answer = _asked.GetOrAdd(id, _ => new TaskCompletionSource<JsonObject>(TaskCreationOptions.RunContinuationsAsynchronously));
        JsonObject message = new() { ["jsonrpc"] = "2.0", ["id"] = id, ["method"] = method };
        if (parameters is not null)
        {
            message["params"] = parameters;
        }

        await WriteAsync(message);
        return await answer.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    /** <inheritdoc/> */
    public ValueTask DisposeAsync()
    {
        if (!_exited.Task.IsCompleted)
        {
            WasKilled = true;
            Exit(-1);
        }

        return ValueTask.CompletedTask;
    }

    /**
    * <summary>
    * Reads messages until it has ended.
    * </summary>
    * <returns>A task that completes then.</returns>
    */
    private async Task ReadAsync()
    {
        Stream input = _input.Reader.AsStream();
        try
        {
            while (await ReadMessageAsync(input) is { } message)
            {
                Received.Enqueue(message);
                await HandleAsync(message);
            }
        }
        catch (Exception exception) when (exception is OperationCanceledException or IOException or InvalidOperationException)
        {
            // It has ended
        }
    }

    /**
    * <summary>
    * Answers a message as a server does.
    * </summary>
    * <param name="message">The message.</param>
    * <returns>A task that completes when it is answered.</returns>
    */
    private async Task HandleAsync(JsonObject message)
    {
        string? method = message["method"]?.ToString();
        if (method is null)
        {
            _asked[message["id"]!.GetValue<int>()].TrySetResult(message);
        }
        else if (method == "initialize" && _initialize is not null)
        {
            await AnswerAsync(message, _initialize);
        }
        else if (method == "shutdown" && !IsStubborn)
        {
            await AnswerAsync(message, null);
        }
        else if (method == "exit" && !IsStubborn)
        {
            Exit(0);
        }
        else if (message["id"] is not null && Answers.TryGetValue(method, out Func<JsonNode?, JsonNode?>? answer))
        {
            await AnswerAsync(message, answer(message["params"]));
        }
    }

    /**
    * <summary>
    * Answers a request.
    * </summary>
    * <param name="request">The request.</param>
    * <param name="result">The result, or an object with the member "error" to refuse it with that.</param>
    * <returns>A task that completes when the answer is written.</returns>
    */
    private Task AnswerAsync(JsonObject request, JsonNode? result)
    {
        JsonObject answer = new() { ["jsonrpc"] = "2.0", ["id"] = request["id"]!.DeepClone() };
        if ((result as JsonObject)?["error"] is { } error)
        {
            answer["error"] = error.DeepClone();
        }
        else
        {
            answer["result"] = result;
        }

        return WriteAsync(answer);
    }

    /**
    * <summary>
    * Writes a message.
    * </summary>
    * <param name="message">The message.</param>
    * <returns>A task that completes when it is written.</returns>
    */
    private async Task WriteAsync(JsonObject message)
    {
        byte[] body = Encoding.UTF8.GetBytes(message.ToJsonString());
        byte[] head = Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"Content-Length: {body.Length}\r\n\r\n"));
        await _writing.WaitAsync();
        try
        {
            await _output.Writer.WriteAsync((byte[])[.. head, .. body]);
        }
        finally
        {
            _writing.Release();
        }
    }

    /**
    * <summary>
    * Reads a message.
    * </summary>
    * <param name="input">Where it comes from.</param>
    * <returns>The message; null at the end.</returns>
    */
    private static async Task<JsonObject?> ReadMessageAsync(Stream input)
    {
        int length = 0;
        while (true)
        {
            StringBuilder line = new();
            byte[] one = new byte[1];
            while (line.Length < 2 || line[^1] != '\n')
            {
                if (await input.ReadAsync(one) == 0)
                {
                    return null;
                }

                line.Append((char)one[0]);
            }

            if (line.Length == 2)
            {
                break;
            }

            string[] parts = line.ToString().Split(':', 2);
            length = parts[0] == "Content-Length" ? int.Parse(parts[1], CultureInfo.InvariantCulture) : length;
        }

        byte[] body = new byte[length];
        await input.ReadExactlyAsync(body);
        return JsonNode.Parse(body)!.AsObject();
    }
}

/**
* LspConnection.cs
* Author: Eric Hooks, 2026
* Purpose: JSON-RPC with a language server over two streams, in the protocol's framing. It is
* the only class that uses StreamJsonRpc.
*/

using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using StreamJsonRpc;
using Termde.Lsp.Protocol;
using Termde.Sdk.LanguageServers;

namespace Termde.Lsp;

/**
* <summary>
* Answers a request or takes a notification from a server.
* </summary>
* <param name="parameters">What it sent; null for nothing.</param>
* <param name="cancellationToken">Canceled when the server takes the request back.</param>
* <returns>The answer; ignored for a notification.</returns>
*/
internal delegate Task<JsonNode?> LspMessageHandler(JsonNode? parameters, CancellationToken cancellationToken);

/**
* <summary>
* A connection with a language server. What the server sends is handled one at a time, in its
* order, on a background thread.
* </summary>
*/
internal sealed class LspConnection : IDisposable
{
    /** <summary>Writes and reads the messages.</summary> */
    private readonly JsonRpc _rpc;

    /**
    * <summary>
    * Creates a connection; nothing is read before <see cref="Listen"/>.
    * </summary>
    * <param name="toServer">What the server reads.</param>
    * <param name="fromServer">What the server writes.</param>
    * <param name="handlers">What answers each of the server's methods; any other request is refused, and any other notification ignored.</param>
    */
    public LspConnection(Stream toServer, Stream fromServer, IReadOnlyDictionary<string, LspMessageHandler> handlers)
    {
        SystemTextJsonFormatter formatter = new() { JsonSerializerOptions = LspJson.Options };
        _rpc = new JsonRpc(new HeaderDelimitedMessageHandler(toServer, fromServer, formatter));
        foreach ((string method, LspMessageHandler handler) in handlers)
        {
            _rpc.AddLocalRpcMethod(HandlerTarget.Method, new HandlerTarget(handler), new JsonRpcMethodAttribute(method) { UseSingleObjectParameterDeserialization = true });
        }
    }

    /** <summary>Completes when the connection has ended, by either side; never fails.</summary> */
    public Task Ended => _rpc.Completion.ContinueWith(_ => { }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

    /** <summary>Starts reading what the server sends.</summary> */
    public void Listen()
    {
        _rpc.StartListening();
    }

    /**
    * <summary>
    * Sends a request.
    * </summary>
    * <param name="method">The method.</param>
    * <param name="parameters">Its parameters; null for none.</param>
    * <param name="cancellationToken">Takes the request back.</param>
    * <returns>The answer; null when the server has none.</returns>
    * <exception cref="LanguageServerException">The server refused it, or the connection ended.</exception>
    * <exception cref="OperationCanceledException">It was taken back.</exception>
    */
    public async Task<JsonNode?> RequestAsync(string method, object? parameters, CancellationToken cancellationToken)
    {
        try
        {
            JsonElement? answer = parameters is null
                ? await _rpc.InvokeWithCancellationAsync<JsonElement?>(method, arguments: null, cancellationToken).ConfigureAwait(false)
                : await _rpc.InvokeWithParameterObjectAsync<JsonElement?>(method, parameters, cancellationToken).ConfigureAwait(false);
            return ToNode(answer);
        }
        catch (RemoteRpcException exception)
        {
            // A lost connection has no code
            throw new LanguageServerException(exception.Message, exception) { Code = (int?)exception.ErrorCode ?? LanguageServerException.NotRunning };
        }
        catch (Exception exception) when (exception is ObjectDisposedException or IOException or InvalidOperationException)
        {
            throw new LanguageServerException("The language server is not running.", exception);
        }
    }

    /**
    * <summary>
    * Sends a notification.
    * </summary>
    * <param name="method">The method.</param>
    * <param name="parameters">Its parameters; null for none.</param>
    * <returns>A task that completes when it is sent, or the connection has ended.</returns>
    */
    public async Task NotifyAsync(string method, object? parameters)
    {
        try
        {
            Task sent = parameters is null ? _rpc.NotifyAsync(method) : _rpc.NotifyWithParameterObjectAsync(method, parameters);
            await sent.ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is ObjectDisposedException or IOException or ConnectionLostException)
        {
            // The server is gone, which the end of the connection tells
        }
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _rpc.Dispose();
    }

    /**
    * <summary>
    * Makes what was read of a message into a node.
    * </summary>
    * <param name="element">What was read.</param>
    * <returns>The node; null for nothing.</returns>
    */
    private static JsonNode? ToNode(JsonElement? element)
    {
        return element is { ValueKind: not (JsonValueKind.Null or JsonValueKind.Undefined) } value ? JsonSerializer.SerializeToNode(value) : null;
    }

    /**
    * <summary>
    * Gives a handler the form StreamJsonRpc calls.
    * </summary>
    * <param name="handler">The handler.</param>
    */
    private sealed class HandlerTarget(LspMessageHandler handler)
    {
        /** <summary>The method called.</summary> */
        public static MethodInfo Method { get; } = typeof(HandlerTarget).GetMethod(nameof(HandleAsync))!;

        /**
        * <summary>
        * Handles a message.
        * </summary>
        * <param name="parameters">Its parameters; none for a message without.</param>
        * <param name="cancellationToken">Canceled when the server takes a request back.</param>
        * <returns>The answer.</returns>
        */
        public Task<JsonNode?> HandleAsync(JsonElement? parameters = null, CancellationToken cancellationToken = default)
        {
            return handler(ToNode(parameters), cancellationToken);
        }
    }
}

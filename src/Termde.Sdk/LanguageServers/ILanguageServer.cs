/**
* ILanguageServer.cs
* Author: Eric Hooks, 2026
* Purpose: A running language server, as code written for one server's own requests uses it.
*/

using System.Text.Json.Nodes;
using Termde.Sdk.Commands;

namespace Termde.Sdk.LanguageServers;

/**
* <summary>
* Answers a request, or takes a notification, that a language server sent. Called on a
* background thread, one at a time in the order they came; until it returns or first awaits,
* nothing else the server sends is handled.
* </summary>
* <param name="server">The server.</param>
* <param name="parameters">What it sent; null for nothing.</param>
* <param name="cancellationToken">Canceled when the server takes the request back, or stops.</param>
* <returns>The answer; ignored for a notification.</returns>
*/
public delegate Task<JsonNode?> LanguageServerHandler(ILanguageServer server, JsonNode? parameters, CancellationToken cancellationToken);

/**
* <summary>
* A running language server. Safe to use from any thread.
* </summary>
*/
public interface ILanguageServer
{
    /** <summary>What describes it.</summary> */
    LanguageServerDefinition Definition { get; }

    /** <summary>The root folder of the project it was started for, as a full path.</summary> */
    string RootFolder { get; }

    /**
    * <summary>
    * Sends a request, after everything sent before it, so the server knows the text as it was
    * when this was called.
    * </summary>
    * <param name="method">The method, such as "textDocument/hover".</param>
    * <param name="parameters">Its parameters; null for none.</param>
    * <param name="cancellationToken">Takes the request back.</param>
    * <returns>The answer; null when the server has none.</returns>
    * <exception cref="LanguageServerException">The server refused the request, or is not running.</exception>
    * <exception cref="OperationCanceledException">The request was taken back.</exception>
    */
    Task<JsonNode?> RequestAsync(string method, JsonNode? parameters = null, CancellationToken cancellationToken = default);

    /**
    * <summary>
    * Sends a notification, after everything sent before it; does nothing when the server has
    * stopped.
    * </summary>
    * <param name="method">The method.</param>
    * <param name="parameters">Its parameters; null for none.</param>
    */
    void Notify(string method, JsonNode? parameters = null);
}

/**
* <summary>
* A request to a language server that failed. In a command it needs no catching: the user is
* shown its message.
* </summary>
*/
public sealed class LanguageServerException : CommandException
{
    /** <summary>The code of a request sent to a server that is not running, which no server uses.</summary> */
    public const int NotRunning = 0;

    /** <summary>Creates an exception with a general message.</summary> */
    public LanguageServerException()
        : this("The language server could not answer.")
    {
    }

    /**
    * <summary>
    * Creates an exception.
    * </summary>
    * <param name="message">Why the request failed.</param>
    */
    public LanguageServerException(string message)
        : base(message)
    {
    }

    /**
    * <summary>
    * Creates an exception for a failure underneath.
    * </summary>
    * <param name="message">Why the request failed.</param>
    * <param name="innerException">The failure.</param>
    */
    public LanguageServerException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /** <summary>The protocol's error code, such as -32601 for a method the server does not know; <see cref="NotRunning"/> when it did not answer.</summary> */
    public int Code { get; init; } = NotRunning;
}

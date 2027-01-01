/**
* GitAskpass.cs
* Author: Eric Hooks, 2026
* Purpose: Lets git and ssh ask the user for a name, a password, or a passphrase through
* termde's own prompt. They have no terminal to ask on, so they run a program that asks
* (askpass), which here is termde itself: it passes the question to the running termde.
*/

using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Termde.Sdk.Threading;
using Termde.Sdk.Views;

namespace Termde.Vcs.Git;

/**
* <summary>
* Answers the questions of git and ssh. It listens, on a socket only the user can reach, from
* the first time a program gets <see cref="GetEnvironment"/> until it is disposed of.
* </summary>
*/
public sealed partial class GitAskpass : IDisposable
{
    /** <summary>The environment variable with the socket's path.</summary> */
    public const string SocketVariable = "TERMDE_ASKPASS_SOCKET";

    /** <summary>The environment variable in which ssh says what kind of answer it wants: "confirm", or "none".</summary> */
    private const string KindVariable = "SSH_ASKPASS_PROMPT";

    /** <summary>The button that agrees.</summary> */
    private const string Yes = "yes";

    /** <summary>The longest question taken, in characters.</summary> */
    private const int MaxQuestion = 16 * 1024;

    /** <summary>The program git and ssh run to ask.</summary> */
    private readonly string _program;

    /** <summary>Asks the user.</summary> */
    private readonly IDialogService _dialogs;

    /** <summary>Where the user is asked.</summary> */
    private readonly IEditorLoop _loop;

    /** <summary>Writes what failed to the log file.</summary> */
    private readonly ILogger _logger;

    /** <summary>Takes back every question as termde ends.</summary> */
    private readonly CancellationTokenSource _ended = new();

    /** <summary>Lets one question be asked at a time: a dialog takes the place of another.</summary> */
    private readonly SemaphoreSlim _asking = new(1);

    /** <summary>Guards the start.</summary> */
    private readonly Lock _gate = new();

    /** <summary>The socket's own folder; null while it does not listen.</summary> */
    private string? _folder;

    /** <summary>The socket; null while it does not listen.</summary> */
    private Socket? _listener;

    /**
    * <summary>
    * Creates it; it does not listen yet.
    * </summary>
    * <param name="program">The program git and ssh run to ask, which runs <see cref="Ask"/>.</param>
    * <param name="dialogs">Asks the user.</param>
    * <param name="loop">Where the user is asked.</param>
    * <param name="logger">Writes what failed to the log file.</param>
    */
    public GitAskpass(string program, IDialogService dialogs, IEditorLoop loop, ILogger<GitAskpass> logger)
    {
        _program = program;
        _dialogs = dialogs;
        _loop = loop;
        _logger = logger;
    }

    /**
    * <summary>
    * Gives the environment variables with which git, and the ssh it runs, ask here. Credential
    * helpers the user configured are asked first, as always.
    * </summary>
    * <returns>The variables.</returns>
    */
    public IReadOnlyDictionary<string, string?> GetEnvironment()
    {
        return new Dictionary<string, string?>
        {
            ["GIT_ASKPASS"] = _program,
            ["SSH_ASKPASS"] = _program,

            // Also without a display, which ssh otherwise wants before it asks this way
            ["SSH_ASKPASS_REQUIRE"] = "force",
            ["GIT_TERMINAL_PROMPT"] = "0",
            [SocketVariable] = Listen(),
        };
    }

    /**
    * <summary>
    * Asks the termde that is running, as the program git or ssh started to ask.
    * </summary>
    * <param name="question">The question.</param>
    * <param name="output">Takes the answer.</param>
    * <returns>The exit code: 0 for an answer, 1 when the user gave none or there is no termde to ask.</returns>
    */
    public static int Ask(string question, TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (Environment.GetEnvironmentVariable(SocketVariable) is not { Length: > 0 } path)
        {
            return 1;
        }

        try
        {
            using Socket socket = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            socket.Connect(new UnixDomainSocketEndPoint(path));
            using NetworkStream stream = new(socket);
            using StreamWriter writer = new(stream) { AutoFlush = true };
            using StreamReader reader = new(stream);
            writer.WriteLine(JsonSerializer.Serialize(new Question(question, Environment.GetEnvironmentVariable(KindVariable))));
            if (reader.ReadLine() is not { } line || JsonSerializer.Deserialize<Answer>(line)?.Text is not { } text)
            {
                return 1;
            }

            output.WriteLine(text);
            output.Flush();
            return 0;
        }
        catch (Exception exception) when (exception is SocketException or IOException or JsonException or ArgumentException)
        {
            return 1;
        }
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        lock (_gate)
        {
            if (_ended.IsCancellationRequested)
            {
                return;
            }

            _ended.Cancel();
            _listener?.Dispose();
            if (_folder is not null)
            {
                try
                {
                    Directory.Delete(_folder, recursive: true);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    LogFailed(exception.Message);
                }
            }
        }
    }

    /**
    * <summary>
    * Starts listening, unless it does.
    * </summary>
    * <returns>The socket's path.</returns>
    */
    private string Listen()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_ended.IsCancellationRequested, this);
            if (_folder is null)
            {
                // In a folder of its own that only the user can enter, as made by this call
                string folder = Directory.CreateTempSubdirectory("termde-ask-").FullName;
                Socket listener = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                listener.Bind(new UnixDomainSocketEndPoint(Path.Combine(folder, "s")));
                listener.Listen();
                _listener = listener;
                _folder = folder;
                _ = AcceptAsync(listener);
            }

            return Path.Combine(_folder, "s");
        }
    }

    /**
    * <summary>
    * Takes questions until termde ends.
    * </summary>
    * <param name="listener">The socket.</param>
    * <returns>A task that completes at the end.</returns>
    */
    private async Task AcceptAsync(Socket listener)
    {
        try
        {
            while (true)
            {
                _ = AnswerAsync(await listener.AcceptAsync(_ended.Token).ConfigureAwait(false));
            }
        }
        catch (Exception exception) when (exception is OperationCanceledException or SocketException or ObjectDisposedException)
        {
            // termde ends
        }
    }

    /**
    * <summary>
    * Asks the user what a program asks, and answers it. The question goes when the program
    * does, as ssh's does once the user has touched a security key.
    * </summary>
    * <param name="client">The program.</param>
    * <returns>A task that completes when it is answered.</returns>
    */
    private async Task AnswerAsync(Socket client)
    {
        using CancellationTokenSource gone = CancellationTokenSource.CreateLinkedTokenSource(_ended.Token);
        try
        {
            using NetworkStream stream = new(client, ownsSocket: true);
            byte[] buffer = new byte[MaxQuestion];
            int length = 0;
            while (length == 0 || buffer[length - 1] != '\n')
            {
                int read = length < buffer.Length ? await stream.ReadAsync(buffer.AsMemory(length), gone.Token).ConfigureAwait(false) : 0;
                if (read == 0)
                {
                    return;
                }

                length += read;
            }

            if (JsonSerializer.Deserialize<Question>(buffer.AsSpan(0, length)) is not { Text: { } text } question)
            {
                return;
            }

            // Nothing more is sent, so this ends when the program does
            Task left = WatchAsync(stream, gone);
            await _asking.WaitAsync(gone.Token).ConfigureAwait(false);
            string? answer;
            try
            {
                answer = await AskUserAsync(text, question.Kind, gone.Token).ConfigureAwait(false);
            }
            finally
            {
                _asking.Release();
            }

            await stream.WriteAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new Answer(answer)) + "\n"), gone.Token).ConfigureAwait(false);
            await left.ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is OperationCanceledException or IOException or SocketException or JsonException or ObjectDisposedException)
        {
            if (!gone.IsCancellationRequested)
            {
                LogFailed(exception.Message);
            }
        }
    }

    /**
    * <summary>
    * Waits for a program to go.
    * </summary>
    * <param name="stream">What it writes to.</param>
    * <param name="gone">Canceled when it went.</param>
    * <returns>A task that completes when it went.</returns>
    */
    private static async Task WatchAsync(NetworkStream stream, CancellationTokenSource gone)
    {
        try
        {
            await stream.ReadAsync(new byte[1], gone.Token).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is OperationCanceledException or IOException or ObjectDisposedException)
        {
            // Gone as well
        }

        await gone.CancelAsync().ConfigureAwait(false);
    }

    /**
    * <summary>
    * Asks the user, on the loop.
    * </summary>
    * <param name="text">The question.</param>
    * <param name="kind">What kind of answer ssh wants: "confirm" for yes or no, "none" for one it does not need; else a text.</param>
    * <param name="cancellationToken">Takes the question back.</param>
    * <returns>The answer; null for none.</returns>
    */
    private Task<string?> AskUserAsync(string text, string? kind, CancellationToken cancellationToken)
    {
        TaskCompletionSource<string?> answered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _loop.Post(async () =>
        {
            try
            {
                string? answer = kind is "confirm" or "none"
                    ? await _dialogs.ConfirmAsync(
                        new Confirmation
                        {
                            Title = "Git",
                            Message = text.Trim(),
                            Buttons = kind == "none" ? [new DialogButton("cancel", "Cancel")] : [new DialogButton(Yes, "Yes"), new DialogButton("no", "No")],
                            DefaultButton = kind == "none" ? 0 : 1,
                        },
                        cancellationToken)
                    : await _dialogs.PromptAsync(new TextPrompt { Title = "Git", Message = text.Trim(), IsSecret = IsSecret(text) }, cancellationToken);
                answered.TrySetResult(kind is "confirm" or "none" && answer != Yes ? null : answer);
            }
            catch (Exception exception)
            {
                answered.TrySetException(exception);
            }
        });
        return answered.Task;
    }

    /**
    * <summary>
    * Tells whether the answer to a question must not be seen: every one but a user name, and
    * ssh's question whether to go on with a host it does not know.
    * </summary>
    * <param name="text">The question.</param>
    * <returns>True for a secret.</returns>
    */
    private static bool IsSecret(string text)
    {
        return !text.StartsWith("Username", StringComparison.OrdinalIgnoreCase) && !text.Contains("(yes/no", StringComparison.Ordinal);
    }

    /**
    * <summary>Logs a question that could not be answered, without what was asked or answered.</summary>
    * <param name="problem">Why not.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "A question of git's could not be answered: {Problem}")]
    private partial void LogFailed(string problem);

    /**
    * <summary>What the program asks.</summary>
    * <param name="Text">The question.</param>
    * <param name="Kind">What kind of answer ssh wants; null for a text.</param>
    */
    private sealed record Question(string Text, string? Kind);

    /**
    * <summary>What it is told.</summary>
    * <param name="Text">The answer; null for none.</param>
    */
    private sealed record Answer(string? Text);
}

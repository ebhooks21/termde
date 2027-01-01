/**
* GitAskpassTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests that git asks for a name and a password through termde: with the real git, the
* real termde-askpass beside termde, and a user the tests play.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Termde.Core.Platform.Processes;
using Termde.Sdk.Threading;
using Termde.Sdk.Views;
using Termde.Vcs.Git;

namespace Termde.App.Tests;

/**
* <summary>
* Tests for <see cref="GitAskpass"/>.
* </summary>
*/
public sealed class GitAskpassTests : IDisposable
{
    /** <summary>The program git runs to ask, as it is beside termde.</summary> */
    private static readonly string Program = Path.Combine(AppContext.BaseDirectory, "termde-askpass");

    /** <summary>Runs git.</summary> */
    private readonly ProcessRunner _processes = new(new PathExecutableLocator(), NullLogger<ProcessRunner>.Instance);

    /** <summary>The user.</summary> */
    private readonly User _user = new();

    /** <summary>What is tested.</summary> */
    private readonly GitAskpass _askpass;

    /** <summary>Creates what is tested.</summary> */
    public GitAskpassTests()
    {
        _askpass = new GitAskpass(Program, _user, new Loop(), NullLogger<GitAskpass>.Instance);
    }

    /** <summary>Stops what a test waits for when it is canceled.</summary> */
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /** <inheritdoc/> */
    public void Dispose()
    {
        _askpass.Dispose();
    }

    /** <summary>git asks for the name, which is seen, and the password, which is not, and takes the answers; without one it fails rather than wait.</summary> */
    [Fact]
    public async Task GitAsksTheUser()
    {
        _user.Answers.Enqueue("me é");
        _user.Answers.Enqueue(" p'w$");
        ProcessResult result = await FillAsync();
        Assert.Contains("username=me é\npassword= p'w$\n", result.StandardOutput, StringComparison.Ordinal);
        Assert.Equal(2, _user.Prompts.Count);
        Assert.Equal(("Username for 'https://example.com':", false), (_user.Prompts[0].Message, _user.Prompts[0].IsSecret));
        Assert.True(_user.Prompts[1].IsSecret);

        _user.Answers.Enqueue(null);
        _user.Answers.Enqueue(null);
        Assert.False((await FillAsync()).Succeeded);
    }

    /** <summary>ssh's questions: whether to go on, a confirmation, and a passphrase.</summary> */
    [Fact]
    public async Task SshAsksTheUser()
    {
        _user.Answers.Enqueue("yes");
        Assert.Equal((0, "yes\n"), await AskAsync("Are you sure you want to continue connecting (yes/no/[fingerprint])? ", null, Cancellation));
        Assert.False(_user.Prompts[^1].IsSecret);
        _user.Answers.Enqueue("open");
        Assert.Equal((0, "open\n"), await AskAsync("Enter passphrase for key '/k': ", null, Cancellation));
        Assert.True(_user.Prompts[^1].IsSecret);
        _user.Answers.Enqueue("yes");
        Assert.Equal(0, (await AskAsync("Allow use of key?", "confirm", Cancellation)).ExitCode);
        _user.Answers.Enqueue("no");
        Assert.Equal(1, (await AskAsync("Allow use of key?", "confirm", Cancellation)).ExitCode);
    }

    /** <summary>A question goes when the program that asks is stopped, and when termde ends; the socket goes with termde, and only the user can reach it.</summary> */
    [Fact]
    public async Task AQuestionGoesWithItsProgram()
    {
        string socket = _askpass.GetEnvironment()[GitAskpass.SocketVariable]!;
        string folder = Path.GetDirectoryName(socket)!;
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(folder));
        }

        using CancellationTokenSource stop = new();
        Task<(int, string)> asked = AskAsync("Touch your key", "none", stop.Token);
        await _user.Waits.WaitAsync(Cancellation);
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => asked);
        await _user.TakenBack.WaitAsync(Cancellation);

        asked = AskAsync("Touch your key", "none", Cancellation);
        await _user.Waits.WaitAsync(Cancellation);
        _askpass.Dispose();
        Assert.Equal(1, (await asked).Item1);
        Assert.False(Directory.Exists(folder));
    }

    /** <summary>Without a termde to ask, the program says so by failing, at once.</summary> */
    [Fact]
    public async Task WithoutTermdeThereIsNoAnswer()
    {
        ProcessResult result = await _processes.RunAsync(new ProcessRequest { FileName = Program, Arguments = ["Password: "], Environment = new Dictionary<string, string?> { [GitAskpass.SocketVariable] = null } }, Cancellation);
        Assert.Equal((1, string.Empty), (result.ExitCode, result.StandardOutput));
        result = await _processes.RunAsync(new ProcessRequest { FileName = Program, Arguments = ["Password: "], Environment = new Dictionary<string, string?> { [GitAskpass.SocketVariable] = "/nowhere/s" } }, Cancellation);
        Assert.Equal((1, string.Empty), (result.ExitCode, result.StandardOutput));
    }

    /**
    * <summary>Has git find the name and password of a site, which nothing but the user knows.</summary>
    * <returns>What git printed.</returns>
    */
    private Task<ProcessResult> FillAsync()
    {
        Dictionary<string, string?> environment = new(_askpass.GetEnvironment()) { ["GIT_CONFIG_GLOBAL"] = "/dev/null", ["GIT_CONFIG_NOSYSTEM"] = "1", ["LC_ALL"] = "C" };
        return _processes.RunAsync(
            new ProcessRequest { FileName = "git", Arguments = ["credential", "fill"], WorkingDirectory = Path.GetTempPath(), Environment = environment, StandardInput = "protocol=https\nhost=example.com\n\n" },
            Cancellation);
    }

    /**
    * <summary>Asks as ssh does.</summary>
    * <param name="question">The question.</param>
    * <param name="kind">What kind of answer is wanted; null for a text.</param>
    * <param name="stop">Stops the program.</param>
    * <returns>The exit code and what was printed.</returns>
    */
    private async Task<(int ExitCode, string Output)> AskAsync(string question, string? kind, CancellationToken stop)
    {
        Dictionary<string, string?> environment = new(_askpass.GetEnvironment()) { ["SSH_ASKPASS_PROMPT"] = kind };
        ProcessResult result = await _processes.RunAsync(new ProcessRequest { FileName = environment["SSH_ASKPASS"]!, Arguments = [question], Environment = environment }, stop);
        return (result.ExitCode, result.StandardOutput);
    }

    /** <summary>A loop that runs work at once.</summary> */
    private sealed class Loop : IEditorLoop
    {
        /** <inheritdoc/> */
        public void Post(Action work)
        {
            work();
        }
    }

    /** <summary>A user who answers what the test says, or, without that, not until the question is taken back.</summary> */
    private sealed class User : IDialogService
    {
        /** <summary>The answers, in order.</summary> */
        public Queue<string?> Answers { get; } = new();

        /** <summary>The texts asked for.</summary> */
        public List<TextPrompt> Prompts { get; } = [];

        /** <summary>Let go when a question waits.</summary> */
        public SemaphoreSlim Waits { get; } = new(0);

        /** <summary>Let go when a question is taken back.</summary> */
        public SemaphoreSlim TakenBack { get; } = new(0);

        /** <inheritdoc/> */
        public Task<string?> ConfirmAsync(Confirmation confirmation, CancellationToken cancellationToken = default)
        {
            return AnswerAsync(cancellationToken);
        }

        /** <inheritdoc/> */
        public Task<string?> PromptAsync(TextPrompt prompt, CancellationToken cancellationToken = default)
        {
            Prompts.Add(prompt);
            return AnswerAsync(cancellationToken);
        }

        /** <inheritdoc/> */
        public Task<IReadOnlyList<string>?> FillAsync(Form form, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        /** <inheritdoc/> */
        public Task<PickListItem<T>?> PickAsync<T>(PickList<T> list, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        /**
        * <summary>Answers.</summary>
        * <param name="cancellationToken">Takes the question back.</param>
        * <returns>The answer.</returns>
        */
        private async Task<string?> AnswerAsync(CancellationToken cancellationToken)
        {
            if (Answers.TryDequeue(out string? answer))
            {
                return answer;
            }

            Waits.Release();
            try
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
                return null;
            }
            finally
            {
                TakenBack.Release();
            }
        }
    }
}
